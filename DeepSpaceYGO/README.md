# DeepSpaceYGO / 深空决斗场

独立游戏王卡牌经营 Mod（基于 DeepSpaceTCG 框架分叉，`v0.1.84`）。

Rank 2～7 共用已验收的上游罕贵度着色器移植。Rank 5/6/7 另有数据驱动的特别印刷：全息、彩虹闪、星闪。基础 Rank 不变。Rank 0～1 仍走原正式箔膜。R 为 Alpha/97，GB 保留加权方向，Alpha 为 255，方向贴图不含固定彩虹，另采样原图局部色彩。旧生成器会覆盖此纹理。仅供个人本地使用，再分发授权未确认，禁止公开发布纹理、Bundle 或整包。

作者：自由的海鸥  
简介：可以在空间站做一个游戏王卡贩子，开卡包，收藏稀有卡。

## 身份

| 项 | 值 |
|---|---|
| Mod ID | `deep_space_ygo` |
| 程序集 | `DeepSpaceYGO.dll` |
| 安装目录 | `F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_ygo\` |
| 物品前缀 | `deep_space_ygo.card.` / `deep_space_ygo.booster` / `deep_space_ygo.lucky_card` |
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
| 5 | 银碎 | 常规 SER；特别版全息 |
| 6 | 红碎 | 常规 20th SER；特别版彩虹闪 |
| 7 | 金碎 | 常规 GScR；特别版星闪 |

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
python tools/sync_ocg_rarities.py
python tools/sync_ocg_rarities.py --force-fetch   # 强制重拉 Yugipedia
```

- 数据源：Yugipedia 密码跳转与各卡 `jp_sets`（日本 OCG 实卡发行记录）；缓存 `tools/.ygo_cache/yugipedia_jp_sets.json`
- 核验报告：`tools/ocg_rarity_report.md`
- 写出：`Data/cards.csv` 的 `allowed_ranks`；`rarity` 列为最高允许档

## 决斗大赛报名（默认关闭）

`TournamentEntry.EnableTournamentEntry = false`：不注册「报名决斗大赛」恩惠、不显示卡组盒。周刊（Ctrl+J）假数据观赏仍可用。

## 正式掉率

`Data/slots.csv` 已与 `Data/slots.release.csv` 对齐（ppm=1e6）。`Data/slots.test.csv` 仅在 `Data/dev_test.csv` 的 `temp_test_mode=true` 时启用。决斗者卖家权重见 `Economy.cs`。

## Foil Shader（方案 A）

1. 用 Unity **2021.3.45f2** 打开 `UnityFoilBuilder/`，菜单 **Tools → DeepSpaceYGO → Build Foil AssetBundle**。
2. 产出 `Assets/Bundles/ygo_foil.bundle`，Release 构建会拷到 Mod 安装目录。
3. 若 bundle 缺失，运行时自动回退 CPU/uGUI 叠层（见 `YgoFoilFx`）。

## 九十九游马

普通柜台访客，立绘 `Textures/npc/yuma_tsukumo.png`（288×211）。开场会报出本次预算。仅在该访客来访期间使用专属立绘；其他访客仍走原版立绘。

## 武藤游戏

普通柜台访客，立绘 `Textures/npcs/yugi_muto.png`（288×211）。收购任意游戏王单卡，不收卡包、工具和非游戏王杂物；禁卡拒收。黑魔导套系单卡按基础收购倍率叠加 +40 个百分点。预算对齐卡牌情怀党（500～1500）。仅在该访客来访期间使用专属立绘。

## 卡牌战力党

`Role.Fighter` 仍保留枚举值，避免旧存档反序列化错位；读档时映射为卡牌情怀党。战力党不进入随机访客池，权重为 0。

## 禁卡收购

除「上层区卡牌收集党」在配置中明确高价收购禁卡外，其余访客一律拒收禁卡。

## 海马濑人

上层区访客，立绘 `Textures/npc/kaiba.png`（288×211）。海马濑人按上层区访客模板生成，不进入普通卡牌访客池；按固定总价采购一张面闪及以上、达到本次攻击力要求的通常或效果怪兽，并可能追加魔法或陷阱卡。调试菜单 Spawn → `YGO Kaiba` 可将海马濑人排到下一位，并使用同一套正式采购订单。

## 幸运卡片

`deep_space_ygo.lucky_card` 是 `TOOL` 工具，不是游戏王卡牌。装备后可点选或框选背包/柜台中的 YGO 卡包批量拆开，跳过撕包动画并弹出与正常拆包相同的 5 张卡展示页；每张卡只 Roll 一次，结算稀有度、单价和总价值与入册/入包结果一致。

幸运卡片累计成功拆包达到末尾连续零节点时，下一包获得一次性罕贵度与特殊印刷权重加成：恰好两个零为第一档 ×1.25，恰好三个零为第二档 ×1.50，至少四个零为第三档 ×1.75。达到节点的当前包不提前获得奖励；普通拆包不消耗该奖励。

拆包揭晓时先把卡牌写入卡册或生成到背包/柜台，再消耗卡包。揭晓盘「×」与 ESC 只把已入册卡牌移回背包；无卡册时点「加入卡册」直接按已交付结果散落关窗，不再弹窗。实体卡精灵按该张印刷罕贵度生成；平卡与银字不保留高罕光晕。箔膜资源在素材就绪和进店后预热。

获取方式：导师开场赠送卡册、导师笔记和幸运卡片；原版拾荒工具商/杂货访客按剪线钳同类概率出售（材料商 15%、综合商 15%），并进入 `toolTable`。基础价格 180。

## 构建

```bash
dotnet build -c Release
```
