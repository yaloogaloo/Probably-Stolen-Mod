#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Ensure CR/HR showcase cards exist locally and write Data/special_finish_cards.csv."""

from __future__ import annotations

import csv
import importlib.util
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))

# password, name_zh, finish, base_rank, price_mult, drop_weight_mult
SPECS = [
    # HR — holographic rare (base Secret / Prismatic tiers)
    (37442336, "宇宙类星龙", "HR", 7, 3.5, 0.18),
    (89631139, "青眼白龙", "HR", 7, 3.8, 0.15),
    (46986414, "黑魔导", "HR", 7, 3.5, 0.16),
    (74677422, "真红眼黑龙", "HR", 7, 3.5, 0.16),
    (44508094, "星尘龙", "HR", 6, 3.2, 0.18),
    (73580471, "黑蔷薇龙", "HR", 6, 3.2, 0.18),
    (70902743, "暗红恶魔龙", "HR", 6, 3.2, 0.18),
    (93717133, "银河眼光子龙", "HR", 7, 3.4, 0.17),
    (84013237, "编号39 希望皇霍普", "HR", 7, 3.4, 0.17),
    (38517737, "青眼亚白龙", "HR", 7, 3.6, 0.16),
    (72989439, "混沌士兵 －开辟的使者－", "HR", 6, 3.3, 0.18),
    # CR — collector's rare (base Ultimate / 浮雕)
    (20315854, "精灵龙", "CR", 5, 2.5, 0.30),
    (14558127, "灰流丽", "CR", 5, 2.6, 0.28),
    (23434538, "增殖的G", "CR", 5, 2.6, 0.28),
    (10045474, "无限泡影", "CR", 5, 2.5, 0.30),
    (65681983, "抹杀之指名者", "CR", 5, 2.4, 0.32),
    (24224830, "墓穴指名者", "CR", 5, 2.4, 0.32),
    (14532163, "闪电风暴", "CR", 5, 2.5, 0.30),
    (24299458, "禁忌的一滴", "CR", 5, 2.5, 0.30),
    (21887175, "双穹之骑士 阿斯特拉姆", "CR", 5, 2.6, 0.28),
    (86066372, "访问码语者", "CR", 5, 2.7, 0.25),
    (84815190, "鲜花之女男爵", "CR", 5, 2.7, 0.25),
    (65741786, "I：P百变莱娜", "CR", 5, 2.5, 0.30),
]

GRADES = ["平卡", "平爆", "银字", "面闪", "金闪", "浮雕", "银碎", "红碎"]
BASE_PRICE = {g: v for g, v in zip(GRADES, [8, 14, 35, 80, 220, 900, 3500, 18000])}
ATTR_MAP = {0x1: "地", 0x2: "水", 0x4: "炎", 0x8: "风", 0x10: "光", 0x20: "暗", 0x40: "神"}
TYPE_SPELL, TYPE_TRAP, TYPE_MONSTER = 0x2, 0x4, 0x1


def load_dl():
    spec = importlib.util.spec_from_file_location("dl", ROOT / "tools" / "download_ygo_cards.py")
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def attr_char(data: dict, dl) -> str:
    t = int(data.get("type") or 0)
    if t & TYPE_SPELL:
        return "魔"
    if t & TYPE_TRAP:
        return "罠"
    if not (t & TYPE_MONSTER):
        return "无"
    return ATTR_MAP.get(int(data.get("attribute") or 0), "无")


def main() -> int:
    dl = load_dl()
    import requests

    session = requests.Session()
    session.headers.update(dl.UA)
    catalog = dl.fetch_catalog(session, force=False)

    map_path = ROOT / "card_download_map_zh.csv"
    cards_path = ROOT / "Data" / "cards.csv"
    with map_path.open(encoding="utf-8", newline="") as f:
        map_rows = list(csv.DictReader(f))
    with cards_path.open(encoding="utf-8", newline="") as f:
        card_rows = list(csv.DictReader(f))

    pw_to_id = {int(r["password"]): r["ygo_id"] for r in map_rows if r.get("password")}
    existing_ids = {r["id"] for r in card_rows}
    max_seq = 0
    for cid in existing_ids:
        if cid.startswith("ygo_"):
            try:
                max_seq = max(max_seq, int(cid[4:]))
            except ValueError:
                pass

    tex_dir = ROOT / "Textures" / "cards"
    newly: list[str] = []
    finish_rows: list[dict] = []

    for password, name_zh, finish, base_rank, price_mult, drop_mult in SPECS:
        card = catalog.get(str(password)) or catalog.get(password)
        if card is None:
            # catalog keys may be string ids
            for v in catalog.values():
                if isinstance(v, dict) and int(v.get("id") or 0) == password:
                    card = v
                    break
        if card is None:
            print(f"[miss-catalog] {password} {name_zh}")
            continue

        if password in pw_to_id:
            local_id = pw_to_id[password]
            print(f"[have] {local_id} {name_zh} ({password})")
        else:
            max_seq += 1
            local_id = f"ygo_{max_seq:03d}" if max_seq < 1000 else f"ygo_{max_seq:04d}"
            dest = tex_dir / local_id
            got = dl.download_image(session, password, "zh-CN", dest, 0.15)
            if got is None:
                print(f"[download-fail] {password} {name_zh}")
                continue
            filename, url = got
            data = card.get("data") or {}
            atk = int(data.get("atk") or 0)
            defense = int(data.get("def") or 0)
            level = dl.level_of(data)
            typ = attr_char(data, dl)
            cn = dl.pick_name(card, "zh-CN") or name_zh
            grade = GRADES[base_rank]
            # allow at least base_rank for draw
            allowed = "|".join(str(x) for x in sorted({0, 2, 3, 4, base_rank} | ({6, 7} if finish == "HR" else {5})))
            if finish == "HR":
                allowed = "|".join(str(x) for x in sorted({0, 2, 3, 4, 6, 7}))
            else:
                allowed = "|".join(str(x) for x in sorted({0, 2, 3, 4, 5}))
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
            pw_to_id[password] = local_id
            newly.append(f"{local_id}:{cn}:{password}")
            print(f"[new] {local_id} {cn} <- {password}")

        # Ensure allowed_ranks includes base_rank for existing cards
        for row in card_rows:
            if row["id"] != pw_to_id[password]:
                continue
            ranks = set()
            for p in (row.get("allowed_ranks") or str(base_rank)).replace(",", "|").split("|"):
                p = p.strip()
                if p.isdigit():
                    ranks.add(int(p))
            ranks.add(base_rank)
            if finish == "HR":
                ranks.update({6, 7})
            else:
                ranks.add(5)
            row["allowed_ranks"] = "|".join(str(x) for x in sorted(ranks))
            # bump canonical rarity to at least base_rank if lower
            cur = GRADES.index(row["rarity"]) if row["rarity"] in GRADES else 0
            if cur < base_rank:
                row["rarity"] = GRADES[base_rank]
                row["base_price"] = str(BASE_PRICE[GRADES[base_rank]] + (max_seq % 7))
            break

        finish_rows.append(
            {
                "card_id": pw_to_id[password],
                "name_zh": name_zh,
                "finish_type": finish,
                "base_rank": str(base_rank),
                "price_mult": str(price_mult),
                "drop_weight_mult": str(drop_mult),
                "password": str(password),
            }
        )

    out = ROOT / "Data" / "special_finish_cards.csv"
    with out.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(
            f,
            fieldnames=["card_id", "name_zh", "finish_type", "base_rank", "price_mult", "drop_weight_mult", "password"],
        )
        w.writeheader()
        w.writerows(finish_rows)

    with map_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(map_rows[0].keys()))
        w.writeheader()
        w.writerows(map_rows)

    fields = list(card_rows[0].keys())
    if "allowed_ranks" not in fields:
        fields.append("allowed_ranks")
    with cards_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=fields)
        w.writeheader()
        w.writerows(card_rows)

    print(f"[write] {out} ({len(finish_rows)})")
    print(f"[cards] {len(card_rows)} newly={newly}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
