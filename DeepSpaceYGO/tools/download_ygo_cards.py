#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
DeepSpaceYGO 卡图 / 元数据下载器

数据源（公开）：
  - 元数据：百鸽 YGOCDB  https://ygocdb.com/api/v0/cards.zip  （含简中名 sc_name）
  - 卡图 CDN：
      zh-CN 优先  https://cdn.233.momobako.com/ygoimg/sc/{password}.jpg|.webp
      回退        https://cdn.233.momobako.com/ygopro/pics/{password}.jpg
      zh-TW 优先  ygopro 卡图（公开库无稳定繁中官方图源时回退），名称优先 cn_name

输出（与 Mod 加载约定对齐）：
  - DeepSpaceYGO/card_download_map_zh.csv
  - DeepSpaceYGO/Data/cards.csv
  - DeepSpaceYGO/Data/decks.json  （可选，--write-decks）
  - DeepSpaceYGO/Textures/cards/ygo_XXX.jpg|png

用法示例：
  python tools/download_ygo_cards.py --lang zh-CN --limit 200
  python tools/download_ygo_cards.py --lang zh-TW --limit 80 --delay 0.35
  python tools/download_ygo_cards.py --lang zh-CN --limit 40 --write-decks

已存在且体积合格的图片会跳过（断点续传）。
"""

from __future__ import annotations

import argparse
import csv
import io
import json
import random
import sys
import time
import zipfile
from pathlib import Path

try:
    import requests
except ImportError:  # pragma: no cover
    print("需要 requests：pip install requests", file=sys.stderr)
    raise

try:
    from PIL import Image
except ImportError:  # pragma: no cover
    Image = None

ROOT = Path(__file__).resolve().parents[1]
CACHE_DIR = ROOT / "tools" / ".ygo_cache"
CARDS_ZIP_URL = "https://ygocdb.com/api/v0/cards.zip"
UA = {"User-Agent": "DeepSpaceYGO-CardDownloader/0.1"}

# 内部 Rank 0..7 对应中文显示名（严禁重排）
GRADES = ["平卡", "平爆", "银字", "面闪", "金闪", "浮雕", "银碎", "红碎"]
# 默认配额：保证每档都有足够数量，limit 小时按比例裁剪
DEFAULT_QUOTA = {
    "平卡": 150,
    "平爆": 100,
    "银字": 80,
    "面闪": 60,
    "金闪": 45,
    "浮雕": 30,
    "银碎": 20,
    "红碎": 15,
}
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
ATTR_MAP = {
    0x1: "地",
    0x2: "水",
    0x4: "炎",
    0x8: "风",
    0x10: "光",
    0x20: "暗",
    0x40: "神",
}
# YGOPro type bits（简化）
TYPE_MONSTER = 0x1
TYPE_SPELL = 0x2
TYPE_TRAP = 0x4


def safe_name(text: str) -> str:
    text = (text or "").replace(",", "，").replace("\n", " ").replace("\r", " ").strip()
    return text or "未知名"


def attr_char(data: dict) -> str:
    t = int(data.get("type") or 0)
    if t & TYPE_SPELL:
        return "魔"
    if t & TYPE_TRAP:
        return "罠"
    if not (t & TYPE_MONSTER):
        return "无"
    return ATTR_MAP.get(int(data.get("attribute") or 0), "无")


def level_of(data: dict) -> int:
    # 灵摆等卡片 level 字段可能打包，低 8 位仍是星级
    return int(data.get("level") or 0) & 0xFF


def pick_name(card: dict, lang: str) -> str:
    if lang == "zh-TW":
        for key in ("cn_name", "cnocg_n", "nwbbs_n", "sc_name", "md_name", "en_name"):
            if card.get(key):
                return safe_name(card[key])
    for key in ("sc_name", "md_name", "cn_name", "nwbbs_n", "en_name"):
        if card.get(key):
            return safe_name(card[key])
    return "未知名"


def image_candidates(password: int, lang: str) -> list[str]:
    p = str(password)
    urls = []
    if lang == "zh-CN":
        # 简中官方图以 webp 为主；jpg 常 404，放后面。
        urls.extend(
            [
                f"https://cdn.233.momobako.com/ygoimg/sc/{p}.webp",
                f"https://cdn.233.momobako.com/ygoimg/sc/{p}.jpg",
            ]
        )
    urls.append(f"https://cdn.233.momobako.com/ygopro/pics/{p}.jpg")
    return urls


def fetch_catalog(session: requests.Session, force: bool = False) -> dict:
    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    json_path = CACHE_DIR / "cards.json"
    if json_path.exists() and not force:
        print(f"[cache] 使用本地 {json_path}")
        return json.loads(json_path.read_text(encoding="utf-8"))

    print(f"[download] {CARDS_ZIP_URL}")
    resp = session.get(CARDS_ZIP_URL, timeout=120)
    resp.raise_for_status()
    with zipfile.ZipFile(io.BytesIO(resp.content)) as zf:
        name = next(n for n in zf.namelist() if n.endswith(".json"))
        raw = zf.read(name)
    json_path.write_bytes(raw)
    print(f"[cache] 写入 {json_path} ({len(raw)} bytes)")
    return json.loads(raw.decode("utf-8"))


def score_card(card: dict) -> float:
    """粗略热度：知名系列 / 高攻 / 效果怪优先，用于挑测试卡。"""
    data = card.get("data") or {}
    name = " ".join(
        str(card.get(k) or "")
        for k in ("sc_name", "cn_name", "en_name", "jp_name")
    )
    score = 0.0
    for kw, w in (
        ("青眼", 50),
        ("黑魔导", 45),
        ("黑暗大法师", 40),
        ("真红眼", 40),
        ("元素英雄", 35),
        ("英雄", 10),
        ("龙", 5),
        ("Blue-Eyes", 50),
        ("Dark Magician", 45),
        ("Red-Eyes", 40),
    ):
        if kw in name:
            score += w
    atk = int(data.get("atk") or 0)
    if atk >= 3000:
        score += 20
    elif atk >= 2500:
        score += 12
    elif atk >= 2000:
        score += 6
    t = int(data.get("type") or 0)
    if t & TYPE_MONSTER:
        score += 3
    return score


def distribute_quota(limit: int) -> dict[str, int]:
    """按 DEFAULT_QUOTA 比例缩放至 limit（可放大也可缩小），每档至少 1。"""
    total = sum(DEFAULT_QUOTA.values())
    if limit <= 0:
        return dict(DEFAULT_QUOTA)
    if limit == total:
        return dict(DEFAULT_QUOTA)
    raw = {g: max(1, int(round(DEFAULT_QUOTA[g] * limit / total))) for g in GRADES}
    # 修正总和到恰好 limit
    while sum(raw.values()) > limit:
        g = max(raw, key=lambda k: raw[k])
        if raw[g] > 1:
            raw[g] -= 1
        else:
            break
    while sum(raw.values()) < limit:
        g = max(DEFAULT_QUOTA, key=lambda k: DEFAULT_QUOTA[k] / max(1, raw[k]))
        raw[g] += 1
    return raw


def load_existing_map(map_path: Path) -> list[dict]:
    if not map_path.exists():
        return []
    with map_path.open(encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f))


def max_local_seq(existing_ids: set[str]) -> int:
    mx = 0
    for cid in existing_ids:
        if not cid.startswith("ygo_"):
            continue
        try:
            mx = max(mx, int(cid[4:]))
        except ValueError:
            continue
    return mx


def map_row_to_card_row(row: dict, seq_hint: int = 0) -> dict:
    grade = row["rarity"]
    try:
        seq = int(str(row.get("ygo_id", "0")).split("_")[-1])
    except ValueError:
        seq = seq_hint
    return {
        "id": row["ygo_id"],
        "name": row["cn_name"],
        "type": row.get("type") or "无",
        "rarity": grade,
        "base_price": BASE_PRICE.get(grade, 8) + (seq % 7),
        "weight": 100,
        "texture_path": f"Textures/cards/{row['image_file']}",
        "description": f"ATK{row.get('atk', 0)}/DEF{row.get('def', 0)}/Lv{row.get('level', 0)}",
    }


def assign_rarity(cards: list[dict], quota: dict[str, int]) -> list[tuple[str, dict]]:
    ranked = sorted(cards, key=score_card, reverse=True)
    assigned: list[tuple[str, dict]] = []
    used = set()
    # 高稀有度先填高分卡
    for grade in reversed(GRADES):
        need = quota[grade]
        if need <= 0:
            continue
        for card in ranked:
            cid = card.get("id")
            if cid in used:
                continue
            used.add(cid)
            assigned.append((grade, card))
            need -= 1
            if need <= 0:
                break
    return assigned


def save_image(content: bytes, dest: Path) -> str:
    """保存为 jpg/png；webp 转 jpg。返回相对 Textures 路径所用扩展名文件名。"""
    dest.parent.mkdir(parents=True, exist_ok=True)
    header = content[:12]
    if header.startswith(b"\xff\xd8\xff"):
        path = dest.with_suffix(".jpg")
        path.write_bytes(content)
        return path.name
    if header.startswith(b"\x89PNG\r\n\x1a\n"):
        path = dest.with_suffix(".png")
        path.write_bytes(content)
        return path.name
    if Image is not None:
        try:
            img = Image.open(io.BytesIO(content)).convert("RGB")
            path = dest.with_suffix(".jpg")
            img.save(path, format="JPEG", quality=90)
            return path.name
        except Exception as ex:  # noqa: BLE001
            print(f"[warn] 图片转换失败 {dest.stem}: {ex}")
    # 无法识别则跳过
    raise ValueError("unsupported image format")


def download_image(session: requests.Session, password: int, lang: str, dest_stem: Path, delay: float) -> tuple[str, str] | None:
    """返回 (filename, url) 或 None。"""
    for url in image_candidates(password, lang):
        existing = None
        for ext in (".jpg", ".png", ".jpeg"):
            p = dest_stem.with_suffix(ext)
            if p.exists() and p.stat().st_size >= 2048:
                existing = p
                break
        if existing is not None:
            return existing.name, url
        try:
            time.sleep(max(0.0, delay))
            r = session.get(url, timeout=30)
            if r.status_code != 200 or len(r.content) < 1024:
                print(f"[skip] HTTP {r.status_code} / small body: {url}")
                continue
            name = save_image(r.content, dest_stem)
            print(f"[ok] {name} <- {url}")
            return name, url
        except Exception as ex:  # noqa: BLE001
            print(f"[skip] {url}: {ex}")
    return None


def write_decks(card_ids: list[str], names: dict[str, str], out_json: Path) -> None:
    """用当前卡池拼 4 套合规预设（各 20 张、≥12 异名、同名≤2）。"""
    if len(card_ids) < 40:
        print("[warn] 卡池过小，跳过 decks.json 生成")
        return
    rng = random.Random(20251219)
    pool = list(card_ids)
    decks = []
    archetypes = ["青眼传说", "黑魔导学院", "真红眼巢穴", "元素宇宙"]
    for i, arch in enumerate(archetypes):
        rng.shuffle(pool)
        picks = []
        name_count: dict[str, int] = {}
        for cid in pool:
            n = names.get(cid, cid)
            if name_count.get(n, 0) >= 2:
                continue
            name_count[n] = name_count.get(n, 0) + 1
            picks.append(cid)
            if len(picks) == 20:
                break
        if len(picks) < 20 or len(name_count) < 12:
            print(f"[warn] 无法为 {arch} 凑满合法卡组")
            continue
        top = sorted(name_count.items(), key=lambda x: -x[1])[:3]
        summary = "、".join(f"{n} ×{c}" for n, c in top)
        decks.append(
            {
                "deck_id": f"ygo_preset_{i+1}",
                "name": arch,
                "archetype": arch,
                "tier_weight": round(1.1 + i * 0.03, 2),
                "core_cards": picks,
                "key_cards_summary": summary,
                "source": "DeepSpaceYGO auto",
            }
        )
    if len(decks) < 4:
        print("[warn] 预设不足 4 套，未写入 decks.json")
        return
    # 两两异名合计校验
    for a in decks:
        for b in decks:
            if a is b:
                continue
            names_ab = {names[c] for c in a["core_cards"] + b["core_cards"]}
            if len(names_ab) < 22:
                # 轻微打散：从全局池补异名
                print(f"[warn] {a['deck_id']} vs {b['deck_id']} 异名不足，仍写入（运行时 Validate 可能回退 ReserveDecks）")
    out_json.write_text(json.dumps({"decks": decks}, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"[write] {out_json} ({len(decks)} decks)")


def main() -> int:
    ap = argparse.ArgumentParser(description="Download Yu-Gi-Oh CN/TW card art + metadata for DeepSpaceYGO")
    ap.add_argument("--lang", choices=("zh-CN", "zh-TW"), default="zh-CN")
    ap.add_argument("--limit", type=int, default=200, help="最多收录卡牌数（按 8 档配额分配）")
    ap.add_argument("--delay", type=float, default=0.25, help="请求间隔秒，降低封禁风险")
    ap.add_argument("--force-catalog", action="store_true", help="强制重新下载 cards.zip")
    ap.add_argument("--write-decks", action="store_true", help="根据本次卡池重写 Data/decks.json")
    ap.add_argument("--seed", type=int, default=42)
    args = ap.parse_args()

    random.seed(args.seed)
    session = requests.Session()
    session.headers.update(UA)

    catalog = fetch_catalog(session, force=args.force_catalog)
    cards = [c for c in catalog.values() if isinstance(c, dict) and c.get("id")]
    print(f"[catalog] {len(cards)} cards")

    quota = distribute_quota(args.limit)
    print("[quota]", quota, "sum=", sum(quota.values()))

    map_path = ROOT / "card_download_map_zh.csv"
    existing_map = load_existing_map(map_path)
    tex_dir = ROOT / "Textures" / "cards"
    tex_dir.mkdir(parents=True, exist_ok=True)

    # 断点续传：保留已有 password→文件 绑定与稀有度，只补齐差额
    map_rows: list[dict] = []
    used_passwords: set[int] = set()
    existing_ids: set[str] = set()
    have = {g: 0 for g in GRADES}
    for row in existing_map:
        try:
            pw = int(row.get("password") or 0)
        except ValueError:
            pw = 0
        img = row.get("image_file") or ""
        img_path = tex_dir / img if img else None
        if pw <= 0 or not img_path or not img_path.exists() or img_path.stat().st_size < 2048:
            continue
        grade = row.get("rarity") or "平卡"
        if grade not in have:
            grade = "平卡"
            row = dict(row)
            row["rarity"] = grade
        map_rows.append(row)
        used_passwords.add(pw)
        existing_ids.add(row["ygo_id"])
        have[grade] += 1
    print(f"[resume] kept {len(map_rows)} existing cards; have={have}")

    need_quota = {g: max(0, quota[g] - have[g]) for g in GRADES}
    print("[need]", need_quota, "sum=", sum(need_quota.values()))
    remaining_cards = [c for c in cards if int(c.get("id") or 0) not in used_passwords]
    assigned = assign_rarity(remaining_cards, need_quota)
    print(f"[assign] {len(assigned)} new selected")

    card_rows = [map_row_to_card_row(r) for r in map_rows]
    id_to_name: dict[str, str] = {r["ygo_id"]: r["cn_name"] for r in map_rows}
    seq = max_local_seq(existing_ids)

    for grade, card in assigned:
        password = int(card["id"])
        seq += 1
        local_id = f"ygo_{seq:03d}"
        while local_id in existing_ids:
            seq += 1
            local_id = f"ygo_{seq:03d}"
        cn = pick_name(card, args.lang)
        data = card.get("data") or {}
        atk = int(data.get("atk") or 0)
        defense = int(data.get("def") or 0)
        level = level_of(data)
        typ = attr_char(data)
        set_name = "百鸽YGOCDB"
        dest = tex_dir / local_id
        got = download_image(session, password, args.lang, dest, args.delay)
        if got is None:
            print(f"[miss] {local_id} password={password} {cn}")
            continue
        filename, url = got
        row = {
            "ygo_id": local_id,
            "cn_name": cn,
            "set_name": set_name,
            "rarity": grade,
            "atk": atk,
            "def": defense,
            "level": level,
            "type": typ,
            "password": password,
            "image_file": filename,
            "image_url": url,
        }
        map_rows.append(row)
        card_rows.append(map_row_to_card_row(row, seq))
        id_to_name[local_id] = cn
        existing_ids.add(local_id)
        have[grade] += 1

    # 保证每档至少一张：若缺档则失败提示
    missing = [g for g, n in have.items() if n == 0]
    if missing:
        print(f"[error] 卡池缺档 {missing}，请提高 --limit 或检查网络", file=sys.stderr)
        return 2
    with map_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(
            f,
            fieldnames=[
                "ygo_id",
                "cn_name",
                "set_name",
                "rarity",
                "atk",
                "def",
                "level",
                "type",
                "password",
                "image_file",
                "image_url",
            ],
        )
        w.writeheader()
        w.writerows(map_rows)
    print(f"[write] {map_path} ({len(map_rows)} rows)")

    cards_csv = ROOT / "Data" / "cards.csv"
    with cards_csv.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(
            f,
            fieldnames=["id", "name", "type", "rarity", "base_price", "weight", "texture_path", "description"],
        )
        w.writeheader()
        w.writerows(card_rows)
    print(f"[write] {cards_csv} ({len(card_rows)} cards)")

    if args.write_decks:
        write_decks([r["id"] for r in card_rows], id_to_name, ROOT / "Data" / "decks.json")

    print("[done] lang=", args.lang, "cards=", len(card_rows))
    return 0


if __name__ == "__main__":
    sys.exit(main())
