#!/usr/bin/env python3
"""Offline converter: battle_cards effect templates + card text -> battle_effects.json."""
from __future__ import annotations

import csv
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DATA = ROOT / "Data"
OUT = DATA / "battle_effects.json"
FAILED = Path(__file__).resolve().parent / "failed.log"
CARDS_CSV = DATA / "cards.csv"
BATTLE_CSV = DATA / "battle_cards.csv"
NAMES = DATA / "i18n" / "zh-CN" / "cards.json"

DEFAULTS = [
    {
        "id": "__default_pokemon_attack",
        "trigger": "on_attack",
        "actions": [{"op": "damage", "target": "foe_active", "amount": "attack"}],
    },
    {"id": "__default_item", "trigger": "on_play", "actions": [{"op": "draw", "count": 1}]},
    {"id": "__default_supporter", "trigger": "on_play", "actions": [{"op": "draw", "count": 1}]},
    {"id": "__default_stadium", "trigger": "on_play", "actions": [{"op": "draw", "count": 1}]},
    {
        "id": "__default_energy",
        "trigger": "on_play",
        "actions": [{"op": "add_energy", "count": 1, "target": "self_best"}],
    },
]

KEY_MAP = {
    "draw_n": lambda val: [{"op": "draw", "count": max(1, val)}],
    "search_basic": lambda val: [{"op": "search", "category": "pokemon", "stage": "basic"}],
    "search_evo": lambda val: [{"op": "search", "category": "pokemon", "stage": "evo"}],
    "heal_n": lambda val: [{"op": "heal", "amount": max(1, val), "target": "self_heal"}],
    "gust_switch": lambda val: [{"op": "gust_switch"}],
    "switch_self": lambda val: [{"op": "switch_self"}],
    "energy_attach": lambda val: [{"op": "add_energy", "count": max(1, val), "target": "self_best"}],
    "damage_boost": lambda val: [{"op": "mod_damage", "amount": max(1, val)}],
}

TEXT_RULES = [
    (re.compile(r"抽\s*(\d+)\s*张"), lambda m: [{"op": "draw", "count": int(m.group(1))}]),
    (re.compile(r"回复\s*(\d+)"), lambda m: [{"op": "heal", "amount": int(m.group(1)), "target": "self_heal"}]),
    (re.compile(r"检索.*基本|找出.*基本"), lambda m: [{"op": "search", "category": "pokemon", "stage": "basic"}]),
    (re.compile(r"检索.*进化|找出.*进化"), lambda m: [{"op": "search", "category": "pokemon", "stage": "evo"}]),
    (re.compile(r"互换|替换.*战斗"), lambda m: [{"op": "switch_self"}]),
    (re.compile(r"拉上|拖上|强制.*互换"), lambda m: [{"op": "gust_switch"}]),
    (re.compile(r"增加\s*(\d+)\s*伤害|伤害\s*\+\s*(\d+)"), lambda m: [{"op": "mod_damage", "amount": int(m.group(1) or m.group(2))}]),
    (re.compile(r"掷硬币|抛硬币"), lambda m: [{"op": "coin", "on_heads": [{"op": "draw", "count": 1}], "on_tails": []}]),
    (re.compile(r"中毒"), lambda m: [{"op": "apply_status", "status": "poison", "target": "foe_active"}]),
    (re.compile(r"睡眠"), lambda m: [{"op": "apply_status", "status": "sleep", "target": "foe_active"}]),
    (re.compile(r"麻痹"), lambda m: [{"op": "apply_status", "status": "paralyze", "target": "foe_active"}]),
    (re.compile(r"灼伤"), lambda m: [{"op": "apply_status", "status": "burn", "target": "foe_active"}]),
    (re.compile(r"混乱"), lambda m: [{"op": "apply_status", "status": "confusion", "target": "foe_active"}]),
]


def load_names() -> dict[str, str]:
    if not NAMES.exists():
        return {}
    data = json.loads(NAMES.read_text(encoding="utf-8"))
    return {k: v for k, v in data.items() if isinstance(v, str) and "." not in k}


def convert_from_key(effect_key: str, effect_val: int):
    factory = KEY_MAP.get(effect_key)
    if factory is None:
        return None
    return factory(effect_val)


def convert_from_text(text: str):
    if not text:
        return None
    for pattern, factory in TEXT_RULES:
        match = pattern.search(text)
        if match:
            return factory(match)
    return None


def trigger_for(category: str) -> str:
    return "on_attack" if category == "pokemon" else "on_play"


def main() -> int:
    names = load_names()
    descriptions = {}
    with CARDS_CSV.open(encoding="utf-8-sig", newline="") as fh:
        for row in csv.DictReader(fh):
            descriptions[row["id"]] = (row.get("description") or "").strip()

    effects = list(DEFAULTS)
    failed = []
    dedicated = 0
    with BATTLE_CSV.open(encoding="utf-8-sig", newline="") as fh:
        reader = csv.DictReader(fh)
        fieldnames = reader.fieldnames or []
        has_legacy = "effect_key" in fieldnames
        for row in reader:
            card_id = (row.get("id") or "").strip()
            category = (row.get("category") or "").strip()
            if not card_id:
                continue
            actions = None
            if has_legacy:
                key = (row.get("effect_key") or "").strip()
                val = int(row.get("effect_val") or 0)
                if key:
                    actions = convert_from_key(key, val)
                    if actions is None:
                        failed.append(f"{card_id}\tunsupported effect_key {key}")
                        continue
            if actions is None:
                text = " ".join(
                    part for part in (names.get(card_id, ""), descriptions.get(card_id, "")) if part
                )
                if category != "pokemon":
                    actions = convert_from_text(text)
                    if actions is None and category in {"item", "supporter", "stadium", "energy"}:
                        # Trainers without a dedicated parse still receive a dedicated default clone
                        # so every configured trainer has an explicit DSL row.
                        default_id = {
                            "item": "__default_item",
                            "supporter": "__default_supporter",
                            "stadium": "__default_stadium",
                            "energy": "__default_energy",
                        }[category]
                        actions = next(item["actions"] for item in DEFAULTS if item["id"] == default_id)
                elif convert_from_text(text):
                    actions = convert_from_text(text)
            if not actions:
                continue
            effects.append(
                {
                    "id": card_id,
                    "trigger": trigger_for(category),
                    "actions": actions,
                }
            )
            dedicated += 1

    OUT.write_text(json.dumps({"effects": effects}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    FAILED.write_text("\n".join(failed) + ("\n" if failed else ""), encoding="utf-8")
    print(f"wrote {OUT} dedicated={dedicated} defaults={len(DEFAULTS)} failed={len(failed)}")
    return 0 if not failed else 1


if __name__ == "__main__":
    raise SystemExit(main())
