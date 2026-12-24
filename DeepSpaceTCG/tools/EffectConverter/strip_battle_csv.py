#!/usr/bin/env python3
"""Keep battle_cards.csv as combat stats only."""
from __future__ import annotations

import csv
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PATH = ROOT / "Data" / "battle_cards.csv"
KEEP = [
    "id",
    "category",
    "stage",
    "evolves_from",
    "hp",
    "atk_name",
    "atk_cost",
    "atk_dmg",
    "weakness",
    "retreat_cost",
]


def main() -> None:
    with PATH.open(encoding="utf-8-sig", newline="") as fh:
        rows = list(csv.DictReader(fh))
    with PATH.open("w", encoding="utf-8", newline="") as fh:
        writer = csv.DictWriter(fh, fieldnames=KEEP, lineterminator="\n")
        writer.writeheader()
        for row in rows:
            writer.writerow({key: row.get(key, "") for key in KEEP})
    print(f"stripped {PATH} rows={len(rows)}")


if __name__ == "__main__":
    main()
