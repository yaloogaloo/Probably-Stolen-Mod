#!/usr/bin/env python3
"""Assemble DeepSpaceYGO foil preview PNG frame sequences into looping GIFs."""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

from PIL import Image


def load_frames(folder: Path) -> list[Image.Image]:
    files = sorted(folder.glob("frame_*.png"))
    if not files:
        raise FileNotFoundError(f"No frame_*.png in {folder}")
    frames = []
    for f in files:
        im = Image.open(f).convert("RGBA")
        # Composite onto opaque dark bg so GIF has no checkerboard alpha.
        bg = Image.new("RGB", im.size, (26, 26, 30))
        bg.paste(im, mask=im.split()[-1])
        frames.append(bg)
    return frames


def save_gif(frames: list[Image.Image], out: Path, duration_ms: int) -> dict:
    out.parent.mkdir(parents=True, exist_ok=True)
    # Quantize via adaptive palette for smaller looping GIFs.
    pal = [fr.convert("P", palette=Image.ADAPTIVE, colors=256) for fr in frames]
    pal[0].save(
        out,
        save_all=True,
        append_images=pal[1:],
        duration=duration_ms,
        loop=0,
        optimize=False,
        disposal=2,
    )
    w, h = frames[0].size
    return {
        "path": str(out.resolve()),
        "width": w,
        "height": h,
        "frames": len(frames),
        "bytes": out.stat().st_size,
        "duration_ms": duration_ms,
    }


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--frames", required=True, help="Root gif_frames directory")
    ap.add_argument("--out", required=True, help="Output gifs directory")
    ap.add_argument("--duration", type=int, default=50, help="Frame duration ms")
    args = ap.parse_args()

    frames_root = Path(args.frames)
    out_dir = Path(args.out)
    out_dir.mkdir(parents=True, exist_ok=True)

    jobs = [
        ("all", "preview_all_rarities.gif"),
        ("r0_n", "r0_n.gif"),
        ("r3_ur", "r3_ur.gif"),
        ("r4_utr", "r4_utr.gif"),
        ("r4_cr", "r4_cr.gif"),
        ("r5_ser", "r5_ser.gif"),
        ("r5_hr", "r5_hr.gif"),
        ("r6_20th", "r6_20th.gif"),
        ("r7_25th", "r7_25th.gif"),
    ]

    results = []
    for folder_name, gif_name in jobs:
        folder = frames_root / folder_name
        if not folder.is_dir():
            print(f"[warn] skip missing {folder}", file=sys.stderr)
            continue
        info = save_gif(load_frames(folder), out_dir / gif_name, args.duration)
        results.append(info)
        print(
            f"[ok] {info['path']}  {info['width']}x{info['height']}  "
            f"frames={info['frames']}  bytes={info['bytes']}"
        )

    meta = out_dir / "gif_manifest.json"
    meta.write_text(json.dumps(results, indent=2), encoding="utf-8")
    print(f"[ok] manifest {meta.resolve()}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
