"""Batch contour relief masks for DeepSpaceTCG SR / SAR / UR foil.

Reads Data/cards.csv, writes Data/FoilMasks/<card_id>.png.
Height 0 = flat; 1 = raised ridge. Bright / weak-edge art gets CLAHE-lite
before edge extract; all masks are ridge-normalized toward strong>=0.4 in
the 7–11% band. Skill/HP text bands stay flattened.

Usage:
  python tools/generate_foil_masks.py              # all SR/SAR/UR (skip existing)
  python tools/generate_foil_masks.py --force      # regenerate all
  python tools/generate_foil_masks.py dstcg_049    # explicit ids
  python tools/generate_foil_masks.py --sync       # also copy to game Mods folder
"""
from __future__ import annotations

import argparse
import csv
import math
import shutil
import sys
import time
from collections import defaultdict
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter, ImageOps

ROOT = Path(__file__).resolve().parents[1]
CARDS_CSV = ROOT / "Data" / "cards.csv"
OUT_DIR = ROOT / "Data" / "FoilMasks"
CARD_DIR = ROOT / "Textures" / "cards"
INSTALL_MASKS = Path(
    r"F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_tcg\Data\FoilMasks"
)
TARGET_RARITIES = ("SR", "SAR", "UR")
BRIGHT_LUMA = 0.58
WEAK_EDGE_P90 = 0.32
STRONG_TARGET = 0.09
STRONG_LO, STRONG_HI = 0.07, 0.11


@dataclass
class CardJob:
    card_id: str
    rarity: str
    texture: Path


@dataclass
class MaskStats:
    card_id: str
    rarity: str
    mean: float
    p90: float
    strong: float
    max_v: float
    bright: bool
    skipped: bool = False


def load_sr_plus_jobs() -> list[CardJob]:
    jobs: list[CardJob] = []
    with CARDS_CSV.open(encoding="utf-8", newline="") as f:
        for row in csv.DictReader(f):
            rarity = (row.get("rarity") or "").strip()
            if rarity not in TARGET_RARITIES:
                continue
            card_id = (row.get("id") or "").strip()
            if not card_id:
                continue
            tex = (row.get("texture_path") or "").strip().replace("\\", "/")
            if tex:
                src = ROOT / tex
            else:
                src = CARD_DIR / f"{card_id}.png"
            if not src.is_file():
                for ext in (".png", ".jpg", ".jpeg"):
                    alt = CARD_DIR / f"{card_id}{ext}"
                    if alt.is_file():
                        src = alt
                        break
            jobs.append(CardJob(card_id, rarity, src))
    return jobs


def _sobel(gray: np.ndarray) -> np.ndarray:
    g = gray.astype(np.float32)
    kx = np.array([[-1, 0, 1], [-2, 0, 2], [-1, 0, 1]], dtype=np.float32)
    ky = np.array([[-1, -2, -1], [0, 0, 0], [1, 2, 1]], dtype=np.float32)

    def conv(k: np.ndarray) -> np.ndarray:
        out = np.zeros_like(g)
        for dy in range(-1, 2):
            for dx in range(-1, 2):
                out += np.roll(np.roll(g, dy, 0), dx, 1) * k[dy + 1, dx + 1]
        return out

    mag = np.hypot(conv(kx), conv(ky))
    p99 = np.percentile(mag, 99.2)
    if p99 <= 1e-6:
        return np.zeros_like(g)
    return np.clip(mag / p99, 0, 1)


def _clahe_lite(gray: np.ndarray, tiles: int = 8, clip: float = 0.02) -> np.ndarray:
    # Interpolate the local tone curves *before* Sobel. Hard 8x8 tile writes
    # leave rectangular contrast edges that become foil relief seams.
    h, w = gray.shape
    low = np.empty((tiles, tiles), dtype=np.float32)
    high = np.empty_like(low)
    for y in range(tiles):
        for x in range(tiles):
            tile = gray[y * h // tiles:(y + 1) * h // tiles, x * w // tiles:(x + 1) * w // tiles]
            low[y, x], high[y, x] = np.percentile(tile, [100 * clip, 100 * (1 - clip)])

    def field(values: np.ndarray) -> np.ndarray:
        return np.asarray(Image.fromarray(values).resize((w, h), Image.Resampling.BILINEAR))

    lo, hi = field(low), field(high)
    # Limit gain on near-flat ink so halftone noise cannot dominate the relief.
    span = np.maximum(hi - lo, 0.18)
    center = (lo + hi) * 0.5
    tone = np.clip(0.5 + (gray - center) / span, 0, 1)
    blurred = Image.fromarray((tone * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2))
    return np.asarray(blurred, dtype=np.float32) / 255.0


def _luma(rgb: Image.Image) -> np.ndarray:
    arr = np.asarray(rgb.convert("RGB"), dtype=np.float32) / 255.0
    return arr @ np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)


def _prepare_gray(rgb: Image.Image) -> tuple[np.ndarray, bool, float, float]:
    """Return working gray, enhance flag, mean luma, edge_p90 on raw gray."""
    raw = np.asarray(ImageOps.grayscale(rgb), dtype=np.float32) / 255.0
    mean_luma = float(_luma(rgb).mean())
    raw_edges = _sobel(raw)
    edge_p90 = float(np.percentile(raw_edges, 90))
    enhance = mean_luma >= BRIGHT_LUMA or edge_p90 < WEAK_EDGE_P90
    if not enhance:
        return raw, False, mean_luma, edge_p90
    lo, hi = np.percentile(raw, 4), np.percentile(raw, 96)
    stretched = np.clip((raw - lo) / max(hi - lo, 1e-6), 0, 1)
    local = _clahe_lite(stretched, tiles=8, clip=0.025)
    mixed = np.clip(0.35 * stretched + 0.65 * local, 0, 1)
    return mixed, True, mean_luma, edge_p90


def _local_var(gray: np.ndarray, radius: int = 3) -> np.ndarray:
    g = gray.astype(np.float32)
    mean = Image.fromarray((g * 255).astype(np.uint8)).filter(ImageFilter.BoxBlur(radius))
    mean = np.asarray(mean, dtype=np.float32) / 255.0
    hf = np.abs(g - mean)
    return np.clip(hf / (np.percentile(hf, 97) + 1e-6), 0, 1)


def _text_protect(h: int, w: int, gray: np.ndarray) -> np.ndarray:
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    u = xx / max(w - 1, 1)
    v_top = yy / max(h - 1, 1)
    protect = np.zeros((h, w), dtype=np.float32)
    protect += np.clip((0.12 - v_top) / 0.12, 0, 1) * 0.95
    protect += np.clip((v_top - 0.62) / 0.10, 0, 1) * 0.98
    protect += np.clip((0.06 - u) / 0.06, 0, 1) * 0.35
    protect += np.clip((u - 0.94) / 0.06, 0, 1) * 0.35
    hf = _local_var(gray, radius=2)
    texty = np.clip((v_top - 0.58) / 0.12, 0, 1) + np.clip((0.14 - v_top) / 0.14, 0, 1)
    protect = np.maximum(protect, hf * (0.55 + 0.45 * texty))
    return np.clip(protect, 0, 1)


def _background_press(h: int, w: int, subject: np.ndarray, enhance: bool) -> np.ndarray:
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.42
    dx = (xx - cx) / max(w, 1)
    dy = (yy - cy) / max(h, 1)
    r = np.hypot(dx, dy * 1.15)
    concentric = 0.5 + 0.5 * np.cos(r * 28.0)
    radial = 0.5 + 0.5 * np.cos(np.arctan2(dy, dx) * 10.0 + r * 6.0)
    wide = 0.5 + 0.5 * np.cos((dx * 9.0 + dy * 3.5) * math.pi)
    press = 0.42 * concentric + 0.33 * radial + 0.25 * wide
    amp = 0.46 if enhance else 0.38
    return press * (1.0 - subject) * amp


def _subject_weight(gray: np.ndarray, edges: np.ndarray) -> np.ndarray:
    mid = np.clip(1.0 - np.abs(gray - 0.48) * 1.6, 0, 1)
    blurred = (
        np.asarray(
            Image.fromarray((edges * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(6)),
            dtype=np.float32,
        )
        / 255.0
    )
    sub = np.clip(0.35 * mid + 0.75 * blurred, 0, 1)
    return (
        np.asarray(
            Image.fromarray((sub * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(4)),
            dtype=np.float32,
        )
        / 255.0
    )


def _boost_strong_ridges(height: np.ndarray, protect: np.ndarray, target: float = STRONG_TARGET) -> np.ndarray:
    """Binary-search gain so final (post-protect) strong>=0.4 hits target."""
    base = np.clip(height, 0, 1)
    live = protect < 0.5
    if not np.any(live):
        return np.clip(base * (1.0 - protect), 0, 1)

    def apply(gain: float, gamma: float) -> np.ndarray:
        cand = base.copy()
        cand[live] = np.power(np.clip(base[live], 0, 1), gamma) * gain
        return np.clip(cand * (1.0 - protect), 0, 1)

    best = np.clip(base * (1.0 - protect), 0, 1)
    best_err = abs(float((best >= 0.4).mean()) - target)
    # Milder gamma keeps mid-ridges from collapsing before gain.
    for gamma in (0.92, 0.85, 0.78):
        lo, hi = 0.55, 4.5
        for _ in range(18):
            gain = 0.5 * (lo + hi)
            cand = apply(gain, gamma)
            strong = float((cand >= 0.4).mean())
            err = abs(strong - target)
            if err < best_err:
                best_err, best = err, cand
            if strong < target:
                lo = gain
            else:
                hi = gain
        if STRONG_LO <= float((best >= 0.4).mean()) <= STRONG_HI:
            break
    # Soft peak cap: avoid dead-white plates while keeping ridge count.
    peak = float(np.percentile(best[live], 99.5)) if np.any(live) else 1.0
    if peak > 0.96:
        scale = 0.96 / peak
        mid = best.copy()
        mid[live] = np.clip(best[live] * scale, 0, 1)
        if abs(float((mid >= 0.4).mean()) - target) <= best_err + 0.015:
            best = mid
    return np.clip(best, 0, 1)


def build_mask(src: Path) -> tuple[Image.Image, bool, float, float]:
    img = Image.open(src).convert("RGBA").convert("RGB")
    gray, enhance, mean_luma, edge_p90 = _prepare_gray(img)
    h, w = gray.shape
    edges = _sobel(gray)
    edge_img = Image.fromarray((edges * 255).astype(np.uint8))
    max_r = 5 if enhance else 3
    blur = 1.0 if enhance else 1.2
    outline = (
        np.asarray(
            edge_img.filter(ImageFilter.MaxFilter(max_r)).filter(ImageFilter.GaussianBlur(blur)),
            dtype=np.float32,
        )
        / 255.0
    )
    floor, span = (0.06, 0.48) if enhance else (0.12, 0.55)
    outline = np.clip((outline - floor) / span, 0, 1)

    subject = _subject_weight(gray, edges)
    press = _background_press(h, w, subject, enhance)
    outline_w = 0.98 if enhance else 0.92
    height = np.clip(outline_w * outline * (0.52 + 0.48 * subject) + press, 0, 1)

    protect = _text_protect(h, w, gray)
    height *= 1.0 - protect
    height = (
        np.asarray(
            Image.fromarray((height * 255).astype(np.uint8)).filter(
                ImageFilter.GaussianBlur(0.7 if enhance else 0.8)
            ),
            dtype=np.float32,
        )
        / 255.0
    )
    height = np.clip(height, 0, 1)
    height *= 1.0 - protect * (0.92 if enhance else 1.0)
    height = np.clip(height, 0, 1)
    # Normalize every mask into the shared strong-ridge band.
    height = _boost_strong_ridges(height, protect, target=STRONG_TARGET)
    height = np.clip(height, 0, 1)

    rgb = np.stack([height, height, height], axis=-1)
    return Image.fromarray((rgb * 255).astype(np.uint8), mode="RGB"), enhance, mean_luma, edge_p90


def _mask_stats(path: Path, card_id: str, rarity: str, bright: bool, skipped: bool) -> MaskStats:
    arr = np.asarray(Image.open(path).convert("RGB"), dtype=np.float32)[..., 0] / 255.0
    return MaskStats(
        card_id=card_id,
        rarity=rarity,
        mean=float(arr.mean()),
        p90=float(np.percentile(arr, 90)),
        strong=float((arr >= 0.4).mean()),
        max_v=float(arr.max()),
        bright=bright,
        skipped=skipped,
    )


def resolve_jobs(ids: list[str] | None) -> list[CardJob]:
    pool = {j.card_id: j for j in load_sr_plus_jobs()}
    if not ids:
        return [pool[k] for k in sorted(pool)]
    jobs: list[CardJob] = []
    for card_id in ids:
        if card_id in pool:
            jobs.append(pool[card_id])
            continue
        src = CARD_DIR / f"{card_id}.png"
        if not src.is_file():
            raise FileNotFoundError(f"unknown id / missing art: {card_id}")
        jobs.append(CardJob(card_id, "?", src))
    return jobs


def generate(jobs: list[CardJob], force: bool) -> list[MaskStats]:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    stats: list[MaskStats] = []
    for i, job in enumerate(jobs, 1):
        out = OUT_DIR / f"{job.card_id}.png"
        if out.is_file() and not force:
            s = _mask_stats(out, job.card_id, job.rarity, bright=False, skipped=True)
            stats.append(s)
            print(f"[{i}/{len(jobs)}] SKIP {job.card_id} ({job.rarity}) strong={s.strong:.2%}")
            continue
        if not job.texture.is_file():
            raise FileNotFoundError(f"{job.card_id}: missing {job.texture}")
        mask, enhance, mean_luma, edge_p90 = build_mask(job.texture)
        mask.save(out, format="PNG", optimize=True)
        s = _mask_stats(out, job.card_id, job.rarity, bright=enhance, skipped=False)
        stats.append(s)
        flag = "CLAHE" if enhance else "std"
        print(
            f"[{i}/{len(jobs)}] {job.card_id} ({job.rarity}) {flag} "
            f"luma={mean_luma:.3f} edge_p90={edge_p90:.3f} -> "
            f"mean={s.mean:.4f} p90={s.p90:.4f} strong={s.strong:.2%}"
        )
    return stats


def sync_install(stats: list[MaskStats]) -> int:
    INSTALL_MASKS.mkdir(parents=True, exist_ok=True)
    n = 0
    for s in stats:
        src = OUT_DIR / f"{s.card_id}.png"
        if not src.is_file():
            continue
        shutil.copy2(src, INSTALL_MASKS / src.name)
        n += 1
    return n


def report(stats: list[MaskStats], elapsed: float) -> None:
    print("\n=== SUMMARY ===")
    print(f"elapsed={elapsed:.1f}s total={len(stats)} "
          f"written={sum(1 for s in stats if not s.skipped)} "
          f"skipped={sum(1 for s in stats if s.skipped)}")
    by: dict[str, list[MaskStats]] = defaultdict(list)
    for s in stats:
        by[s.rarity].append(s)
    print(f"{'rarity':<6} {'n':>4} {'mean_avg':>9} {'mean_rng':>16} {'strong_avg':>11} {'strong_rng':>16}")
    for rarity in TARGET_RARITIES:
        group = by.get(rarity, [])
        if not group:
            continue
        means = [s.mean for s in group]
        strongs = [s.strong for s in group]
        print(
            f"{rarity:<6} {len(group):>4} {sum(means)/len(means):>9.4f} "
            f"{min(means):.3f}–{max(means):.3f} "
            f"{sum(strongs)/len(strongs):>10.2%} "
            f"{min(strongs):.1%}–{max(strongs):.1%}"
        )
    dark = [s for s in stats if s.strong < STRONG_LO - 0.01 or s.mean < 0.04]
    hot = [s for s in stats if s.strong > STRONG_HI + 0.02]
    if dark:
        print(
            "anomalous_dark/weak:",
            ", ".join(f"{s.card_id}(strong={s.strong:.1%})" for s in dark[:12]),
            ("..." if len(dark) > 12 else ""),
        )
    else:
        print("anomalous_dark/weak: none")
    if hot:
        print(
            "anomalous_hot/bright:",
            ", ".join(f"{s.card_id}(strong={s.strong:.1%},max={s.max_v:.2f})" for s in hot[:12]),
            ("..." if len(hot) > 12 else ""),
        )
    else:
        print("anomalous_hot/bright: none")
    in_band = sum(1 for s in stats if STRONG_LO <= s.strong <= STRONG_HI)
    print(
        f"strong in [{STRONG_LO:.0%},{STRONG_HI:.0%}]: {in_band}/{len(stats)} "
        f"({in_band / max(len(stats), 1):.1%})"
    )


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Batch-generate Data/FoilMasks for SR/SAR/UR")
    parser.add_argument("ids", nargs="*", help="optional card_id list (default: all SR/SAR/UR)")
    parser.add_argument("--force", action="store_true", help="overwrite existing masks")
    parser.add_argument("--sync", action="store_true", help=f"copy masks to {INSTALL_MASKS}")
    parser.add_argument("--no-sync", action="store_true", help="do not sync even if default sync desired")
    args = parser.parse_args(argv)

    jobs = resolve_jobs(args.ids or None)
    missing = [j for j in jobs if not j.texture.is_file()]
    if missing:
        for j in missing[:20]:
            print(f"MISSING art: {j.card_id} {j.texture}", file=sys.stderr)
        raise SystemExit(f"{len(missing)} cards missing source art")

    t0 = time.perf_counter()
    stats = generate(jobs, force=args.force)
    elapsed = time.perf_counter() - t0
    report(stats, elapsed)

    do_sync = args.sync or (not args.ids and not args.no_sync)
    if do_sync:
        n = sync_install(stats)
        print(f"synced {n} files -> {INSTALL_MASKS}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
