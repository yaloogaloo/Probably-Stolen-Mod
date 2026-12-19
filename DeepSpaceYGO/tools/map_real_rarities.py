#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
将 DeepSpaceYGO 卡池稀有度改为「现实已发售罕贵度」映射。

数据源：
  1. YGOPRODeck API  https://db.ygoprodeck.com/api/v7/cardinfo.php?id=...
     读取 card_sets[].set_rarity → 内部 Rank 0..7
  2. Data/real_rarities_override.csv  （密码优先覆盖 / 补洞）

输出：
  - 更新 Data/cards.csv（rarity=最高允许档；新增 allowed_ranks 列）
  - 同步 card_download_map_zh.csv 的 rarity
  - 写出 tools/.ygo_cache/real_rarity_report.json（各档数量与未命中列表）

用法：
  python tools/map_real_rarities.py
  python tools/map_real_rarities.py --delay 0.12 --force-fetch
"""

from __future__ import annotations

import argparse
import csv
import json
import time
from collections import Counter, defaultdict
from pathlib import Path

try:
    import requests
except ImportError as ex:  # pragma: no cover
    raise SystemExit("需要 requests：pip install requests") from ex

ROOT = Path(__file__).resolve().parents[1]
CACHE_DIR = ROOT / "tools" / ".ygo_cache"
API = "https://db.ygoprodeck.com/api/v7/cardinfo.php"
UA = {"User-Agent": "DeepSpaceYGO-RealRarityMapper/0.1"}

GRADES = ["平卡", "平爆", "银字", "面闪", "金闪", "浮雕", "银碎", "红碎"]
BASE_PRICE = {
    "平卡": 8,
    "平爆": 14,
    "银字": 35,
    "面闪": 80,
    "金闪": 220,
    "浮雕": 900,
    "银碎": 3500,
    "红碎": 18000,
}

# set_rarity (lower) → max rank contribution
RARITY_RULES: list[tuple[tuple[str, ...], int]] = [
    # Rank 7 红碎 / 顶级纪念
    (
        (
            "prismatic secret rare",
            "quarter century secret rare",
            "20th secret rare",
            "starlight rare",
            "10000 secret rare",
            "platinum secret rare",
            "ghost rare",
            "extra secret rare",
            "secret rare (special edition)",
        ),
        7,
    ),
    # Rank 6 银碎
    (("secret rare",), 6),
    # Rank 5 浮雕
    (("ultimate rare", "holographic rare", "holographic parallel rare"), 5),
    # Rank 4 金闪
    (("ultra rare", "ultra parallel rare", "gold rare", "premium gold rare", "gold secret rare"), 4),
    # Rank 3 面闪
    (("super rare", "super parallel rare", "duel terminal super parallel rare"), 3),
    # Rank 2 银字
    (("rare", "normal rare", "duel terminal rare parallel rare"), 2),
    # Rank 1 平爆 / 平行类
    (
        (
            "parallel rare",
            "normal parallel rare",
            "duel terminal normal parallel rare",
            "mosaic rare",
            "shatterfoil rare",
            "starfoil rare",
            "tinsel rare",
            "platinum rare",
        ),
        1,
    ),
    # Rank 0 平卡
    (("common", "short print", "duel terminal normal rare parallel rare"), 0),
]


def rarity_to_rank(label: str) -> int | None:
    s = (label or "").strip().lower()
    if not s:
        return None
    # Prefer exact match, then longest substring — never let bare "rare" steal Parallel/Secret/Ultra.
    best: tuple[int, int] | None = None  # (key_len, rank)
    for keys, rank in RARITY_RULES:
        for key in keys:
            if s == key:
                return rank
            if key in s:
                cand = (len(key), rank)
                if best is None or cand[0] > best[0]:
                    best = cand
    if best is not None:
        return best[1]
    if "secret" in s:
        return 6
    if "ultra" in s:
        return 4
    if "super" in s:
        return 3
    if "parallel" in s or "mosaic" in s or "shatterfoil" in s or "starfoil" in s:
        return 1
    if s == "rare" or (s.endswith(" rare") and "parallel" not in s):
        return 2
    if "common" in s:
        return 0
    return None


def parse_allowed(text: str) -> set[int]:
    out: set[int] = set()
    for part in (text or "").replace(",", "|").split("|"):
        part = part.strip()
        if not part:
            continue
        if part.isdigit():
            out.add(int(part))
            continue
        if part in GRADES:
            out.add(GRADES.index(part))
    return {r for r in out if 0 <= r <= 7}


def load_override(path: Path) -> dict[int, set[int]]:
    if not path.exists():
        return {}
    out: dict[int, set[int]] = {}
    with path.open(encoding="utf-8", newline="") as f:
        for row in csv.DictReader(f):
            try:
                pw = int(row["password"])
            except (KeyError, ValueError):
                continue
            ranks = parse_allowed(row.get("allowed_ranks") or "")
            if ranks:
                out[pw] = ranks
    return out


def labels_from_card(card: dict) -> list[str]:
    labels: list[str] = []
    for entry in card.get("card_sets") or []:
        lab = str(entry.get("set_rarity") or "").strip()
        if lab:
            labels.append(lab)
    return labels


def ranks_from_labels(labels: list[str]) -> set[int]:
    ranks: set[int] = set()
    for lab in labels:
        r = rarity_to_rank(lab)
        if r is not None:
            ranks.add(r)
    return ranks


def ranks_from_card(card: dict) -> set[int]:
    return ranks_from_labels(labels_from_card(card))


def fetch_batch(session: requests.Session, passwords: list[int], delay: float) -> dict[int, list[str]]:
    """Query YGOPRODeck; return password → list of set_rarity labels."""
    found: dict[int, list[str]] = {}
    chunk = 40
    for i in range(0, len(passwords), chunk):
        batch = passwords[i : i + chunk]
        ids = ",".join(str(p) for p in batch)
        time.sleep(max(0.0, delay))
        try:
            resp = session.get(API, params={"id": ids}, timeout=60)
            if resp.status_code == 400:
                for pw in batch:
                    time.sleep(max(0.0, delay))
                    r2 = session.get(API, params={"id": str(pw)}, timeout=30)
                    if r2.status_code != 200:
                        continue
                    data = r2.json().get("data") or []
                    if data:
                        found[pw] = labels_from_card(data[0])
                continue
            resp.raise_for_status()
            for card in resp.json().get("data") or []:
                pw = int(card.get("id") or 0)
                if pw:
                    found[pw] = labels_from_card(card)
        except Exception as ex:  # noqa: BLE001
            print(f"[warn] batch {batch[0]}..: {ex}")
    return found


def ensure_all_ranks(by_password: dict[int, set[int]], map_rows: list[dict]) -> None:
    """若某档为空，从高分卡里兜底抬一档（仅填洞，避免抽卡缺档）。"""
    have = Counter()
    pw_to_row = {int(r["password"]): r for r in map_rows}
    for pw, ranks in by_password.items():
        for r in ranks:
            have[r] += 1
    missing = [g for g in range(8) if have[g] == 0]
    if not missing:
        return
    print(f"[warn] empty ranks {missing}; seeding from overrides/high cards")
    # Prefer passwords already in pool ordered by current map rarity high→low
    ranked = sorted(
        by_password.keys(),
        key=lambda p: max(by_password[p] or [0]),
        reverse=True,
    )
    for g in missing:
        for pw in ranked:
            # only seed if card exists and doesn't already claim a higher exclusive set
            by_password.setdefault(pw, set()).add(g)
            name = pw_to_row.get(pw, {}).get("cn_name", pw)
            print(f"[seed] Rank {g} ({GRADES[g]}) <- {name} ({pw})")
            break


def main() -> int:
    ap = argparse.ArgumentParser(description="Map real Yu-Gi-Oh print rarities onto DeepSpaceYGO cards.csv")
    ap.add_argument("--delay", type=float, default=0.15)
    ap.add_argument("--force-fetch", action="store_true")
    ap.add_argument("--batch", type=int, default=40)
    args = ap.parse_args()

    map_path = ROOT / "card_download_map_zh.csv"
    cards_path = ROOT / "Data" / "cards.csv"
    override_path = ROOT / "Data" / "real_rarities_override.csv"
    cache_path = CACHE_DIR / "ygoprodeck_rarities.json"
    report_path = CACHE_DIR / "real_rarity_report.json"
    CACHE_DIR.mkdir(parents=True, exist_ok=True)

    with map_path.open(encoding="utf-8", newline="") as f:
        map_rows = list(csv.DictReader(f))
    with cards_path.open(encoding="utf-8", newline="") as f:
        card_rows = list(csv.DictReader(f))

    passwords = sorted({int(r["password"]) for r in map_rows if r.get("password")})
    print(f"[map] {len(map_rows)} cards, {len(passwords)} unique passwords")

    # Cache stores raw set_rarity labels so mapping rules can be fixed without re-download.
    cache_labels_path = CACHE_DIR / "ygoprodeck_set_rarities.json"
    cached_labels: dict[str, list[str]] = {}
    if cache_labels_path.exists() and not args.force_fetch:
        cached_labels = json.loads(cache_labels_path.read_text(encoding="utf-8"))
        print(f"[cache] {cache_labels_path.name} entries={len(cached_labels)}")

    need = [p for p in passwords if str(p) not in cached_labels]
    session = requests.Session()
    session.headers.update(UA)
    if need:
        print(f"[fetch] {len(need)} passwords from YGOPRODeck")
        global_chunk = max(1, args.batch)

        def fetch_chunked(pws: list[int]) -> dict[int, list[str]]:
            found: dict[int, list[str]] = {}
            for i in range(0, len(pws), global_chunk):
                part = pws[i : i + global_chunk]
                found.update(fetch_batch(session, part, args.delay))
                print(f"[fetch] {min(i + global_chunk, len(pws))}/{len(pws)}")
            return found

        fetched = fetch_chunked(need)
        for pw, labels in fetched.items():
            cached_labels[str(pw)] = labels
        cache_labels_path.write_text(json.dumps(cached_labels, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"[cache] wrote {cache_labels_path} (+{len(fetched)})")
    else:
        print("[fetch] all passwords cached")

    overrides = load_override(override_path)
    print(f"[override] {len(overrides)} passwords")

    by_password: dict[int, set[int]] = {}
    api_miss: list[int] = []
    rank_cache: dict[str, list[int]] = {}
    for pw in passwords:
        labels = cached_labels.get(str(pw)) or []
        ranks = ranks_from_labels(labels)
        if not ranks:
            api_miss.append(pw)
        if pw in overrides:
            ranks |= overrides[pw]
        if not ranks:
            ranks = {0}  # 无数据默认平卡
        by_password[pw] = ranks
        rank_cache[str(pw)] = sorted(ranks)
    cache_path.write_text(json.dumps(rank_cache, ensure_ascii=False, indent=2), encoding="utf-8")

    ensure_all_ranks(by_password, map_rows)

    # Rebuild cards.csv
    id_to_map = {r["ygo_id"]: r for r in map_rows}
    new_cards: list[dict] = []
    dist = Counter()
    for i, row in enumerate(card_rows):
        cid = row["id"]
        m = id_to_map.get(cid)
        if not m:
            print(f"[warn] no map for {cid}, keep row")
            # migrate old rows without allowed_ranks
            ranks = parse_allowed(row.get("allowed_ranks") or "")
            if not ranks:
                g = GRADES.index(row["rarity"]) if row["rarity"] in GRADES else 0
                ranks = {g}
            hi = max(ranks)
            row = dict(row)
            row["rarity"] = GRADES[hi]
            row["allowed_ranks"] = "|".join(str(x) for x in sorted(ranks))
            row["base_price"] = str(BASE_PRICE[GRADES[hi]] + ((i + 1) % 7))
            new_cards.append(row)
            for r in ranks:
                dist[r] += 1
            continue
        pw = int(m["password"])
        ranks = by_password.get(pw) or {0}
        hi = max(ranks)
        grade = GRADES[hi]
        new_cards.append(
            {
                "id": cid,
                "name": row.get("name") or m.get("cn_name") or cid,
                "type": row.get("type") or m.get("type") or "无",
                "rarity": grade,
                "base_price": str(BASE_PRICE[grade] + ((i + 1) % 7)),
                "weight": row.get("weight") or "100",
                "texture_path": row.get("texture_path") or f"Textures/cards/{m.get('image_file')}",
                "description": row.get("description") or "",
                "allowed_ranks": "|".join(str(x) for x in sorted(ranks)),
            }
        )
        for r in ranks:
            dist[r] += 1
        m["rarity"] = grade

    # Validate every rank has ≥1 card whose allowed set contains it
    pool_by_rank = Counter()
    for row in new_cards:
        for r in parse_allowed(row["allowed_ranks"]):
            pool_by_rank[r] += 1
    missing = [GRADES[g] for g in range(8) if pool_by_rank[g] == 0]
    if missing:
        print(f"[error] still missing draw pools: {missing}", flush=True)
        return 2

    fieldnames = [
        "id",
        "name",
        "type",
        "rarity",
        "base_price",
        "weight",
        "texture_path",
        "description",
        "allowed_ranks",
    ]
    with cards_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=fieldnames)
        w.writeheader()
        w.writerows(new_cards)

    with map_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(map_rows[0].keys()))
        w.writeheader()
        w.writerows(map_rows)

    report = {
        "cards": len(new_cards),
        "api_miss": api_miss,
        "highest_rarity_counts": {GRADES[i]: sum(1 for r in new_cards if r["rarity"] == GRADES[i]) for i in range(8)},
        "draw_pool_counts": {GRADES[i]: pool_by_rank[i] for i in range(8)},
        "allowed_membership_total": dict(dist),
    }
    report_path.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print("[write]", cards_path)
    print("[write]", map_path)
    print("[report]", report_path)
    print("[highest]", report["highest_rarity_counts"])
    print("[draw_pools]", report["draw_pool_counts"])
    print(f"[api_miss] {len(api_miss)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
