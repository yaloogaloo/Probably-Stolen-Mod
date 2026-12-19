import csv
import json
from collections import Counter
from pathlib import Path

root = Path(__file__).resolve().parents[1]
cards = {r["id"]: r["name"] for r in csv.DictReader((root / "Data" / "cards.csv").open(encoding="utf-8"))}
decks = json.loads((root / "Data" / "decks.json").read_text(encoding="utf-8"))["decks"]
print("decks", len(decks), "cards", len(cards))
ok = True
for d in decks:
    ids = d["core_cards"]
    names = [cards[i] for i in ids]
    c = Counter(names)
    if len(ids) != 20:
        print("len", d["deck_id"], len(ids))
        ok = False
    if len(set(names)) < 12:
        print("distinct", d["deck_id"], len(set(names)))
        ok = False
    if any(v > 2 for v in c.values()):
        print("copies", d["deck_id"], dict(c))
        ok = False
for a in decks:
    for b in decks:
        if a is b:
            continue
        names = {cards[i] for i in a["core_cards"] + b["core_cards"]}
        if len(names) < 22:
            print("pair", a["deck_id"], b["deck_id"], len(names))
            ok = False
print("OK" if ok else "FAIL")

lines = [
    "namespace DeepSpaceYGO",
    "{",
    "    // Auto-synced from Data/decks.json for corrupt-JSON recovery.",
    "    internal static class ReserveDecks",
    "    {",
    "        public static Deck[] Create() => new Deck[]",
    "        {",
]
for d in decks:
    cards_arr = ",".join(f'"{x}"' for x in d["core_cards"])
    lines.append(
        "            new Deck { "
        f'deck_id="{d["deck_id"]}", name="{d["name"]}", archetype="{d["archetype"]}", '
        f'tier_weight={d["tier_weight"]}f, core_cards=new[]{{{cards_arr}}}, '
        f'key_cards_summary="{d["key_cards_summary"]}", source="{d["source"]}" '
        "},"
    )
lines += ["        };", "    }", "}", ""]
(root / "ReserveDecks.cs").write_text("\n".join(lines), encoding="utf-8")
print("wrote ReserveDecks.cs")
