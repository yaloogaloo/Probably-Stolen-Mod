#!/usr/bin/env python3
import csv
import importlib.util
from collections import Counter
from pathlib import Path

import requests

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("dl", ROOT / "tools" / "download_ygo_cards.py")
dl = importlib.util.module_from_spec(spec)
spec.loader.exec_module(dl)

session = requests.Session()
session.headers.update(dl.UA)
catalog = dl.fetch_catalog(session, False)
map_rows = list(csv.DictReader((ROOT / "card_download_map_zh.csv").open(encoding="utf-8")))
card_rows = list(csv.DictReader((ROOT / "Data" / "cards.csv").open(encoding="utf-8")))
special = list(csv.DictReader((ROOT / "Data" / "special_finish_cards.csv").open(encoding="utf-8")))
special = [r for r in special if r.get("password") not in ("44095762", "94192482")]

BASE = {"平卡": 8, "银字": 35, "面闪": 80, "金闪": 220, "浮雕": 900, "银碎": 3500, "红碎": 18000, "金碎": 28000}
ATTR = {0x1: "地", 0x2: "水", 0x4: "炎", 0x8: "风", 0x10: "光", 0x20: "暗", 0x40: "神"}
pw_to = {int(r["password"]): r["ygo_id"] for r in map_rows if r.get("password")}
need = [(53582587, "激流葬", 3.6, 0.15), (94192409, "强制脱出装置", 3.6, 0.15)]

for pw, name, pm, dm in need:
    if pw not in pw_to:
        card = None
        for v in catalog.values():
            if isinstance(v, dict) and int(v.get("id") or 0) == pw:
                card = v
                break
        max_seq = max(int(r["id"][4:]) for r in card_rows if r["id"].startswith("ygo_"))
        max_seq += 1
        local = f"ygo_{max_seq:04d}"
        got = dl.download_image(session, pw, "zh-CN", ROOT / "Textures" / "cards" / local, 0.12)
        if not got:
            print("fail", pw)
            continue
        fn, url = got
        data = card.get("data") or {}
        t = int(data.get("type") or 0)
        typ = "魔" if t & 2 else "罠" if t & 4 else ATTR.get(int(data.get("attribute") or 0), "无")
        cn = dl.pick_name(card, "zh-CN") or name
        atk = int(data.get("atk") or 0)
        defense = int(data.get("def") or 0)
        lv = dl.level_of(data)
        map_rows.append(
            {
                "ygo_id": local,
                "cn_name": cn,
                "set_name": "百鸽YGOCDB",
                "rarity": "金碎",
                "atk": atk,
                "def": defense,
                "level": lv,
                "type": typ,
                "password": pw,
                "image_file": fn,
                "image_url": url,
            }
        )
        card_rows.append(
            {
                "id": local,
                "name": cn,
                "type": typ,
                "rarity": "金碎",
                "base_price": str(BASE["金碎"] + (max_seq % 7)),
                "weight": "100",
                "texture_path": f"Textures/cards/{fn}",
                "description": f"ATK{atk}/DEF{defense}/Lv{lv}",
                "allowed_ranks": "0|1|2|3|6|7",
            }
        )
        pw_to[pw] = local
        print("new", local, cn)
    cid = pw_to[pw]
    for r in card_rows:
        if r["id"] == cid:
            ranks = set(int(x) for x in r["allowed_ranks"].split("|") if x.isdigit())
            ranks.update({6, 7})
            r["allowed_ranks"] = "|".join(str(x) for x in sorted(ranks))
            r["rarity"] = "金碎"
            r["base_price"] = str(BASE["金碎"] + (int(cid.split("_")[-1]) % 7))
            break
    if not any(s["card_id"] == cid and s["finish_type"] == "GR" for s in special):
        special.append(
            {
                "card_id": cid,
                "name_zh": name,
                "finish_type": "GR",
                "base_rank": "7",
                "price_mult": str(pm),
                "drop_weight_mult": str(dm),
                "password": str(pw),
            }
        )

with (ROOT / "Data" / "cards.csv").open("w", encoding="utf-8", newline="") as f:
    w = csv.DictWriter(f, fieldnames=list(card_rows[0].keys()))
    w.writeheader()
    w.writerows(card_rows)
with (ROOT / "card_download_map_zh.csv").open("w", encoding="utf-8", newline="") as f:
    w = csv.DictWriter(f, fieldnames=list(map_rows[0].keys()))
    w.writeheader()
    w.writerows(map_rows)
with (ROOT / "Data" / "special_finish_cards.csv").open("w", encoding="utf-8", newline="") as f:
    w = csv.DictWriter(
        f,
        fieldnames=["card_id", "name_zh", "finish_type", "base_rank", "price_mult", "drop_weight_mult", "password"],
    )
    w.writeheader()
    w.writerows(special)
print("cards", len(card_rows), Counter(r["rarity"] for r in card_rows))
print("GR", [s for s in special if s["finish_type"] == "GR"])
