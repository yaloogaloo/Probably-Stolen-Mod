#!/usr/bin/env python3
"""
Offline expansion script for DeepSpaceYGO:
1. Expands card pool with 22 popular Master Duel + classic archetypes.
2. Downloads missing card art (8 threads, retries, PIL RGB JPEG q=90, resumable).
3. Adds 11th column `setcodes` to Data/cards.csv for all cards without altering existing fields.
4. Appends new cards to card_download_map_zh.csv.
5. Regenerates Data/archetypes.json with exact 22 archetypes and verified card_ids.
"""
import csv
import io
import json
import os
import sys
import time
import zipfile
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

import requests
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
CACHE_DIR = ROOT / "tools" / ".ygo_cache"
CACHE_JSON = CACHE_DIR / "cards.json"
CARDS_CSV = ROOT / "Data" / "cards.csv"
MAP_CSV = ROOT / "card_download_map_zh.csv"
ARCHETYPES_JSON = ROOT / "Data" / "archetypes.json"
TEX_DIR = ROOT / "Textures" / "cards"

YGOCDB_ZIP_URL = "https://ygocdb.com/api/v0/cards.zip"
HEADERS = {
    "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 "
    "(KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36"
}

RANK_NAMES = ["平卡", "银字", "面闪", "金闪", "浮雕", "银碎", "红碎", "金碎"]
RANK_BASE_PRICE = [8, 35, 80, 220, 900, 3500, 18000, 28000]
ATTR_MAP = {
    0x01: "地",
    0x02: "水",
    0x04: "炎",
    0x08: "风",
    0x10: "光",
    0x20: "暗",
    0x40: "神",
}

ARCHETYPE_DEFS = [
    ("tearlaments", "珠泪哀歌族", [0x181]),
    ("labrynth", "白银城", [0x17E]),
    ("branded", "烙印", [0x15D, 0x164]),
    ("fiendsmith", "刻魔", [0x1B0]),
    ("snake_eye", "蛇眼", [0x19C]),
    ("sky_striker", "闪刀姬", [0x115]),
    ("kashtira", "俱舍怒威族", [0x189]),
    ("swordsoul", "相剑", [0x16B]),
    ("dragonmaid", "龙女仆", [0x133]),
    ("eldlich", "黄金国", [0x142, 0x143]),
    ("virtual_world", "电脑堺", [0x14E]),
    ("purrely", "纯爱妖精", [0x18C]),
    ("spright", "卫星闪灵", [0x180]),
    ("fire_king", "炎王", [0x81]),
    ("yubel", "尤贝尔", [0x1A5]),
    ("centur_ion", "百夫长骑士", [0x1A2]),
    ("blue_eyes", "青眼", [0xDD]),
    ("dark_magician", "黑魔导", [0x10A2, 0x30A2]),
    ("elemental_hero", "元素英雄", [0x3008]),
    ("cyber_dragon", "电子龙", [0x1093]),
    ("stardust", "星尘", [0xA3]),
    ("red_eyes", "真红眼", [0x3B]),
]


def load_ygocdb() -> dict:
    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    if not CACHE_JSON.exists():
        print(f"[cache] Downloading {YGOCDB_ZIP_URL} ...", flush=True)
        resp = requests.get(YGOCDB_ZIP_URL, headers=HEADERS, timeout=60)
        resp.raise_for_status()
        with zipfile.ZipFile(io.BytesIO(resp.content)) as zf:
            with zf.open("cards.json") as src, open(CACHE_JSON, "wb") as dst:
                dst.write(src.read())
        print(f"[cache] Saved {CACHE_JSON}", flush=True)
    with open(CACHE_JSON, "r", encoding="utf-8") as f:
        raw = json.load(f)
    by_pw = {}
    for entry in raw.values():
        pw = entry.get("id")
        if not pw:
            continue
        pw = int(pw)
        if pw not in by_pw:
            by_pw[pw] = entry
    return by_pw


def extract_setcodes(setcode_val) -> list:
    v = int(setcode_val or 0)
    res = []
    while v > 0:
        code = v & 0xFFFF
        if code and code not in res:
            res.append(code)
        v >>= 16
    return res


def format_setcodes(codes: list) -> str:
    return "|".join(f"0x{c:x}" for c in codes)


def match_setcode(card_scs: list, targets: list) -> bool:
    for t in targets:
        t_base = t & 0x0FFF
        t_sub = t & 0xF000
        for sc in card_scs:
            if (sc & 0x0FFF) == t_base and (sc & t_sub) == t_sub:
                return True
    return False


def pick_name(entry: dict) -> str:
    for key in ("sc_name", "md_name", "cn_name", "nwbbs_n", "en_name"):
        val = (entry.get(key) or "").strip()
        if val:
            return val.replace(",", "，")
    return f"Card_{entry.get('id', 0)}"


def matches_archetype(aid: str, targets: list, pw: int, entry: dict) -> bool:
    data = entry.get("data") or {}
    ctype = int(data.get("type", 0) or 0)
    if ctype & 0x4000:
        return False
    cscs = extract_setcodes(data.get("setcode", 0))
    if match_setcode(cscs, targets):
        return True
    desc = (entry.get("text") or {}).get("desc") or ""
    if aid == "branded":
        if pw == 68468459:
            return True
        if (ctype & 0x40) and ("阿不思的落胤" in desc):
            return True
    elif aid == "yubel":
        en = entry.get("en_name") or ""
        cn = pick_name(entry)
        if any(bad in cn for bad in ("新宇贤人", "新宇智者")) or any(
            bad in en for bad in ("Neos Kluger", "Neos Wiseman")
        ):
            return False
        if ("Yubel" in en) or ("尤贝尔" in desc) or ("于贝尔" in desc):
            return True
    return False


def classify_card(entry: dict):
    data = entry.get("data") or {}
    ctype = int(data.get("type", 0) or 0)
    is_spell = bool(ctype & 0x2)
    is_trap = bool(ctype & 0x4)
    if is_spell:
        attr_char = "魔"
        card_type = "魔法"
        atk, df, lv = 0, 0, 0
    elif is_trap:
        attr_char = "罠"
        card_type = "陷阱"
        atk, df, lv = 0, 0, 0
    else:
        attr_char = ATTR_MAP.get(int(data.get("attribute", 0) or 0), "无")
        if ctype & 0x4000000:
            card_type = "连接"
        elif ctype & 0x800000:
            card_type = "超量"
        elif ctype & 0x2000:
            card_type = "同调"
        elif ctype & 0x40:
            card_type = "融合"
        elif ctype & 0x80:
            card_type = "仪式"
        elif ctype & 0x1000000:
            card_type = "灵摆"
        elif ctype & 0x10:
            card_type = "通常"
        else:
            card_type = "效果"
        atk = max(0, int(data.get("atk", 0) or 0))
        df = 0 if (ctype & 0x4000000) else max(0, int(data.get("def", 0) or 0))
        lv = int(data.get("level", 0) or 0) & 0xFF
    desc = f"ATK{atk}/DEF{df}/Lv{lv}"
    return attr_char, card_type, atk, df, lv, desc, ctype


def assign_rarity(ctype: int, atk: int, lv: int, seq: int):
    is_extra = bool(ctype & (0x40 | 0x2000 | 0x800000 | 0x4000000))
    is_spell_trap = bool(ctype & (0x2 | 0x4))
    is_link = bool(ctype & 0x4000000)
    if (is_extra and (atk >= 2800 or (is_link and lv >= 4) or lv >= 10)) or atk >= 3000:
        max_rank = 6
        allowed = "0|1|2|3|5|6"
    elif is_extra or lv >= 7 or atk >= 2400:
        max_rank = 5
        allowed = "0|1|2|3|5"
    elif is_spell_trap:
        if ctype & (0x10000 | 0x80000 | 0x20000 | 0x100000):
            max_rank = 3
            allowed = "0|1|2|3"
        else:
            max_rank = 2
            allowed = "0|1|2"
    elif ctype & 0x10:
        max_rank = 1
        allowed = "0|1"
    else:
        max_rank = 3
        allowed = "0|1|2|3"
    rarity = RANK_NAMES[max_rank]
    base_price = RANK_BASE_PRICE[max_rank] + (seq % 7)
    return rarity, base_price, allowed


def is_valid_image(path: Path) -> bool:
    if not path.exists() or path.stat().st_size <= 4096:
        return False
    try:
        with Image.open(path) as im:
            im.verify()
        return True
    except Exception:
        return False


def download_card_image(ygo_id: str, pw: int):
    out_path = TEX_DIR / f"{ygo_id}.jpg"
    if is_valid_image(out_path):
        return ygo_id, f"https://cdn.233.momobako.com/ygoimg/sc/{pw}.webp", "cached"
    urls = [
        f"https://cdn.233.momobako.com/ygoimg/sc/{pw}.webp",
        f"https://cdn.233.momobako.com/ygoimg/sc/{pw}.jpg",
        f"https://cdn.233.momobako.com/ygopro/pics/{pw}.jpg",
        f"https://images.ygoprodeck.com/images/cards/{pw}.jpg",
    ]
    last_err = ""
    for url in urls:
        for attempt in range(3):
            try:
                resp = requests.get(url, headers=HEADERS, timeout=20)
                if resp.status_code == 200 and len(resp.content) > 1024:
                    with Image.open(io.BytesIO(resp.content)) as im:
                        rgb = im.convert("RGB")
                        tmp_path = out_path.with_suffix(".tmp.jpg")
                        rgb.save(tmp_path, format="JPEG", quality=90)
                    if is_valid_image(tmp_path):
                        os.replace(tmp_path, out_path)
                        return ygo_id, url, "downloaded"
                    tmp_path.unlink(missing_ok=True)
                else:
                    last_err = f"HTTP {resp.status_code} ({len(resp.content)}B) @ {url}"
            except Exception as exc:
                last_err = f"{exc} @ {url}"
            time.sleep(0.4 * (attempt + 1))
    return ygo_id, "", f"FAILED: {last_err}"


def parse_seq(ygo_id: str) -> int:
    try:
        return int(ygo_id.split("_", 1)[1])
    except Exception:
        return 0


def main() -> int:
    TEX_DIR.mkdir(parents=True, exist_ok=True)
    by_pw = load_ygocdb()
    print(f"[db] Loaded {len(by_pw)} unique cards from YGOCDB cache.", flush=True)

    with open(CARDS_CSV, "r", encoding="utf-8", newline="") as f:
        existing_cards = list(csv.DictReader(f))
    with open(MAP_CSV, "r", encoding="utf-8", newline="") as f:
        existing_maps = list(csv.DictReader(f))

    id_to_pw = {}
    pw_to_id = {}
    for row in existing_maps:
        yid = row["ygo_id"].strip()
        pw = int(row["password"])
        id_to_pw[yid] = pw
        if pw not in pw_to_id:
            pw_to_id[pw] = yid

    max_seq = max((parse_seq(r["id"]) for r in existing_cards), default=0)
    print(f"[existing] cards={len(existing_cards)}, maps={len(existing_maps)}, max_seq={max_seq}", flush=True)

    # Match all 22 archetypes
    archetype_pws = {}
    missing_pws_ordered = []
    missing_seen = set()
    for aid, aname, scs in ARCHETYPE_DEFS:
        matched = [pw for pw, entry in by_pw.items() if matches_archetype(aid, scs, pw, entry)]
        matched.sort(key=lambda p: (int(by_pw[p].get("cid") or 0), p))
        archetype_pws[aid] = matched
        for pw in matched:
            if pw not in pw_to_id and pw not in missing_seen:
                missing_seen.add(pw)
                missing_pws_ordered.append(pw)

    print(f"[match] Missing cards to add: {len(missing_pws_ordered)}", flush=True)

    # Assign sequential IDs to missing cards
    new_items = []
    seq = max_seq
    for pw in missing_pws_ordered:
        seq += 1
        yid = f"ygo_{seq}"
        pw_to_id[pw] = yid
        id_to_pw[yid] = pw
        new_items.append((seq, yid, pw, by_pw[pw]))

    # Download missing images concurrently (8 workers)
    downloaded_urls = {}
    failures = []
    if new_items:
        print(f"[download] Downloading {len(new_items)} card images (8 threads)...", flush=True)
        with ThreadPoolExecutor(max_workers=8) as ex:
            futs = {ex.submit(download_card_image, yid, pw): (yid, pw) for _, yid, pw, _ in new_items}
            done = 0
            for fut in as_completed(futs):
                yid, url, status = fut.result()
                done += 1
                if status.startswith("FAILED"):
                    failures.append((yid, futs[fut][1], status))
                    print(f"[FAIL] {yid} (pw={futs[fut][1]}): {status}", flush=True)
                else:
                    downloaded_urls[yid] = url
                if done % 40 == 0 or done == len(new_items):
                    print(f"[download] Progress {done}/{len(new_items)} (failures={len(failures)})", flush=True)

    if failures:
        print(f"[ERROR] {len(failures)} image downloads failed! Aborting CSV write.", flush=True)
        return 1

    # Build updated cards.csv rows (preserving all existing 10 fields untouched)
    cards_fieldnames = [
        "id", "name", "type", "rarity", "base_price", "weight",
        "texture_path", "description", "allowed_ranks", "card_type", "setcodes",
    ]
    out_cards = []
    for row in existing_cards:
        yid = row["id"]
        pw = id_to_pw.get(yid)
        entry = by_pw.get(pw) if pw else None
        scs = extract_setcodes((entry.get("data") or {}).get("setcode", 0)) if entry else []
        out_cards.append({
            "id": row["id"],
            "name": row["name"],
            "type": row["type"],
            "rarity": row["rarity"],
            "base_price": row["base_price"],
            "weight": row["weight"],
            "texture_path": row["texture_path"],
            "description": row["description"],
            "allowed_ranks": row["allowed_ranks"],
            "card_type": row["card_type"],
            "setcodes": format_setcodes(scs),
        })

    new_map_rows = []
    for seq_num, yid, pw, entry in new_items:
        name = pick_name(entry)
        attr_char, card_type, atk, df, lv, desc, ctype = classify_card(entry)
        rarity, base_price, allowed = assign_rarity(ctype, atk, lv, seq_num)
        scs = extract_setcodes((entry.get("data") or {}).get("setcode", 0))
        out_cards.append({
            "id": yid,
            "name": name,
            "type": attr_char,
            "rarity": rarity,
            "base_price": str(base_price),
            "weight": "100",
            "texture_path": f"Textures/cards/{yid}.jpg",
            "description": desc,
            "allowed_ranks": allowed,
            "card_type": card_type,
            "setcodes": format_setcodes(scs),
        })
        new_map_rows.append({
            "ygo_id": yid,
            "cn_name": name,
            "set_name": "百鸽YGOCDB",
            "rarity": rarity,
            "atk": str(atk),
            "def": str(df),
            "level": str(lv),
            "type": attr_char,
            "password": str(pw),
            "image_file": f"{yid}.jpg",
            "image_url": downloaded_urls.get(yid, f"https://cdn.233.momobako.com/ygoimg/sc/{pw}.webp"),
        })

    with open(CARDS_CSV, "w", encoding="utf-8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=cards_fieldnames, lineterminator="\n")
        writer.writeheader()
        writer.writerows(out_cards)
    print(f"[write] Wrote {len(out_cards)} cards to {CARDS_CSV}", flush=True)

    map_fieldnames = [
        "ygo_id", "cn_name", "set_name", "rarity", "atk", "def",
        "level", "type", "password", "image_file", "image_url",
    ]
    all_maps = list(existing_maps) + new_map_rows
    with open(MAP_CSV, "w", encoding="utf-8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=map_fieldnames, lineterminator="\n")
        writer.writeheader()
        writer.writerows(all_maps)
    print(f"[write] Wrote {len(all_maps)} rows to {MAP_CSV}", flush=True)

    # Generate Data/archetypes.json
    arch_entries = []
    for aid, aname, scs in ARCHETYPE_DEFS:
        cids = sorted({pw_to_id[pw] for pw in archetype_pws[aid] if pw in pw_to_id}, key=parse_seq)
        arch_entries.append({
            "id": aid,
            "name": aname,
            "setcodes": [int(x) for x in scs],
            "card_ids": cids,
            "name_keywords": [],
            "desc_keywords": [],
            "exclude_keywords": [],
        })
        print(f"[archetype] {aid:16s} {aname:8s}: {len(cids)} cards", flush=True)

    payload = {
        "_note": "22 精选热门套系（16 个现代 MD 热门 + 6 个经典高人气）。由 tools/expand_md_archetypes.py 离线基于官方 16 位 setcode 与核验 card_ids 生成。",
        "archetypes": arch_entries,
    }
    with open(ARCHETYPES_JSON, "w", encoding="utf-8", newline="\n") as f:
        json.dump(payload, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print(f"[write] Wrote {len(arch_entries)} archetypes to {ARCHETYPES_JSON}", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
