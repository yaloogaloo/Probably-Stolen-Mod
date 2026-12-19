#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Remap DeepSpaceYGO rarities: merge 平爆→平卡, shift 2..7→1..6, add Rank7 金碎 + GR finishes."""

from __future__ import annotations

import csv
import importlib.util
import sys
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))

OLD = ["平卡", "平爆", "银字", "面闪", "金闪", "浮雕", "银碎", "红碎"]
NEW = ["平卡", "银字", "面闪", "金闪", "浮雕", "银碎", "红碎", "金碎"]
BASE_PRICE = {
    "平卡": 8,
    "银字": 35,
    "面闪": 80,
    "金闪": 220,
    "浮雕": 900,
    "银碎": 3500,
    "红碎": 18000,
    "金碎": 28000,
}

# Passwords for Rank-7 25th QCSER showcase pool (highest rarity = 金碎)
QCSER_PASSWORDS = {
    89631139,  # 青眼白龙
    46986414,  # 黑魔导
    74677422,  # 真红眼黑龙
    23995346,  # 青眼究极龙
    38517737,  # 青眼亚白龙
    55410871,  # 青眼混沌极限龙
    44508094,  # 星尘龙
    73580471,  # 黑蔷薇龙
    70902743,  # 暗红恶魔龙
    93717133,  # 银河眼光子龙
    84013237,  # 希望皇霍普
    37442336,  # 宇宙类星龙
    72989439,  # 混沌士兵开辟
    14558127,  # 灰流丽
    23434538,  # 增殖的G
    10045474,  # 无限泡影
    14532163,  # 闪电风暴
    86066372,  # 访问码语者
    84815190,  # 鲜花女男爵
}

# GR golden rare showcase (finish on Rank 7)
GR_SPECS = [
    (89631139, "青眼白龙", 4.2, 0.12),
    (46986414, "黑魔导", 4.0, 0.13),
    (74677422, "真红眼黑龙", 4.0, 0.13),
    (83764718, "死者苏生", 3.8, 0.14),
    (41420027, "神之宣告", 3.8, 0.14),
    (44095762, "激流葬", 3.6, 0.15),
    (94192482, "强制脱出装置", 3.6, 0.15),
    (23434538, "增殖的G", 3.8, 0.14),
]


def remap_rank(r: int) -> int:
    if r <= 0:
        return 0
    if r == 1:
        return 0  # 平爆 → 平卡
    return r - 1  # 2..7 → 1..6


def remap_allowed(text: str) -> str:
    ranks = set()
    for p in (text or "").replace(",", "|").split("|"):
        p = p.strip()
        if p.isdigit():
            ranks.add(remap_rank(int(p)))
    return "|".join(str(x) for x in sorted(ranks)) if ranks else "0"


def remap_label(label: str) -> str:
    if label == "平爆":
        return "平卡"
    if label in NEW:
        return label
    if label in OLD:
        # old index → new label after merge/shift
        oi = OLD.index(label)
        ni = remap_rank(oi)
        return NEW[ni]
    return "平卡"


def load_dl():
    spec = importlib.util.spec_from_file_location("dl", ROOT / "tools" / "download_ygo_cards.py")
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def ensure_card(dl, session, catalog, map_rows, card_rows, password: int, name_zh: str, grade: str, allowed: str):
    pw_to = {int(r["password"]): r for r in map_rows if r.get("password")}
    if password in pw_to:
        return pw_to[password]["ygo_id"], False
    card = None
    for v in catalog.values():
        if isinstance(v, dict) and int(v.get("id") or 0) == password:
            card = v
            break
    if card is None:
        print(f"[miss-catalog] {password} {name_zh}")
        return None, False
    max_seq = 0
    for r in card_rows:
        if r["id"].startswith("ygo_"):
            try:
                max_seq = max(max_seq, int(r["id"][4:]))
            except ValueError:
                pass
    max_seq += 1
    local_id = f"ygo_{max_seq:04d}" if max_seq >= 1000 else f"ygo_{max_seq:03d}"
    dest = ROOT / "Textures" / "cards" / local_id
    got = dl.download_image(session, password, "zh-CN", dest, 0.12)
    if got is None:
        print(f"[dl-fail] {password}")
        return None, False
    filename, url = got
    data = card.get("data") or {}
    atk = int(data.get("atk") or 0)
    defense = int(data.get("def") or 0)
    level = dl.level_of(data)
    t = int(data.get("type") or 0)
    if t & 0x2:
        typ = "魔"
    elif t & 0x4:
        typ = "罠"
    else:
        typ = {0x1: "地", 0x2: "水", 0x4: "炎", 0x8: "风", 0x10: "光", 0x20: "暗", 0x40: "神"}.get(
            int(data.get("attribute") or 0), "无"
        )
    cn = dl.pick_name(card, "zh-CN") or name_zh
    map_rows.append(
        {
            "ygo_id": local_id,
            "cn_name": cn,
            "set_name": "百鸽YGOCDB",
            "rarity": grade,
            "atk": atk,
            "def": defense,
            "level": level,
            "type": typ,
            "password": password,
            "image_file": filename,
            "image_url": url,
        }
    )
    card_rows.append(
        {
            "id": local_id,
            "name": cn,
            "type": typ,
            "rarity": grade,
            "base_price": str(BASE_PRICE[grade] + (max_seq % 7)),
            "weight": "100",
            "texture_path": f"Textures/cards/{filename}",
            "description": f"ATK{atk}/DEF{defense}/Lv{level}",
            "allowed_ranks": allowed,
        }
    )
    print(f"[new] {local_id} {cn}")
    return local_id, True


def main() -> int:
    import requests

    cards_path = ROOT / "Data" / "cards.csv"
    map_path = ROOT / "card_download_map_zh.csv"
    special_path = ROOT / "Data" / "special_finish_cards.csv"

    with cards_path.open(encoding="utf-8", newline="") as f:
        card_rows = list(csv.DictReader(f))
    with map_path.open(encoding="utf-8", newline="") as f:
        map_rows = list(csv.DictReader(f))

    pw_by_id = {r["ygo_id"]: int(r["password"]) for r in map_rows if r.get("password")}

    # 1) Remap allowed_ranks + rarity labels
    for row in card_rows:
        row["allowed_ranks"] = remap_allowed(row.get("allowed_ranks") or "")
        row["rarity"] = remap_label(row.get("rarity") or "平卡")
        # ensure canonical rarity is in allowed
        ri = NEW.index(row["rarity"])
        ranks = set(int(x) for x in row["allowed_ranks"].split("|") if x.isdigit())
        ranks.add(ri)
        row["allowed_ranks"] = "|".join(str(x) for x in sorted(ranks))
        row["base_price"] = str(BASE_PRICE[row["rarity"]] + (int(row["id"].split("_")[-1]) % 7))

    # 2) Promote QCSER showcase cards to 金碎 (rank 7)
    for row in card_rows:
        pw = pw_by_id.get(row["id"])
        if pw in QCSER_PASSWORDS:
            ranks = set(int(x) for x in row["allowed_ranks"].split("|") if x.isdigit())
            ranks.add(7)
            ranks.add(6)  # also keep 20th pool eligibility
            row["allowed_ranks"] = "|".join(str(x) for x in sorted(ranks))
            row["rarity"] = "金碎"
            row["base_price"] = str(BASE_PRICE["金碎"] + (int(row["id"].split("_")[-1]) % 7))

    # Also promote a slice of former top 红碎 (now rarity 红碎) that aren't already 金碎
    # to flesh out rank-7 pool: pick high-score names already in pool with 6 in allowed
    extra = 0
    for row in card_rows:
        if row["rarity"] != "红碎":
            continue
        ranks = set(int(x) for x in row["allowed_ranks"].split("|") if x.isdigit())
        if 6 not in ranks:
            continue
        # promote ~40 additional chase cards by id sequence heuristic
        seq = int(row["id"].split("_")[-1])
        if seq <= 80 or seq in (360, 209, 1312, 859, 186, 449):
            ranks.add(7)
            row["allowed_ranks"] = "|".join(str(x) for x in sorted(ranks))
            row["rarity"] = "金碎"
            row["base_price"] = str(BASE_PRICE["金碎"] + (seq % 7))
            extra += 1
    print(f"[qcser] promoted extra={extra}")

    # 3) Ensure GR staple cards exist
    dl = load_dl()
    session = requests.Session()
    session.headers.update(dl.UA)
    catalog = dl.fetch_catalog(session, False)
    id_by_pw = {int(r["password"]): r["ygo_id"] for r in map_rows if r.get("password")}

    for pw, name, _, _ in GR_SPECS:
        if pw not in id_by_pw:
            cid, _ = ensure_card(dl, session, catalog, map_rows, card_rows, pw, name, "金碎", "0|1|2|3|6|7")
            if cid:
                id_by_pw[pw] = cid
        # refresh map
        id_by_pw = {int(r["password"]): r["ygo_id"] for r in map_rows if r.get("password")}
        cid = id_by_pw.get(pw)
        if not cid:
            continue
        for row in card_rows:
            if row["id"] != cid:
                continue
            ranks = set(int(x) for x in remap_allowed(row.get("allowed_ranks") or "7").split("|") if x.isdigit())
            ranks.update({6, 7})
            row["allowed_ranks"] = "|".join(str(x) for x in sorted(ranks))
            if NEW.index(row["rarity"]) < 7:
                row["rarity"] = "金碎"
                row["base_price"] = str(BASE_PRICE["金碎"] + (int(cid.split("_")[-1]) % 7))
            break

    # 4) Rebuild special_finish_cards.csv
    # Remap old CR/HR base ranks; add GR
    old_special = []
    if special_path.exists():
        with special_path.open(encoding="utf-8", newline="") as f:
            old_special = list(csv.DictReader(f))

    finish_rows = []
    seen = set()
    for row in old_special:
        fin = row["finish_type"].upper()
        br = int(row["base_rank"])
        # old: CR@5→4, HR@6or7→5
        if fin == "CR":
            nbr = 4
        elif fin == "HR":
            nbr = 5
        else:
            continue
        key = (row["card_id"], fin)
        if key in seen:
            continue
        seen.add(key)
        finish_rows.append(
            {
                "card_id": row["card_id"],
                "name_zh": row["name_zh"],
                "finish_type": fin,
                "base_rank": str(nbr),
                "price_mult": row["price_mult"],
                "drop_weight_mult": row["drop_weight_mult"],
                "password": row.get("password", ""),
            }
        )

    id_by_pw = {int(r["password"]): r["ygo_id"] for r in map_rows if r.get("password")}
    name_by_id = {r["id"]: r["name"] for r in card_rows}
    for pw, name, price_mult, drop_mult in GR_SPECS:
        cid = id_by_pw.get(pw)
        if not cid:
            continue
        key = (cid, "GR")
        if key in seen:
            continue
        seen.add(key)
        finish_rows.append(
            {
                "card_id": cid,
                "name_zh": name_by_id.get(cid, name),
                "finish_type": "GR",
                "base_rank": "7",
                "price_mult": str(price_mult),
                "drop_weight_mult": str(drop_mult),
                "password": str(pw),
            }
        )

    # sync map rarity labels
    card_by_id = {r["id"]: r for r in card_rows}
    for m in map_rows:
        c = card_by_id.get(m["ygo_id"])
        if c:
            m["rarity"] = c["rarity"]

    with cards_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(card_rows[0].keys()))
        w.writeheader()
        w.writerows(card_rows)
    with map_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(map_rows[0].keys()))
        w.writeheader()
        w.writerows(map_rows)
    with special_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(
            f,
            fieldnames=["card_id", "name_zh", "finish_type", "base_rank", "price_mult", "drop_weight_mult", "password"],
        )
        w.writeheader()
        w.writerows(finish_rows)

    dist = Counter(r["rarity"] for r in card_rows)
    pools = Counter()
    for r in card_rows:
        for x in r["allowed_ranks"].split("|"):
            if x.isdigit():
                pools[int(x)] += 1
    print("[write]", cards_path, "n=", len(card_rows))
    print("[highest]", dict(dist))
    print("[draw_pools]", {NEW[i]: pools[i] for i in range(8)})
    print("[special]", Counter(r["finish_type"] for r in finish_rows), "n=", len(finish_rows))
    # ensure every pool non-empty
    missing = [NEW[i] for i in range(8) if pools[i] == 0]
    if missing:
        print("[error] empty pools", missing)
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
