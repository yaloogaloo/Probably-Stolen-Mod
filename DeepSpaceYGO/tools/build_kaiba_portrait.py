# -*- coding: utf-8 -*-
"""Rebuild Kaiba portrait from source alpha, keeping clothing intact."""
from collections import deque
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "_tmp" / "npc_art_ref" / "kaiba_source.png"
OUT = ROOT / "Textures" / "npc" / "kaiba.png"
PREVIEW = ROOT / "logs" / "kaiba-portrait" / "integrity"
V147 = ROOT / "logs" / "kaiba-portrait" / "v0147" / "kaiba.png"
V149 = ROOT / "logs" / "kaiba-portrait" / "kaiba_v0149.png"
SCENE = ROOT / "_tmp" / "npc_art_ref" / "preview_scene_and_portrait.png"

CANVAS_W, CANVAS_H = 288, 211
TARGET_BODY_W = 148
HEAD_MIN, HEAD_MAX = 47, 72


def is_outer_fringe(r, g, b):
    # Bright magenta outline only. Muted coat/shadow purples stay.
    return r >= 140 and b >= 120 and g + 35 < r and g + 25 < b


def neighbors4(x, y, w, h):
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        xx, yy = x + dx, y + dy
        if 0 <= xx < w and 0 <= yy < h:
            yield xx, yy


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


def extract_character(path):
    src = Image.open(path).convert("RGBA")
    w, h = src.size
    sp = src.load()
    mask = Image.new("L", (w, h), 0)
    mp = mask.load()
    for y in range(h):
        for x in range(w):
            if sp[x, y][3] >= 96:
                mp[x, y] = 255
    mask = largest_component(fill_holes(mask))
    mp = mask.load()

    # Drop only the bright outer magenta fringe; never punch interior clothing.
    drop = []
    for y in range(h):
        for x in range(w):
            if mp[x, y] == 0:
                continue
            r, g, b, a = sp[x, y]
            if not is_outer_fringe(r, g, b):
                continue
            edge = x == 0 or y == 0 or x == w - 1 or y == h - 1
            if not edge:
                for xx, yy in neighbors4(x, y, w, h):
                    if mp[xx, yy] == 0:
                        edge = True
                        break
            if edge:
                drop.append((x, y))
    for x, y in drop:
        mp[x, y] = 0
    mask = largest_component(fill_holes(mask))
    mp = mask.load()

    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    op = out.load()
    for y in range(h):
        for x in range(w):
            if mp[x, y] == 0:
                continue
            r, g, b, a = sp[x, y]
            if is_outer_fringe(r, g, b):
                # Recolor leftover fringe to nearest kept neighbor instead of deleting cloth.
                found = None
                for rad in range(1, 4):
                    for yy in range(max(0, y - rad), min(h, y + rad + 1)):
                        for xx in range(max(0, x - rad), min(w, x + rad + 1)):
                            rr, gg, bb, aa = sp[xx, yy]
                            if mp[xx, yy] and not is_outer_fringe(rr, gg, bb):
                                found = (rr, gg, bb)
                                break
                        if found:
                            break
                    if found:
                        break
                if found:
                    op[x, y] = (*found, 255)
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
    dw = TARGET_BODY_W
    dh = max(1, round(ch * (TARGET_BODY_W / cw)))
    max_h = CANVAS_H - HEAD_MIN
    min_h = CANVAS_H - HEAD_MAX
    if dh > max_h:
        dh = max_h
        dw = max(1, round(cw * (dh / ch)))
    elif dh < min_h:
        dh = min_h
        dw = max(1, round(cw * (dh / ch)))
    scaled = crop.resize((dw, dh), Image.Resampling.LANCZOS)
    px = scaled.load()
    for y in range(dh):
        for x in range(dw):
            r, g, b, a = px[x, y]
            px[x, y] = (0, 0, 0, 0) if a < 128 else (r, g, b, 255)
    # Restore any interior holes created by resampling, using nearby opaque color.
    mask = scaled.split()[-1]
    filled = fill_holes(mask)
    fp = filled.load()
    mp = mask.load()
    for y in range(dh):
        for x in range(dw):
            if fp[x, y] and not mp[x, y]:
                color = None
                for rad in range(1, 4):
                    for yy in range(max(0, y - rad), min(dh, y + rad + 1)):
                        for xx in range(max(0, x - rad), min(dw, x + rad + 1)):
                            if mp[xx, yy]:
                                color = px[xx, yy]
                                break
                        if color:
                            break
                    if color:
                        break
                if color:
                    px[x, y] = color
    return scaled


def compose(body):
    canvas = Image.new("RGBA", (CANVAS_W, CANVAS_H), (0, 0, 0, 0))
    bw, bh = body.size
    x0 = (CANVAS_W - bw) // 2
    y0 = max(HEAD_MIN, CANVAS_H - bh)
    canvas.paste(body, (x0, y0), body)
    return canvas


def checker(im, cell=8):
    bg = Image.new("RGBA", im.size, (0, 0, 0, 255))
    px = bg.load()
    w, h = im.size
    for y in range(h):
        for x in range(w):
            px[x, y] = (200, 200, 200, 255) if ((x // cell) + (y // cell)) % 2 == 0 else (120, 120, 120, 255)
    bg.alpha_composite(im)
    return bg


def on_bg(im, color):
    bg = Image.new("RGBA", im.size, color)
    bg.alpha_composite(im)
    return bg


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


def save_previews(source_preview, v149, candidate):
    PREVIEW.mkdir(parents=True, exist_ok=True)
    trio = Image.new("RGBA", (CANVAS_W * 3 + 16, CANVAS_H), (16, 14, 20, 255))
    trio.paste(source_preview, (0, 0))
    trio.paste(on_bg(v149, (16, 14, 20, 255)), (CANVAS_W + 8, 0))
    trio.paste(on_bg(candidate, (16, 14, 20, 255)), (CANVAS_W * 2 + 16, 0))
    trio.save(PREVIEW / "trio_source_v0149_candidate.png")
    trio.resize((trio.size[0] * 2, trio.size[1] * 2), Image.Resampling.NEAREST).save(
        PREVIEW / "trio_source_v0149_candidate_2x.png"
    )
    checker(candidate).resize((CANVAS_W * 2, CANVAS_H * 2), Image.Resampling.NEAREST).save(
        PREVIEW / "candidate_checker_2x.png"
    )
    on_bg(candidate, (255, 255, 255, 255)).resize((CANVAS_W * 2, CANVAS_H * 2), Image.Resampling.NEAREST).save(
        PREVIEW / "candidate_white_2x.png"
    )
    if SCENE.exists():
        scene = Image.open(SCENE).convert("RGBA")
        wall = scene.crop((360, 70, 648, 281)).resize((CANVAS_W, CANVAS_H), Image.Resampling.NEAREST)
        wall.alpha_composite(candidate)
        wall.resize((CANVAS_W * 2, CANVAS_H * 2), Image.Resampling.NEAREST).save(PREVIEW / "candidate_counter_2x.png")

    crops = {
        "left_collar": (78, 88, 128, 138),
        "right_collar": (158, 88, 210, 138),
        "chest": (118, 118, 172, 175),
        "left_shoulder": (62, 108, 128, 168),
        "right_shoulder": (160, 108, 226, 168),
        "left_sleeve": (62, 145, 118, 205),
        "right_sleeve": (170, 145, 226, 205),
    }
    for name, box in crops.items():
        sheet = Image.new("RGBA", ((box[2] - box[0]) * 8 + 8, (box[3] - box[1]) * 4), (20, 18, 24, 255))
        left = v149.crop(box).resize(((box[2] - box[0]) * 4, (box[3] - box[1]) * 4), Image.Resampling.NEAREST)
        right = candidate.crop(box).resize(((box[2] - box[0]) * 4, (box[3] - box[1]) * 4), Image.Resampling.NEAREST)
        sheet.paste(left, (0, 0))
        sheet.paste(right, (left.size[0] + 8, 0))
        sheet.save(PREVIEW / f"closeup_{name}_4x.png")


def source_on_canvas(src_char):
    box = bbox(src_char)
    crop = src_char.crop((box[0], box[1], box[2] + 1, box[3] + 1))
    fitted = crop.resize((TARGET_BODY_W, max(1, round(crop.size[1] * TARGET_BODY_W / crop.size[0]))), Image.Resampling.NEAREST)
    return on_bg(compose(fitted), (16, 14, 20, 255))


def main():
    if not V149.exists():
        Image.open(OUT).convert("RGBA").save(V149)
    v149 = Image.open(V149).convert("RGBA")
    character = extract_character(SRC)
    body = scale_character(character)
    candidate = compose(body)
    PREVIEW.mkdir(parents=True, exist_ok=True)
    candidate.save(PREVIEW / "kaiba_candidate.png")
    save_previews(source_on_canvas(character), v149, candidate)
    holes = interior_holes(candidate)
    print("candidate", candidate.size, "holes", holes, "bbox", bbox(candidate))
    if holes:
        raise SystemExit("interior holes remain")


if __name__ == "__main__":
    main()
