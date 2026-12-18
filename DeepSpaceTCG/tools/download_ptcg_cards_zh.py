import csv
import html
import re
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path

BASE_URL = "https://asia.pokemon-card.com"
LIST_URL = f"{BASE_URL}/tw/card-search/list/"
HEADERS = {"User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) DeepSpaceTCG/1.0"}

TARGET_DIRS = [
    Path(r"F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_tcg\Textures\cards"),
    Path(r"D:\project\modder\Probably Stolen\DeepSpaceTCG\Textures\cards"),
]
CSV_PATH = Path(r"D:\project\modder\Probably Stolen\DeepSpaceTCG\card_download_map_zh.csv")
PNG_SIG = b"\x89PNG\r\n\x1a\n"
MIN_BYTES = 15 * 1024

CARD_RE = re.compile(r'href="/tw/card-search/detail/(\d+)/"[^>]*>.*?data-original="([^"]+)"', re.S)
TITLE_RE = re.compile(r"<title>(.*?)</title>", re.S)
EXP_RE = re.compile(r"收錄商品</h3>\s*<a[^>]*>(.*?)</a>", re.S)

# Official asia.pokemon-card.com/tw rarity[] codes:
# C=1, U=2, R=3, RR=4, SR=8, UR=10, SAR=15
TIERS = [
    {
        "label": "C",
        "rarity_id": "1",
        "start": 1,
        "count": 18,
        "queries": [
            {"expansionCodes": "SV2a", "pageNo": "1"},
            {"expansionCodes": "SV2a", "pageNo": "2"},
            {"expansionCodes": "SV2a", "pageNo": "3"},
            {"pageNo": "1"},
        ],
    },
    {
        "label": "U",
        "rarity_id": "2",
        "start": 19,
        "count": 14,
        "queries": [
            {"expansionCodes": "SV2a", "pageNo": "1"},
            {"expansionCodes": "SV2a", "pageNo": "2"},
            {"pageNo": "1"},
        ],
    },
    {
        "label": "R",
        "rarity_id": "3",
        "start": 33,
        "count": 5,
        "queries": [
            {"expansionCodes": "SV2a", "pageNo": "1"},
            {"pageNo": "1"},
        ],
    },
    {
        "label": "RR",
        "rarity_id": "4",
        "start": 38,
        "count": 3,
        "queries": [
            {"expansionCodes": "SV2a", "keyword": "噴火龍"},
            {"expansionCodes": "SV2a", "keyword": "夢幻"},
            {"expansionCodes": "SV2a", "keyword": "水箭龜"},
            {"expansionCodes": "SV2a", "pageNo": "1"},
            {"pageNo": "1"},
        ],
    },
    {
        "label": "SR",
        "rarity_id": "8",
        "start": 41,
        "count": 5,
        "queries": [
            {"keyword": "噴火龍"},
            {"keyword": "夢幻"},
            {"keyword": "奇樹"},
            {"keyword": "莉佳"},
            {"keyword": "皮卡丘"},
            {"keyword": "水箭龜"},
            {"pageNo": "1"},
        ],
    },
]

TIERS.extend([
    {
        "label": "SAR",
        "rarity_id": "15",
        "start": 46,
        "count": 3,
        "queries": [
            {"keyword": "噴火龍"},
            {"keyword": "皮卡丘"},
            {"keyword": "月亮伊布"},
            {"keyword": "仙子伊布"},
            {"keyword": "伊布"},
            {"keyword": "夢幻"},
            {"pageNo": "1"},
        ],
    },
    {
        "label": "UR",
        "rarity_id": "10",
        "start": 49,
        "count": 2,
        "queries": [
            {"keyword": "皮卡丘"},
            {"keyword": "噴火龍"},
            {"keyword": "阿爾宙斯"},
            {"keyword": "夢幻"},
            {"pageNo": "1"},
        ],
    },
])


def fetch_bytes(url, retries=3):
    for attempt in range(1, retries + 1):
        try:
            req = urllib.request.Request(url, headers=HEADERS)
            with urllib.request.urlopen(req, timeout=20) as resp:
                if resp.status == 200:
                    return resp.read()
        except Exception as e:
            print(f"[WARN] Retry {attempt}/{retries} failed ({url}): {e}", flush=True)
            time.sleep(1.0 * attempt)
    return None


def search_cards(rarity_id, params):
    q = [("rarity[]", rarity_id)]
    for k, v in params.items():
        q.append((k, v))
    url = f"{LIST_URL}?{urllib.parse.urlencode(q)}"
    raw = fetch_bytes(url)
    if not raw:
        return []
    text = raw.decode("utf-8", errors="ignore")
    return CARD_RE.findall(text)


def fetch_card_meta(card_id):
    url = f"{BASE_URL}/tw/card-search/detail/{card_id}/"
    raw = fetch_bytes(url)
    if not raw:
        return f"Card_{card_id}", ""
    text = raw.decode("utf-8", errors="ignore")
    m_title = TITLE_RE.search(text)
    name = html.unescape(m_title.group(1)).split("|")[0].strip() if m_title else f"Card_{card_id}"
    m_exp = EXP_RE.search(text)
    set_name = html.unescape(re.sub(r"<[^>]+>", "", m_exp.group(1))).strip() if m_exp else ""
    return name, set_name


def download_valid_png(img_url):
    for attempt in range(1, 4):
        data = fetch_bytes(img_url, retries=1)
        if data and len(data) > MIN_BYTES and data[:8] == PNG_SIG:
            return data
        print(f"[WARN] Invalid/small PNG attempt {attempt}: {img_url} ({len(data) if data else 0}B)", flush=True)
        time.sleep(1.0 * attempt)
    return None


def main():
    for d in TARGET_DIRS:
        d.mkdir(parents=True, exist_ok=True)

    used_ids = set()
    rows = []

    for tier in TIERS:
        label = tier["label"]
        rarity_id = tier["rarity_id"]
        start = tier["start"]
        count = tier["count"]
        print(f"=== Tier {label}: dstcg_{start:03d}..dstcg_{start + count - 1:03d} ===", flush=True)

        picked = []
        used_names = set()

        for qparams in tier["queries"]:
            if len(picked) >= count:
                break
            candidates = search_cards(rarity_id, qparams)
            is_kw = "keyword" in qparams
            taken_here = 0
            for cid, img_url in candidates:
                if len(picked) >= count:
                    break
                if cid in used_ids:
                    continue
                cn_name, set_name = fetch_card_meta(cid)
                if cn_name in used_names:
                    continue
                data = download_valid_png(img_url)
                if data is None:
                    continue
                used_ids.add(cid)
                used_names.add(cn_name)
                picked.append((cid, cn_name, set_name, img_url, data))
                taken_here += 1
                if is_kw and taken_here >= 1:
                    break

        if len(picked) < count:
            print(f"[ERROR] Tier {label} only got {len(picked)}/{count} cards!", flush=True)
            sys.exit(1)

        for offset, (cid, cn_name, set_name, img_url, data) in enumerate(picked):
            idx = start + offset
            dstcg_id = f"dstcg_{idx:03d}"
            fname = f"{dstcg_id}.png"
            for d in TARGET_DIRS:
                (d / fname).write_bytes(data)
            rows.append({
                "dstcg_id": dstcg_id,
                "cn_name": cn_name,
                "set_name": set_name,
                "rarity": label,
                "image_url": img_url,
            })
            print(f"  {fname} | {label:3s} | {cn_name} | {set_name} | {len(data)//1024}KB", flush=True)

    with CSV_PATH.open("w", newline="", encoding="utf-8-sig") as f:
        writer = csv.DictWriter(f, fieldnames=["dstcg_id", "cn_name", "set_name", "rarity", "image_url"])
        writer.writeheader()
        writer.writerows(rows)

    print(f"DONE: {len(rows)}/50 Chinese cards saved. CSV: {CSV_PATH}", flush=True)


if __name__ == "__main__":
    main()
