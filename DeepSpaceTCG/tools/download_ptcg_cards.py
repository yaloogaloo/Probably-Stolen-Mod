import csv
import json
import os
import shutil
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path

API_URL = "https://api.pokemontcg.io/v2/cards"
HEADERS = {"User-Agent": "DeepSpaceTCG-CardDownloader/1.0"}

TARGET_DIRS = [
    Path(r"F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_tcg\Textures\cards"),
    Path(r"D:\project\modder\Probably Stolen\DeepSpaceTCG\Textures\cards"),
]
CSV_PATH = Path(r"D:\project\modder\Probably Stolen\DeepSpaceTCG\tools\card_download_map.csv")
PNG_SIG = b"\x89PNG\r\n\x1a\n"
MIN_BYTES = 10 * 1024

TIERS = [
    {
        "label": "C",
        "start": 1,
        "count": 18,
        "queries": [
            'supertype:Pokémon rarity:"Common" set.id:sv3pt5',
            'supertype:Pokémon rarity:"Common" set.series:"Scarlet & Violet"',
        ],
        "prefer": [
            "Pikachu", "Charmander", "Bulbasaur", "Squirtle", "Eevee", "Jigglypuff",
            "Meowth", "Psyduck", "Growlithe", "Poliwag", "Abra", "Machop",
            "Gastly", "Magikarp", "Cubone", "Vulpix", "Oddish", "Geodude",
            "Slowpoke", "Diglett", "Koffing", "Ponyta", "Dratini", "Clefairy",
        ],
    },
    {
        "label": "U",
        "start": 19,
        "count": 14,
        "queries": [
            'rarity:"Uncommon" set.id:sv3pt5',
            'rarity:"Uncommon" set.id:sv1',
            'rarity:"Uncommon" set.series:"Scarlet & Violet"',
        ],
        "prefer": [
            "Charmeleon", "Ivysaur", "Wartortle", "Haunter", "Kadabra", "Dragonair",
            "Snorlax", "Scyther", "Electabuzz", "Magmar", "Ultra Ball", "Rare Candy",
            "Switch", "Nest Ball", "Poliwhirl", "Machoke", "Graveler", "Gloom",
        ],
    },
    {
        "label": "R",
        "start": 33,
        "count": 5,
        "queries": [
            'supertype:Pokémon rarity:"Rare" set.id:sv3pt5',
            'supertype:Pokémon rarity:"Rare Holo"',
        ],
        "prefer": [
            "Gengar", "Dragonite", "Gyarados", "Mewtwo", "Jolteon",
            "Vaporeon", "Flareon", "Snorlax", "Articuno", "Moltres", "Raichu",
        ],
    },
    {
        "label": "RR",
        "start": 38,
        "count": 3,
        "queries": [
            'rarity:"Double Rare" set.id:sv3pt5',
            'rarity:"Double Rare"',
        ],
        "prefer": [
            "Charizard ex", "Mew ex", "Blastoise ex", "Venusaur ex",
            "Alakazam ex", "Zapdos ex", "Pikachu ex", "Gardevoir ex",
        ],
    },
    {
        "label": "SR",
        "start": 41,
        "count": 5,
        "queries": [
            'rarity:"Ultra Rare" (name:Iono OR name:Erika OR name:Giovanni OR name:Miriam OR name:Charizard OR name:Mew OR name:Blastoise OR name:Venusaur OR name:Pikachu OR name:Gardevoir)',
            'rarity:"Ultra Rare"',
        ],
        "prefer": [
            "Charizard ex", "Mew ex", "Iono", "Erika's Invitation",
            "Blastoise ex", "Venusaur ex", "Giovanni's Charisma", "Pikachu ex",
            "Gardevoir ex", "Miriam",
        ],
    },
]

TIERS.extend([
    {
        "label": "SAR",
        "start": 46,
        "count": 3,
        "queries": [
            'set.id:sv3pt5 rarity:"Special Illustration Rare"',
            'set.id:sv8 rarity:"Special Illustration Rare"',
            'set.id:sv8pt5 rarity:"Special Illustration Rare"',
            'set.id:sv4pt5 rarity:"Special Illustration Rare"',
            'set.id:sv3 rarity:"Special Illustration Rare"',
        ],
        "prefer": [
            "Charizard ex", "Pikachu ex", "Umbreon ex", "Sylveon ex", "Espeon ex",
            "Eevee ex", "Mew ex", "Greninja ex", "Gardevoir ex", "Blastoise ex",
        ],
    },
    {
        "label": "UR",
        "start": 49,
        "count": 2,
        "queries": [
            'set.id:sv3 rarity:"Hyper Rare"',
            'set.id:sv8 rarity:"Hyper Rare"',
            'set.id:sv3pt5 rarity:"Hyper Rare"',
            'set.id:sv1 rarity:"Hyper Rare"',
        ],
        "prefer": [
            "Charizard ex", "Pikachu ex", "Mew ex", "Arceus VSTAR",
            "Miraidon ex", "Koraidon ex", "Terapagos ex",
        ],
        "put_top_last": True,
    },
])


def fetch_json(query, page_size=100, retries=3):
    params = urllib.parse.urlencode({"q": query, "pageSize": page_size})
    url = f"{API_URL}?{params}"
    for attempt in range(1, retries + 1):
        try:
            req = urllib.request.Request(url, headers=HEADERS)
            with urllib.request.urlopen(req, timeout=25) as resp:
                return json.loads(resp.read().decode("utf-8")).get("data", [])
        except Exception as e:
            print(f"[WARN] Query retry {attempt}/{retries} failed ({query[:40]}): {e}", flush=True)
            time.sleep(1.5 * attempt)
    return []


def download_image(url, retries=3):
    for attempt in range(1, retries + 1):
        try:
            req = urllib.request.Request(url, headers=HEADERS)
            with urllib.request.urlopen(req, timeout=25) as resp:
                data = resp.read()
            if len(data) > MIN_BYTES and data[:8] == PNG_SIG:
                return data
            print(f"[WARN] Invalid PNG or too small ({len(data)}B) attempt {attempt}: {url}", flush=True)
        except Exception as e:
            print(f"[WARN] Image retry {attempt}/{retries} failed ({url}): {e}", flush=True)
        time.sleep(1.2 * attempt)
    return None


def rank_candidates(cards, prefer_list, used_ids):
    seen = set()
    unique = []
    for c in cards:
        cid = c.get("id")
        imgs = c.get("images") or {}
        if not cid or cid in used_ids or cid in seen:
            continue
        if not (imgs.get("large") or imgs.get("small")):
            continue
        seen.add(cid)
        unique.append(c)

    prefer_lower = [p.lower() for p in prefer_list]
    def score(c):
        name = (c.get("name") or "").lower()
        for idx, pref in enumerate(prefer_lower):
            if name == pref:
                return (0, idx, name)
            if pref in name:
                return (1, idx, name)
        return (2, 999, name)

    unique.sort(key=score)
    return unique


def main():
    for d in TARGET_DIRS:
        d.mkdir(parents=True, exist_ok=True)

    used_ids = set()
    rows = []

    for tier in TIERS:
        label = tier["label"]
        count = tier["count"]
        start = tier["start"]
        print(f"=== Tier {label}: dstcg_{start:03d}..dstcg_{start + count - 1:03d} ===", flush=True)

        pool = []
        for q in tier["queries"]:
            pool.extend(fetch_json(q, page_size=100))
            if len(pool) >= count * 4:
                break

        candidates = rank_candidates(pool, tier["prefer"], used_ids)
        picked = []
        used_names_in_tier = set()

        for pass_idx in range(2):
            for c in candidates:
                if len(picked) >= count:
                    break
                cid = c["id"]
                if cid in used_ids:
                    continue
                cname = (c.get("name") or "").strip()
                if pass_idx == 0 and cname.lower() in used_names_in_tier:
                    continue

                imgs = c.get("images") or {}
                img_url = imgs.get("large") or imgs.get("small")
                data = download_image(img_url)
                if data is None and imgs.get("small") and imgs.get("small") != img_url:
                    img_url = imgs["small"]
                    data = download_image(img_url)
                if data is None:
                    continue

                used_ids.add(cid)
                used_names_in_tier.add(cname.lower())
                picked.append((c, img_url, data))
            if len(picked) >= count:
                break

        if len(picked) < count:
            print(f"[ERROR] Tier {label} only got {len(picked)}/{count} cards!", flush=True)
            sys.exit(1)

        if tier.get("put_top_last") and len(picked) >= 2:
            picked = list(reversed(picked))

        for offset, (c, img_url, data) in enumerate(picked):
            idx = start + offset
            dstcg_id = f"dstcg_{idx:03d}"
            fname = f"{dstcg_id}.png"
            for d in TARGET_DIRS:
                (d / fname).write_bytes(data)

            set_name = (c.get("set") or {}).get("name", "")
            rarity = c.get("rarity", "")
            name = c.get("name", "")
            rows.append({
                "dstcg_id": dstcg_id,
                "pokemon_name": name,
                "set_name": set_name,
                "rarity": rarity,
                "image_url": img_url,
            })
            print(f"  {fname} | {label:3s} | {name} | {set_name} | {rarity} | {len(data)//1024}KB", flush=True)

    with CSV_PATH.open("w", newline="", encoding="utf-8-sig") as f:
        writer = csv.DictWriter(f, fieldnames=["dstcg_id", "pokemon_name", "set_name", "rarity", "image_url"])
        writer.writeheader()
        writer.writerows(rows)

    print(f"DONE: {len(rows)} cards saved. CSV: {CSV_PATH}", flush=True)


if __name__ == "__main__":
    main()
