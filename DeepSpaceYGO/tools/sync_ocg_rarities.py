#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Rebuild cards.csv allowed_ranks from Japanese OCG print rarities.

Data source: Yugipedia password redirects + card page |jp_sets|.
English wiki names from the local Baige cache are a fallback only.

Usage:
  python tools/sync_ocg_rarities.py
  python tools/sync_ocg_rarities.py --force-fetch
"""
from __future__ import annotations

import argparse
import csv
import json
import time
import urllib.parse
import urllib.request
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CACHE_DIR = ROOT / "tools" / ".ygo_cache"
REPORT_JSON = ROOT / "tools" / "ocg_rarity_report.json"
REPORT_MD = ROOT / "tools" / "ocg_rarity_report.md"
BACKUP = ROOT / "tools" / "cards_before_ocg_rarity_0.1.57.csv"
UA = "DeepSpaceYGO-OCGRaritySync/0.1.58 (offline catalog rebuild; contact: local-dev)"
YUGIPEDIA = "https://yugipedia.com/api.php"

GRADES = ["平卡", "银字", "面闪", "金闪", "浮雕", "银碎", "红碎", "金碎"]
RANK_BASE_PRICE = [8, 35, 80, 220, 900, 3500, 18000, 28000]

# Quality lists: keep authentic high-rarity cores/staples, drop junk from R6/R7.
ACE_NAMES = {
    "青眼白龙",
    "青眼究极龙",
    "青眼亚白龙",
    "黑魔导",
    "黑魔导女孩",
    "真红眼黑龙",
    "闪刀姬－零",
    "闪刀姬-零衣",
    "闪刀姬－零衣",
    "迷宫城的白银姬・拉比丽斯",
    "迷宫城的白银姬",
    "冰剑龙 镜翠幻种",
    "冰剑龙 幻冰龙",
    "泪冠哀歌・琪多卡洛斯",
    "珠泪哀歌族·水仙女人鱼",
    "蛇眼炎龙",
    "被封印的艾克佐迪亚",
    "星尘龙",
    "电子龙",
    "宇宙类星龙",
    "混沌士兵 －开辟的使者－",
    "访问码语者",
    "鲜花之女男爵",
    "灰流丽",
    "增殖的G",
    "无限泡影",
    "死者苏生",
    "闪电风暴",
    "神之宣告",
    "阿尔白斯之落胤",
    "契印魔镌・镇魂棺",
    "相剑大公－承影",
}
JUNK_HIGH_NAMES = {
    "青眼卡通究极龙",
    "青眼卡通龙",
    "寄托于心的青眼龙",
    "真红眼黑全钢龙",
    "卡通黑魔导女孩",
    "卡通黑魔导",
    "卡通混沌士兵",
    "王之仆从－黑魔导",
    "魔术师的弟子－黑魔导女孩",
    "黑色魔术师－黑魔导",
    "真红眼黑星龙",
    "真红眼亚黑龙",
    "元素－英雄 闪耀新宇翼人",
}


def http_json(url: str, params: dict | None = None, delay: float = 0.0) -> dict:
    if delay:
        time.sleep(delay)
    if params:
        url = url + "?" + urllib.parse.urlencode(params)
    req = urllib.request.Request(url, headers={"User-Agent": UA})
    last_err: Exception | None = None
    for attempt in range(4):
        try:
            with urllib.request.urlopen(req, timeout=60) as resp:
                return json.loads(resp.read().decode("utf-8"))
        except Exception as err:  # noqa: BLE001 — offline sync retries transient wiki timeouts
            last_err = err
            time.sleep(1.5 * (attempt + 1))
    raise last_err  # type: ignore[misc]


def load_csv(path: Path) -> list[dict]:
    with path.open(encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f))


def write_csv(path: Path, rows: list[dict], fieldnames: list[str]) -> None:
    with path.open("w", encoding="utf-8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=fieldnames, lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)


def parse_ranks(text: str) -> set[int]:
    out: set[int] = set()
    for part in (text or "").replace(",", "|").split("|"):
        part = part.strip()
        if part.isdigit():
            rank = int(part)
            if 0 <= rank <= 7:
                out.add(rank)
    return out


def format_ranks(ranks: set[int]) -> str:
    return "|".join(str(x) for x in sorted(ranks))


def seq_of(card_id: str) -> int:
    try:
        return int(card_id.rsplit("_", 1)[-1])
    except ValueError:
        return 0


def price_for_rank(card_id: str, rank: int) -> int:
    return RANK_BASE_PRICE[max(0, min(7, rank))] + (seq_of(card_id) % 7)


def load_wiki_en(map_rows: list[dict]) -> dict[int, str]:
    names: dict[int, str] = {}
    cache_path = CACHE_DIR / "cards.json"
    if cache_path.exists():
        raw = json.loads(cache_path.read_text(encoding="utf-8"))
        for item in raw.values():
            if not isinstance(item, dict) or not item.get("id"):
                continue
            name = str(item.get("wiki_en") or item.get("en_name") or "").strip()
            if name:
                names[int(item["id"])] = name
    return names


def extract_jp_sets(wikitext: str) -> list[str]:
    lines = wikitext.splitlines()
    start = None
    for i, line in enumerate(lines):
        if line.startswith("| jp_sets"):
            start = i
            break
    if start is None:
        return []
    block: list[str] = []
    first = lines[start]
    after = first.split("=", 1)[1].strip() if "=" in first else ""
    if after:
        block.append(after)
    for line in lines[start + 1 :]:
        if line.startswith("| ") or line.startswith("|}"):
            break
        if line.strip():
            block.append(line.strip())
    return block


def rarity_tokens(line: str) -> list[str]:
    if ";" not in line:
        return []
    tail = line.split(";")[-1]
    return [part.strip() for part in tail.split(",") if part.strip()]


def ranks_from_rarity(label: str) -> set[int]:
    s = label.strip().lower()
    if not s:
        return set()
    if "quarter century secret" in s:
        return {7}
    if "20th secret" in s:
        return {6}
    # Prismatic / Extra / Parallel Secret stay in the Secret family (R5), not 20th.
    if "secret" in s:
        return {5}
    if (
        "ultimate" in s
        or "holographic" in s
        or "ghost" in s
        or "collector" in s
        or "grand master" in s
    ):
        return {4}
    if "ultra" in s or "gold" in s or "millennium rare" in s:
        return {3}
    if "super" in s:
        return {2}
    if "normal rare" in s:
        return {0}
    if s == "rare" or s.endswith(" rare") or " rare " in s:
        return {1}
    if "common" in s or "normal" in s or s == "short print":
        return {0}
    return set()


def ranks_from_jp_sets(lines: list[str]) -> tuple[set[int], list[str]]:
    ranks: set[int] = set()
    labels: list[str] = []
    for line in lines:
        for token in rarity_tokens(line):
            labels.append(token)
            ranks |= ranks_from_rarity(token)
    return ranks, labels


def wiki_query_titles(titles: list[str]) -> dict:
    return http_json(
        YUGIPEDIA,
        {
            "action": "query",
            "prop": "revisions",
            "rvslots": "main",
            "rvprop": "content",
            "titles": "|".join(titles),
            "redirects": "1",
            "format": "json",
            "formatversion": "2",
        },
        delay=1.05,
    )


def page_wikitext(page: dict | None) -> str:
    if not page or page.get("missing"):
        return ""
    revs = page.get("revisions") or []
    if not revs:
        return ""
    slot = (revs[0].get("slots") or {}).get("main") or {}
    return slot.get("content") or revs[0].get("content") or ""


def resolve_query_map(query: dict, requested: list[str]) -> dict[str, dict]:
    redirects = {r["from"]: r["to"] for r in query.get("redirects") or []}
    normalized = {n["from"]: n["to"] for n in query.get("normalized") or []}
    pages = {p.get("title"): p for p in query.get("pages") or []}
    out: dict[str, dict] = {}
    for title in requested:
        step = normalized.get(title, title)
        resolved = redirects.get(step, step)
        resolved = redirects.get(resolved, resolved)
        page = pages.get(resolved) or pages.get(step) or pages.get(title)
        wikitext = page_wikitext(page)
        out[title] = {
            "resolved": resolved,
            "jp_sets": extract_jp_sets(wikitext),
            "missing": not bool(wikitext),
        }
    return out


def fetch_yugipedia_pages(titles: list[str], cache: dict, force: bool) -> dict:
    need = [t for t in titles if t and (force or t not in cache or not cache[t].get("jp_sets"))]
    cache_path = CACHE_DIR / "yugipedia_jp_sets.json"
    for i in range(0, len(need), 15):
        batch = need[i : i + 15]
        data = wiki_query_titles(batch)
        cache.update(resolve_query_map(data.get("query") or {}, batch))
        cache_path.write_text(json.dumps(cache, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"[wiki] {min(i + 15, len(need))}/{len(need)}", flush=True)
    return cache


def password_keys(password: int) -> list[str]:
    raw = str(password)
    padded = raw.zfill(8)
    keys = [padded]
    if raw != padded:
        keys.append(raw)
    return keys


def resolve_passwords(passwords: list[int], cache: dict, force: bool) -> dict:
    need: list[int] = []
    for pw in passwords:
        cached = cache.get(str(pw)) or {}
        if force or not cached.get("resolved"):
            need.append(pw)
    query_titles: list[str] = []
    title_owner: dict[str, int] = {}
    for pw in need:
        for key in password_keys(pw):
            if key not in title_owner:
                query_titles.append(key)
                title_owner[key] = pw
    for i in range(0, len(query_titles), 40):
        batch = query_titles[i : i + 40]
        data = http_json(
            YUGIPEDIA,
            {
                "action": "query",
                "titles": "|".join(batch),
                "redirects": "1",
                "format": "json",
                "formatversion": "2",
            },
            delay=1.05,
        )
        query = data.get("query") or {}
        redirects = {r["from"]: r["to"] for r in query.get("redirects") or []}
        normalized = {n["from"]: n["to"] for n in query.get("normalized") or []}
        pages = {p.get("title"): p for p in query.get("pages") or []}
        found: dict[int, str] = {}
        for raw in batch:
            step = normalized.get(raw, raw)
            resolved = redirects.get(step, "")
            page = pages.get(resolved) if resolved else pages.get(step)
            if resolved and not (page and page.get("missing")):
                found[title_owner[raw]] = resolved
        for raw in batch:
            pw = title_owner[raw]
            resolved = found.get(pw) or (cache.get(str(pw)) or {}).get("resolved") or ""
            cache[str(pw)] = {"resolved": resolved, "missing": not bool(resolved)}
        print(f"[pw] {min(i + 40, len(query_titles))}/{len(query_titles)}", flush=True)
    return cache


def search_yugipedia(term: str) -> str:
    data = http_json(
        YUGIPEDIA,
        {
            "action": "query",
            "list": "search",
            "srsearch": term,
            "srlimit": "8",
            "format": "json",
        },
        delay=1.05,
    )
    for hit in (data.get("query") or {}).get("search") or []:
        title = hit.get("title") or ""
        low = title.lower()
        if not title or "master duel" in low or "duel links" in low or "(anime)" in low:
            continue
        if title.isdigit():
            continue
        return title
    return ""


def load_archetype_icons() -> set[str]:
    path = ROOT / "Data" / "archetypes.json"
    data = json.loads(path.read_text(encoding="utf-8"))
    icons = set()
    for arch in data.get("archetypes") or []:
        icon = arch.get("icon_card_id")
        if icon:
            icons.add(icon)
    return icons


def load_finish_ids() -> dict[str, set[int]]:
    path = ROOT / "Data" / "special_finish_cards.csv"
    out: dict[str, set[int]] = defaultdict(set)
    if not path.exists():
        return out
    for row in load_csv(path):
        try:
            out[row["card_id"]].add(int(row["base_rank"]))
        except (KeyError, ValueError):
            continue
    return out


def pool_counts(rows: list[dict]) -> dict[str, int]:
    counts = {str(i): 0 for i in range(8)}
    for row in rows:
        for rank in parse_ranks(row.get("allowed_ranks") or ""):
            counts[str(rank)] += 1
    return counts


def is_junk_high(name: str) -> bool:
    return name in JUNK_HIGH_NAMES or "卡通" in name


def pick_page(wiki_cache: dict, titles: list[str]) -> tuple[str, dict]:
    for title in titles:
        if not title:
            continue
        page = wiki_cache.get(title) or {}
        if page.get("jp_sets"):
            return title, page
        card_title = title if title.endswith(" (card)") else f"{title} (card)"
        page = wiki_cache.get(card_title) or {}
        if page.get("jp_sets"):
            return card_title, page
    return (titles[0] if titles else ""), {}


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--force-fetch", action="store_true")
    args = ap.parse_args()

    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    cards_path = ROOT / "Data" / "cards.csv"
    map_path = ROOT / "card_download_map_zh.csv"
    wiki_cache_path = CACHE_DIR / "yugipedia_jp_sets.json"
    pw_cache_path = CACHE_DIR / "yugipedia_passwords.json"

    card_rows = load_csv(cards_path)
    map_rows = load_csv(map_path)
    if len(card_rows) != 1794 or len(map_rows) != 1794:
        raise SystemExit(f"expected 1794 cards, got cards={len(card_rows)} map={len(map_rows)}")

    if not BACKUP.exists():
        BACKUP.write_text(cards_path.read_text(encoding="utf-8"), encoding="utf-8")

    before_counts = pool_counts(card_rows)
    id_to_map = {r["ygo_id"]: r for r in map_rows}
    wiki_en = load_wiki_en(map_rows)

    wiki_cache = {}
    if wiki_cache_path.exists() and not args.force_fetch:
        wiki_cache = json.loads(wiki_cache_path.read_text(encoding="utf-8"))
        print(f"[cache] yugipedia pages={len(wiki_cache)}", flush=True)
    pw_cache = {}
    if pw_cache_path.exists() and not args.force_fetch:
        pw_cache = json.loads(pw_cache_path.read_text(encoding="utf-8"))
        print(f"[cache] passwords={len(pw_cache)}", flush=True)

    passwords = [int(r["password"]) for r in map_rows]
    pw_cache = resolve_passwords(passwords, pw_cache, args.force_fetch)
    pw_cache_path.write_text(json.dumps(pw_cache, ensure_ascii=False, indent=2), encoding="utf-8")

    titles: list[str] = []
    id_titles: dict[str, list[str]] = {}
    for row in map_rows:
        cid = row["ygo_id"]
        pw = int(row["password"])
        candidates: list[str] = []
        resolved = (pw_cache.get(str(pw)) or {}).get("resolved") or ""
        if resolved:
            candidates.append(resolved)
        en = wiki_en.get(pw) or ""
        if en:
            candidates.append(en)
        id_titles[cid] = candidates
        titles.extend(candidates)

    wiki_cache = fetch_yugipedia_pages(sorted(set(titles)), wiki_cache, args.force_fetch)

    # Retry remaining misses: password-1, then Yugipedia search.
    for row in map_rows:
        cid = row["ygo_id"]
        title, page = pick_page(wiki_cache, id_titles.get(cid) or [])
        if page.get("jp_sets"):
            continue
        pw = int(row["password"])
        extras: list[str] = []
        if pw > 1:
            alt = pw_cache.get(str(pw - 1))
            if alt is None:
                pw_cache = resolve_passwords([pw - 1], pw_cache, True)
                alt = pw_cache.get(str(pw - 1)) or {}
            if alt.get("resolved"):
                extras.append(alt["resolved"])
        en = wiki_en.get(pw) or ""
        if en:
            extras.append(en)
            extras.append(en + " (card)")
            found = search_yugipedia(en)
            if found:
                extras.append(found)
                extras.append(found + " (card)")
        if extras:
            wiki_cache = fetch_yugipedia_pages(extras, wiki_cache, True)
            id_titles[cid] = extras + (id_titles.get(cid) or [])
    pw_cache_path.write_text(json.dumps(pw_cache, ensure_ascii=False, indent=2), encoding="utf-8")
    wiki_cache_path.write_text(json.dumps(wiki_cache, ensure_ascii=False, indent=2), encoding="utf-8")

    icons = load_archetype_icons()
    finish_ids = load_finish_ids()
    authentic: dict[str, dict] = {}
    misses: list[dict] = []

    for row in card_rows:
        cid = row["id"]
        mapped = id_to_map.get(cid)
        if not mapped:
            misses.append({"id": cid, "reason": "no password map"})
            continue
        pw = int(mapped["password"])
        title, page = pick_page(wiki_cache, id_titles.get(cid) or [])
        jp_sets = page.get("jp_sets") or []
        ranks, labels = ranks_from_jp_sets(jp_sets)
        authentic[cid] = {
            "id": cid,
            "name": row["name"],
            "password": pw,
            "en_name": title,
            "jp_set_count": len(jp_sets),
            "labels": sorted(set(labels)),
            "authentic_ranks": sorted(ranks),
            "before": row["allowed_ranks"],
        }
        if not jp_sets:
            misses.append(
                {
                    "id": cid,
                    "name": row["name"],
                    "password": pw,
                    "en_name": title,
                    "reason": "no jp_sets",
                }
            )

    rebuilt: dict[str, set[int]] = {}
    quality_removed: list[dict] = []
    for row in card_rows:
        cid = row["id"]
        info = authentic.get(cid)
        current = parse_ranks(row["allowed_ranks"])
        if not info or not info["jp_set_count"]:
            ranks = set(current)
            ranks.discard(6)
            ranks.discard(7)
            if not ranks:
                ranks = {0}
            rebuilt[cid] = ranks
            continue
        ranks = set(info["authentic_ranks"])
        if 0 in current or 0 in ranks:
            ranks.add(0)
        if not ranks:
            ranks = {0}
        if is_junk_high(row["name"]):
            removed = sorted(r for r in (6, 7) if r in ranks)
            if removed:
                quality_removed.append(
                    {"id": cid, "name": row["name"], "removed": removed, "authentic": sorted(ranks)}
                )
            ranks.discard(6)
            ranks.discard(7)
        if not ranks:
            ranks = {0}
        rebuilt[cid] = ranks

    # Featured aces / icons / GR finishes keep authentic 20SER and QCSER.
    for row in card_rows:
        cid = row["id"]
        if is_junk_high(row["name"]):
            continue
        info = authentic.get(cid) or {}
        authentic_ranks = set(info.get("authentic_ranks") or [])
        featured = cid in icons or row["name"] in ACE_NAMES or cid in finish_ids
        if not featured:
            continue
        if 6 in authentic_ranks:
            rebuilt[cid].add(6)
        if 7 in authentic_ranks:
            rebuilt[cid].add(7)

    for cid, base_ranks in finish_ids.items():
        if cid not in rebuilt:
            continue
        authentic_ranks = set((authentic.get(cid) or {}).get("authentic_ranks") or [])
        for base in base_ranks:
            if base in authentic_ranks:
                rebuilt[cid].add(base)

    def count_rank(rank: int) -> int:
        return sum(1 for ranks in rebuilt.values() if rank in ranks)

    for rank in range(8):
        if count_rank(rank) == 0:
            raise SystemExit(f"rank {rank} pool is empty after rebuild")

    fieldnames = list(card_rows[0].keys())
    if fieldnames != [
        "id",
        "name",
        "type",
        "rarity",
        "base_price",
        "weight",
        "texture_path",
        "description",
        "allowed_ranks",
        "card_type",
        "setcodes",
    ]:
        raise SystemExit(f"unexpected cards.csv columns: {fieldnames}")

    changed = 0
    for row in card_rows:
        ranks = rebuilt[row["id"]]
        if not ranks:
            ranks = {0}
            rebuilt[row["id"]] = ranks
        new_allowed = format_ranks(ranks)
        high = max(ranks)
        new_rarity = GRADES[high]
        new_price = str(price_for_rank(row["id"], high))
        if (
            row["allowed_ranks"] != new_allowed
            or row["rarity"] != new_rarity
            or row["base_price"] != new_price
        ):
            changed += 1
        row["allowed_ranks"] = new_allowed
        # CardPool re-adds the catalog rarity bit; rarity must follow the new highest allowed rank.
        row["rarity"] = new_rarity
        row["base_price"] = new_price
    write_csv(cards_path, card_rows, fieldnames)

    # Runtime ReadNames matches catalog rarity; keep the download map in lockstep.
    id_to_rarity = {r["id"]: r["rarity"] for r in card_rows}
    map_fields = list(map_rows[0].keys())
    for mapped in map_rows:
        mapped["rarity"] = id_to_rarity[mapped["ygo_id"]]
    write_csv(map_path, map_rows, map_fields)

    after_counts = pool_counts(card_rows)
    r7_list = [
        {"id": r["id"], "name": r["name"], "allowed_ranks": r["allowed_ranks"]}
        for r in card_rows
        if 7 in parse_ranks(r["allowed_ranks"])
    ]
    r6_list = [
        {"id": r["id"], "name": r["name"], "allowed_ranks": r["allowed_ranks"]}
        for r in card_rows
        if 6 in parse_ranks(r["allowed_ranks"])
    ]

    report = {
        "source": "Yugipedia password redirect + jp_sets",
        "cards": len(card_rows),
        "changed_rows": changed,
        "before_pool_counts": before_counts,
        "after_pool_counts": after_counts,
        "yugipedia_misses": misses,
        "quality_removed": quality_removed,
        "r7": r7_list,
        "r6": r6_list,
        "cards_detail": authentic,
    }
    REPORT_JSON.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")

    lines = [
        "# OCG 实卡罕贵度核验报告",
        "",
        "数据源：Yugipedia 密码跳转页 + 各卡 `jp_sets`（日本 OCG 实卡发行记录）。",
        "",
        "映射：N/NR→R0，R→R1，SR→R2，UR/Gold/Millennium→R3，UTR/CR/Grand Master→R4，SER/Prismatic Secret→R5，20th Secret→R6，Quarter Century Secret→R7。",
        "",
        "## 各档卡池数量",
        "",
        "| Rank | 清洗前 | 清洗后 |",
        "|---:|---:|---:|",
    ]
    for i, grade in enumerate(GRADES):
        lines.append(f"| R{i} {grade} | {before_counts[str(i)]} | {after_counts[str(i)]} |")
    lines += ["", f"Yugipedia 未命中：{len(misses)}", "", "## 质量收紧移出 R6/R7", ""]
    if quality_removed:
        for item in quality_removed:
            lines.append(f"- {item['id']} {item['name']} 移除 {item['removed']}")
    else:
        lines.append("- （无）")
    lines += ["", "## R7 金碎完整名单", ""]
    for item in r7_list:
        lines.append(f"- {item['id']} {item['name']} `{item['allowed_ranks']}`")
    lines += ["", "## R6 红碎前 30 张", ""]
    for item in r6_list[:30]:
        lines.append(f"- {item['id']} {item['name']} `{item['allowed_ranks']}`")
    if misses:
        lines += ["", "## 未命中", ""]
        for item in misses:
            lines.append(f"- {item.get('id')} {item.get('name', '')} {item.get('reason')}")
    REPORT_MD.write_text("\n".join(lines) + "\n", encoding="utf-8")

    print("[before]", before_counts, flush=True)
    print("[after]", after_counts, flush=True)
    print("[changed]", changed, flush=True)
    print("[misses]", len(misses), flush=True)
    print("[quality_removed]", len(quality_removed), flush=True)
    print("[r7]", len(r7_list), flush=True)
    print("[r6]", len(r6_list), flush=True)
    print("[report]", REPORT_MD, flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
