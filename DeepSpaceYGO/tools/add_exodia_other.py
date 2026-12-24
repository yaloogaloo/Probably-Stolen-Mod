#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Offline: add 被封印的艾克佐迪亚 (33396948) as ygo_1794 and the catch-all 其它 archetype."""
from __future__ import annotations

import csv
import io
import json
import sys
import time
from pathlib import Path

import requests
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))

from expand_md_archetypes import (  # noqa: E402
    ATTR_MAP,
    HEADERS,
    classify_card,
    extract_setcodes,
    format_setcodes,
    pick_name,
)
from map_real_rarities import rarity_to_rank  # noqa: E402
from remap_ranks_v8 import remap_rank  # noqa: E402

PASSWORD = 33396948
CARD_ID = "ygo_1794"
SEQ = 1794
CARDS_CSV = ROOT / "Data" / "cards.csv"
MAP_CSV = ROOT / "card_download_map_zh.csv"
ARCH_JSON = ROOT / "Data" / "archetypes.json"
TEX_PATH = ROOT / "Textures" / "cards" / f"{CARD_ID}.jpg"
CACHE_DIR = ROOT / "tools" / ".ygo_cache"
YGOCDB_CARD = f"https://ygocdb.com/api/v0/card/{PASSWORD}"
YGOPRODECK = f"https://db.ygoprodeck.com/api/v7/cardinfo.php?id={PASSWORD}"
GRADES = ["平卡", "银字", "面闪", "金闪", "浮雕", "银碎", "红碎", "金碎"]
BASE_PRICE = [8, 35, 80, 220, 900, 3500, 18000, 28000]
TARGET_SIZE = (680, 986)
IMAGE_URLS = [
    f"https://cdn.233.momobako.com/ygoimg/sc/{PASSWORD}.webp",
    f"https://cdn.233.momobako.com/ygoimg/sc/{PASSWORD}.jpg",
    f"https://cdn.233.momobako.com/ygopro/pics/{PASSWORD}.jpg",
    f"https://images.ygoprodeck.com/images/cards/{PASSWORD}.jpg",
]


def fetch_json(url: str) -> dict:
    last = None
    for attempt in range(4):
        try:
            resp = requests.get(url, headers=HEADERS, timeout=30)
            resp.raise_for_status()
            return resp.json()
        except Exception as exc:
            last = exc
            time.sleep(0.5 * (attempt + 1))
    raise RuntimeError(f"fetch failed {url}: {last}")


def load_ygocdb_entry() -> dict:
    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    live_path = CACHE_DIR / f"card_{PASSWORD}.json"
    try:
        entry = fetch_json(YGOCDB_CARD)
        live_path.write_text(json.dumps(entry, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"[ygocdb] live {YGOCDB_CARD}")
    except Exception as exc:
        print(f"[ygocdb] live fetch failed ({exc}), falling back to cards.json cache")
        raw = json.loads((CACHE_DIR / "cards.json").read_text(encoding="utf-8"))
        entry = None
        for item in raw.values():
            if int(item.get("id") or 0) == PASSWORD:
                entry = item
                break
        if entry is None:
            raise SystemExit(f"password {PASSWORD} missing from YGOCDB cache")
    if int(entry.get("id") or 0) != PASSWORD:
        raise SystemExit(f"YGOCDB id mismatch: {entry.get('id')}")
    text = entry.get("text") or {}
    for key in ("sc_name", "md_name", "cn_name", "nwbbs_n", "en_name", "name"):
        if not (entry.get(key) or "").strip() and (text.get(key) or "").strip():
            entry[key] = text[key]
    if not (entry.get("cn_name") or "").strip() and (text.get("name") or "").strip():
        entry["cn_name"] = text["name"]
    return entry


def download_art() -> str:
    TEX_PATH.parent.mkdir(parents=True, exist_ok=True)
    last_err = ""
    for url in IMAGE_URLS:
        for attempt in range(3):
            try:
                resp = requests.get(url, headers=HEADERS, timeout=25)
                if resp.status_code == 200 and len(resp.content) > 1024:
                    with Image.open(io.BytesIO(resp.content)) as im:
                        rgb = im.convert("RGB")
                        if rgb.size != TARGET_SIZE:
                            rgb = rgb.resize(TARGET_SIZE, Image.Resampling.LANCZOS)
                        tmp = TEX_PATH.with_suffix(".tmp.jpg")
                        rgb.save(tmp, format="JPEG", quality=90)
                    with Image.open(tmp) as check:
                        check.load()
                        if check.size != TARGET_SIZE or check.mode != "RGB":
                            tmp.unlink(missing_ok=True)
                            raise RuntimeError(f"bad normalized image {check.size} {check.mode}")
                    tmp.replace(TEX_PATH)
                    size = TEX_PATH.stat().st_size
                    if size <= 4096:
                        raise RuntimeError(f"image too small: {size}")
                    print(f"[art] {TEX_PATH.name} {TARGET_SIZE} {size}B from {url}")
                    return url
                last_err = f"HTTP {resp.status_code} ({len(resp.content)}B) @ {url}"
            except Exception as exc:
                last_err = f"{exc} @ {url}"
            time.sleep(0.4 * (attempt + 1))
    raise SystemExit(f"image download failed: {last_err}")


def real_ranks() -> tuple[set[int], list[str], str]:
    labels: list[str] = []
    card_type_api = ""
    try:
        payload = fetch_json(YGOPRODECK)
        data = (payload.get("data") or [None])[0] or {}
        card_type_api = str(data.get("type") or "")
        for card_set in data.get("card_sets") or []:
            label = (card_set.get("set_rarity") or "").strip()
            if label:
                labels.append(label)
        cache_path = CACHE_DIR / "ygoprodeck_set_rarities.json"
        cached = json.loads(cache_path.read_text(encoding="utf-8")) if cache_path.exists() else {}
        cached[str(PASSWORD)] = labels
        cache_path.write_text(json.dumps(cached, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"[rarity] YGOPRODeck type={card_type_api!r} labels={sorted(set(labels))}")
    except Exception as exc:
        print(f"[rarity] YGOPRODeck fetch failed: {exc}")
    ranks: set[int] = set()
    for label in labels:
        old = rarity_to_rank(label)
        if old is None:
            continue
        ranks.add(remap_rank(old))
        if old == 7:
            ranks.add(6)
    if any("quarter century" in (lb or "").lower() or "qcsr" in (lb or "").lower() for lb in labels):
        ranks.add(7)
        ranks.add(6)
    return ranks, labels, card_type_api


def append_csv_row(path: Path, fieldnames: list[str], row: dict) -> None:
    with path.open("r", encoding="utf-8", newline="") as f:
        existing = list(csv.DictReader(f))
        header = list(existing[0].keys()) if existing else fieldnames
    if any(r.get(fieldnames[0]) == row[fieldnames[0]] for r in existing):
        print(f"[csv] {path.name} already has {row[fieldnames[0]]}, rewriting last matching row")
        existing = [r for r in existing if r.get(fieldnames[0]) != row[fieldnames[0]]]
    existing.append(row)
    with path.open("w", encoding="utf-8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=header, lineterminator="\n")
        writer.writeheader()
        writer.writerows(existing)
    print(f"[csv] {path.name} rows={len(existing)}")


def leftover_ids(card_ids: list[str], archetypes: list[dict]) -> list[str]:
    featured: set[str] = set()
    for arch in archetypes:
        if arch.get("is_catch_all"):
            continue
        for cid in arch.get("card_ids") or []:
            featured.add(cid)
    leftover = [cid for cid in card_ids if cid not in featured]
    leftover.sort(key=lambda x: int(x.split("_", 1)[1]))
    return leftover


def main() -> int:
    entry = load_ygocdb_entry()
    name = pick_name(entry)
    if name != "被封印的艾克佐迪亚":
        raise SystemExit(f"unexpected name {name!r}")
    attr_char, card_type, atk, df, lv, desc, ctype = classify_card(entry)
    scs = extract_setcodes((entry.get("data") or {}).get("setcode", 0))
    print(
        f"[meta] name={name} attr={attr_char} card_type={card_type} "
        f"atk={atk} def={df} lv={lv} type_bits={ctype} setcodes={format_setcodes(scs)}"
    )
    print(f"[meta] ygocdb types={(entry.get('text') or {}).get('types')}")

    image_url = download_art()
    ranks, labels, api_type = real_ranks()
    if api_type:
        if "Normal" in api_type and card_type != "通常":
            print(f"[meta] YGOPRODeck says {api_type}; keeping YGOCDB card_type={card_type}")
        elif "Effect" in api_type and card_type != "效果":
            print(f"[meta] YGOPRODeck says {api_type}; keeping YGOCDB card_type={card_type}")

    if not ranks:
        # Same heuristic as tools/expand_md_archetypes.py for newly appended cards.
        if ctype & 0x10:
            ranks = {0, 1}
        else:
            ranks = {0, 1, 2, 3}
        print(f"[rarity] fallback heuristic ranks={sorted(ranks)}")
    hi = max(ranks)
    rarity = GRADES[hi]
    price = BASE_PRICE[hi] + (SEQ % 7)
    allowed = "|".join(str(x) for x in sorted(ranks))
    print(f"[rarity] rarity={rarity} allowed={allowed} price={price}")

    with CARDS_CSV.open(encoding="utf-8", newline="") as f:
        cards = list(csv.DictReader(f))
    if any(r["id"] == CARD_ID for r in cards):
        print(f"[cards] {CARD_ID} already present")
    elif len(cards) != 1793:
        raise SystemExit(f"expected 1793 cards before append, got {len(cards)}")

    append_csv_row(
        CARDS_CSV,
        ["id", "name", "type", "rarity", "base_price", "weight", "texture_path",
         "description", "allowed_ranks", "card_type", "setcodes"],
        {
            "id": CARD_ID,
            "name": name,
            "type": attr_char,
            "rarity": rarity,
            "base_price": str(price),
            "weight": "100",
            "texture_path": f"Textures/cards/{CARD_ID}.jpg",
            "description": desc,
            "allowed_ranks": allowed,
            "card_type": card_type,
            "setcodes": format_setcodes(scs),
        },
    )
    append_csv_row(
        MAP_CSV,
        ["ygo_id", "cn_name", "set_name", "rarity", "atk", "def", "level", "type",
         "password", "image_file", "image_url"],
        {
            "ygo_id": CARD_ID,
            "cn_name": name,
            "set_name": "百鸽YGOCDB",
            "rarity": rarity,
            "atk": str(atk),
            "def": str(df),
            "level": str(lv),
            "type": attr_char,
            "password": str(PASSWORD),
            "image_file": f"{CARD_ID}.jpg",
            "image_url": image_url,
        },
    )

    with CARDS_CSV.open(encoding="utf-8", newline="") as f:
        card_ids = [r["id"] for r in csv.DictReader(f)]
    if len(card_ids) != 1794 or card_ids[-1] != CARD_ID:
        raise SystemExit(f"cards.csv count/id mismatch: {len(card_ids)} last={card_ids[-1]}")

    payload = json.loads(ARCH_JSON.read_text(encoding="utf-8"))
    arches = [a for a in payload["archetypes"] if a.get("id") != "other"]
    if len(arches) != 22 or arches[-1].get("id") != "red_eyes":
        raise SystemExit("expected 22 featured archetypes ending with red_eyes")
    leftover = leftover_ids(card_ids, arches)
    print(f"[other] leftover={len(leftover)} featured_union={len(card_ids) - len(leftover)}")
    if CARD_ID not in leftover:
        raise SystemExit("ygo_1794 unexpectedly belongs to a featured archetype")
    if len(leftover) != 1323:
        raise SystemExit(f"expected 1323 leftover cards, got {len(leftover)}")

    arches.append(
        {
            "id": "other",
            "name": "其它",
            "setcodes": [],
            "card_ids": leftover,
            "name_keywords": [],
            "desc_keywords": [],
            "exclude_keywords": [],
            "icon_card_id": CARD_ID,
            "is_catch_all": True,
        }
    )
    payload["_note"] = (
        "22 精选热门套系 + 第 23 个「其它」兜底套系。"
        "前 22 项由 tools/expand_md_archetypes.py 基于官方 setcode 与核验 card_ids 生成；"
        "「其它」收录未归属前 22 套系的卡牌，代表卡为被封印的艾克佐迪亚。"
    )
    payload["archetypes"] = arches
    ARCH_JSON.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"[write] archetypes={len(arches)} other={len(leftover)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
