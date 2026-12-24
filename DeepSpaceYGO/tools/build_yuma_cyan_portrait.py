# -*- coding: utf-8 -*-
"""Cyan-screen Yuma cutout, native-grid snap, Kaiba-grade corridor grade, window previews."""
from __future__ import annotations

import argparse
from collections import Counter, deque
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageEnhance

ROOT = Path(__file__).resolve().parents[1]
SRC = Path(r"D:\Temp\Gemini_Generated_Image_79faace06a591238.jpeg")
KAIBA_RUNTIME = ROOT / "logs" / "kaiba-height" / "runtime_after.png"
KAIBA_SPRITE = ROOT / "Textures" / "npc" / "kaiba.png"
YUGI_SPRITE = ROOT / "Textures" / "npcs" / "yugi_muto.png"
STORE = ROOT / "logs" / "kaiba-height"
OUT = ROOT / "Textures" / "npc" / "yuma_tsukumo.png"
PREVIEW = ROOT / "logs"
WORK = ROOT / "logs" / "yuma-cyan"
CANVAS_W, CANVAS_H = 288, 211
HEAD_MIN = 48
# 13-year-old: shorter than Kaiba/Yugi body height 171.
TARGET_BODY_H = 158
GRID = 9

# Sampled from Kaiba runtime window + kaiba.png
KAIBA_BLACK = np.array([42, 35, 43], dtype=np.float32)  # ~#2A232B
KAIBA_WHITE_CAP = 188.0
CORRIDOR_FOG = np.array([64, 53, 70], dtype=np.float32)  # dark cool purple-gray

GRADES = {
    "raw": None,
    "b": dict(sat=0.76, val=0.85, fog=0.16, lift=0.22, bottom=0.08),
    "c": dict(sat=0.66, val=0.79, fog=0.22, lift=0.28, bottom=0.12),
}


def is_cyan(r, g, b, loose=False):
    r, g, b = int(r), int(g), int(b)
    lead = 26 if loose else 38
    if g < 78 or b < 78:
        return False
    if g > r + lead and b > r + lead and abs(g - b) <= 48:
        return True
    if loose and g > r + 16 and b > r + 16 and g >= 110 and b >= 110 and min(g, b) - r >= 16:
        return True
    return False


def neighbors8(x, y, w, h):
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            if dx == 0 and dy == 0:
                continue
            xx, yy = x + dx, y + dy
            if 0 <= xx < w and 0 <= yy < h:
                yield xx, yy


def snap_grid(im: Image.Image, grid: int) -> Image.Image:
    arr = np.array(im.convert("RGB"))
    h, w = arr.shape[:2]
    h2, w2 = h - h % grid, w - w % grid
    arr = arr[:h2, :w2]
    bh, bw = h2 // grid, w2 // grid
    blocks = arr.reshape(bh, grid, bw, grid, 3)
    # Median per native pixel keeps JPEG noise out without bilinear blur.
    snapped = np.median(blocks, axis=(1, 3)).astype(np.uint8)
    return Image.fromarray(snapped, "RGB")


def flood_cyan(im: Image.Image):
    w, h = im.size
    px = im.load()
    bg = [[False] * w for _ in range(h)]
    q = deque()

    def seed(x, y):
        r, g, b = px[x, y][:3]
        if is_cyan(r, g, b, loose=True) and not bg[y][x]:
            bg[y][x] = True
            q.append((x, y))

    for x in range(w):
        seed(x, 0)
        seed(x, h - 1)
    for y in range(h):
        seed(0, y)
        seed(w - 1, y)
    while q:
        x, y = q.popleft()
        for xx, yy in neighbors8(x, y, w, h):
            if bg[yy][xx]:
                continue
            r, g, b = px[xx, yy][:3]
            if is_cyan(r, g, b, loose=True):
                bg[yy][xx] = True
                q.append((xx, yy))
    # Second pass: leftover cyan pockets touching cleared background,
    # including the two arm/vest cyan slits that open at the bottom crop.
    changed = True
    while changed:
        changed = False
        extra = []
        for y in range(h):
            for x in range(w):
                if bg[y][x]:
                    continue
                r, g, b = px[x, y][:3]
                if not is_cyan(r, g, b, loose=True):
                    continue
                if any(bg[yy][xx] for xx, yy in neighbors8(x, y, w, h)):
                    extra.append((x, y))
        for x, y in extra:
            bg[y][x] = True
            changed = True
    return bg


def dist_to_bg(bg, x, y, w, h, radius=2):
    for rad in range(1, radius + 1):
        for yy in range(max(0, y - rad), min(h, y + rad + 1)):
            for xx in range(max(0, x - rad), min(w, x + rad + 1)):
                if bg[yy][xx]:
                    return rad
    return 99


def local_despill(r, g, b):
    # Edge-only: pull cyan fringe toward the non-cyan channel, then darken slightly.
    cap = max(r, min(g, b) - 8)
    g = min(g, max(r + 6, cap))
    b = min(b, max(r + 6, cap))
    return int(r * 0.92), int(g * 0.90), int(b * 0.90)


def extract(im: Image.Image) -> Image.Image:
    w, h = im.size
    px = im.load()
    bg = flood_cyan(im)
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    op = out.load()
    for y in range(h):
        for x in range(w):
            if bg[y][x]:
                continue
            r, g, b = px[x, y][:3]
            d = dist_to_bg(bg, x, y, w, h, 2)
            if d <= 2 and is_cyan(r, g, b, loose=True):
                continue
            if d <= 2 and g > r + 10 and b > r + 10:
                r, g, b = local_despill(r, g, b)
            elif d == 1:
                r, g, b = int(r * 0.94), int(g * 0.94), int(b * 0.94)
            op[x, y] = (r, g, b, 255)
    return out


def bbox(im: Image.Image):
    px = im.load()
    w, h = im.size
    minx, miny, maxx, maxy = w, h, -1, -1
    for y in range(h):
        for x in range(w):
            if px[x, y][3]:
                minx = min(minx, x)
                miny = min(miny, y)
                maxx = max(maxx, x)
                maxy = max(maxy, y)
    if maxx < 0:
        raise SystemExit("empty character")
    return minx, miny, maxx, maxy


def compose(cut: Image.Image) -> Image.Image:
    box = bbox(cut)
    crop = cut.crop((box[0], box[1], box[2] + 1, box[3] + 1))
    cw, ch = crop.size
    dh = min(TARGET_BODY_H, CANVAS_H - HEAD_MIN)
    dw = max(1, round(cw * (dh / ch)))
    if dw > CANVAS_W - 16:
        dw = CANVAS_W - 16
        dh = max(1, round(ch * (dw / cw)))
    scaled = crop.resize((dw, dh), Image.Resampling.NEAREST)
    px = scaled.load()
    for y in range(dh):
        for x in range(dw):
            r, g, b, a = px[x, y]
            px[x, y] = (0, 0, 0, 0) if a < 128 else (r, g, b, 255)
    canvas = Image.new("RGBA", (CANVAS_W, CANVAS_H), (0, 0, 0, 0))
    x0 = (CANVAS_W - dw) // 2
    y0 = CANVAS_H - dh  # bottom flush with window lip
    if y0 < HEAD_MIN:
        y0 = HEAD_MIN
    canvas.paste(scaled, (x0, y0), scaled)
    return canvas


def grade(im: Image.Image, sat, val, fog, lift, bottom) -> Image.Image:
    rgba = np.array(im.convert("RGBA")).astype(np.float32)
    rgb, alpha = rgba[:, :, :3], rgba[:, :, 3]
    mask = alpha > 0
    # Saturation / value
    pil = Image.fromarray(rgb.astype(np.uint8), "RGB")
    pil = ImageEnhance.Color(pil).enhance(sat)
    pil = ImageEnhance.Brightness(pil).enhance(val)
    rgb = np.array(pil).astype(np.float32)
    lum = rgb.mean(axis=2, keepdims=True)
    # Lift crushed shadows toward Kaiba purple-charcoal black point.
    shadow = np.clip((70.0 - lum) / 70.0, 0.0, 1.0)
    rgb = rgb * (1.0 - lift * shadow) + KAIBA_BLACK * (lift * shadow)
    # Mix corridor fog.
    rgb = rgb * (1.0 - fog) + CORRIDOR_FOG * fog
    # Compress highlights to Kaiba coat ceiling.
    over = np.clip((rgb.max(axis=2, keepdims=True) - KAIBA_WHITE_CAP) / 67.0, 0.0, 1.0)
    rgb = rgb * (1.0 - 0.55 * over) + np.minimum(rgb, KAIBA_WHITE_CAP) * (0.55 * over)
    # Very light bottom contact darken.
    h = rgb.shape[0]
    for y in range(h):
        t = max(0.0, (y - (h - 18)) / 18.0)
        if t > 0:
            rgb[y] *= 1.0 - bottom * t
    rgb = np.clip(rgb, 0, 255)
    out = np.dstack([rgb, alpha]).astype(np.uint8)
    out[~mask] = 0
    return Image.fromarray(out, "RGBA")


def charcoal_check(sprite: Image.Image, path: Path):
    bg = Image.new("RGBA", sprite.size, (36, 34, 38, 255))
    bg.alpha_composite(sprite)
    bg.resize((sprite.width * 4, sprite.height * 4), Image.Resampling.NEAREST).save(path)


def store_canvas(sprite: Image.Image) -> Image.Image:
    bg = Image.new("RGBA", (960, 540), (0, 0, 0, 255))
    for name in (
        "store_background", "store_background_rail", "store_mid_stairs", "store_mid",
        "store_mid_rail", "store_front_floor", "store_front_wall_lit", "store_front_lamp",
    ):
        layer = STORE / f"layer_{name}.png"
        if layer.exists():
            bg.alpha_composite(Image.open(layer).convert("RGBA"))
    wall = STORE / "layer_wall.png"
    counter = STORE / "layer_front_counter.png"
    cx, cy = 0.003941, 1.582904
    left = cx * 100 + 480 - 144
    top = 540 - (cy * 100 + 270) - 105.5
    canvas = bg.copy()
    canvas.alpha_composite(sprite, (int(round(left)), int(round(top))))
    if wall.exists():
        canvas.alpha_composite(Image.open(wall).convert("RGBA"))
    if counter.exists():
        canvas.alpha_composite(Image.open(counter).convert("RGBA"))
    draw = ImageDraw.Draw(canvas)
    pack_line = int(round(top + CANVAS_H - 18))
    draw.line((int(left) - 8, pack_line, int(left) + CANVAS_W + 8, pack_line), fill=(255, 210, 70, 255), width=1)
    return canvas.crop((280, 0, 680, 280)).resize((800, 560), Image.Resampling.NEAREST)


def leftover_cyan(im: Image.Image) -> int:
    px = im.load()
    w, h = im.size
    n = 0
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a and is_cyan(r, g, b, loose=True):
                n += 1
    return n


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--grade", choices=("b", "c"), default="b")
    parser.add_argument("--export", action="store_true")
    args = parser.parse_args()

    WORK.mkdir(parents=True, exist_ok=True)
    PREVIEW.mkdir(parents=True, exist_ok=True)
    src = Image.open(SRC)
    print("source", src.size, src.mode, src.format, "grid", GRID)
    snapped = snap_grid(src, GRID)
    snapped.save(WORK / "yuma_snapped.png")
    cut = extract(snapped)
    cut.save(WORK / "yuma_cutout_full.png")
    raw = compose(cut)
    graded_b = grade(raw, **GRADES["b"])
    graded_c = grade(raw, **GRADES["c"])
    raw.save(WORK / "yuma_raw_canvas.png")
    graded_b.save(WORK / "yuma_grade_b.png")
    graded_c.save(WORK / "yuma_grade_c.png")

    charcoal_check(raw, PREVIEW / "yuma_alpha_check.png")
    win_raw = store_canvas(raw)
    win_b = store_canvas(graded_b)
    win_c = store_canvas(graded_c)
    extras = []
    if KAIBA_SPRITE.exists():
        extras.append(store_canvas(Image.open(KAIBA_SPRITE).convert("RGBA")))
    if YUGI_SPRITE.exists():
        extras.append(store_canvas(Image.open(YUGI_SPRITE).convert("RGBA")))
    cols = [win_raw, win_b, win_c] + extras
    sheet = Image.new("RGBA", (800 * len(cols) + 8 * (len(cols) - 1), 560), (12, 12, 14, 255))
    x = 0
    for col in cols:
        sheet.paste(col, (x, 0))
        x += 808
    sheet.save(PREVIEW / "yuma_window_compare.png")

    chosen = graded_b if args.grade == "b" else graded_c
    if args.export:
        chosen.save(OUT)
        print("exported", OUT, "grade", args.grade)
    box = bbox(raw)
    print("raw bbox", box, "cyan", leftover_cyan(raw), "size", raw.size)
    print("grade b cyan", leftover_cyan(graded_b), "grade c cyan", leftover_cyan(graded_c))
    print("preview", PREVIEW / "yuma_alpha_check.png")
    print("compare", PREVIEW / "yuma_window_compare.png")
    print("kaiba runtime ref", KAIBA_RUNTIME, "exists", KAIBA_RUNTIME.exists())


if __name__ == "__main__":
    main()
