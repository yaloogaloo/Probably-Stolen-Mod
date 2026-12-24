#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Phase 2: move confirmed album leaks, download missing cards, recompute 其它.

Does not rewrite ygo_001..ygo_1794 rows. New IDs start at ygo_1795.
"""
from __future__ import annotations

import csv
import hashlib
import io
import json
import os
import sys
import time
from pathlib import Path

import requests
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))

from expand_md_archetypes import (  # noqa: E402
    HEADERS,
    classify_card,
    extract_setcodes,
    format_setcodes,
    load_ygocdb,
    pick_name,
)
from sync_ocg_rarities import (  # noqa: E402
    ACE_NAMES,
    GRADES,
    fetch_yugipedia_pages,
    format_ranks,
    is_junk_high,
    pick_page,
    price_for_rank,
    ranks_from_jp_sets,
    resolve_passwords,
    search_yugipedia,
)

CARDS_CSV = ROOT / "Data" / "cards.csv"
MAP_CSV = ROOT / "card_download_map_zh.csv"
ARCH_JSON = ROOT / "Data" / "archetypes.json"
TEX_DIR = ROOT / "Textures" / "cards"
CACHE_DIR = ROOT / "tools" / ".ygo_cache"
LOG_DIR = ROOT / "logs" / "archetype-leak-fix-02"
BACKUP_DIR = LOG_DIR / "backup"
TARGET_SIZE = (680, 986)
OLD_COUNT = 1794

MOVE = {
    "blue_eyes": ["ygo_368", "ygo_110"],
    "cyber_dragon": ["ygo_846", "ygo_175", "ygo_975"],
    "branded": ["ygo_1015"],
    "dark_magician": ["ygo_158", "ygo_159", "ygo_076", "ygo_108", "ygo_123"],
}

# Confirmed download list. Passwords are the identity key when names differ.
DOWNLOADS = [
    ("blue_eyes", 17947697, "白之少女", "Maiden of White"),
    ("blue_eyes", 93437091, "宾果机器 冲！冲！", "Bingo Machine, Go!!!"),
    ("blue_eyes", 54332792, "真帝王海马", "Neo Kaiser Sea Horse"),
    ("blue_eyes", 80326401, "青之眼的祈祷", "Wishes for Eyes of Blue"),
    ("blue_eyes", 66961194, "龙之主宰－龙的独裁者", "Dictator of D."),
    ("cyber_dragon", 79229522, "嵌合要塞龙", "Chimeratech Fortress Dragon"),
    ("cyber_dragon", 87116928, "嵌合巨舰龙", "Chimeratech Megafleet Dragon"),
    ("cyber_dragon", 84058253, "嵌合暴走龙", "Chimeratech Rampage Dragon"),
    ("cyber_dragon", 64599569, "嵌合超载龙", "Chimeratech Overdragon"),
    ("cyber_dragon", 60600126, "紧急呼救电子", "Cyber Emergency"),
    ("cyber_dragon", 55704856, "电子负载结合", "Cyberload Fusion"),
    ("branded", 37683547, "灰烬的阿尔白斯", "Albaz the Ashen"),
    ("branded", 73819701, "白之落胤", "Fallen of the White Dragon"),
    ("branded", 45005708, "深渊兽 阿卢绯尔", "The Bystial Aluber"),
    ("dark_magician", 99789342, "黑魔术的布幕", "Dark Magic Curtain"),
    ("dark_magician", 82404868, "黑魔术的面纱", "Dark Magic Veil"),
    ("dark_magician", 2314238, "黑・魔・导", "Dark Magic Attack"),
    ("dark_magician", 76792184, "混沌－黑魔术仪式", "Black Magic Ritual"),
    ("dark_magician", 47963370, "混沌之魔导", "Magician of Chaos"),
    ("dark_magician", 1784686, "提玛欧斯之眼", "The Eye of Timaeus"),
    ("fiendsmith", 71818935, "闭月天女 南娜", "Moon of the Closed Heaven"),
]

KEEP_OTHER = {
    "ygo_385",  # 蓝眼银龙 / Indigo-Eyes Silver Dragon
    "ygo_122",
    "ygo_1077",
    "ygo_1276",
    "ygo_201",
    "ygo_407",
    "ygo_850",
    "ygo_978",
    "ygo_983",
    "ygo_1180",
    "ygo_335",
    "ygo_579",
    "ygo_1179",
}


def seq_of(card_id: str) -> int:
    return int(card_id.split("_", 1)[1])


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    h.update(path.read_bytes())
    return h.hexdigest()


def first10_fingerprint(rows: list[dict]) -> str:
    h = hashlib.sha256()
    keys = [
        "id", "name", "type", "rarity", "base_price", "weight",
        "texture_path", "description", "allowed_ranks", "card_type",
    ]
    for row in rows:
        if seq_of(row["id"]) > OLD_COUNT:
            continue
        h.update(("|".join(row[k] for k in keys) + "\n").encode("utf-8"))
    return h.hexdigest()


def backup_sources() -> None:
    BACKUP_DIR.mkdir(parents=True, exist_ok=True)
    for src in (CARDS_CSV, MAP_CSV, ARCH_JSON):
        dst = BACKUP_DIR / src.name
        if not dst.exists():
            dst.write_bytes(src.read_bytes())


def is_valid_image(path: Path) -> bool:
    if not path.exists() or path.stat().st_size <= 4096:
        return False
    try:
        with Image.open(path) as im:
            im.verify()
        with Image.open(path) as im:
            im.load()
            if im.size != TARGET_SIZE or im.mode != "RGB":
                return False
        return True
    except Exception:
        return False


def download_art(ygo_id: str, pw: int) -> str:
    TEX_DIR.mkdir(parents=True, exist_ok=True)
    out_path = TEX_DIR / f"{ygo_id}.jpg"
    if is_valid_image(out_path):
        return f"https://cdn.233.momobako.com/ygoimg/sc/{pw}.webp"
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
                resp = requests.get(url, headers=HEADERS, timeout=25)
                if resp.status_code == 200 and len(resp.content) > 1024:
                    with Image.open(io.BytesIO(resp.content)) as im:
                        rgb = im.convert("RGB")
                        if rgb.size != TARGET_SIZE:
                            rgb = rgb.resize(TARGET_SIZE, Image.Resampling.LANCZOS)
                        tmp = out_path.with_suffix(".tmp.jpg")
                        rgb.save(tmp, format="JPEG", quality=90)
                    if is_valid_image(tmp):
                        os.replace(tmp, out_path)
                        print(f"[art] {ygo_id} {out_path.stat().st_size}B from {url}", flush=True)
                        return url
                    tmp.unlink(missing_ok=True)
                    last_err = f"invalid normalized image @ {url}"
                else:
                    last_err = f"HTTP {resp.status_code} ({len(resp.content)}B) @ {url}"
            except Exception as exc:
                last_err = f"{exc} @ {url}"
            time.sleep(0.4 * (attempt + 1))
    raise SystemExit(f"image download failed {ygo_id} pw={pw}: {last_err}")


def ocg_ranks_for_new(card_id: str, name: str, pw: int, en_name: str, ctype: int) -> tuple[set[int], list[str], str]:
    pw_cache_path = CACHE_DIR / "yugipedia_passwords.json"
    wiki_cache_path = CACHE_DIR / "yugipedia_jp_sets.json"
    pw_cache = json.loads(pw_cache_path.read_text(encoding="utf-8")) if pw_cache_path.exists() else {}
    wiki_cache = json.loads(wiki_cache_path.read_text(encoding="utf-8")) if wiki_cache_path.exists() else {}
    pw_cache = resolve_passwords([pw], pw_cache, False)
    titles = []
    resolved = (pw_cache.get(str(pw)) or {}).get("resolved") or ""
    if resolved:
        titles.append(resolved)
    if en_name:
        titles.append(en_name)
        titles.append(en_name + " (card)")
    wiki_cache = fetch_yugipedia_pages(titles, wiki_cache, False)
    title, page = pick_page(wiki_cache, titles)
    if not page.get("jp_sets") and en_name:
        found = search_yugipedia(en_name)
        extras = [found, found + " (card)"] if found else []
        if extras:
            wiki_cache = fetch_yugipedia_pages(extras, wiki_cache, True)
            title, page = pick_page(wiki_cache, extras + titles)
    pw_cache_path.write_text(json.dumps(pw_cache, ensure_ascii=False, indent=2), encoding="utf-8")
    wiki_cache_path.write_text(json.dumps(wiki_cache, ensure_ascii=False, indent=2), encoding="utf-8")

    labels: list[str] = []
    ranks: set[int] = set()
    jp_sets = page.get("jp_sets") or []
    if jp_sets:
        ranks, labels = ranks_from_jp_sets(jp_sets)
        if 0 in ranks:
            ranks.add(0)
        if is_junk_high(name):
            ranks.discard(6)
            ranks.discard(7)
        if name in ACE_NAMES:
            authentic = set(ranks)
            if 6 in authentic:
                ranks.add(6)
            if 7 in authentic:
                ranks.add(7)
        if not ranks:
            ranks = {0}
        return ranks, labels, title
    if ctype & 0x10:
        ranks = {0, 1}
    elif ctype & (0x2 | 0x4):
        ranks = {0, 1, 2}
    else:
        ranks = {0, 1, 2, 3}
    print(f"[rarity] fallback {card_id} {name} ranks={sorted(ranks)}", flush=True)
    return ranks, labels, title


def append_csv(path: Path, fieldnames: list[str], new_rows: list[dict]) -> None:
    with path.open("r", encoding="utf-8", newline="") as f:
        existing = list(csv.DictReader(f))
        header = list(existing[0].keys()) if existing else fieldnames
    have = {r[fieldnames[0]] for r in existing}
    added = [row for row in new_rows if row[fieldnames[0]] not in have]
    if not added:
        print(f"[csv] {path.name} already has new rows", flush=True)
        return
    with path.open("a", encoding="utf-8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=header, lineterminator="\n")
        writer.writerows(added)
    print(f"[csv] appended {len(added)} rows to {path.name}", flush=True)


def featured_ids(arches: list[dict]) -> set[str]:
    featured: set[str] = set()
    for arch in arches:
        if arch.get("is_catch_all"):
            continue
        for cid in arch.get("card_ids") or []:
            featured.add(cid)
        for cid in arch.get("honorary_card_ids") or []:
            featured.add(cid)
    return featured


def main() -> int:
    LOG_DIR.mkdir(parents=True, exist_ok=True)
    backup_sources()
    by_pw = load_ygocdb()

    with CARDS_CSV.open(encoding="utf-8", newline="") as f:
        cards = list(csv.DictReader(f))
    with MAP_CSV.open(encoding="utf-8", newline="") as f:
        maps = list(csv.DictReader(f))
    before_fp = first10_fingerprint(cards)
    if len(cards) < OLD_COUNT:
        raise SystemExit(f"expected at least {OLD_COUNT} cards, got {len(cards)}")
    if cards[OLD_COUNT - 1]["id"] != "ygo_1794":
        raise SystemExit("ygo_1794 is not the last original card")

    pw_to_id = {}
    id_to_pw = {}
    for row in maps:
        yid = row["ygo_id"].strip()
        pw = int(row["password"])
        id_to_pw[yid] = pw
        pw_to_id.setdefault(pw, yid)

    max_seq = max(seq_of(r["id"]) for r in cards)
    new_card_rows = []
    new_map_rows = []
    assigned = []
    series_new_ids: dict[str, list[str]] = {k: [] for k in MOVE}
    series_new_ids["fiendsmith"] = []

    for series, pw, expect_cn, expect_en in DOWNLOADS:
        entry = by_pw.get(pw)
        if entry is None:
            raise SystemExit(f"password {pw} missing from YGOCDB cache ({expect_cn})")
        en = (entry.get("en_name") or "").strip()
        if en != expect_en:
            raise SystemExit(f"password {pw} en_name {en!r} != {expect_en!r}")
        name = pick_name(entry)
        if pw in pw_to_id:
            yid = pw_to_id[pw]
            print(f"[skip] {expect_cn} already in pool as {yid} ({name})", flush=True)
        else:
            max_seq += 1
            yid = f"ygo_{max_seq}"
            pw_to_id[pw] = yid
            id_to_pw[yid] = pw
            attr_char, card_type, atk, df, lv, desc, ctype = classify_card(entry)
            ranks, labels, wiki_title = ocg_ranks_for_new(yid, name, pw, en, ctype)
            high = max(ranks)
            rarity = GRADES[high]
            price = price_for_rank(yid, high)
            allowed = format_ranks(ranks)
            scs = extract_setcodes((entry.get("data") or {}).get("setcode", 0))
            image_url = download_art(yid, pw)
            new_card_rows.append({
                "id": yid,
                "name": name,
                "type": attr_char,
                "rarity": rarity,
                "base_price": str(price),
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
                "image_url": image_url,
            })
            print(
                f"[new] {yid} {name} / {en} pw={pw} rarity={rarity} ranks={allowed} "
                f"wiki={wiki_title!r} labels={sorted(set(labels))}",
                flush=True,
            )
        assigned.append({
            "series": series,
            "id": yid,
            "name": name,
            "password": pw,
            "en_name": en,
            "requested": expect_cn,
        })
        series_new_ids[series].append(yid)

    append_csv(
        CARDS_CSV,
        ["id", "name", "type", "rarity", "base_price", "weight", "texture_path",
         "description", "allowed_ranks", "card_type", "setcodes"],
        new_card_rows,
    )
    append_csv(
        MAP_CSV,
        ["ygo_id", "cn_name", "set_name", "rarity", "atk", "def", "level", "type",
         "password", "image_file", "image_url"],
        new_map_rows,
    )

    with CARDS_CSV.open(encoding="utf-8", newline="") as f:
        cards = list(csv.DictReader(f))
    after_fp = first10_fingerprint(cards)
    if after_fp != before_fp:
        raise SystemExit("first 10 columns of ygo_001..ygo_1794 changed")

    payload = json.loads(ARCH_JSON.read_text(encoding="utf-8"))
    arches = payload["archetypes"]
    by_id = {a["id"]: a for a in arches}
    before_counts = {
        aid: len(by_id[aid].get("card_ids") or []) + len(by_id[aid].get("honorary_card_ids") or [])
        for aid in ("blue_eyes", "cyber_dragon", "branded", "dark_magician", "fiendsmith", "other")
    }

    for series, ids in MOVE.items():
        current = list(by_id[series].get("card_ids") or [])
        for cid in ids:
            if cid not in current:
                current.append(cid)
        by_id[series]["card_ids"] = sorted(set(current), key=seq_of)

    for series, ids in series_new_ids.items():
        if series == "fiendsmith":
            honorary = list(by_id[series].get("honorary_card_ids") or [])
            for cid in ids:
                if cid not in honorary:
                    honorary.append(cid)
            by_id[series]["honorary_card_ids"] = sorted(set(honorary), key=seq_of)
            continue
        current = list(by_id[series].get("card_ids") or [])
        for cid in ids:
            if cid not in current:
                current.append(cid)
        by_id[series]["card_ids"] = sorted(set(current), key=seq_of)

    card_ids = [r["id"] for r in cards]
    featured = featured_ids(arches)
    leftover = [cid for cid in card_ids if cid not in featured]
    leftover.sort(key=seq_of)
    other = by_id["other"]
    other["card_ids"] = leftover
    other["is_catch_all"] = True
    other["icon_card_id"] = "ygo_1794"
    if "ygo_1794" not in leftover:
        raise SystemExit("ygo_1794 missing from other")
    for cid in KEEP_OTHER:
        if cid not in leftover:
            raise SystemExit(f"{cid} should remain in other")
    if "ygo_385" in featured:
        raise SystemExit("ygo_385 must stay out of featured series")

    payload["_note"] = (
        "22 精选热门套系 + 第 23 个「其它」兜底套系。"
        "前 22 项由 tools/expand_md_archetypes.py 基于官方 setcode 与核验 card_ids 生成；"
        "honorary_card_ids 为确认收录、但缺少官方套系字段的名誉成员，运行时与 card_ids 合并；"
        "「其它」收录未归属前 22 套系的卡牌，代表卡为被封印的艾克佐迪亚。"
    )
    ARCH_JSON.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    after_counts = {
        aid: len(by_id[aid].get("card_ids") or []) + len(by_id[aid].get("honorary_card_ids") or [])
        for aid in ("blue_eyes", "cyber_dragon", "branded", "dark_magician", "fiendsmith", "other")
    }
    featured = featured_ids(arches)
    overlap = featured & set(leftover)
    union = featured | set(leftover)
    if overlap:
        raise SystemExit(f"featured/other overlap: {sorted(overlap)[:8]}")
    if union != set(card_ids):
        missing = sorted(set(card_ids) - union)
        extra = sorted(union - set(card_ids))
        raise SystemExit(f"coverage mismatch missing={missing[:8]} extra={extra[:8]}")

    image_report = []
    for row in assigned:
        path = TEX_DIR / f"{row['id']}.jpg"
        ok = is_valid_image(path)
        image_report.append({
            **row,
            "image": str(path.relative_to(ROOT)).replace("\\", "/"),
            "bytes": path.stat().st_size if path.exists() else 0,
            "verify": ok,
        })
        if not ok:
            raise SystemExit(f"image verify failed {row['id']}")

    report = {
        "old_count": OLD_COUNT,
        "new_count": len(cards),
        "first10_sha256": after_fp,
        "before_counts": before_counts,
        "after_counts": after_counts,
        "moved": MOVE,
        "downloaded": assigned,
        "images": image_report,
        "ygo_385": {
            "decision": "stay_other",
            "reason": "Indigo-Eyes Silver Dragon, Rank 8 Xyz, not Azure-Eyes Silver Dragon",
        },
        "other_count": len(leftover),
        "featured_union": len(featured),
    }
    (LOG_DIR / "apply_report.json").write_text(
        json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )
    print(json.dumps({
        "pool": len(cards),
        "before": before_counts,
        "after": after_counts,
        "downloaded": len(assigned),
        "first10_ok": True,
    }, ensure_ascii=False), flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
