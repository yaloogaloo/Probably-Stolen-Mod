import csv
import html
import re
import sys
import time
import urllib.parse
import urllib.request
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

BASE_URL = "https://asia.pokemon-card.com"
LIST_URL = f"{BASE_URL}/tw/card-search/list/"
HEADERS = {"User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) DeepSpaceTCG/1.1"}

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

RARITIES = [
    ("C", "1"), ("U", "2"), ("R", "3"), ("RR", "4"),
    ("AR", "14"), ("SR", "8"), ("SAR", "15"), ("UR", "10"),
]

# Pull full SV2a (151) + rich samples from SV8a, SV3, SV8 (target ~270+ new cards -> 320+ total)
SET_PLANS = [
    ("SV2a", 999),  # 寶可夢卡牌151 全量补齐
    ("SV8a", 60),   # 太晶慶典ex
    ("SV3", 50),    # 黯焰支配者
    ("SV8", 50),    # 超電突圍
]


def fetch_bytes(url, retries=3):
    for attempt in range(1, retries + 1):
        try:
            req = urllib.request.Request(url, headers=HEADERS)
            with urllib.request.urlopen(req, timeout=20) as resp:
                if resp.status == 200:
                    return resp.read()
        except Exception:
            time.sleep(0.8 * attempt)
    return None


def list_set_rarity(exp_code, rarity_id, max_pages=10):
    found = []
    seen = set()
    for page in range(1, max_pages + 1):
        q = urllib.parse.urlencode([
            ("expansionCodes", exp_code),
            ("rarity[]", rarity_id),
            ("pageNo", str(page)),
        ])
        raw = fetch_bytes(f"{LIST_URL}?{q}")
        if not raw:
            break
        matches = CARD_RE.findall(raw.decode("utf-8", errors="ignore"))
        new_in_page = 0
        for cid, img_url in matches:
            if cid not in seen:
                seen.add(cid)
                found.append((cid, img_url))
                new_in_page += 1
        if new_in_page < 20:
            break
    return found


def fetch_one_card(item):
    cid, img_url, rarity_label = item
    meta_raw = fetch_bytes(f"{BASE_URL}/tw/card-search/detail/{cid}/")
    cn_name, set_name = f"Card_{cid}", ""
    if meta_raw:
        text = meta_raw.decode("utf-8", errors="ignore")
        m_title = TITLE_RE.search(text)
        if m_title:
            cn_name = html.unescape(m_title.group(1)).split("|")[0].strip()
        m_exp = EXP_RE.search(text)
        if m_exp:
            set_name = html.unescape(re.sub(r"<[^>]+>", "", m_exp.group(1))).strip()

    for attempt in range(1, 4):
        data = fetch_bytes(img_url, retries=1)
        if data and len(data) > MIN_BYTES and data[:8] == PNG_SIG:
            return (cid, cn_name, set_name, rarity_label, img_url, data)
        time.sleep(0.8 * attempt)
    return None


def main():
    for d in TARGET_DIRS:
        d.mkdir(parents=True, exist_ok=True)

    existing_rows = []
    existing_urls = set()
    max_idx = 0
    if CSV_PATH.exists():
        with CSV_PATH.open("r", encoding="utf-8-sig", newline="") as f:
            for r in csv.DictReader(f):
                existing_rows.append(r)
                existing_urls.add(r["image_url"].strip())
                m = re.match(r"dstcg_(\d+)$", r["dstcg_id"].strip())
                if m:
                    max_idx = max(max_idx, int(m.group(1)))

    print(f"Existing cards preserved: {len(existing_rows)} (up to dstcg_{max_idx:03d})", flush=True)

    queue = []
    seen_urls = set(existing_urls)

    for exp_code, limit in SET_PLANS:
        set_added = 0
        # For capped sets, prioritize high rarities first so SAR/UR/SR/AR/RR are all included
        rar_order = RARITIES if limit >= 500 else list(reversed(RARITIES))
        for rar_label, rar_id in rar_order:
            if set_added >= limit:
                break
            cards = list_set_rarity(exp_code, rar_id)
            for cid, img_url in cards:
                if set_added >= limit:
                    break
                if img_url in seen_urls:
                    continue
                seen_urls.add(img_url)
                queue.append((cid, img_url, rar_label))
                set_added += 1
        print(f"Queued {set_added} new cards from {exp_code}", flush=True)

    print(f"Total new cards queued: {len(queue)}. Downloading with 6 workers...", flush=True)

    results = []
    with ThreadPoolExecutor(max_workers=6) as ex:
        fut_to_pos = {ex.submit(fetch_one_card, item): pos for pos, item in enumerate(queue)}
        done_cnt = 0
        for fut in as_completed(fut_to_pos):
            pos = fut_to_pos[fut]
            res = fut.result()
            if res is not None:
                results.append((pos, res))
            done_cnt += 1
            if done_cnt % 40 == 0 or done_cnt == len(queue):
                print(f"  Progress: {done_cnt}/{len(queue)} fetched ({len(results)} valid)", flush=True)

    results.sort(key=lambda x: x[0])

    new_rows = []
    next_idx = max_idx + 1
    for _, (cid, cn_name, set_name, rar_label, img_url, data) in results:
        dstcg_id = f"dstcg_{next_idx:03d}"
        fname = f"{dstcg_id}.png"
        for d in TARGET_DIRS:
            (d / fname).write_bytes(data)
        new_rows.append({
            "dstcg_id": dstcg_id,
            "cn_name": cn_name,
            "set_name": set_name,
            "rarity": rar_label,
            "image_url": img_url,
        })
        next_idx += 1

    all_rows = existing_rows + new_rows
    with CSV_PATH.open("w", newline="", encoding="utf-8-sig") as f:
        w = csv.DictWriter(f, fieldnames=["dstcg_id", "cn_name", "set_name", "rarity", "image_url"])
        w.writeheader()
        w.writerows(all_rows)

    print(f"EXPANSION DONE: +{len(new_rows)} new cards -> total {len(all_rows)} (dstcg_001..dstcg_{next_idx - 1:03d})", flush=True)


if __name__ == "__main__":
    main()
