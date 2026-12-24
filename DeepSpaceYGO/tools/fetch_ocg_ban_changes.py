#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Download official KONAMI OCG limit lists and emit period-to-period changes."""
from __future__ import annotations

import csv
import json
import re
import time
import unicodedata
from pathlib import Path

import requests
from bs4 import BeautifulSoup

ROOT = Path(__file__).resolve().parents[1]
CACHE = ROOT / "tools" / ".ocg_cache"
OUT = ROOT / "Data" / "ocg_ban_changes.json"
REPORT = ROOT / "Data" / "ocg_ban_changes_report.json"
INDEX = "https://www.yugioh-card.com/japan/event/limitregulation/?list="
HEADERS = {"User-Agent": "Mozilla/5.0 DeepSpaceYGO-OCG-Archive/0.1"}
STATUS = {
    "禁止": "forbidden",
    "制限": "limited",
    "準制限": "semi_limited",
    "解除": "unlimited",
}
RANK = {"forbidden": 0, "limited": 1, "semi_limited": 2, "unlimited": 3}


def norm(text: str) -> str:
    text = unicodedata.normalize("NFKC", text or "")
    text = text.replace("\u3000", " ").replace("－", "-").replace("—", "-").replace("–", "-")
    text = re.sub(r"\s+", " ", text).strip()
    return text


def clean_cell(text: str) -> str:
    text = re.sub(r"<[^>]+>", "", text or "")
    text = text.replace("※", "").strip()
    if text in {"", "-", "－", "—"}:
        return ""
    return text


def key_name(text: str) -> str:
    return re.sub(r"[\s\-・･\.]", "", norm(text)).casefold()


def fetch(url: str) -> bytes:
    CACHE.mkdir(parents=True, exist_ok=True)
    name = re.sub(r"[^0-9A-Za-z]+", "_", url)[-80:] + ".html"
    path = CACHE / name
    if path.exists() and path.stat().st_size > 1000:
        return path.read_bytes()
    last = None
    for attempt in range(4):
        try:
            resp = requests.get(url, headers=HEADERS, timeout=30)
            resp.raise_for_status()
            if "禁止カード" not in resp.text and "過去の" not in resp.text:
                raise RuntimeError("unexpected page")
            path.write_bytes(resp.content)
            return resp.content
        except Exception as exc:
            last = exc
            time.sleep(0.4 * (attempt + 1))
    raise RuntimeError(f"{url}: {last}")


def discover_keys() -> list[str]:
    html = fetch(INDEX).decode("utf-8", "replace")
    keys = re.findall(r"list=(\d{6})", html)
    extra = ["200503", "202701"]
    ordered = []
    for key in extra + keys:
        if key not in ordered:
            ordered.append(key)
    return sorted(ordered)


def section_status(title: str) -> str | None:
    if "禁止" in title:
        return "forbidden"
    if "準制限" in title:
        return "semi_limited"
    if "制限解除" in title or "解除" in title:
        return "unlimited"
    if "制限" in title:
        return "limited"
    return None


def parse_list(html: bytes, key: str) -> dict:
    soup = BeautifulSoup(html, "html.parser")
    title = soup.find("h1")
    title_text = title.get_text(" ", strip=True) if title else ""
    date = ""
    match = re.search(r"(\d{4})年(\d{1,2})月(\d{1,2})日", title_text)
    if match:
        date = f"{int(match.group(1)):04d}-{int(match.group(2)):02d}-{int(match.group(3)):02d}"
    cards = []
    current = None
    for node in soup.find_all(["h2", "table"]):
        if node.name == "h2":
            current = section_status(node.get_text(" ", strip=True))
            continue
        if current is None:
            continue
        for row in node.find_all("tr")[1:]:
            cells = [c.get_text(" ", strip=True) for c in row.find_all(["th", "td"])]
            if len(cells) < 2 or not cells[0] or cells[0] == "遊戯王OCG":
                continue
            note = cells[2] if len(cells) > 2 else ""
            if note == "今回追加":
                note = ""
            cards.append(
                {
                    "name_jp": clean_cell(cells[0]),
                    "name_en": clean_cell(cells[1]),
                    "status": current,
                    "official_note": note,
                }
            )
    return {
        "id": key,
        "effective": date,
        "source_url": f"https://www.yugioh-card.com/japan/event/limitregulation/?list={key}",
        "title": title_text,
        "cards": cards,
    }


def load_ygocdb() -> tuple[dict, dict]:
    raw = json.loads((ROOT / "tools" / ".ygo_cache" / "cards.json").read_text(encoding="utf-8"))
    by_jp: dict[str, list[int]] = {}
    by_en: dict[str, list[int]] = {}
    names: dict[int, dict] = {}
    for entry in raw.values():
        pw = int(entry.get("id") or 0)
        if not pw:
            continue
        names[pw] = entry
        for field, bucket in (("jp_name", by_jp), ("en_name", by_en)):
            val = key_name(entry.get(field) or "")
            if val:
                bucket.setdefault(val, [])
                if pw not in bucket[val]:
                    bucket[val].append(pw)
    return {"jp": by_jp, "en": by_en}, names


def load_pool() -> dict[int, list[str]]:
    out: dict[int, list[str]] = {}
    with (ROOT / "card_download_map_zh.csv").open(encoding="utf-8", newline="") as f:
        for row in csv.DictReader(f):
            pw = int(row["password"])
            out.setdefault(pw, []).append(row["ygo_id"])
    return out


def resolve(card: dict, index: dict, names: dict, pool: dict) -> dict:
    jp = key_name(card["name_jp"])
    en = key_name(card["name_en"])
    hits = list(index["jp"].get(jp, []))
    method = "jp_name" if hits else ""
    if not hits and en:
        hits = list(index["en"].get(en, []))
        method = "en_name" if hits else ""
    if len(hits) != 1:
        return {
            **card,
            "password": None,
            "card_ids": [],
            "match": "unresolved",
            "reason": "ambiguous" if len(hits) > 1 else "name_not_in_ygocdb",
            "candidates": hits[:8],
        }
    pw = hits[0]
    ids = pool.get(pw, [])
    return {
        **card,
        "password": pw,
        "cn_name": (names[pw].get("sc_name") or names[pw].get("cn_name") or ""),
        "card_ids": ids,
        "match": "matched" if ids else "absent",
        "reason": "" if ids else "not_in_mod_pool",
        "method": method,
    }


def card_key(card: dict) -> str:
    return key_name(card["name_jp"] or card["name_en"])


def diff_lists(prev: dict, cur: dict) -> list[dict]:
    before = {card_key(c): c for c in prev["cards"] if card_key(c)}
    after = {card_key(c): c for c in cur["cards"] if card_key(c)}
    changes = []
    for key, card in after.items():
        old = before.get(key)
        old_status = old["status"] if old else "unlimited"
        if old_status == card["status"]:
            continue
        changes.append({**card, "from": old_status, "to": card["status"], "basis": "adjacent_official_lists"})
    for key, card in before.items():
        if key in after:
            continue
        changes.append({**card, "status": "unlimited", "from": card["status"], "to": "unlimited", "basis": "adjacent_official_lists"})
    return changes


def main() -> int:
    keys = discover_keys()
    print(f"[discover] {len(keys)} official keys")
    snapshots = []
    for key in keys:
        url = f"https://www.yugioh-card.com/japan/event/limitregulation/?list={key}"
        html = fetch(url)
        parsed = parse_list(html, key)
        if not parsed["cards"] or not parsed["effective"]:
            print(f"[skip] {key} not a list page")
            continue
        snapshots.append(parsed)
        print(f"[list] {parsed['effective']} cards={len(parsed['cards'])}")
        time.sleep(0.05)
    snapshots.sort(key=lambda s: s["effective"])
    index, names = load_ygocdb()
    pool = load_pool()

    missing = [
        {
            "period": "pre-2005-03",
            "reason": "KONAMI current official archive starts at 2005-03-01. Earlier lists (1999-08 through 2004-09) are not published on yugioh-card.com and were not invented.",
        }
    ]
    periods = []
    unresolved = []
    for i, snap in enumerate(snapshots):
        if i == 0:
            missing.append(
                {
                    "period": snap["effective"],
                    "id": snap["id"],
                    "reason": "Official full list exists, but no earlier official snapshot is published, so period-to-period changes cannot be computed. The full list is not used as a change list.",
                    "full_list_count": len(snap["cards"]),
                    "source_url": snap["source_url"],
                }
            )
            continue
        raw_changes = diff_lists(snapshots[i - 1], snap)
        resolved = [resolve(c, index, names, pool) for c in raw_changes]
        matched_ids = []
        for change in resolved:
            if change["match"] == "matched":
                matched_ids.extend(change["card_ids"])
            elif change["match"] == "unresolved":
                unresolved.append(
                    {
                        "period": snap["effective"],
                        "name_jp": change["name_jp"],
                        "name_en": change["name_en"],
                        "from": change["from"],
                        "to": change["to"],
                        "reason": change["reason"],
                    }
                )
        matched_ids = sorted(set(matched_ids), key=lambda x: int(x.split("_")[1]))
        periods.append(
            {
                "id": snap["id"],
                "effective": snap["effective"],
                "source_url": snap["source_url"],
                "previous": snapshots[i - 1]["effective"],
                "raw_change_count": len(raw_changes),
                "matched_count": len(matched_ids),
                "absent_count": sum(1 for c in resolved if c["match"] == "absent"),
                "unresolved_count": sum(1 for c in resolved if c["match"] == "unresolved"),
                "card_ids": matched_ids,
                "changes": [
                    {
                        "name_jp": c["name_jp"],
                        "name_en": c["name_en"],
                        "cn_name": c.get("cn_name") or "",
                        "password": c.get("password"),
                        "card_ids": c.get("card_ids") or [],
                        "from": c["from"],
                        "to": c["to"],
                        "match": c["match"],
                        "reason": c.get("reason") or "",
                    }
                    for c in resolved
                ],
            }
        )
        print(
            f"[diff] {snap['effective']} raw={len(raw_changes)} matched={len(matched_ids)} "
            f"absent={periods[-1]['absent_count']} unresolved={periods[-1]['unresolved_count']}"
        )

    payload = {
        "source": "KONAMI official OCG limit regulation archive",
        "source_index": INDEX,
        "format": "OCG",
        "rule": "Each period stores cards whose limit status changed versus the previous official OCG snapshot. Full lists are not used as weekly ban pools.",
        "periods": periods,
    }
    OUT.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    report = {
        "period_count": len(periods),
        "first": periods[0]["effective"] if periods else "",
        "last": periods[-1]["effective"] if periods else "",
        "missing": missing,
        "unresolved": unresolved,
        "periods": [
            {
                "effective": p["effective"],
                "source_url": p["source_url"],
                "raw_change_count": p["raw_change_count"],
                "matched_count": p["matched_count"],
                "absent_count": p["absent_count"],
                "unresolved_count": p["unresolved_count"],
            }
            for p in periods
        ],
    }
    REPORT.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"[write] periods={len(periods)} unresolved={len(unresolved)} -> {OUT.name}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
