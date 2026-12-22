# Deep Space TCG 独立拓展包模板（Mods / 创意工坊 & ModData 双源兼容）

需要启用 `deep_space_tcg` 0.6.53 或更高版本。**推荐所有新拓展包统一使用 `deep_space_tcg_exp_<系列>` 命名**（例如 `deep_space_tcg_exp_sv10`、`deep_space_tcg_exp_sv9`），以便在 Mod 管理器与创意工坊中清晰归类。

## 方式一：正式独立 Mod / Steam 创意工坊（推荐）

将本模板目录复制到游戏 `Mods\deep_space_tcg_exp_<系列>\`（或打包上传至 Steam 创意工坊），保留自带的极简空壳 `DeepSpaceTCG.ExpansionStub.dll`（零 Harmony、零文件/网络 I/O，直接复制复用，无需为每个系列写 C# 代码）：

```text
Mods\deep_space_tcg_exp_<系列>\
  DeepSpaceTCG.ExpansionStub.dll
  manifest.xml            (<ID> 与目录名一致，<Assemblies> 填该空壳 DLL)
  pack_meta.json          ("enabled": true)
  Data/cards.csv
  Data/slots.csv          (仅 reuse_slots: false 时需要)
  Data/FoilMasks/*.png    (可选：本拓展包自有浮雕蒙版，命名为 <完整卡ID>.png 或 <短ID>.png)
  Textures/cards/001.png
  Textures/packs/cover.png
```

重启游戏后，在原生 Mod 管理器中即可独立勾选启停该拓展包。

## 方式二：ModData 本地调试覆盖

开发调试时也可将同结构目录放入：
`%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\ModData\deep_space_tcg\Expansions\<系列id>\`

**多源去重优先级**：`ModData` 本地调试副本（若 `enabled: true`） > 本地 `Mods\` > Steam 创意工坊；同系列 `id` 仅加载最高优先级的一份，低优先级副本自动静默跳过。

## pack_meta.json 与 Data/cards.csv 规范

- `id` 为系列命名空间，仅小写英文字母、数字和下划线（保留 `deep_space_tcg`）。
- `pack_item_id` 须为 `<id>.<token>`（如 `exp_sv10.booster`）；`cover` 与所有卡图路径须以 `Textures/` 开头、使用正斜杠。
- `Data/cards.csv` 表头：`id,name,type,rarity,base_price,weight,texture_path,description`，卡牌 ID 须为 `<id>.<token>`。
- 属性使用 `grass/fire/water/lightning/psychic/fighting/dark/steel/dragon/colorless/other`；`C/U/R/RR/AR/SR/SAR/UR` 8 档每档至少 1 张。
