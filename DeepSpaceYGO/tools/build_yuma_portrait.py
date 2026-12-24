# -*- coding: utf-8 -*-
"""Cut Yuma portrait from baked checkerboard and fit vanilla 288x211 visitor canvas."""
from collections import deque
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
SRC = Path(r"D:\Temp\像素风炫彩少年角色立绘.png")
OUT = ROOT / "Textures" / "npc" / "yuma_tsukumo.png"
PREVIEW_DIR = ROOT / "logs" / "yuma-portrait"
CANVAS_W, CANVAS_H = 288, 211
# Vanilla scav portraits sit on the bottom edge with ~47px headroom.
HEAD_MIN = 40
TARGET_BODY_H = 171


def sat(r, g, b):
    return max(r, g, b) - min(r, g, b)


def lum(r, g, b):
    return (r + g + b) / 3.0


def is_cool_gray(r, g, b, sat_max=22):
    return sat(r, g, b) <= sat_max and abs(r - g) <= 10 and abs(g - b) <= 10 and abs(r - b) <= 12


def is_light_checker(r, g, b):
    return is_cool_gray(r, g, b) and 188 <= lum(r, g, b) <= 228


def is_dark_checker(r, g, b):
    return is_cool_gray(r, g, b) and 122 <= lum(r, g, b) <= 168


def is_checker_tone(r, g, b):
    return is_light_checker(r, g, b) or is_dark_checker(r, g, b)


def neighbors4(x, y, w, h):
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        xx, yy = x + dx, y + dy
        if 0 <= xx < w and 0 <= yy < h:
            yield xx, yy


def neighbors8(x, y, w, h):
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            if dx == 0 and dy == 0:
                continue
            xx, yy = x + dx, y + dy
            if 0 <= xx < w and 0 <= yy < h:
                yield xx, yy


def local_checker_score(px, x, y, w, h):
    light = dark = 0
    for yy in range(max(0, y - 12), min(h, y + 13), 2):
        for xx in range(max(0, x - 12), min(w, x + 13), 2):
            r, g, b = px[xx, yy][:3]
            if is_light_checker(r, g, b):
                light += 1
            elif is_dark_checker(r, g, b):
                dark += 1
    return light, dark


def flood_background(im):
    w, h = im.size
    px = im.load()
    bg = [[False] * w for _ in range(h)]
    q = deque()

    def try_seed(x, y):
        r, g, b, a = px[x, y]
        if is_checker_tone(r, g, b) or (is_cool_gray(r, g, b, 28) and lum(r, g, b) >= 118):
            if not bg[y][x]:
                bg[y][x] = True
                q.append((x, y))

    for x in range(w):
        try_seed(x, 0)
        try_seed(x, h - 1)
    for y in range(h):
        try_seed(0, y)
        try_seed(w - 1, y)

    while q:
        x, y = q.popleft()
        for xx, yy in neighbors8(x, y, w, h):
            if bg[yy][xx]:
                continue
            r, g, b, a = px[xx, yy]
            if is_checker_tone(r, g, b):
                bg[yy][xx] = True
                q.append((xx, yy))
                continue
            # Soft fringe: cool gray close to checker, still connected to the outside.
            if is_cool_gray(r, g, b, 30) and 118 <= lum(r, g, b) <= 232:
                light, dark = local_checker_score(px, xx, yy, w, h)
                if light + dark >= 6 and (light >= 1 and dark >= 1 or is_checker_tone(r, g, b)):
                    bg[yy][xx] = True
                    q.append((xx, yy))
    return bg


def character_mask(im, bg):
    w, h = im.size
    mask = Image.new("L", (w, h), 0)
    mp = mask.load()
    for y in range(h):
        for x in range(w):
            if not bg[y][x]:
                mp[x, y] = 255
    return mask


def fill_holes(mask):
    w, h = mask.size
    px = mask.load()
    seen = [[False] * w for _ in range(h)]
    q = deque()
    for x in range(w):
        q.append((x, 0))
        q.append((x, h - 1))
    for y in range(h):
        q.append((0, y))
        q.append((w - 1, y))
    while q:
        x, y = q.popleft()
        if x < 0 or y < 0 or x >= w or y >= h or seen[y][x]:
            continue
        seen[y][x] = True
        if px[x, y]:
            continue
        for xx, yy in neighbors4(x, y, w, h):
            if not seen[yy][xx]:
                q.append((xx, yy))
    for y in range(h):
        for x in range(w):
            if not seen[y][x]:
                px[x, y] = 255
    return mask


def largest_component(mask):
    w, h = mask.size
    px = mask.load()
    seen = [[False] * w for _ in range(h)]
    best = []
    for y in range(h):
        for x in range(w):
            if seen[y][x] or px[x, y] == 0:
                continue
            q = deque([(x, y)])
            seen[y][x] = True
            cells = []
            while q:
                cx, cy = q.popleft()
                cells.append((cx, cy))
                for xx, yy in neighbors4(cx, cy, w, h):
                    if not seen[yy][xx] and px[xx, yy]:
                        seen[yy][xx] = True
                        q.append((xx, yy))
            if len(cells) > len(best):
                best = cells
    out = Image.new("L", (w, h), 0)
    op = out.load()
    for x, y in best:
        op[x, y] = 255
    return out


def clean_fringe(im, mask):
    w, h = im.size
    px = im.load()
    mp = mask.load()
    drop = []
    for y in range(h):
        for x in range(w):
            if mp[x, y] == 0:
                continue
            r, g, b, a = px[x, y]
            edge = False
            trans_n = 0
            for xx, yy in neighbors8(x, y, w, h):
                if mp[xx, yy] == 0:
                    edge = True
                    trans_n += 1
            if not edge:
                continue
            # Hair-tip / arm-gap leftover checker and gray fringe.
            if is_checker_tone(r, g, b) or (is_cool_gray(r, g, b, 26) and 118 <= lum(r, g, b) <= 230 and trans_n >= 2):
                drop.append((x, y))
                continue
            # Mixed spike fringe: dark hair blended with gray, still cool and edge-heavy.
            if trans_n >= 3 and is_cool_gray(r, g, b, 36) and lum(r, g, b) >= 90:
                drop.append((x, y))
    for x, y in drop:
        mp[x, y] = 0
    return mask


def extract_character(path):
    src = Image.open(path).convert("RGBA")
    bg = flood_background(src)
    mask = character_mask(src, bg)
    mask = largest_component(fill_holes(mask))
    mask = clean_fringe(src, mask)
    mask = largest_component(fill_holes(mask))
    # Second fringe pass after hole fill, then a tight gray cleanup in remaining gaps.
    mask = clean_fringe(src, mask)
    w, h = src.size
    px = src.load()
    mp = mask.load()
    extra = []
    for y in range(h):
        for x in range(w):
            if mp[x, y] == 0:
                continue
            r, g, b, a = px[x, y]
            if not (is_checker_tone(r, g, b) or (is_cool_gray(r, g, b, 20) and 125 <= lum(r, g, b) <= 220)):
                continue
            trans_n = sum(1 for xx, yy in neighbors8(x, y, w, h) if mp[xx, yy] == 0)
            if trans_n:
                extra.append((x, y))
    for x, y in extra:
        mp[x, y] = 0
    mask = largest_component(fill_holes(mask))
    mp = mask.load()
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    op = out.load()
    for y in range(h):
        for x in range(w):
            if mp[x, y] == 0:
                continue
            r, g, b, a = px[x, y]
            op[x, y] = (r, g, b, 255)
    return out


def bbox(im):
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


def scale_character(im):
    box = bbox(im)
    crop = im.crop((box[0], box[1], box[2] + 1, box[3] + 1))
    cw, ch = crop.size
    dh = min(TARGET_BODY_H, CANVAS_H - HEAD_MIN)
    dw = max(1, round(cw * (dh / ch)))
    if dw > CANVAS_W - 8:
        dw = CANVAS_W - 8
        dh = max(1, round(ch * (dw / cw)))
    scaled = crop.resize((dw, dh), Image.Resampling.NEAREST)
    px = scaled.load()
    for y in range(dh):
        for x in range(dw):
            r, g, b, a = px[x, y]
            px[x, y] = (0, 0, 0, 0) if a < 128 else (r, g, b, 255)
    return scaled


def compose(body):
    canvas = Image.new("RGBA", (CANVAS_W, CANVAS_H), (0, 0, 0, 0))
    bw, bh = body.size
    x0 = (CANVAS_W - bw) // 2
    y0 = CANVAS_H - bh
    if y0 < HEAD_MIN:
        y0 = HEAD_MIN
    canvas.paste(body, (x0, y0), body)
    return canvas


def on_bg(im, color):
    bg = Image.new("RGBA", im.size, color)
    bg.alpha_composite(im)
    return bg


def leftover_checker(im):
    px = im.load()
    w, h = im.size
    n = 0
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a and is_checker_tone(r, g, b):
                # Interior fur/teeth are warmer or brighter; leftover checker is cool gray.
                n += 1
    return n


def interior_holes(im):
    px = im.load()
    w, h = im.size
    holes = 0
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if px[x, y][3]:
                continue
            if all(px[x + dx, y + dy][3] for dy in (-1, 0, 1) for dx in (-1, 0, 1) if dx or dy):
                holes += 1
    return holes


def main():
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
    src = Image.open(SRC)
    print("source", src.size, src.mode)
    character = extract_character(SRC)
    character.save(PREVIEW_DIR / "yuma_cutout_full.png")
    body = scale_character(character)
    canvas = compose(body)
    OUT.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(OUT)
    dark = on_bg(canvas, (36, 34, 38, 255))
    dark.save(PREVIEW_DIR / "yuma_on_charcoal.png")
    dark.resize((CANVAS_W * 3, CANVAS_H * 3), Image.Resampling.NEAREST).save(
        PREVIEW_DIR / "yuma_on_charcoal_3x.png"
    )
    checker_bg = Image.new("RGBA", canvas.size, (0, 0, 0, 255))
    cp = checker_bg.load()
    for y in range(CANVAS_H):
        for x in range(CANVAS_W):
            cp[x, y] = (200, 200, 200, 255) if ((x // 8) + (y // 8)) % 2 == 0 else (90, 90, 90, 255)
    checker_bg.alpha_composite(canvas)
    checker_bg.resize((CANVAS_W * 3, CANVAS_H * 3), Image.Resampling.NEAREST).save(
        PREVIEW_DIR / "yuma_checker_3x.png"
    )
    print("canvas", canvas.size, "bbox", bbox(canvas), "holes", interior_holes(canvas),
          "cool_gray_kept", leftover_checker(canvas))
    print("wrote", OUT)
    print("preview", PREVIEW_DIR / "yuma_on_charcoal.png")


if __name__ == "__main__":
    main()
