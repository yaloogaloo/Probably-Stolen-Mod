#!/usr/bin/env python3
"""Generate high-frequency tileable foil drive textures for DeepSpaceYGO.

No external open-source foil PNGs were found in the workspace — this script
produces sharper replacement art. Drop real scanned PNGs over the same names
anytime (see REPLACE_FOIL_TEXTURES.md).
"""
from __future__ import annotations

import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "UnityFoilBuilder" / "Assets" / "Textures" / "Foil"
DOC = Path(__file__).resolve().parent / "REPLACE_FOIL_TEXTURES.md"

SIZE = 1024
LUT_W = 1024


def _hash2(i: np.ndarray, j: np.ndarray) -> np.ndarray:
    return np.mod(np.sin(i * 127.1 + j * 311.7) * 43758.5453, 1.0)


def make_cross(size: int = SIZE) -> Image.Image:
    """Sharp 0°+90° hairline foil with random micro-breaks — tileable 1024²."""
    y, x = np.mgrid[0:size, 0:size]
    fx = (x.astype(np.float32) / size) * 128.0  # denser hairlines
    fy = (y.astype(np.float32) / size) * 168.0
    # Narrow AA: large multiplier → thin bright cores
    hx = 1.0 - np.minimum(np.abs(np.mod(fx, 1.0) - 0.5) * 72.0, 1.0)
    hy = 1.0 - np.minimum(np.abs(np.mod(fy, 1.0) - 0.5) * 72.0, 1.0)
    stroke = np.maximum(hx, hy)
    stroke = np.power(np.clip(stroke, 0, 1), 3.2)  # kill soft gauze

    cell_x = np.floor(fx).astype(np.float32)
    cell_y = np.floor(fy).astype(np.float32)
    brk = _hash2(cell_x, cell_y)
    # more broken segments → engraved look
    stroke = np.where(brk < 0.32, stroke * 0.02, stroke)
    # occasional thicker glints at crossings
    near_x = 1.0 - np.minimum(np.abs(np.mod(fx, 1.0) - 0.5) * 28.0, 1.0)
    near_y = 1.0 - np.minimum(np.abs(np.mod(fy, 1.0) - 0.5) * 28.0, 1.0)
    cross = near_x * near_y
    cross = np.power(np.clip(cross, 0, 1), 2.0) * (brk > 0.55).astype(np.float32)
    stroke = np.clip(stroke + cross * 0.85, 0, 1)

    n = _hash2(x.astype(np.float32) * 0.21, y.astype(np.float32) * 0.17)
    g = np.clip(stroke * (0.78 + 0.22 * n), 0, 1)
    a = np.clip(stroke * 0.98, 0, 1)
    rgba = np.dstack([g, g, g, a])
    return Image.fromarray((rgba * 255).astype(np.uint8), "RGBA")


def make_diag(size: int = SIZE) -> Image.Image:
    """Sharp ±45° secret grain with micro-breaks — tileable 1024²."""
    y, x = np.mgrid[0:size, 0:size].astype(np.float32)
    u = x / size
    v = y / size
    a = (u + v) * 140.0
    b = (u - v) * 140.0
    la = 1.0 - np.minimum(np.abs(np.mod(a, 1.0) - 0.5) * 64.0, 1.0)
    lb = 1.0 - np.minimum(np.abs(np.mod(b, 1.0) - 0.5) * 64.0, 1.0)
    stroke = np.maximum(la, lb)
    stroke = np.power(np.clip(stroke, 0, 1), 3.0)
    cell = np.floor(a).astype(np.float32)
    cell2 = np.floor(b).astype(np.float32)
    brk = _hash2(cell, cell2)
    stroke = np.where(brk < 0.28, stroke * 0.03, stroke)
    n = _hash2(x * 0.19, y * 0.23)
    g = np.clip(stroke * (0.75 + 0.25 * n), 0, 1)
    achan = np.clip(stroke * 0.97, 0, 1)
    return Image.fromarray((np.dstack([g, g, g, achan]) * 255).astype(np.uint8), "RGBA")


def make_sparkle(size: int = SIZE) -> Image.Image:
    """High-contrast discrete micro-stars (RGB = independent phase fields). Not gray grit."""
    rng = np.random.default_rng(20251220)
    out = np.zeros((size, size, 3), dtype=np.float32)

    def sprinkle(ch: int, count: int, r_min: int, r_max: int, seed: int):
        local = np.random.default_rng(seed)
        field = np.zeros((size, size), dtype=np.float32)
        for _ in range(count):
            x0 = int(local.integers(0, size))
            y0 = int(local.integers(0, size))
            r = int(local.integers(r_min, r_max + 1))
            bright = 0.70 + 0.30 * float(local.random())
            # hard diamond / plus flake
            for dy in range(-r - 1, r + 2):
                for dx in range(-r - 1, r + 2):
                    px = (x0 + dx) % size
                    py = (y0 + dy) % size
                    manh = abs(dx) + abs(dy)
                    if manh <= r:
                        v = bright * (1.0 - manh / (r + 0.01))
                        # cross flare
                        if dx == 0 or dy == 0:
                            v = max(v, bright * (1.0 - max(abs(dx), abs(dy)) / (r + 1.5)))
                        field[py, px] = max(field[py, px], v)
        # sparse single-pixel hot dots
        dots = local.random((size, size)) > 0.9975
        field = np.maximum(field, dots.astype(np.float32) * (0.55 + 0.45 * local.random((size, size))))
        out[..., ch] = np.clip(field, 0, 1)

    sprinkle(0, 1400, 1, 2, 11)
    sprinkle(1, 1100, 1, 3, 22)
    sprinkle(2, 900, 1, 2, 33)
    return Image.fromarray((out * 255).astype(np.uint8), "RGB")


def make_rainbow_lut(width: int = LUT_W) -> Image.Image:
    """Max-chroma thin-film interference ramp (not a card-wide beam texture)."""
    t = np.linspace(0, 1, width, dtype=np.float32)
    # dual-cycle spectral for sharper cut colors
    hue = np.mod(t * 1.85 + 0.05, 1.0)
    h6 = hue * 6.0
    sector = np.floor(h6).astype(np.int32)
    f = h6 - sector
    v = np.full_like(t, 1.0)
    s = np.full_like(t, 1.0)  # full saturation
    p = v * (1 - s)
    q = v * (1 - s * f)
    t2 = v * (1 - s * (1 - f))
    rgb = np.zeros((width, 3), dtype=np.float32)
    for i in range(width):
        c = int(sector[i] % 6)
        vv, pp, qq, tt = float(v[i]), float(p[i]), float(q[i]), float(t2[i])
        if c == 0:
            rgb[i] = (vv, tt, pp)
        elif c == 1:
            rgb[i] = (qq, vv, pp)
        elif c == 2:
            rgb[i] = (pp, vv, tt)
        elif c == 3:
            rgb[i] = (pp, qq, vv)
        elif c == 4:
            rgb[i] = (tt, pp, vv)
        else:
            rgb[i] = (vv, pp, qq)
    # slight value lift so dark art still pops chroma
    rgb = np.clip(rgb * 1.05, 0, 1)
    img = np.repeat(rgb[None, ...], 16, axis=0)
    return Image.fromarray((img * 255).astype(np.uint8), "RGB")


def _font(size: int):
    for name in (
        "C:/Windows/Fonts/arialbd.ttf",
        "C:/Windows/Fonts/segoeuib.ttf",
        "C:/Windows/Fonts/arial.ttf",
    ):
        p = Path(name)
        if p.exists():
            return ImageFont.truetype(str(p), size)
    return ImageFont.load_default()


def make_stamp(text: str, size: tuple[int, int] = (512, 192)) -> Image.Image:
    img = Image.new("RGBA", size, (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    font = _font(92)
    margin = 18
    draw.ellipse([margin, margin, size[0] - margin, size[1] - margin], outline=(230, 235, 245, 220), width=6)
    draw.ellipse([margin + 8, margin + 8, size[0] - margin - 8, size[1] - margin - 8], outline=(180, 190, 210, 90), width=2)
    bbox = draw.textbbox((0, 0), text, font=font)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    xy = ((size[0] - tw) / 2, (size[1] - th) / 2 - 6)
    draw.text((xy[0] + 2, xy[1] + 2), text, font=font, fill=(40, 50, 70, 120))
    draw.text(xy, text, font=font, fill=(245, 248, 255, 235))
    return img


def write_doc():
    DOC.write_text(
        """# 替换 Foil 贴图说明（零改代码）

**本机仓库未找到外部开源 Foil/Glitter PNG**；当前文件由 `generate_foil_textures.py` 生成。
把更好的开源 / 实卡扫描 PNG **同名覆盖**到：

`DeepSpaceYGO/UnityFoilBuilder/Assets/Textures/Foil/`

然后用 Unity `2021.3.45f2` 重新执行 `BuildYgoFoilBundle.BuildBatch`。

| 文件 | 用途 | 建议规格 |
|------|------|----------|
| `foil_secret_cross.png` | Rank 6/7 十字箔膜 | 无缝 1024²+，细密 0°+90°，Wrap=Repeat |
| `foil_secret_diag.png` | Rank 5 银碎斜箔 | 无缝 1024²+，±45°，Wrap=Repeat |
| `foil_sparkle_noise.png` | 碎钻星点（RGB=三相） | 高对比离散亮点，勿糊成灰噪 |
| `foil_rainbow_lut.png` | 薄膜干涉彩虹 LUT | 宽色带（如 1024×16），**禁止**整卡斜光柱图 |
| `stamp_20th.png` / `stamp_25th.png` | 可选钢印 | 透明底；删除则不画 |
""",
        encoding="utf-8",
    )


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    make_cross().save(OUT / "foil_secret_cross.png")
    make_diag().save(OUT / "foil_secret_diag.png")
    make_sparkle().save(OUT / "foil_sparkle_noise.png")
    make_rainbow_lut().save(OUT / "foil_rainbow_lut.png")
    # Keep stamps if present; regenerate defaults
    make_stamp("20th").save(OUT / "stamp_20th.png")
    make_stamp("25th").save(OUT / "stamp_25th.png")
    write_doc()
    print("Wrote textures to", OUT)
    for p in sorted(OUT.glob("*.png")):
        print(f"  {p.name:28s} {p.stat().st_size:8d} bytes")


if __name__ == "__main__":
    main()
