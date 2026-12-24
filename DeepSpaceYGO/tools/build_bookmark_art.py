# -*- coding: utf-8 -*-
"""Offline crop of archetype icon-card art into gray/color bookmark PNGs."""
from __future__ import annotations

import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageOps

ROOT = Path(__file__).resolve().parents[1]
ARCH_PATH = ROOT / "Data" / "archetypes.json"
CARD_DIR = ROOT / "Textures" / "cards"
OUT_DIR = ROOT / "Textures" / "bookmarks"
OUT_SIZE = 108
MAX_ALPHA = 225

# Standard YGO art window, relative to each source card's actual (W, H).
# Spot-checked on Dark Magician / Blue-Eyes / Sky Striker 680x986 scans:
# outer reference 0.12/0.88/0.18/0.71 still kisses the printed art-frame lines,
# so the crop uses the inner art edges and then takes a centered square.
ART_LEFT = 0.128
ART_RIGHT = 0.872
ART_TOP = 0.188
ART_BOTTOM = 0.700


def art_square_box(width: int, height: int) -> tuple[int, int, int, int]:
    left = ART_LEFT * width
    right = ART_RIGHT * width
    top = ART_TOP * height
    bottom = ART_BOTTOM * height
    side = min(right - left, bottom - top)
    cx = (left + right) * 0.5
    cy = (top + bottom) * 0.5
    x0 = int(round(cx - side * 0.5))
    y0 = int(round(cy - side * 0.5))
    x1 = int(round(cx + side * 0.5))
    y1 = int(round(cy + side * 0.5))
    x0 = max(0, min(x0, width - 1))
    y0 = max(0, min(y0, height - 1))
    x1 = max(x0 + 1, min(x1, width))
    y1 = max(y0 + 1, min(y1, height))
    return x0, y0, x1, y1


def fade_alpha(width: int) -> np.ndarray:
    xs = np.linspace(0.0, 1.0, width, dtype=np.float32)
    alpha = np.empty(width, dtype=np.float32)
    for i, t in enumerate(xs):
        if t <= 0.12:
            alpha[i] = 0.0
        elif t >= 0.45:
            alpha[i] = float(MAX_ALPHA)
        else:
            u = (t - 0.12) / 0.33
            u = u * u * (3.0 - 2.0 * u)
            alpha[i] = MAX_ALPHA * u
    return np.clip(np.rint(alpha), 0, 255).astype(np.uint8)


def apply_left_fade(rgb: Image.Image) -> Image.Image:
    rgba = rgb.convert("RGBA")
    arr = np.array(rgba)
    arr[:, :, 3] = fade_alpha(arr.shape[1])[None, :]
    return Image.fromarray(arr)


def to_gray(rgb: Image.Image) -> Image.Image:
    gray = ImageOps.autocontrast(ImageOps.grayscale(rgb), cutoff=1)
    return Image.merge("RGB", (gray, gray, gray))


def build_one(card_id: str, archetype_id: str) -> None:
    src = CARD_DIR / f"{card_id}.jpg"
    if not src.exists():
        raise FileNotFoundError(src)
    card = Image.open(src).convert("RGB")
    box = art_square_box(*card.size)
    art = card.crop(box).resize((OUT_SIZE, OUT_SIZE), Image.Resampling.LANCZOS)
    color = apply_left_fade(art)
    gray = apply_left_fade(to_gray(art))
    color.save(OUT_DIR / f"{archetype_id}_color.png", "PNG")
    gray.save(OUT_DIR / f"{archetype_id}_gray.png", "PNG")
    print(f"{archetype_id}: {card_id} size={card.size} box={box} -> {OUT_SIZE}x{OUT_SIZE}")


def main() -> None:
    data = json.loads(ARCH_PATH.read_text(encoding="utf-8"))
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    missing = []
    for arch in data["archetypes"]:
        card_id = (arch.get("icon_card_id") or "").strip()
        arch_id = (arch.get("id") or "").strip()
        if not card_id or not arch_id:
            missing.append(arch_id or "?")
            continue
        build_one(card_id, arch_id)
    if missing:
        raise SystemExit("missing icon_card_id: " + ", ".join(missing))
    pngs = sorted(OUT_DIR.glob("*.png"))
    print(f"wrote {len(pngs)} files to {OUT_DIR}")


if __name__ == "__main__":
    main()
