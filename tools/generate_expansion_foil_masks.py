"""Generate expansion relief masks with continuous local contrast. Run from the workspace tools directory or anywhere."""
import argparse
import csv
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

WORKSPACE = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(WORKSPACE / 'DeepSpaceTCG' / 'tools'))
import generate_foil_masks as foil

ROOT = WORKSPACE / 'DeepSpaceTCG_Expansion'


def continuous_contrast(gray, tiles=8, clip=0.025):
    # Interpolate the local tone curves *before* Sobel. Blurring a tiled
    # image afterwards leaves the tile boundaries encoded as height ridges.
    h, w = gray.shape
    low = np.empty((tiles, tiles), dtype=np.float32)
    high = np.empty_like(low)
    for y in range(tiles):
        for x in range(tiles):
            tile = gray[y*h//tiles:(y+1)*h//tiles, x*w//tiles:(x+1)*w//tiles]
            low[y,x], high[y,x] = np.percentile(tile, [100*clip, 100*(1-clip)])

    def field(values):
        return np.asarray(Image.fromarray(values).resize((w, h), Image.Resampling.BILINEAR))

    lo, hi = field(low), field(high)
    # Limit gain on near-flat ink so halftone noise cannot dominate the relief.
    span = np.maximum(hi-lo, 0.18)
    center = (lo+hi)*0.5
    tone = np.clip(0.5 + (gray-center)/span, 0, 1)
    blurred = Image.fromarray((tone*255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2))
    return np.asarray(blurred, dtype=np.float32)/255


def generate(job):
    source, target = job
    mask, enhanced, _, _ = foil.build_mask(source)
    strong = float((np.asarray(mask)[:,:,0] >= 102).mean())
    if not foil.STRONG_LO <= strong <= foil.STRONG_HI:
        raise ValueError(f'{target}: ridge coverage {strong:.2%}')
    target.parent.mkdir(parents=True, exist_ok=True)
    if target.is_file():
        with Image.open(target) as previous:
            if np.array_equal(np.asarray(previous.convert('RGB')), np.asarray(mask)):
                return f'{target.name} unchanged'
    mask.save(target)
    return f'{target.name} enhanced={enhanced} strong={strong:.4%}'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=ROOT, help='Root for Packs/<series>/Data/FoilMasks')
    parser.add_argument('--workers', type=int, default=4)
    args = parser.parse_args()
    # This process generates expansion masks only. Keep the base generator and
    # its shape, text protection, background and ridge normalization untouched.
    foil._clahe_lite = continuous_contrast
    jobs = []
    for table in sorted(ROOT.glob('Packs/*/Data/cards.csv')):
        pack = table.parents[1]
        with table.open(encoding='utf-8-sig', newline='') as f:
            for row in csv.DictReader(f):
                if row['rarity'] in ('AR', *foil.TARGET_RARITIES):
                    dst = args.output / pack.relative_to(ROOT) / 'Data/FoilMasks' / (row['id']+'.png')
                    jobs.append((pack / row['texture_path'], dst))
    with ThreadPoolExecutor(args.workers) as executor:
        for result in executor.map(generate, jobs):
            print(result, flush=True)


if __name__ == '__main__':
    main()
