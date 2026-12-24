#!/usr/bin/env python3
"""Validate Data/battle_effects.json schema, ops and required defaults."""
from __future__ import annotations

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PATH = ROOT / "Data" / "battle_effects.json"

OPS = {
    "damage",
    "heal",
    "mod_damage",
    "draw",
    "search",
    "switch_self",
    "gust_switch",
    "add_energy",
    "discard_energy",
    "apply_status",
    "coin",
    "if_cond",
}
TRIGGERS = {"on_play", "on_attack", "on_ability"}
STATUSES = {"poison", "sleep", "paralyze", "burn", "confusion"}
DEFAULTS = {
    "__default_pokemon_attack",
    "__default_item",
    "__default_supporter",
    "__default_stadium",
    "__default_energy",
}


def fail(errors: list[str], message: str) -> None:
    errors.append(message)


def check_action(action, path: str, errors: list[str]) -> None:
    if not isinstance(action, dict):
        fail(errors, f"{path}: action must be object")
        return
    op = action.get("op")
    if op not in OPS:
        fail(errors, f"{path}: illegal op {op!r}")
        return
    if op in {"draw", "add_energy", "discard_energy"}:
        count = action.get("count", 1)
        if not isinstance(count, int) or count < 1 or count > 10:
            fail(errors, f"{path}: count out of range")
    if op in {"heal", "mod_damage"}:
        amount = action.get("amount", 0)
        if not isinstance(amount, int) or amount < 0 or amount > 300:
            fail(errors, f"{path}: amount out of range")
    if op == "damage":
        amount = action.get("amount", 0)
        if amount != "attack" and (not isinstance(amount, int) or amount < 0 or amount > 400):
            fail(errors, f"{path}: damage amount invalid")
    if op == "search":
        if action.get("category") not in {None, "pokemon", "item", "supporter", "stadium", "energy"}:
            fail(errors, f"{path}: search category invalid")
    if op == "apply_status" and action.get("status") not in STATUSES:
        fail(errors, f"{path}: status invalid")
    if op == "if_cond" and not action.get("cond"):
        fail(errors, f"{path}: if_cond missing cond")
    for key in ("on_heads", "on_tails", "then", "else"):
        nested = action.get(key)
        if nested is None:
            continue
        if not isinstance(nested, list):
            fail(errors, f"{path}.{key}: must be array")
            continue
        for i, child in enumerate(nested):
            check_action(child, f"{path}.{key}[{i}]", errors)


def main() -> int:
    errors: list[str] = []
    if not PATH.exists():
        print(f"missing {PATH}")
        return 1
    data = json.loads(PATH.read_text(encoding="utf-8"))
    effects = data.get("effects") if isinstance(data, dict) else data
    if not isinstance(effects, list):
        print("effects array missing")
        return 1
    seen = set()
    ids = set()
    for i, entry in enumerate(effects):
        path = f"effects[{i}]"
        if not isinstance(entry, dict):
            fail(errors, f"{path}: must be object")
            continue
        card_id = entry.get("id")
        trigger = entry.get("trigger")
        actions = entry.get("actions")
        if not card_id or not isinstance(card_id, str):
            fail(errors, f"{path}: missing id")
            continue
        if trigger not in TRIGGERS:
            fail(errors, f"{path}: illegal trigger {trigger!r}")
        if not isinstance(actions, list) or not actions:
            fail(errors, f"{path}: actions required")
            continue
        key = (card_id, trigger)
        if key in seen:
            fail(errors, f"{path}: duplicate {card_id}/{trigger}")
        seen.add(key)
        ids.add(card_id)
        for j, action in enumerate(actions):
            check_action(action, f"{path}.actions[{j}]", errors)
    missing = sorted(DEFAULTS - ids)
    if missing:
        fail(errors, "missing defaults: " + ", ".join(missing))
    if errors:
        print(f"FAIL {len(errors)}")
        for item in errors:
            print(item)
        return 1
    print(f"PASS effects={len(effects)} defaults={len(DEFAULTS)} dedicated={len(ids) - len(DEFAULTS)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
