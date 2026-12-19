#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
DeepSpaceYGO 卡包封面下载器

从 Yugipedia 公开补充包封面图下载 8 张游戏王卡包贴图，覆盖：
  Textures/packs/pack_01.png … pack_08.png
  Textures/booster_pack.png（= pack_01，商店默认皮）

用法：
  python tools/download_ygo_packs.py
  python tools/download_ygo_packs.py --force   # 强制重下
  python tools/download_ygo_packs.py --delay 0.4

已存在且体积合格的文件默认跳过（断点续传）。
"""

from __future__ import annotations

import argparse
import io
import sys
import time
from pathlib import Path

try:
    import requests
except ImportError:
    print("需要 requests：pip install requests", file=sys.stderr)
    raise

try:
    from PIL import Image
except ImportError:
    print("需要 Pillow：pip install pillow", file=sys.stderr)
    raise

ROOT = Path(__file__).resolve().parents[1]
PACK_DIR = ROOT / "Textures" / "packs"
TEX_DIR = ROOT / "Textures"
UA = {
    "User-Agent": "DeepSpaceYGO-PackDownloader/0.1.1 (mod tooling; +https://yugipedia.com/)",
    "Accept": "image/*,*/*",
}

# Yugipedia Special:FilePath 会 302 到实际静态资源。
# 选取 8 个经典/知名补充包英文封面，比例接近竖向卡包包装图。
PACKS = [
    ("pack_01.png", "Legend of Blue Eyes White Dragon", "LOB-BoosterEN.png"),
    ("pack_02.png", "Metal Raiders", "MRD-BoosterEN.png"),
    ("pack_03.png", "Spell Ruler", "SRL-BoosterEN.png"),
    ("pack_04.png", "Pharaoh's Servant", "PSV-BoosterEN.png"),
    ("pack_05.png", "Labyrinth of Nightmare", "LON-BoosterNA.png"),
    ("pack_06.png", "Legacy of Darkness", "LOD-BoosterEN.png"),
    ("pack_07.png", "Invasion of Chaos", "IOC-BoosterEN.png"),
    ("pack_08.png", "Ancient Sanctuary", "AST-BoosterEN.png"),
]

FALLBACKS = {
    # 个别文件名在镜像上可能变体
    "SRL-BoosterEN.png": ["MRL-BoosterEN.png", "SRL-BoosterNA.png"],
    "PSV-BoosterEN.png": ["PSV-BoosterNA.png"],
    "LON-BoosterEN.png": ["LON-BoosterNA.png"],
    "LOD-BoosterEN.png": ["LOD-BoosterNA.png"],
    "IOC-BoosterEN.png": ["IOC-BoosterNA.png"],
    "AST-BoosterEN.png": ["AST-BoosterNA.png"],
}


def file_url(filename: str) -> str:
    return f"https://yugipedia.com/wiki/Special:FilePath/{filename}"


def fetch_image(session: requests.Session, filename: str, delay: float) -> bytes | None:
    candidates = [filename] + FALLBACKS.get(filename, [])
    for name in candidates:
        url = file_url(name)
        try:
            time.sleep(max(0.0, delay))
            r = session.get(url, timeout=45, allow_redirects=True)
            if r.status_code != 200 or len(r.content) < 2048:
                print(f"[skip] HTTP {r.status_code} size={len(r.content)} {url}")
                continue
            # 确认可被 Pillow 打开
            Image.open(io.BytesIO(r.content)).verify()
            print(f"[ok] {name} <- {r.url} ({len(r.content)//1024}KB)")
            return r.content
        except Exception as ex:  # noqa: BLE001
            print(f"[skip] {name}: {ex}")
    return None


def to_pack_png(raw: bytes) -> bytes:
    """保存为 PNG；尽量保留原图，仅去透明边并转 RGBA。"""
    im = Image.open(io.BytesIO(raw)).convert("RGBA")
    bbox = im.getbbox()
    if bbox:
        im = im.crop(bbox)
    out = io.BytesIO()
    im.save(out, format="PNG", optimize=True)
    return out.getvalue()


def main() -> int:
    ap = argparse.ArgumentParser(description="Download Yu-Gi-Oh booster covers for DeepSpaceYGO")
    ap.add_argument("--force", action="store_true", help="覆盖已存在文件")
    ap.add_argument("--delay", type=float, default=0.35)
    args = ap.parse_args()

    PACK_DIR.mkdir(parents=True, exist_ok=True)
    TEX_DIR.mkdir(parents=True, exist_ok=True)

    session = requests.Session()
    session.headers.update(UA)

    ok = 0
    for fname, label, wiki_file in PACKS:
        dest = PACK_DIR / fname
        if dest.exists() and dest.stat().st_size >= 4096 and not args.force:
            print(f"[skip-existing] {fname} ({dest.stat().st_size//1024}KB) | {label}")
            ok += 1
            if fname == "pack_01.png":
                booster = TEX_DIR / "booster_pack.png"
                if not booster.exists() or args.force:
                    booster.write_bytes(dest.read_bytes())
            continue

        raw = fetch_image(session, wiki_file, args.delay)
        if raw is None:
            print(f"[fail] {fname} | {label}", file=sys.stderr)
            continue
        try:
            png = to_pack_png(raw)
        except Exception as ex:  # noqa: BLE001
            print(f"[fail] convert {fname}: {ex}", file=sys.stderr)
            continue
        dest.write_bytes(png)
        if fname == "pack_01.png":
            (TEX_DIR / "booster_pack.png").write_bytes(png)
        print(f"[write] {dest.relative_to(ROOT)} | {label} | {len(png)//1024}KB")
        ok += 1

    print(f"[done] {ok}/{len(PACKS)} pack covers ready in {PACK_DIR}")
    return 0 if ok == len(PACKS) else 2


if __name__ == "__main__":
    sys.exit(main())
