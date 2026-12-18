# 物质复制器 | Matter Replicator (`v0.1.11`)

**Mod ID**: `matter_replicator`  
**作者**: 自由的海鸥  
**适用游戏**: 《Probably Stolen》（深空当铺：可能是偷的）  
**权限声明**: `<Capabilities />`（零敏感权限，`ModScanner` v4 原生扫描通过）

---

## 一、Mod 简介

> **通过质子级的微观编辑，实现了物品的完美复制，但是极度危险，使用请注意安全。**

**物质复制器（Matter Replicator）** 是一台完全融入《Probably Stolen》原版机制的超科技生产机器：

- **机器占格**：本体 **3×3**（9 格），配备专属 48×48 工业科幻超科技像素图标。
- **违禁等级**：**高危级违禁品（Critical-Level Contraband，等级 4）**。
- **窗口面板**：电池供电槽（支持飞船电网与高能电池）、标准 7 宽十字模组舱（支持原版两阶段模组舱扩容）、**输入槽（Input）**、**5×5 输出区（Output，共 25 格）**、右侧**机器说明书槽（内置《物质复制器说明》）**。
- **购买与解锁**：仅在玩家买断当铺房产（获得房契、`IsPropertyPaid == true`）并解锁原版**超科技走私犯（Hypertech Smuggler）**后，才会在超科技走私犯到访的交易台刷出（基础售价 **`20,000` 信用点**），完整走原版超科技溢价、违禁品加价及交易扣款流程。
- **非消耗式单件模板复制**：放入的物品仅作为扫描模板，复制完成**不会消耗原始物品**；若放入堆叠物，始终按**单件（数量 1）**计算工作量并产出单件复制品。
- **酒类静置力场**：成品酒位于物质复制器的输入槽或 5×5 输出区期间，**暂停每晚陈化与年份增长**；取出至外部容器或柜台后立即恢复正常陈化。

---

## 二、核心机制与数值公式

### 1. 购买与解锁方式
1. 在原版流程中买断当铺房产（`PlayerStore.Instance.IsPropertyPaid == true`），解锁乔·怀尔德网络中的 `Advanced`（高级）页签。
2. 在怀尔德网络中解锁 **超科技走私犯（`HYPERTECH_SMUGGLER`）** 或开启每日服务 **`HYPERTECH_SMUGGLER_SERVICE`**。
3. 超科技走私犯到访时，**物质复制器**（基础售价 `20,000` 信用点，高危级违禁品）以**与原版超科技商品完全相同的等权随机权重**加入原版 5 件商品抽选池（单次到访最多刷出 1 台，不额外增加商品数量，不强制必刷）。

### 2. 可复制与不可复制物品规则
可否复制严格由**物品类型与结构特征**决定，**绝不因高价格拒绝复制**：
- **允许复制**：普通商品、材料、金属锭、药品、食物、种子、成品酒（`WINE_CONTAINER_STATE == 2`）、电子元件、武器、护甲、普通工具等。
- **禁止复制**：
  - 所有机器与舰船系统（`MACHINE`、`machinery`、`STANDARD_MACHINE_TAG`、`SYSTEM_TAG`、`BROKEN_MACHINE_TAG` 等）
  - 所有机器与装备升级模组（`MODULE`、`NODE`、`MODULE_TAG`、`SHIP_MODULE_TAG`、`EQUIPMENT_MODULE_TAG` 等）
  - 所有容器、箱子、背包、腰包、笼子及带内部窗口的物品（`STORAGE`、`CONTAINER_TAG`、`BACKPACK_TAG`、`POUCH_TAG`、`SAFE_TAG`、`contentWindow != null`、`examineWindow != null`，包括空酒瓶和未发酵完的酒瓶）
  - 所有文件、纸张、说明书、证书、合同（`DOCUMENT`、`MACHINE_MANUAL_TAG`、`HANDNOTE_TITLE`、`CERTIFICATE_TAG`、`PERMIT_TAG`）
  - 所有活体生物（角色 `GameCharacterItem`、活鼠/活体动物、活鱼/鱼卵/鱼苗）
  - 所有剧情关键物品、房契、通行证（`IMPORTANT_TAG`、`ACCESS_CARD`、`deed`、`business_permit`、`luxury_supply_crate` 等）

### 3. 工作量与当前实际价值换算公式
每个批次启动时锁定模板**当前真实的单件价值** $P$（调用原版 `item.GetCurrentValue(false, false, false, false, 0L)`，包含物品当前真实单价、葡萄酒已获得的久酿增值、电池电量、液体价值与固有特征加成，不含商人议价、零售溢价或临时市场事件加价；下一批次启动时重新读取模板当前价值）：

$$\text{requiredWork} = \text{clamp}\left(P + 100 \times \left\lfloor \frac{P}{100} \right\rfloor + 1000 \times \left\lfloor \frac{P}{1000} \right\rfloor,\ 1,\ 1\,000\,000\,000\right)$$

- 物品价值每满 `100 Cr` 额外增加 `100` 工作量，每满 `1000 Cr` 再额外增加 `1000` 工作量，两种阶梯加成同时叠加生效（例如 `25 → 25`、`100 → 200`、`220 → 420`、`999 → 1,899`、`1,000 → 3,000`、`1,100 → 3,200`、`2,000 → 6,000`、`5,000 → 15,000`）。
- 所有工作量与进度均采用 64 位整数（`long`）运算与持久化，防止中间数值溢出。
- **`1,000,000,000`（10 亿）是工作量封顶值，不是拒绝复制阈值**：任何合法可复制物品绝不因价格过高被拒绝，超过 10 亿工作量后自动截断封顶为 `1,000,000,000`。
- 每天仅在原版夜间结算时推进一次，即使工作量低于 `100`，仍需经过一次正常夜间结算才可完成。

### 4. 三类原版机器模组效果（支持正负双向影响）
物质复制器完整复用原版 `ModuleHelper` 模组属性汇总，并在机器右侧说明书槽内置《物质复制器说明》文档：
1. **效率（Efficiency，`TOTAL_PERCENTAGE_POWER_BONUS_INT`）**：降低或提高机器运行所需电力（基础耗电 `25`/天，由原版 `ModuleHelper.ApplyBasicModuleEffect` 实时计算，正效率省电、负效率增耗，最低 `1`/天）。供电不足时当晚不推进进度，但保留当前任务与锁定状态。
2. **性能（Performance，`TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT`）**：提高或降低每晚推进的复制工作量（最低 `1`/晚）：
   $$\text{dailyWork} = \max\left(1,\ \left\lfloor \frac{100 \times (100 + \text{performanceBonus})}{100} \right\rfloor\right)$$
   无性能模组时每晚固定推进 `100` 工作量。
3. **质量（Quality，`TOTAL_PERCENTAGE_QUALITY_BONUS_INT`）**：确定性增减单批完成时的复制产出数量（正负对称向零截断，质量影响产出数量，不影响复制品自身品质）：
   $$\text{outputCount} = \max\left(0,\ 1 + \text{trunc}\left(\frac{\text{qualityBonus}}{250}\right)\right)$$
   - 正向每累计 **`+250%`** 质量加成，单批额外复制 `1` 件物品（`+250% → 2`、`+500% → 3`、`+750% → 4`）。
   - 负向每累计 **`-250%`** 质量减益，单批减少 `1` 件物品（`-100% / -249% → 1`、`-250% / -500% → 0`）。
   - **零产出合法**：质量为 `-250%` 时任务仍正常累计工作量、正常消耗电力并完成解锁，仅跳过产物创建。

### 5. 任务锁定、原版输出溢出与右键「切换」取消
- **生产期间锁定**：放入合法模板且机器具备有效供电并正式启动生产任务后，自动通过原版 `MachineHelper.LockModuleInv`（`LOCKED_WORKING_TAG` + `moduleBay.LockInv()`）及 `GeneralHelper.LockItem` + `inputSlot.LockInv()` 锁定输入物品与全部模组；尚未启动或未通电时绝不提前锁定。
- **原版输出与溢出**：任务达到目标工作量后，通过原版 `GraphUtils.EmporiumTryAdd(outputGrid, replica)` 依次放入 `5×5` 输出区并交由原版堆叠/料斗/溢出机制处理，完成后自动解除输入与模组锁定。
- **右键「切换」取消任务**：复制期间右键点击原版「切换（Toggle）」可强制取消当前任务，立即清零进度、清除目标工作量并解除输入与模组锁定，保留原始模板与已有输出物品，返回可自由操作模板与模组的空闲状态（无长期“已停止”状态）。

---

## 三、安装说明

1. 解压发布包 `MatterReplicator-v0.1.9.zip`。
2. 将其中的 `matter_replicator` 文件夹复制到游戏安装目录下的 `Mods` 目录：
   ```text
   F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\matter_replicator\
   ├── manifest.xml
   ├── MatterReplicator.dll
   ├── README.md
   ├── Localization\
   │   ├── en.csv
   │   └── zh.csv
   └── Textures\
       └── Items\
           └── matter_replicator.png
   ```
3. 启动游戏，在主菜单 **Mods** 列表中启用 **物质复制器 | Matter Replicator**。
