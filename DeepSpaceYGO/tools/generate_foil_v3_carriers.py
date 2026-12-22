#!/usr/bin/env python3
"""Generate packed Foil V3 data. Use --diag-only for the Rank 5 carrier."""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

SEED = 20261220
SIZE = 1024
CARD_ASPECT = 140.0 / 202.0
# Physical periods: coarse enough that tear (140px) shows ~6–9 lines, not a gauze.

ORTHO_PERIOD = 0.10
BAND_FRAC = 0.035    # bright core width as fraction of period (~3.5%)
SOFT = 0.025


def make_grid(n: int):
    i = (np.arange(n) + 0.5) / n
    u, v = np.meshgrid(i, i)
    return u, v


def hash2(ix, iy, seed, period):
    ix = np.mod(ix, period)
    iy = np.mod(iy, period)
    n = (ix.astype(np.int64) * 374761393 + iy.astype(np.int64) * 668265263 + seed * 1274126177) & 0x7FFFFFFF
    n = (n ^ (n >> 13)) * 1274126177
    return ((n ^ (n >> 16)) & 0x7FFFFFFF).astype(np.float64) / 0x7FFFFFFF


def value_noise(u, v, cells, seed):
    x, y = u * cells, v * cells
    x0, y0 = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = x - x0, y - y0
    sx, sy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    n00 = hash2(x0, y0, seed, cells)
    n10 = hash2(x0 + 1, y0, seed, cells)
    n01 = hash2(x0, y0 + 1, seed, cells)
    n11 = hash2(x0 + 1, y0 + 1, seed, cells)
    return (n00 * (1 - sx) + n10 * sx) * (1 - sy) + (n01 * (1 - sx) + n11 * sx) * sy


def sparse_band(phase: np.ndarray, band_frac: float, soft: float) -> np.ndarray:
    """Thin bright ridge once per period; rest near 0."""
    t = (phase % 1.0)
    # distance to 0.5 peak
    d = np.abs(t - 0.5)
    half = band_frac * 0.5
    core = np.clip(1.0 - d / max(half, 1e-6), 0.0, 1.0)
    # soften edges
    core = core * core
    # soft halo
    halo = np.exp(-((d - half).clip(0) / max(soft, 1e-6)) ** 2) * 0.25
    return np.clip(core + halo, 0.0, 1.0)


def build_diag(size: int):
    """Tile short, bevel-ended facets in card space, with one reflection axis per facet."""
    rng = np.random.default_rng(SEED)
    # One repeat in pixels at the reference inspection size (tiling 1.35).
    h = 498.0
    w = h * CARD_ASPECT
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 255))
    draw = ImageDraw.Draw(canvas)
    # Staggered, broken rows. Integer windings keep the slant continuous across seams.
    nx, ny = 89, 129
    for row in range(ny):
        x = rng.uniform(-6, 6)
        while x < w:
            length = rng.uniform(3.4, 7.6)
            width = length * rng.uniform(0.46, 0.78)
            y = ((row - nx * x / w) * h / ny + rng.uniform(-1.25, 1.25)) % h
            theta = rng.normal(-math.pi / 4, 0.085)
            c, t = math.cos(theta), math.sin(theta)
            # Premultiply direction by reflectance for filtered/mipmapped samples.
            a = rng.uniform(0.52, 1)
            dx, dy = rng.uniform(-1, 1, 2)
            data = tuple(round(255 * q) for q in (a, a*(dx+1)/2, a*(dy+1)/2, 1))
            cut = rng.uniform(0.08, 0.4)
            corners = [(0, 0), (cut, -0.5), (0.77, -0.38), (1, -0.06), (1-cut, 0.5), (0.16, 0.36)]
            points = [(x+c*u*length-t*v*width, y+t*u*length+c*v*width) for u,v in corners]
            for ox in ([0, w] if x < 3 else [0, -w] if x > w-16 else [0]):
                for oy in ([0, h] if y < 16 else [0, -h] if y > h-3 else [0]):
                    draw.polygon([((px+ox)*size/w, (py+oy)*size/h) for px,py in points], fill=data)
            x += length * c + rng.uniform(1.5, 5.4)
    rgba = np.asarray(canvas)
    return rgba, {"rows": ny, "frac_gt_0.15": float((rgba[...,0] > 38).mean())}


def build_ortho(size: int) -> np.ndarray:
    u, v = make_grid(size)
    freq = max(1, int(round(1.0 / ORTHO_PERIOD)))
    warp_h = (value_noise(u, v, 8, SEED + 21) - 0.5) * 0.035
    warp_v = (value_noise(u, v, 8, SEED + 27) - 0.5) * 0.035
    # Horizontal lines (constant v bands) → 0° family
    h = sparse_band(freq * v + warp_h, BAND_FRAC, SOFT)
    # Vertical lines (constant u bands) → 90° family
    vv = sparse_band(freq * u + warp_v, BAND_FRAC, SOFT)
    wh = np.clip((value_noise(u, v, 22, SEED + 31) - 0.40) / 0.38, 0, 1) ** 1.35
    wv = np.clip((value_noise(u, v, 22, SEED + 37) - 0.40) / 0.38, 0, 1) ** 1.35
    h *= wh
    vv *= wv
    spark = value_noise(u * 1.5, v * 1.5, 64, SEED + 41)
    spark = np.clip((spark - 0.80) / 0.16, 0.0, 1.0) ** 3
    rgba = np.zeros((size, size, 4), np.uint8)
    rgba[..., 0] = (np.clip(h, 0, 1) * 255).astype(np.uint8)
    rgba[..., 1] = (np.clip(vv, 0, 1) * 255).astype(np.uint8)
    rgba[..., 2] = (np.clip(np.maximum(h, vv) * 0.7 + spark * 0.5, 0, 1) * 255).astype(np.uint8)
    rgba[..., 3] = (np.clip(np.maximum(h, vv) * 0.85 + spark * 0.4, 0, 1) * 255).astype(np.uint8)
    return rgba, {
        "freq": freq,
        "H_mean": float(h.mean()),
        "V_mean": float(vv.mean()),
        "frac_combined_gt_0.15": float((np.maximum(h, vv) > 0.15).mean()),
    }


def write_meta(path: Path, guid: str):
    path.write_text(
        f"""fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 12
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: 0
    linearTexture: 1
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMasterTextureLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 2
    mipBias: -0.5
    wrapU: 0
    wrapV: 0
    wrapW: 0
  nPOTScale: 1
  lightmap: 0
  compressionQuality: 50
  spriteMode: 0
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsPerUnit: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 0
  spriteTessellationDetail: -1
  textureType: 0
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 1
  applyGammaDecoding: 0
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 1024
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    physicsShape: []
    bones: []
    spriteID: 
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
  spritePackingTag: 
  pSDRemoveMatte: 0
  pSDShowRemoveMatteOption: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
""",
        encoding="utf-8",
    )


def main():
    root = Path(__file__).resolve().parents[1]
    asset = root / "UnityFoilBuilder" / "Assets" / "Textures" / "Foil" / "foil_v3"
    report = root / "_tmp" / "foil_v3"
    asset.mkdir(parents=True, exist_ok=True)
    report.mkdir(parents=True, exist_ok=True)

    np.random.seed(SEED)
    diag, dmeta = build_diag(SIZE)
    parser = argparse.ArgumentParser()
    parser.add_argument("--diag-only", action="store_true")
    only = parser.parse_args().diag_only
    if only:
        Image.fromarray(diag).save(asset / "foil_v3_diag_light.png", optimize=True)
        ometa = json.loads((asset / "generation_params.json").read_text(encoding="utf-8"))["ortho"]
    else:
        ortho, ometa = build_ortho(SIZE)

        for name, arr in (("foil_v3_diag_light.png", diag), ("foil_v3_ortho_light.png", ortho)):
            Image.fromarray(arr, "RGBA").save(asset / name, optimize=True)
            Image.fromarray(arr, "RGBA").save(report / name, optimize=True)

        write_meta(asset / "foil_v3_diag_light.png.meta", "c4d5e6f708192a3b4c5d6e7f8091a2b3")
        write_meta(asset / "foil_v3_ortho_light.png.meta", "d5e6f708192a3b4c5d6e7f8091a2b3c4")
        (asset.parent / "foil_v3.meta").write_text(
            "fileFormatVersion: 2\nguid: e6f708192a3b4c5d6e7f8091a2b3c4d5\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
            encoding="utf-8",
        )

    channels = f"""# foil_v3 CHANNELS

Seed `{SEED}` size `{SIZE}`

## foil_v3_diag_light.png (Rank 5)
- R: short 45° facet reflectance
- GB: preferred tilt (remapped to 0..1 and multiplied by R)
- A: opaque
{json.dumps(dmeta, indent=2)}

## foil_v3_ortho_light.png (Rank 6/7)
- R: sparse 0° (horizontal) band lightness
- G: sparse 90° (vertical) band lightness
- B: combined + sparkle
- A: combined mask
{json.dumps(ometa, indent=2)}

## Semantics
Lightness carriers for Color → ColorDodge. Dark ≈ leave art unchanged.
NOT additive ridge emission (Foil V2).
"""
    (asset / "CHANNELS.md").write_text(channels, encoding="utf-8")
    (report / "CHANNELS.md").write_text(channels, encoding="utf-8")
    params = {
        "seed": SEED,
        "size": SIZE,
        "ortho_period": ORTHO_PERIOD,
        "band_frac": BAND_FRAC,
        "diag": dmeta,
        "ortho": ometa,
        "gates": {
            "diag_facets": 0.15 < dmeta["frac_gt_0.15"] < 0.55,
            "ortho_sparse": ometa["frac_combined_gt_0.15"] < 0.14,
        },
    }
    (report / "generation_params.json").write_text(json.dumps(params, indent=2), encoding="utf-8")
    (asset / "generation_params.json").write_text(json.dumps(params, indent=2), encoding="utf-8")
    ok = all(params["gates"].values())
    print(json.dumps(params, indent=2))
    print("ASSET_PASS" if ok else "ASSET_FAIL")
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
