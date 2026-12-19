import io
import urllib.request
from pathlib import Path
from PIL import Image

HEADERS = {"User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) DeepSpaceYGO/1.1"}
BASE = "https://asia.pokemon-card.com"

PACKS = [
    ("pack_01.png", "強化擴充包「寶可夢卡牌151」", f"{BASE}/tw/wp-content/uploads/sites/2/2023/05/tw_product_thumbnail_SV2a.png"),
    ("pack_02.png", "高級擴充包「太晶慶典ex」", f"{BASE}/tw/wp-content/uploads/sites/2/2024/11/twhk_product_thumbnail_SV8a.png"),
    ("pack_03.png", "擴充包「黯焰支配者」", f"{BASE}/tw/wp-content/uploads/sites/2/2023/07/tw_product_thumbnail_SV3.png"),
    ("pack_04.png", "擴充包「超電突圍」", f"{BASE}/tw/wp-content/uploads/sites/2/2024/10/tw_product_thumbnail_SV8.png"),
    ("pack_05.png", "擴充包「對戰搭檔」", f"{BASE}/tw/wp-content/uploads/sites/2/2025/01/twhk_product_thumbnail_SV9_pillow.png"),
    ("pack_06.png", "擴充包「烈獄狂火X」", f"{BASE}/tw/wp-content/uploads/sites/2/2025/09/tw_product_thumbnail_m2_pkg.png"),
    ("pack_07.png", "擴充包「火箭隊的榮耀」", f"{BASE}/tw/wp-content/uploads/sites/2/2025/03/twhk_product_thumbnail_SV10.png"),
    ("pack_08.png", "擴充包「波導探求者」", f"{BASE}/tw/card-img/products/M7_pillow_img_TWHK.png"),
]

BINDER_CANDIDATES = [
    ("SV9 莉莉艾卡冊組", f"{BASE}/tw/wp-content/uploads/sites/2/2025/01/twhk_product_thumbnail_SV9bundle_Lillie.png"),
    ("SV9 N卡冊組", f"{BASE}/tw/wp-content/uploads/sites/2/2025/01/twhk_product_thumbnail_SV9bundle_N.png"),
    ("新春限定卡冊組", f"{BASE}/tw/wp-content/uploads/sites/2/2024/12/tw_product_thumbnail_lunar-new-year-products_fileset.png"),
    ("SV8 超電突圍收藏冊組", f"{BASE}/tw/wp-content/uploads/sites/2/2024/12/SV8_TWHK_collectorsset_img_fol_2.png"),
]

PACK_DIRS = [
    Path(r"F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_ygo\Textures\packs"),
    Path(r"D:\project\modder\Probably Stolen\DeepSpaceYGO\Textures\packs"),
]
TEX_DIRS = [
    Path(r"F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_ygo\Textures"),
    Path(r"D:\project\modder\Probably Stolen\DeepSpaceYGO\Textures"),
]


def fetch(url):
    req = urllib.request.Request(url, headers=HEADERS)
    with urllib.request.urlopen(req, timeout=20) as r:
        if r.status != 200:
            raise RuntimeError(f"HTTP {r.status}")
        return r.read()


def crop_4x3(img: Image.Image) -> Image.Image:
    img = img.convert("RGBA")
    # First trim transparent outer margins if any
    bbox = img.getbbox()
    if bbox:
        img = img.crop(bbox)
    w, h = img.size
    target_ratio = 4.0 / 3.0
    cur_ratio = w / h
    if abs(cur_ratio - target_ratio) > 0.005:
        if cur_ratio > target_ratio:
            new_w = int(round(h * target_ratio))
            left = (w - new_w) // 2
            img = img.crop((left, 0, left + new_w, h))
        else:
            new_h = int(round(w / target_ratio))
            top = (h - new_h) // 2
            img = img.crop((0, top, w, top + new_h))
    return img


def main():
    for d in PACK_DIRS + TEX_DIRS:
        d.mkdir(parents=True, exist_ok=True)

    for fname, label, url in PACKS:
        raw = fetch(url)
        im = Image.open(io.BytesIO(raw)).convert("RGBA")
        # Trim empty transparent margins so pack fills frame cleanly
        bbox = im.getbbox()
        if bbox:
            im = im.crop(bbox)
        out = io.BytesIO()
        im.save(out, format="PNG", optimize=True)
        png_bytes = out.getvalue()
        for d in PACK_DIRS:
            (d / fname).write_bytes(png_bytes)
        if fname == "pack_01.png":
            for d in TEX_DIRS:
                (d / "booster_pack.png").write_bytes(png_bytes)
        print(f"PACK | {fname} | {label} | {im.size[0]}x{im.size[1]} | {len(png_bytes)//1024}KB", flush=True)

    # Pick the best high-res official binder cover and crop cleanly to 4:3
    best = None
    for label, url in BINDER_CANDIDATES:
        try:
            raw = fetch(url)
            im = Image.open(io.BytesIO(raw))
            area = im.size[0] * im.size[1]
            print(f"BINDER_CAND | {label} | {im.size[0]}x{im.size[1]} | mode={im.mode} | {len(raw)//1024}KB", flush=True)
            if best is None or area > best[0]:
                best = (area, label, url, im)
        except Exception as e:
            print(f"BINDER_ERR | {label} | {e}", flush=True)

    if best is None:
        raise RuntimeError("No binder image available!")

    _, label, url, im = best
    cropped = crop_4x3(im)
    out = io.BytesIO()
    cropped.save(out, format="PNG", optimize=True)
    album_bytes = out.getvalue()
    for d in TEX_DIRS:
        (d / "album_cover.png").write_bytes(album_bytes)
    print(f"ALBUM | {label} | {cropped.size[0]}x{cropped.size[1]} (ratio={cropped.size[0]/cropped.size[1]:.4f}) | {len(album_bytes)//1024}KB", flush=True)


if __name__ == "__main__":
    main()
