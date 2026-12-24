#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Read-only archetype leak audit. Does not modify cards.csv or archetypes.json."""
from __future__ import annotations

import csv
import json
import re
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
CACHE_JSON = ROOT / "tools" / ".ygo_cache" / "cards.json"
CARDS_CSV = ROOT / "Data" / "cards.csv"
MAP_CSV = ROOT / "card_download_map_zh.csv"
ARCHETYPES_JSON = ROOT / "Data" / "archetypes.json"
OUT_DIR = ROOT / "logs" / "archetype-leak-audit-01"

PRIORITY_IDS = ["blue_eyes", "cyber_dragon", "branded", "dark_magician", "fiendsmith"]

# Community nicknames / player-named cards. Status is resolved against cache + pool.
NICKNAME_QUERIES = {
    "blue_eyes": [
        ("白爹", ["青眼亚白龙", "青眼暴君龙", "青眼混沌极龙", "青眼之白灵龙", "青眼究极灵龙",
                 "究极龙魔导师", "蓝色眼睛的少女", "白之少女", "深渊青眼龙", "青眼双爆裂龙"]),
    ],
    "cyber_dragon": [
        ("老朋友", ["嵌合要塞龙", "嵌合巨舰龙", "嵌合狂暴龙", "嵌合超载龙", "电子龙核",
                  "电子紧急呼救", "电子负载融合", "电子龙·新星", "电子龙·无限", "电子龙·凯旋",
                  "电子化天使-", "电子化天使－"]),
        ("双头龙", ["电子双生龙"]),
    ],
    "branded": [
        ("黑衣龙", ["黑衣龙 阿尔比昂", "黑衣龙　阿尔比昂", "黑衣龙之艾克利西亚"]),
    ],
    "dark_magician": [
        ("黑之魔导阵", ["黑之魔导阵"]),
        ("黑·魔·导·强化", ["黑·魔·导·强化", "黑魔导强化", "黑·魔·导强化"]),
        ("混黑", ["混沌之黑魔术师", "混沌黑魔术", "混沌之黑魔导", "黑魔术的カーテン",
                 "魔术师的右手", "魔术师的左手", "混沌战士", "超魔导战士"]),
    ],
    "fiendsmith": [
        ("闭锁天之月", ["闭锁天之月"]),
    ],
}

STRONG_PATTERNS = [
    re.compile(r"在规则上[也]?当作[「『\"“]?([^」』\"”]+)[」』\"”]?卡?使用"),
    re.compile(r"当作[「『\"“]([^」』\"”]+)[」』\"”]卡?使用"),
    re.compile(r"卡名[也]?当作[「『\"“]([^」』\"”]+)[」』\"”]"),
    re.compile(r"卡名记述[有]?[「『\"“]([^」』\"”]+)[」』\"”]"),
    re.compile(r"这张卡的卡名也当作[「『\"“]([^」』\"”]+)[」』\"”]"),
]

SEP_RE = re.compile(r"[·・\.\s　\-－—_「」『』\"“”]")


def extract_setcodes(setcode_val) -> list[int]:
    v = int(setcode_val or 0)
    res = []
    while v > 0:
        code = v & 0xFFFF
        if code and code not in res:
            res.append(code)
        v >>= 16
    return res


def match_setcode_exact(card_scs: list[int], targets: list[int]) -> bool:
    """Match the stored album setcode, including subtype bits such as 0x1093."""
    for t in targets:
        t_base = t & 0x0FFF
        t_sub = t & 0xF000
        for sc in card_scs:
            if (sc & 0x0FFF) == t_base and (sc & t_sub) == t_sub:
                return True
    return False


def match_setcode_base(card_scs: list[int], targets: list[int]) -> bool:
    """Match official archetype family by the low 12 bits, e.g. 0x93 and 0x1093."""
    bases = {t & 0x0FFF for t in targets if t}
    return any((sc & 0x0FFF) in bases for sc in card_scs)


def pick_name(entry: dict) -> str:
    for key in ("sc_name", "md_name", "cn_name", "nwbbs_n", "en_name"):
        val = (entry.get(key) or "").strip()
        if val:
            return val
    return f"Card_{entry.get('id', 0)}"


def norm(text: str) -> str:
    return SEP_RE.sub("", text or "")


def is_token(entry: dict) -> bool:
    data = entry.get("data") or {}
    return bool(int(data.get("type", 0) or 0) & 0x4000)


def ot_label(entry: dict) -> str:
    ot = int((entry.get("data") or {}).get("ot", 0) or 0)
    bits = []
    if ot & 0x1:
        bits.append("OCG")
    if ot & 0x2:
        bits.append("TCG")
    if ot & 0x4:
        bits.append("Anime")
    if ot & 0x8:
        bits.append("Illegal")
    if ot & 0x10:
        bits.append("Video")
    if ot & 0x20:
        bits.append("Custom")
    if ot & 0x40:
        bits.append("Speed")
    if ot & 0x100:
        bits.append("Rush")
    if ot & 0x200:
        bits.append("Legend")
    return "|".join(bits) if bits else f"ot={ot}"


def load_ygocdb() -> dict[int, dict]:
    raw = json.loads(CACHE_JSON.read_text(encoding="utf-8"))
    by_pw = {}
    for entry in raw.values():
        pw = entry.get("id")
        if not pw:
            continue
        pw = int(pw)
        if pw not in by_pw:
            by_pw[pw] = entry
    return by_pw


def desc_of(entry: dict) -> str:
    text = entry.get("text") or {}
    parts = [text.get("desc") or "", text.get("pdesc") or ""]
    return "\n".join(p for p in parts if p)


def strong_hits(desc: str, arch_names: list[str]) -> list[str]:
    hits = []
    if not desc:
        return hits
    extracted = []
    for pat in STRONG_PATTERNS:
        extracted.extend(pat.findall(desc))
    extracted_norm = [norm(x) for x in extracted]
    for name in arch_names:
        n = norm(name)
        if not n:
            continue
        if any(n == e or n in e or e in n for e in extracted_norm if e):
            hits.append(name)
            continue
        # Quoted archetype mention next to 当作 / 卡名记述 even if regex missed a variant.
        if f"「{name}」" in desc or f"『{name}』" in desc:
            if any(k in desc for k in ("当作", "卡名记述", "也当作")):
                hits.append(name)
    return hits


def name_variant_hit(card_name: str, arch_name: str, extra_aliases: list[str]) -> bool:
    cn = norm(card_name)
    keys = [norm(arch_name)] + [norm(a) for a in extra_aliases]
    return any(k and k in cn for k in keys)


def main() -> int:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    by_pw = load_ygocdb()
    cards = list(csv.DictReader(CARDS_CSV.open(encoding="utf-8")))
    maps = list(csv.DictReader(MAP_CSV.open(encoding="utf-8")))
    arch_file = json.loads(ARCHETYPES_JSON.read_text(encoding="utf-8"))
    archetypes = arch_file["archetypes"]

    id_to_pw = {r["ygo_id"].strip(): int(r["password"]) for r in maps}
    pw_to_id = {}
    for r in maps:
        pw = int(r["password"])
        pw_to_id.setdefault(pw, r["ygo_id"].strip())

    pool_by_id = {c["id"]: c for c in cards}
    featured = [a for a in archetypes if not a.get("is_catch_all")]
    catch = next(a for a in archetypes if a.get("is_catch_all"))
    other_ids = list(catch.get("card_ids") or [])

    membership = defaultdict(list)
    for a in featured:
        for cid in a.get("card_ids") or []:
            membership[cid].append(a["id"])

    aliases = {
        "blue_eyes": ["青眼", "蓝眼", "Blue-Eyes", "Blue Eyes"],
        "cyber_dragon": ["电子龙", "Cyber Dragon"],
        "branded": ["烙印", "Albaz", "阿不思", "Despia", "デスピア"],
        "dark_magician": ["黑魔导", "黑魔术", "黑魔术师", "黑魔术少女", "黑·魔·导", "黑之魔导", "Dark Magician"],
        "fiendsmith": ["刻魔", "Fiendsmith", "デモンスミス"],
        "tearlaments": ["珠泪", "Tearlaments"],
        "labrynth": ["白银城", "Labrynth"],
        "snake_eye": ["蛇眼", "Snake-Eye", "Snake Eye"],
        "sky_striker": ["闪刀", "Sky Striker"],
        "kashtira": ["俱舍", "Kashtira"],
        "swordsoul": ["相剑", "Swordsoul"],
        "dragonmaid": ["龙女仆", "Dragonmaid"],
        "eldlich": ["黄金国", "Eldlich"],
        "virtual_world": ["电脑堺", "Virtual World"],
        "purrely": ["纯爱", "Purrely"],
        "spright": ["卫星闪灵", "Spright"],
        "fire_king": ["炎王", "Fire King"],
        "yubel": ["尤贝尔", "于贝尔", "Yubel"],
        "centur_ion": ["百夫长", "Centur-Ion", "Centurion"],
        "elemental_hero": ["元素英雄", "Elemental HERO", "Elemental Hero"],
        "stardust": ["星尘", "Stardust"],
        "red_eyes": ["真红眼", "Red-Eyes", "Red Eyes"],
    }

    def ygocdb_for_pool(cid: str):
        pw = id_to_pw.get(cid)
        return pw, by_pw.get(pw) if pw else None

    def classify_pool_card(cid: str) -> dict:
        card = pool_by_id[cid]
        pw, entry = ygocdb_for_pool(cid)
        csv_name = card["name"]
        csv_set = card.get("setcodes") or ""
        rec = {
            "id": cid,
            "name": csv_name,
            "password": pw,
            "csv_setcodes": csv_set,
            "in_archetypes": membership.get(cid, []),
            "in_other": cid in set(other_ids),
            "ygocdb_name": None,
            "ygocdb_setcodes": [],
            "ot": None,
            "token": False,
            "setcode_hits": [],
            "base_setcode_hits": [],
            "text_hits": [],
            "name_hits": [],
            "desc_excerpt": "",
        }
        if not entry:
            rec["missing_cache"] = True
            return rec
        rec["ygocdb_name"] = pick_name(entry)
        rec["ygocdb_setcodes"] = extract_setcodes((entry.get("data") or {}).get("setcode", 0))
        rec["ot"] = ot_label(entry)
        rec["token"] = is_token(entry)
        desc = desc_of(entry)
        rec["desc_excerpt"] = desc.replace("\n", " ")[:180]
        for a in featured:
            targets = [int(x) for x in (a.get("setcodes") or [])]
            if match_setcode_exact(rec["ygocdb_setcodes"], targets):
                rec["setcode_hits"].append(a["id"])
            elif match_setcode_base(rec["ygocdb_setcodes"], targets):
                rec.setdefault("base_setcode_hits", []).append(a["id"])
            names = [a["name"]] + aliases.get(a["id"], [])
            th = strong_hits(desc, names)
            if th:
                rec["text_hits"].append(a["id"])
            if name_variant_hit(csv_name, a["name"], aliases.get(a["id"], [])):
                rec["name_hits"].append(a["id"])
        return rec

    other_set = set(other_ids)
    other_rows = [classify_pool_card(cid) for cid in other_ids if cid in pool_by_id]

    misplaced = []
    for rec in other_rows:
        reasons = []
        targets = []
        if rec["setcode_hits"]:
            reasons.append("setcode")
            targets.extend(rec["setcode_hits"])
        if rec.get("base_setcode_hits"):
            reasons.append("setcode家族低12位")
            targets.extend(rec["base_setcode_hits"])
        if rec["text_hits"]:
            reasons.append("效果文本记述")
            targets.extend(rec["text_hits"])
        # Name variant alone is weaker; keep as candidate, not automatic membership.
        if rec["name_hits"] and not rec["setcode_hits"] and not rec.get("base_setcode_hits") and not rec["text_hits"]:
            reasons.append("卡名变体")
            targets.extend(rec["name_hits"])
        if not reasons:
            continue
        rec = dict(rec)
        rec["reasons"] = reasons
        rec["suggested"] = sorted(set(targets))
        rec["status"] = "已在 other 错分"
        misplaced.append(rec)

    # Pool cards whose CSV setcodes disagree with YGOCDB packed setcodes.
    setcode_mismatch = []
    missing_cache = []
    for card in cards:
        pw, entry = ygocdb_for_pool(card["id"])
        if not entry:
            missing_cache.append({"id": card["id"], "name": card["name"], "password": pw})
            continue
        y_scs = extract_setcodes((entry.get("data") or {}).get("setcode", 0))
        csv_raw = (card.get("setcodes") or "").strip()
        csv_scs = []
        if csv_raw:
            for part in csv_raw.split("|"):
                part = part.strip()
                if part:
                    csv_scs.append(int(part, 16) if part.lower().startswith("0x") else int(part, 0))
        if sorted(csv_scs) != sorted(y_scs):
            setcode_mismatch.append({
                "id": card["id"],
                "name": card["name"],
                "csv_setcodes": csv_raw,
                "ygocdb_setcodes": [f"0x{c:x}" for c in y_scs],
                "in_other": card["id"] in other_set,
                "in_archetypes": membership.get(card["id"], []),
            })

    def pool_status_by_name(name: str) -> list[dict]:
        n = norm(name)
        hits = []
        for card in cards:
            if norm(card["name"]) == n or n in norm(card["name"]) or norm(card["name"]) in n:
                rec = classify_pool_card(card["id"])
                hits.append(rec)
        return hits

    def cache_hits_by_name(name: str) -> list[dict]:
        n = norm(name)
        hits = []
        for pw, entry in by_pw.items():
            names = [pick_name(entry), entry.get("cn_name") or "", entry.get("en_name") or "",
                     entry.get("md_name") or "", entry.get("nwbbs_n") or ""]
            if any(n and (n == norm(x) or n in norm(x)) for x in names if x):
                hits.append({
                    "password": pw,
                    "name": pick_name(entry),
                    "en_name": entry.get("en_name") or "",
                    "setcodes": [f"0x{c:x}" for c in extract_setcodes((entry.get("data") or {}).get("setcode", 0))],
                    "ot": ot_label(entry),
                    "token": is_token(entry),
                    "pool_id": pw_to_id.get(pw),
                    "desc_excerpt": desc_of(entry).replace("\n", " ")[:180],
                })
        hits.sort(key=lambda r: (r["pool_id"] is None, r["name"], r["password"]))
        return hits

    # Missing official / strong-association cards for the 5 priority archetypes.
    missing_by_arch = {}
    for a in featured:
        if a["id"] not in PRIORITY_IDS:
            continue
        targets = [int(x) for x in (a.get("setcodes") or [])]
        names = [a["name"]] + aliases.get(a["id"], [])
        official_missing = []
        strong_missing = []
        official_in_pool_other = []
        official_in_arch = []
        for pw, entry in by_pw.items():
            if is_token(entry):
                continue
            scs = extract_setcodes((entry.get("data") or {}).get("setcode", 0))
            desc = desc_of(entry)
            official = match_setcode_exact(scs, targets)
            base = match_setcode_base(scs, targets)
            text = bool(strong_hits(desc, names))
            namehit = name_variant_hit(pick_name(entry), a["name"], aliases.get(a["id"], []))
            pool_id = pw_to_id.get(pw)
            row = {
                "password": pw,
                "name": pick_name(entry),
                "en_name": entry.get("en_name") or "",
                "setcodes": [f"0x{c:x}" for c in scs],
                "ot": ot_label(entry),
                "pool_id": pool_id,
                "in_this_arch": bool(pool_id and a["id"] in membership.get(pool_id, [])),
                "in_other": bool(pool_id and pool_id in other_set),
                "in_archetypes": membership.get(pool_id, []) if pool_id else [],
                "official_setcode": official,
                "base_setcode": base,
                "strong_text": text,
                "name_variant": namehit,
                "desc_excerpt": desc.replace("\n", " ")[:180],
            }
            if official:
                if not pool_id:
                    official_missing.append(row)
                elif pool_id in other_set:
                    official_in_pool_other.append(row)
                elif a["id"] in membership.get(pool_id, []):
                    official_in_arch.append(row)
            elif base:
                missing_by_arch.setdefault(a["id"] + "__base", {"in_other": [], "missing": []})
                if not pool_id:
                    missing_by_arch[a["id"] + "__base"]["missing"].append(row)
                elif pool_id in other_set:
                    missing_by_arch[a["id"] + "__base"]["in_other"].append(row)
            elif (text or namehit) and not pool_id:
                strong_missing.append(row)
        official_missing.sort(key=lambda r: (r["ot"], r["name"]))
        strong_missing.sort(key=lambda r: (r["ot"], r["name"]))
        missing_by_arch[a["id"]] = {
            "name": a["name"],
            "current_count": len(a.get("card_ids") or []),
            "official_in_arch": len(official_in_arch),
            "official_in_other": official_in_pool_other,
            "official_missing": official_missing,
            "base_in_other": (missing_by_arch.get(a["id"] + "__base") or {}).get("in_other") or [],
            "base_missing": (missing_by_arch.get(a["id"] + "__base") or {}).get("missing") or [],
            "strong_or_name_missing": strong_missing,
        }
        missing_by_arch.pop(a["id"] + "__base", None)

    # Remaining 17: other-bucket leaks + missing official counts.
    other17 = []
    for a in featured:
        if a["id"] in PRIORITY_IDS:
            continue
        targets = [int(x) for x in (a.get("setcodes") or [])]
        leaks = [r for r in misplaced if a["id"] in r["suggested"]]
        missing = []
        for pw, entry in by_pw.items():
            if is_token(entry) or pw in pw_to_id:
                continue
            scs = extract_setcodes((entry.get("data") or {}).get("setcode", 0))
            if match_setcode_exact(scs, targets) or match_setcode_base(scs, targets):
                missing.append({
                    "password": pw,
                    "name": pick_name(entry),
                    "ot": ot_label(entry),
                    "setcodes": [f"0x{c:x}" for c in scs],
                })
        other17.append({
            "id": a["id"],
            "name": a["name"],
            "current_count": len(a.get("card_ids") or []),
            "other_leak_count": len(leaks),
            "other_leak_examples": [f"{r['id']} {r['name']}" for r in leaks[:8]],
            "missing_official_count": len(missing),
            "missing_official_ocg_count": sum(1 for m in missing if "OCG" in m["ot"]),
            "missing_examples": [m["name"] for m in missing[:8]],
        })

    nickname_report = {}
    for aid, groups in NICKNAME_QUERIES.items():
        nickname_report[aid] = []
        for label, names in groups:
            items = []
            seen = set()
            for name in names:
                for hit in cache_hits_by_name(name):
                    key = hit["password"]
                    if key in seen:
                        continue
                    seen.add(key)
                    pool_id = hit["pool_id"]
                    if pool_id:
                        status = "已在 other 错分" if pool_id in other_set else (
                            "已在目标套系" if aid in membership.get(pool_id, []) else
                            f"已在卡池但归属 {membership.get(pool_id) or ['未归类']}"
                        )
                    else:
                        status = "不在卡池需下载"
                    items.append({
                        "query": name,
                        "nickname": label,
                        "status": status,
                        **hit,
                    })
            nickname_report[aid].append({"nickname": label, "candidates": items})

    # Extra lookups for player-named cards that may not share the query substring well.
    extra_names = [
        "黑·魔·导·强化", "黑魔导强化", "混沌之黑魔术师", "混沌之黑魔导",
        "闭锁天之月", "黑衣龙 阿尔比昂", "电子双生龙", "青眼暴君龙",
        "青眼混沌极龙", "青眼究极灵龙", "究极龙魔导师",
    ]
    extra_lookup = {name: cache_hits_by_name(name) for name in extra_names}

    report = {
        "pool_count": len(cards),
        "map_count": len(maps),
        "ygocdb_count": len(by_pw),
        "archetype_count": len(archetypes),
        "other_count": len(other_ids),
        "other_classified": len(other_rows),
        "misplaced_in_other": misplaced,
        "misplaced_count": len(misplaced),
        "setcode_mismatch_count": len(setcode_mismatch),
        "setcode_mismatch_other": [r for r in setcode_mismatch if r["in_other"]],
        "missing_cache": missing_cache,
        "priority": missing_by_arch,
        "nicknames": nickname_report,
        "extra_lookup": extra_lookup,
        "other17": other17,
        "membership_rule": "ArchetypeCatalog.Matches uses card_ids exclusively when card_ids is non-empty.",
    }

    (OUT_DIR / "report.json").write_text(
        json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8"
    )

    # Compact markdown for human review.
    lines = []
    lines.append("# 卡册套系漏收审计（阶段一，只读）")
    lines.append("")
    lines.append(f"- 卡池：{len(cards)} 张；下载映射：{len(maps)}；YGOCDB 缓存：{len(by_pw)}")
    lines.append(f"- 「其它」：{len(other_ids)} 张；其中疑似错分：{len(misplaced)} 张")
    lines.append(f"- cards.csv setcodes 与 YGOCDB 不一致：{len(setcode_mismatch)} 张（其中 other：{sum(1 for r in setcode_mismatch if r['in_other'])}）")
    lines.append(f"- 卡池无法映射到 YGOCDB：{len(missing_cache)}")
    lines.append("- 当前运行时归属：`card_ids` 非空时只认 card_ids，不回退 setcode。")
    lines.append("")

    def dump_card_line(rec, extra=""):
        reasons = " / ".join(rec.get("reasons") or [])
        suggested = ",".join(rec.get("suggested") or rec.get("setcode_hits") or rec.get("base_setcode_hits") or [])
        return (f"- `{rec.get('id') or rec.get('pool_id') or '-'}` {rec.get('name')} "
                f"| 状态：{rec.get('status', '')} | 建议：{suggested} | 依据：{reasons or extra} "
                f"| YGOCDB setcode={rec.get('ygocdb_setcodes') or rec.get('setcodes')} | ot={rec.get('ot')}")

    lines.append("## 「其它」错分总表")
    by_arch = defaultdict(list)
    for rec in misplaced:
        for aid in rec["suggested"]:
            by_arch[aid].append(rec)
    for a in featured:
        rows = by_arch.get(a["id"], [])
        lines.append(f"### {a['name']}（{a['id']}）错分 {len(rows)}")
        for rec in rows:
            lines.append(dump_card_line(rec))
        if not rows:
            lines.append("- 无")
        lines.append("")

    lines.append("## 五套系点名核查")
    for aid in PRIORITY_IDS:
        block = missing_by_arch[aid]
        lines.append(f"### {block['name']}（当前 card_ids {block['current_count']}）")
        lines.append(f"- 官方 setcode 已在本套系：{block['official_in_arch']}")
        lines.append(f"- 官方 setcode 已在卡池但落在 other：{len(block['official_in_other'])}")
        for row in block["official_in_other"]:
            lines.append(f"  - `{row['pool_id']}` {row['name']} | 已在 other 错分 | setcode | {row['setcodes']} | {row['ot']}")
        lines.append(f"- 官方 setcode 不在卡池：{len(block['official_missing'])}")
        for row in block["official_missing"]:
            lines.append(f"  - {row['name']} / {row['en_name']} | 不在卡池需下载 | setcode | {row['setcodes']} | {row['ot']} | pw={row['password']}")
        lines.append(f"- 家族低12位 setcode 已在 other：{len(block['base_in_other'])}")
        for row in block["base_in_other"]:
            lines.append(f"  - `{row['pool_id']}` {row['name']} | 已在 other 错分 | setcode家族低12位 | {row['setcodes']} | {row['ot']}")
        lines.append(f"- 家族低12位 setcode 不在卡池：{len(block['base_missing'])}")
        for row in block["base_missing"]:
            lines.append(f"  - {row['name']} / {row['en_name']} | 不在卡池需下载 | setcode家族低12位 | {row['setcodes']} | {row['ot']} | pw={row['password']}")
        lines.append(f"- 非官方 setcode、但卡名/强文本关联且不在卡池：{len(block['strong_or_name_missing'])}")
        for row in block["strong_or_name_missing"][:40]:
            why = []
            if row["strong_text"]:
                why.append("效果文本记述")
            if row["name_variant"]:
                why.append("卡名变体")
            lines.append(f"  - {row['name']} / {row['en_name']} | 不在卡池需下载 | {'+'.join(why)} | {row['setcodes']} | {row['ot']}")
        lines.append("")
        for group in nickname_report.get(aid, []):
            lines.append(f"#### 俗称「{group['nickname']}」候选")
            if not group["candidates"]:
                lines.append("- 缓存未命中")
            for c in group["candidates"]:
                lines.append(
                    f"- 查询「{c['query']}」→ {c['name']} / {c['en_name']} | {c['status']} | "
                    f"pool={c['pool_id']} | setcode={c['setcodes']} | {c['ot']} | pw={c['password']}"
                )
            lines.append("")

    lines.append("## 其余 17 套系")
    for row in other17:
        lines.append(
            f"- {row['name']}：other 错分 {row['other_leak_count']}；"
            f"官方本家未入池 {row['missing_official_count']}（其中 OCG {row['missing_official_ocg_count']}）；"
            f"错分示例：{('、'.join(row['other_leak_examples']) or '无')}；"
            f"未入池示例：{('、'.join(row['missing_examples']) or '无')}"
        )
    lines.append("")
    lines.append("## 点名卡精确检索")
    for name, hits in extra_lookup.items():
        lines.append(f"### {name}")
        if not hits:
            lines.append("- 缓存未命中")
        for h in hits:
            status = "不在卡池需下载" if not h["pool_id"] else (
                "已在 other 错分" if h["pool_id"] in other_set else
                f"已在卡池 {h['pool_id']} 归属 {membership.get(h['pool_id']) or ['未归类']}"
            )
            lines.append(f"- {h['name']} / {h['en_name']} | {status} | setcode={h['setcodes']} | {h['ot']} | pw={h['password']}")
        lines.append("")

    (OUT_DIR / "report.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"pool={len(cards)} other={len(other_ids)} misplaced={len(misplaced)} "
          f"setcode_mismatch={len(setcode_mismatch)} missing_cache={len(missing_cache)}")
    print(f"wrote {OUT_DIR / 'report.md'}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
