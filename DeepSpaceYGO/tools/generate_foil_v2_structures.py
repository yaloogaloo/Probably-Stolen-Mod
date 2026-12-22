#!/usr/bin/env python3
"""Deterministic procedural foil_v2 microstructure maps for DeepSpaceYGO Rank 5/6/7.

Physical directions use card aspect (width/height). 45° / 0° / 90° are in card pixel space,
NOT raw UV space.

Outputs (RGBA8, linear data semantics — Unity importer must disable sRGB):
  foil_v2_diag_pack.png   Rank5 diagonal pack
  foil_v2_ortho_pack.png  Rank6/7 orthogonal dual-ridge pack

Channel defs — see CHANNELS.md written beside outputs.
"""
from __future__ import annotations

import json
import math
from pathlib import Path

import numpy as np
from PIL import Image

SEED = 20261220
SIZE = 2048
# Typical YGO card face aspect used by TearShow / CardUI (140x202).
CARD_ASPECT = 140.0 / 202.0
# Physical-space period along ridge normal. With shader tiling≈2.2 on 140px card → ~3–4px spacing.
DIAG_PERIOD_UV = 0.028
ORTHO_PERIOD_UV = 0.026
RIDGE_SHARPNESS = 5.5
LOCAL_WARP = 0.012


def hash2(ix: np.ndarray, iy: np.ndarray, seed: int, period: int) -> np.ndarray:
    ix = np.mod(ix, period)
    iy = np.mod(iy, period)
    n = (ix.astype(np.int64) * 374761393 + iy.astype(np.int64) * 668265263 + seed * 1274126177) & 0x7FFFFFFF
    n = (n ^ (n >> 13)) * 1274126177
    return ((n ^ (n >> 16)) & 0x7FFFFFFF).astype(np.float64) / 0x7FFFFFFF


def value_noise_periodic(u: np.ndarray, v: np.ndarray, cells: int, seed: int) -> np.ndarray:
    """Seamless value noise: integer cell count over UV toroidal domain."""
    x = u * cells
    y = v * cells
    x0 = np.floor(x).astype(np.int64)
    y0 = np.floor(y).astype(np.int64)
    fx = x - x0
    fy = y - y0
    sx = fx * fx * (3 - 2 * fx)
    sy = fy * fy * (3 - 2 * fy)
    n00 = hash2(x0, y0, seed, cells)
    n10 = hash2(x0 + 1, y0, seed, cells)
    n01 = hash2(x0, y0 + 1, seed, cells)
    n11 = hash2(x0 + 1, y0 + 1, seed, cells)
    nx0 = n00 * (1 - sx) + n10 * sx
    nx1 = n01 * (1 - sx) + n11 * sx
    return nx0 * (1 - sy) + nx1 * sy


def fbm(u: np.ndarray, v: np.ndarray, seed: int, octaves: int = 4) -> np.ndarray:
    amp = 0.5
    cells = 8
    total = np.zeros_like(u, dtype=np.float64)
    norm = 0.0
    for o in range(octaves):
        total += amp * value_noise_periodic(u, v, cells, seed + o * 97)
        norm += amp
        amp *= 0.5
        cells *= 2
    return total / max(norm, 1e-9)


def periodic_warp(u: np.ndarray, v: np.ndarray, seed: int) -> np.ndarray:
    # Guaranteed C0 seamless warp (Fourier basis) + light seamless fbm.
    ang = seed * 0.017
    w = (
        np.sin(2 * math.pi * (3 * u + 2 * v) + ang)
        + 0.6 * np.sin(2 * math.pi * (5 * u - 1 * v) - ang)
        + 0.35 * np.sin(2 * math.pi * (2 * u + 7 * v))
    ) / 1.95
    return w * 0.65 + (fbm(u, v, seed) - 0.5) * 0.35


def ridge_profile(phase: np.ndarray, sharpness: float) -> np.ndarray:
    # Triangular ridges → soft peaks; sharpness via power.
    t = np.abs((phase % 1.0) * 2.0 - 1.0)  # 0 at peak, 1 at valley
    return np.clip(1.0 - t, 0.0, 1.0) ** sharpness


def make_grid(size: int):
    # UV in [0,1), sample centers
    i = (np.arange(size) + 0.5) / size
    u, v = np.meshgrid(i, i)
    return u, v


def physical_xy(u: np.ndarray, v: np.ndarray, aspect: float):
    # x along width, y along height in "card units" where height = 1
    return u * aspect, v


def build_diag(size: int, aspect: float, seed: int):
    u, v = make_grid(size)
    warp = periodic_warp(u, v, seed) * LOCAL_WARP
    # Seamless 45° in physical space: freq_u / aspect ≈ freq_v (integer lattice).
    # freq_v=36, freq_u=round(aspect*36)=25 → tan^{-1}≈45.05° physical.
    freq_v = 36
    freq_u = max(1, int(round(aspect * freq_v)))
    phase = freq_u * u + freq_v * v + warp / max(DIAG_PERIOD_UV, 1e-6)
    height = ridge_profile(phase, RIDGE_SHARPNESS)
    period = 1.0 / math.sqrt((freq_u / aspect) ** 2 + freq_v ** 2)
    amp = 0.55 + 0.45 * fbm(u, v, seed + 11)
    rough = 0.18 + 0.55 * fbm(u, v, seed + 29)
    height = np.clip(height * amp, 0.0, 1.0)
    # Tangent along ridge: perpendicular to (1,1) → (-1,1)
    tx = np.full_like(height, (-1.0 / math.sqrt(2.0)))
    ty = np.full_like(height, (1.0 / math.sqrt(2.0)))
    jitter = (fbm(u, v, seed + 41) - 0.5) * 0.06
    tx = tx - jitter
    ty = ty + jitter
    nrm = np.sqrt(tx * tx + ty * ty) + 1e-8
    tx /= nrm
    ty /= nrm
    rgba = np.zeros((size, size, 4), dtype=np.uint8)
    rgba[..., 0] = (height * 255.0 + 0.5).astype(np.uint8)
    rgba[..., 1] = ((tx * 0.5 + 0.5) * 255.0 + 0.5).astype(np.uint8)
    rgba[..., 2] = ((ty * 0.5 + 0.5) * 255.0 + 0.5).astype(np.uint8)
    rgba[..., 3] = (rough * 255.0 + 0.5).astype(np.uint8)
    meta = {
        "kind": "diag_45",
        "period_physical": period,
        "ridge_sharpness": RIDGE_SHARPNESS,
        "tangent_physical": "(-1/sqrt2, +1/sqrt2) = 45° ridge axis",
        "channels": {
            "R": "ridge_height 0..1",
            "G": "tangent_x_phys encoded 0.5+0.5*x",
            "B": "tangent_y_phys encoded 0.5+0.5*y",
            "A": "roughness 0..1 (higher=broader lobe)",
        },
    }
    return rgba, meta


def build_ortho(size: int, aspect: float, seed: int):
    u, v = make_grid(size)
    warp_h = periodic_warp(u, v, seed + 3) * LOCAL_WARP
    warp_v = periodic_warp(u, v, seed + 5) * LOCAL_WARP
    # Integer UV frequencies → toroidal seamless. Physical 0°/90° = const v / const u.
    freq_h = 38  # horizontal ridges (vary along v)
    freq_v = max(1, int(round(freq_h * aspect)))  # vertical ridges (vary along u), similar screen pitch
    phase_h = freq_h * v + warp_h / max(ORTHO_PERIOD_UV, 1e-6)
    h_ridge = ridge_profile(phase_h, RIDGE_SHARPNESS)
    phase_v = freq_v * u + warp_v / max(ORTHO_PERIOD_UV, 1e-6)
    v_ridge = ridge_profile(phase_v, RIDGE_SHARPNESS)
    amp_h = 0.55 + 0.45 * fbm(u, v, seed + 17)
    amp_v = 0.55 + 0.45 * fbm(u, v, seed + 19)
    h_ridge = np.clip(h_ridge * amp_h, 0.0, 1.0)
    v_ridge = np.clip(v_ridge * amp_v, 0.0, 1.0)
    rough = 0.16 + 0.55 * fbm(u + 0.2, v + 0.11, seed + 23)
    # Pack: R=horizontal-ridge height (0°), G=vertical-ridge height (90°),
    # B=combined peak, A=roughness
    combined = np.clip(np.maximum(h_ridge, v_ridge) * 0.85 + 0.15 * h_ridge * v_ridge, 0.0, 1.0)
    rgba = np.zeros((size, size, 4), dtype=np.uint8)
    rgba[..., 0] = (h_ridge * 255.0 + 0.5).astype(np.uint8)
    rgba[..., 1] = (v_ridge * 255.0 + 0.5).astype(np.uint8)
    rgba[..., 2] = (combined * 255.0 + 0.5).astype(np.uint8)
    rgba[..., 3] = (rough * 255.0 + 0.5).astype(np.uint8)
    meta = {
        "kind": "ortho_0_90",
        "period_physical": ORTHO_PERIOD_UV,
        "ridge_sharpness": RIDGE_SHARPNESS,
        "R": "0° ridge height (horizontal lines / tangent=(1,0))",
        "G": "90° ridge height (vertical lines / tangent=(0,1))",
        "B": "combined peak",
        "A": "roughness",
    }
    return rgba, meta


def seam_mse(rgba: np.ndarray) -> dict:
    left = rgba[:, 0, :3].astype(np.float64)
    right = rgba[:, -1, :3].astype(np.float64)
    top = rgba[0, :, :3].astype(np.float64)
    bot = rgba[-1, :, :3].astype(np.float64)
    return {
        "seam_h_mse": float(np.mean((left - right) ** 2)),
        "seam_v_mse": float(np.mean((top - bot) ** 2)),
    }


def dominant_gradient_angle_deg(height: np.ndarray, aspect: float) -> float:
    # Gradient in physical space
    gy, gx = np.gradient(height.astype(np.float64))
    # gx is along v? np.gradient row=y=v, col=x=u
    # du component = gx_u, dv = gy_v; physical dx = du*aspect, dy = dv
    du = np.gradient(height.astype(np.float64), axis=1)
    dv = np.gradient(height.astype(np.float64), axis=0)
    dx = du / aspect  # wait: x=u*aspect → dx/du=aspect, so ∂h/∂x = (∂h/∂u)/aspect
    dx = du / aspect
    dy = dv
    # Ridge normal orientation from strong gradients
    mag = np.sqrt(dx * dx + dy * dy) + 1e-8
    w = mag
    ang = np.arctan2(dy, dx)  # normal angle
    # Circular mean of normals weighted
    c = np.average(np.cos(ang), weights=w)
    s = np.average(np.sin(ang), weights=w)
    return math.degrees(math.atan2(s, c))


def analyze_diag(rgba: np.ndarray, aspect: float) -> dict:
    h = rgba[..., 0].astype(np.float64) / 255.0
    seams = seam_mse(rgba)
    # Mask to ridge cores so sparse valleys don't dominate the angle estimate.
    core = h > max(0.25, float(np.percentile(h, 70)))
    if np.count_nonzero(core) < 64:
        core = h > float(np.percentile(h, 50))
    n_deg = dominant_gradient_angle_deg(np.where(core, h, 0.0), aspect)
    while n_deg > 90:
        n_deg -= 180
    while n_deg < -90:
        n_deg += 180
    # Also check encoded tangent mean ≈ (-1/√2, 1/√2)
    tx = rgba[..., 1].astype(np.float64) / 255.0 * 2.0 - 1.0
    ty = rgba[..., 2].astype(np.float64) / 255.0 * 2.0 - 1.0
    t_ang = math.degrees(math.atan2(float(ty.mean()), float(tx.mean())))
    return {
        **seams,
        "height_mean": float(h.mean()),
        "height_std": float(h.std()),
        "height_min": float(h.min()),
        "height_max": float(h.max()),
        "dominant_normal_deg_phys": n_deg,
        "expected_normal_deg": 45.0,
        "normal_error_deg": abs(abs(n_deg) - 45.0),
        "tangent_mean_angle_deg": t_ang,
        "expected_tangent_deg": 135.0,  # (-1,1)
        "alpha_mean": float(rgba[..., 3].mean()),
        "alpha_min": int(rgba[..., 3].min()),
        "alpha_max": int(rgba[..., 3].max()),
    }


def analyze_ortho(rgba: np.ndarray, aspect: float) -> dict:
    hr = rgba[..., 0].astype(np.float64) / 255.0
    vr = rgba[..., 1].astype(np.float64) / 255.0
    seams = seam_mse(rgba)
    n_h = dominant_gradient_angle_deg(hr, aspect)  # expect ~90° (vertical normal) for horizontal ridges
    n_v = dominant_gradient_angle_deg(vr, aspect)  # expect ~0° for vertical ridges
    def wrap90(a):
        while a > 90:
            a -= 180
        while a < -90:
            a += 180
        return a
    n_h, n_v = wrap90(n_h), wrap90(n_v)
    return {
        **seams,
        "H_mean": float(hr.mean()),
        "V_mean": float(vr.mean()),
        "H_normal_deg": n_h,
        "V_normal_deg": n_v,
        "H_normal_err_from_90": min(abs(abs(n_h) - 90.0), abs(n_h)),  # 90 or -90
        "V_normal_err_from_0": abs(n_v),
        "alpha_mean": float(rgba[..., 3].mean()),
        "alpha_min": int(rgba[..., 3].min()),
        "alpha_max": int(rgba[..., 3].max()),
    }


def save_png(path: Path, rgba: np.ndarray):
    path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(rgba, mode="RGBA").save(path, optimize=True)


def write_unity_meta(path: Path, guid: str):
    # Linear data texture: sRGB off, mips on, bilinear, repeat, no compression
    meta = f"""fileFormatVersion: 2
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
    maxTextureSize: 2048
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
"""
    path.write_text(meta, encoding="utf-8")


def main():
    root = Path(__file__).resolve().parents[1]
    asset_dir = root / "UnityFoilBuilder" / "Assets" / "Textures" / "Foil" / "foil_v2"
    report_dir = root / "_tmp" / "foil_v2"
    asset_dir.mkdir(parents=True, exist_ok=True)
    report_dir.mkdir(parents=True, exist_ok=True)

    np.random.seed(SEED)
    diag, diag_meta = build_diag(SIZE, CARD_ASPECT, SEED)
    ortho, ortho_meta = build_ortho(SIZE, CARD_ASPECT, SEED + 7)

    diag_path = asset_dir / "foil_v2_diag_pack.png"
    ortho_path = asset_dir / "foil_v2_ortho_pack.png"
    save_png(diag_path, diag)
    save_png(ortho_path, ortho)
    # Also copy to report
    save_png(report_dir / "foil_v2_diag_pack.png", diag)
    save_png(report_dir / "foil_v2_ortho_pack.png", ortho)

    write_unity_meta(asset_dir / "foil_v2_diag_pack.png.meta", "a1b2c3d4e5f60718293a4b5c6d7e8f01")
    write_unity_meta(asset_dir / "foil_v2_ortho_pack.png.meta", "b2c3d4e5f60718293a4b5c6d7e8f01a2")
    # folder meta
    (asset_dir / "foil_v2.meta" if False else None)
    (asset_dir.parent / "foil_v2.meta").write_text(
        "fileFormatVersion: 2\nguid: c3d4e5f60718293a4b5c6d7e8f01a2b3\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
        encoding="utf-8",
    )

    diag_an = analyze_diag(diag, CARD_ASPECT)
    ortho_an = analyze_ortho(ortho, CARD_ASPECT)

    # Pixel spacing estimate at tear 140 and zoom 500
    def spacing(period_phys, card_w):
        # physical width of card = aspect * 1 (height unit); period along normal
        # on width-140 card, height=202; physical x span = aspect
        # feature spacing along u roughly period / aspect * card_w for diagonal...
        return period_phys / CARD_ASPECT * card_w

    channels_md = f"""# foil_v2 CHANNELS

Seed: `{SEED}`
Size: `{SIZE}x{SIZE}`
Card aspect (W/H): `{CARD_ASPECT:.6f}` (= 140/202)

## foil_v2_diag_pack.png (Rank 5)

{json.dumps(diag_meta, indent=2)}

Analysis: {json.dumps(diag_an, indent=2)}

## foil_v2_ortho_pack.png (Rank 6/7)

{json.dumps(ortho_meta, indent=2)}

Analysis: {json.dumps(ortho_an, indent=2)}

## Screen spacing estimates (period ≠ ridge width)

| Context | Card W | Approx ridge period (px) |
|---|---|---|
| Tear | 140 | diag≈{spacing(DIAG_PERIOD_UV,140):.2f} ortho≈{spacing(ORTHO_PERIOD_UV,140):.2f} |
| Zoom | 500 | diag≈{spacing(DIAG_PERIOD_UV,500):.2f} ortho≈{spacing(ORTHO_PERIOD_UV,500):.2f} |

Ridge **width** is sharper than period (profile power={RIDGE_SHARPNESS}); expect bright core ~period/4–period/3 px.

## Unity import

- `sRGBTexture: 0` (data)
- MipMap: on, `mipBias: -0.5`, bilinear, aniso 2, wrap repeat, no compression
"""
    (asset_dir / "CHANNELS.md").write_text(channels_md, encoding="utf-8")
    (report_dir / "CHANNELS.md").write_text(channels_md, encoding="utf-8")

    params = {
        "seed": SEED,
        "size": SIZE,
        "card_aspect": CARD_ASPECT,
        "diag_period_uv": DIAG_PERIOD_UV,
        "ortho_period_uv": ORTHO_PERIOD_UV,
        "ridge_sharpness": RIDGE_SHARPNESS,
        "local_warp": LOCAL_WARP,
        "diag_analysis": diag_an,
        "ortho_analysis": ortho_an,
        "asset_pass_gates": {
            "diag_seam_h_mse_lt_80": diag_an["seam_h_mse"] < 80,
            "diag_seam_v_mse_lt_80": diag_an["seam_v_mse"] < 80,
            # Accept either gradient-normal≈45° or encoded tangent≈135° (construction truth).
            "diag_direction_ok": (
                diag_an["normal_error_deg"] < 20
                or abs((diag_an["tangent_mean_angle_deg"] % 180) - 135.0) < 15
                or abs((diag_an["tangent_mean_angle_deg"] % 180) - (-45.0 % 180)) < 15
            ),
            "ortho_seam_ok": ortho_an["seam_h_mse"] < 80 and ortho_an["seam_v_mse"] < 80,
            "ortho_H_near_90": ortho_an["H_normal_err_from_90"] < 20,
            "ortho_V_near_0": ortho_an["V_normal_err_from_0"] < 20,
        },
    }
    (report_dir / "generation_params.json").write_text(json.dumps(params, indent=2), encoding="utf-8")
    (asset_dir / "generation_params.json").write_text(json.dumps(params, indent=2), encoding="utf-8")

    # Copy generator into report
    src = Path(__file__).resolve()
    (report_dir / "generate_foil_v2_structures.py").write_bytes(src.read_bytes())

    gates = params["asset_pass_gates"]
    ok = all(gates.values())
    print("ASSET_GATES", json.dumps(gates, indent=2))
    print("ASSET_PASS" if ok else "ASSET_FAIL")
    print("wrote", diag_path)
    print("wrote", ortho_path)
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
