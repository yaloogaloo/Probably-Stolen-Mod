# DeepSpaceYGO / 深空决斗场

独立游戏王卡牌经营 Mod（基于 DeepSpaceTCG 框架分叉，`v0.1.41`）。

Foil V4 使用人工验收的 Rank 5～7 预设。Rank 6、7 沿用 MSE 20th SER 正交结构，三档共享 jialiang 闪片和独立动态光谱层。Rank 5 银碎沿用 [MSE Secret Foil](https://raw.githubusercontent.com/amarillonmc/MSE201_w_ygos10/master/data/yugioh-series10.mse-style/customfoils/secretfoil.png) 实验 B。R 为 Alpha/97，GB 保留加权方向，Alpha 为 255，方向贴图不含固定彩虹，另采样原图局部色彩。旧生成器会覆盖此纹理。仅供个人本地使用，再分发授权未确认，禁止公开发布纹理、Bundle 或整包。

作者：自由的海鸥  
简介：可以在空间站做一个游戏王卡贩子，开卡包，收藏稀有卡。

## 身份

| 项 | 值 |
|---|---|
| Mod ID | `deep_space_ygo` |
| 程序集 | `DeepSpaceYGO.dll` |
| 安装目录 | `F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_ygo\` |
| 物品前缀 | `deep_space_ygo.card.` / `deep_space_ygo.booster` |
| 稀有度 Tag | `ygo_r_plus`（Rank ≥ 1，即「银字」及以上） |
| 存档键 | `ygo_league.v1` |

## 稀有度显示（Rank 0~7）

| Rank | 显示名 | 备注 |
|---:|---|---|
| 0 | 平卡 | 原平爆并入 |
| 1 | 银字 | |
| 2 | 面闪 | |
| 3 | 金闪 | |
| 4 | 浮雕 | 专属子工艺 CR |
| 5 | 银碎 | 专属子工艺 HR |
| 6 | 红碎 | 20th SER |
| 7 | 金碎 | 25th QCSER；专属子工艺 GR 黄金闪 |

## 卡图 / 卡包下载

```bash
python tools/download_ygo_cards.py --lang zh-CN --limit 1500 --write-decks
python tools/download_ygo_packs.py --force
```

- 卡图元数据：百鸽 YGOCDB；简中图 `cdn.233.momobako.com`
- 卡包封面：Yugipedia `Special:FilePath`（LOB/MRD/SRL/PSV/LON/LOD/IOC/AST）

## 真实罕贵度映射

拆包按「先定 Rank，再从现实发售过该档的卡池抽」：

```bash
python tools/map_real_rarities.py
python tools/map_real_rarities.py --force-fetch   # 强制重拉 YGOPRODeck
```

- 数据源：YGOPRODeck `card_sets.set_rarity`；缓存 `tools/.ygo_cache/ygoprodeck_set_rarities.json`
- 手工覆盖：`Data/real_rarities_override.csv`
- 写出：`Data/cards.csv` 增加 `allowed_ranks`（`0|2|4|6`）；`rarity` 列为最高允许档

## 决斗大赛报名（默认关闭）

`TournamentEntry.EnableTournamentEntry = false`：不注册「报名决斗大赛」恩惠、不显示卡组盒。周刊（Ctrl+J）假数据观赏仍可用。

## 正式掉率

`Data/slots.csv` 已与 `Data/slots.release.csv` 对齐（ppm=1e6）。`Data/slots.test.csv` 仅在 `Data/dev_test.csv` 的 `temp_test_mode=true` 时启用。决斗者卖家权重见 `Economy.cs`。

## Foil Shader（方案 A）

1. 用 Unity **2021.3.45f2** 打开 `UnityFoilBuilder/`，菜单 **Tools → DeepSpaceYGO → Build Foil AssetBundle**。
2. 产出 `Assets/Bundles/ygo_foil.bundle`，Release 构建会拷到 Mod 安装目录。
3. 若 bundle 缺失，运行时自动回退 CPU/uGUI 叠层（见 `YgoFoilFx`）。

## 构建

```bash
dotnet build -c Release
```
