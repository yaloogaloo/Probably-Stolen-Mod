# -*- coding: utf-8 -*-
"""Cut Yugi portrait from JPEG green screen, despill, and fit 288x211 visitor canvas."""
from collections import deque
from pathlib import Path
from PIL import Image, ImageEnhance, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
SRC = Path(r"D:\Temp\Gemini_Generated_Image_067f11665ee9551c.jpeg")
OUT_DIR = ROOT / "Textures" / "npcs"
OUT = OUT_DIR / "yugi_muto.png"
PREVIEW = ROOT / "logs" / "yugi-portrait"
STORE = ROOT / "logs" / "kaiba-height"
CANVAS_W, CANVAS_H = 288, 211
HEAD_MIN = 40
TARGET_BODY_H = 171


def lum(r, g, b):
    return (r + g + b) / 3.0


def is_green_screen(r, g, b, loose=False):
    # JPEG green is near (0,255,0) but compression creates dirty greens.
    if g < 70:
        return False
    lead = 28 if loose else 40
    if g > r + lead and g > b + lead and g >= 90:
        return True
    if loose and g > r + 18 and g > b + 18 and g >= 110 and (g - max(r, b)) >= 18:
        return True
    return False


def is_protected_character(r, g, b):
    # Gold hair / puzzle, gray collar, brown bracer, skin, eye white.
    if r >= 150 and g >= 110 and b <= 170 and r + 8 >= g and r > b + 20:
        return True  # gold / blond
    if abs(r - g) <= 18 and abs(g - b) <= 18 and 140 <= lum(r, g, b) <= 230:
        return True  # gray-white collar
    if r >= 70 and r > g + 8 and r > b + 8 and g < 140:
        return True  # brown / skin
    if r >= 200 and g >= 200 and b >= 190:
        return True  # eye white / highlights
    return False


def neighbors8(x, y, w, h):
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            if dx == 0 and dy == 0:
                continue
            xx, yy = x + dx, y + dy
            if 0 <= xx < w and 0 <= yy < h:
                yield xx, yy


def flood_green(im):
    w, h = im.size
    px = im.load()
    bg = [[False] * w for _ in range(h)]
    q = deque()

    def seed(x, y, loose=False):
        r, g, b = px[x, y][:3]
        if is_green_screen(r, g, b, loose=loose) and not bg[y][x]:
            bg[y][x] = True
            q.append((x, y))

    for x in range(w):
        seed(x, 0, True)
        seed(x, h - 1, True)
    for y in range(h):
        seed(0, y, True)
        seed(w - 1, y, True)

    while q:
        x, y = q.popleft()
        for xx, yy in neighbors8(x, y, w, h):
            if bg[yy][xx]:
                continue
            r, g, b = px[xx, yy][:3]
            if is_protected_character(r, g, b) and not is_green_screen(r, g, b, True):
                continue
            if is_green_screen(r, g, b, loose=True):
                bg[yy][xx] = True
                q.append((xx, yy))
    return bg


def despill_pixel(r, g, b):
    if is_protected_character(r, g, b):
        return r, g, b
    if g > r + 12 and g > b + 12:
        cap = max(r, b)
        # Pull green toward the stronger of R/B without inventing new hues.
        g = min(g, cap + 8)
        if g > r + 18 and g > b + 18:
            g = cap
    return r, g, b


def extract(path):
    src = Image.open(path).convert("RGBA")
    w, h = src.size
    px = src.load()
    bg = flood_green(src)
    # Second pass: leftover green pockets touching already-cleared background,
    # including the two narrow waist gaps near the bottom.
    changed = True
    while changed:
        changed = False
        extra = []
        for y in range(h):
            for x in range(w):
                if bg[y][x]:
                    continue
                r, g, b = px[x, y][:3]
                if is_protected_character(r, g, b) and not is_green_screen(r, g, b, True):
                    continue
                if not is_green_screen(r, g, b, loose=True):
                    continue
                if any(bg[yy][xx] for xx, yy in neighbors8(x, y, w, h)):
                    extra.append((x, y))
        for x, y in extra:
            bg[y][x] = True
            changed = True

    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    op = out.load()
    for y in range(h):
        for x in range(w):
            if bg[y][x]:
                continue
            r, g, b, a = px[x, y]
            # Edge despill only.
            edge = any(bg[yy][xx] for xx, yy in neighbors8(x, y, w, h))
            if edge or (g > r + 16 and g > b + 16 and not is_protected_character(r, g, b)):
                r, g, b = despill_pixel(r, g, b)
                if is_green_screen(r, g, b, loose=True) and not is_protected_character(r, g, b):
                    continue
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


def grade(im, sat=0.90, val=0.90):
    rgb = im.convert("RGBA")
    r, g, b, a = rgb.split()
    color = Image.merge("RGB", (r, g, b))
    color = ImageEnhance.Color(color).enhance(sat)
    color = ImageEnhance.Brightness(color).enhance(val)
    out = color.convert("RGBA")
    out.putalpha(a)
    return out


def store_preview(sprite, path):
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
    # Bottom pack-occlusion reference: counter lip sits near y=248 in the 960x540 store view.
    pack_line = int(round(top + CANVAS_H - 18))
    draw.line((int(left) - 8, pack_line, int(left) + CANVAS_W + 8, pack_line), fill=(255, 210, 70, 255), width=1)
    crop = canvas.crop((280, 0, 680, 280)).resize((800, 560), Image.Resampling.NEAREST)
    crop.save(path)
    canvas.save(path.replace("_2x.png", ".png"))


def leftover_green(im):
    px = im.load()
    w, h = im.size
    n = 0
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a and g > r + 24 and g > b + 24 and not is_protected_character(r, g, b):
                n += 1
    return n


def main():
    PREVIEW.mkdir(parents=True, exist_ok=True)
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    src = Image.open(SRC)
    print("source", src.size, src.mode, src.format)
    cut = extract(SRC)
    cut.save(PREVIEW / "yugi_cutout_full.png")
    body = scale_character(cut)
    raw = compose(body)
    graded = grade(raw, 0.90, 0.90)
    raw.save(PREVIEW / "yugi_raw_canvas.png")
    graded.save(OUT)
    store_preview(raw, str(PREVIEW / "preview_raw_store_2x.png"))
    store_preview(graded, str(PREVIEW / "preview_graded_store_2x.png"))
    dark = Image.new("RGBA", raw.size, (36, 34, 38, 255))
    dark.alpha_composite(raw)
    dark.resize((CANVAS_W * 3, CANVAS_H * 3), Image.Resampling.NEAREST).save(PREVIEW / "yugi_raw_charcoal_3x.png")
    dark2 = Image.new("RGBA", graded.size, (36, 34, 38, 255))
    dark2.alpha_composite(graded)
    dark2.resize((CANVAS_W * 3, CANVAS_H * 3), Image.Resampling.NEAREST).save(PREVIEW / "yugi_graded_charcoal_3x.png")
    print("raw bbox", bbox(raw), "green", leftover_green(raw))
    print("graded bbox", bbox(graded), "green", leftover_green(graded))
    print("wrote", OUT)
    print("preview raw", PREVIEW / "preview_raw_store_2x.png")
    print("preview graded", PREVIEW / "preview_graded_store_2x.png")


if __name__ == "__main__":
    main()
