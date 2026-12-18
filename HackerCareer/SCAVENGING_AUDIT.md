# Rev13 原版垃圾场拾荒审计

基线为 Steam Build 26525552，游戏显示 VERSION 100-REV13，Mod API 0.46D。检查了原版 `Assembly-CSharp.dll` 的 IL，并在隔离实机的 `ModHook.OnLootTablesLoaded` 读取注册表。程序集 SHA-256 为 `725CB999D019DFF1FF31BED353C7F9BB8D81A7605A15DE1F80F5A3A6CF7B1D05`。54 条明细保留引擎返回的浮点权重及每个 ID 生成后的英文名称和违禁等级。[物品池明细](SCAVENGING_POOL_REV13.csv) · [实机原始输出](validation/runtime-audit-0.5.0.log)

## 调用链与权重

地图的 `MapUIManager.ScavengeButtonClick` 调用 `ScavHelper.ScavengeDumpingGrounds`，通过原版次数和伤势检查后依次处理轻伤、重伤和厄运。成功分支调用 `GetRandomScavengedItem(ref GameItem)`，然后将结果交给 `RunStats.OnScavengedItems`，并用 `GraphUtils.TryAcceptAll` 放入 `EmporiumEntry.afterhourInventory`。该库存是场景拾取区，玩家带走后才进入随身库存。空间不足仍由原版库存处理。

`TableMaster.Start` 与 `TableGroupMaster.Start` 将场景序列化表送入 `LootRegistry.LoadVanillaTables/LoadVanillaGroups`。`Flatten` 将累计概率的区间宽度转换为权重并乘以 1000。`SpawnDumpingGroundLoot` 按 `dumpingGroundTG` 抽子表，`RollGroup` 再按所选表抽一个物品 ID，交给 `ItemSpawner`。原版子表的名义权重如下，精确值见 CSV。

- 垃圾 `junkTable` 650，材料 `materialTable` 150。
- 一阶模组 `t1moduleTable` 10，二阶模组 `t2moduleTable` 5，工具 `toolTable` 20。
- 日用品 `householdTable` 47.5，简易武器 `makeshiftWeaponTable` 20，包装食品 `packedFoodTable` 47.5，医疗 `dumpingGroundMedical` 50。

每次主表抽取中，子表概率为 `该表有效权重 / 所有子表有效权重之和`，表内物品概率为 `物品权重 / 表内总权重`。将两者相乘。相同 ID 出现多次要相加，例如铅管同时出现在垃圾和简易武器表。地点事件的 `junk_chance` 仅将垃圾表权重乘以 `max(0, 1 + junk_chance / 100)`。这条主抽取路径没有按日期、职业、玩家等级或已搜次数切换物品表的分支。稀有度来自各子表和物品的权重，54 条原版记录实际生成的违禁等级均为 0。原版提供 `ModHelper.RegisterLootTable`、`SpawnFromLootTable` 和带权重回调的 `LootRegistry.RollGroup`，可用现有物品 ID 扩展。

## 次数、伤势和附加掉落

- 每次进入垃圾场由 `DumpingGroundLocation.Arrive → ResetScavenging` 将已用次数归零。地图出门会记录 `lastAfterhourOutingDay`。普通上限为 5，熟练拾荒 +2，谨慎拾荒 −2，残障直接为 0。退行性骨关节炎扣 `floor((游戏日 − 1) / 7)`，若减到 3 以下直接为 0。正常路径再加取整的 `scav_attempts` 地点事件修正，并将上限夹到至少 0。剩余是上限减已用次数。接受的尝试无论空手、受伤或成功都消费一次。原版开发模式有自己的绕过分支。
- 若已用次数为 `n`，轻伤基础检查是 `(5+n)%`，重伤是 `(1+0.25n)%`。随身手电筒将两者减半，地点事件再乘 `1 + injury_chance / 100`。谨慎拾荒或 `injury_immunity > 0` 时两者归零。走原版教程的新档，前 10 次免轻伤检查、前 20 次免重伤检查。计数随每次接受的尝试递减。
- 先检查轻伤，轻伤分支未触发才检查重伤。正幸运值有机会免伤，但本次仍然空手。实际轻伤增加 2 点伤势，重伤增加 5 点，两者都会留下新伤并阻止后续搜索。只有前两个伤害分支都未触发时，才对负幸运值的绝对值做空手判定。幸运值包括角色值、随身彩票和液体幸运加成。若将本次实际生效的轻伤、重伤及厄运检查写作小数 `m, M, b`，进入掉落分支的概率是 `(1−m)(1−M)(1−b)`。
- 成功分支有一次主表抽取。原版还独立判定 3% 的合格背包掉落。先检查 `satchel`，获得或已发现后检查 `kids_backpack`，排除已拥有或已发现的目标。另有独立的 1% 降质磁带和 1% `mouse_trap`。降质磁带由 `CreateUnownedDegradedCassette` 选择，可能返回空。
- 随身有 `screwdriver`、`wire_cutter`、`welder` 时，各自独立有 10% 额外掉落 `nuts_metal`、`wire`、`scrap_metal`。地点的 `loot_double_chance` 加随身 `metal_scanner` 的 `SCAV_SCANNER_DOUBLE_CHANCE` 产生一次可选的第二次主表抽取。扫描器初始 15%，每次升级 +5 个百分点，上限 100%。这些附加判定与每日搜索上限是不同机制。固定的磁带逐项概率取决于当前可选集合。
- `PlayerStore.WriteSlotFile` 原生 ES3 写入 `playerStore`。隔离旧档可直接查到 `scavengingAttempts`、两个教程免伤计数、两个背包发现标志和 `healthData` 内的伤势及新伤标记。带回的物品经原版库存图进入物品存档，场景拾取区的物品还需玩家收取。

## 0.4.0 旧加成

旧版给 `GetRandomScavengedItem(ref GameItem)` 加 Postfix，检查垃圾场和随身已启用义肢，成功抽取后按 `floor(0.4 × R)%`（封顶 100%）追加一次 `SpawnDumpingGroundLoot`。同一个 Postfix 扣完好度并判定报废，归零后清除启用并独立判定轻伤。原版一次成功搜索只调用该带引用参数的方法一次，原版第二次抽奖直接走 `SpawnDumpingGroundLoot`。不过无参重载也会转发到该方法，旧补丁缺少一次真实搜索的作用域，其他直接调用在同一场景也能触发它。

## 0.5.0 参数

- 低频（实际 50–74%）正式参数为常规受伤率 ×0.65。发布开关 `LowTierUsesPerfectScavengingBonus` 默认启用，因此本版临时按完美的常规防伤、稀有度及次数计算。真实等级、价格、违禁状态和硬件风险仍按低频处理。
- 标准（75–99%）常规受伤率 ×1，工具、一阶、二阶子表权重分别 ×1.25、×1.75、×2.5。
- 完美（100%）常规受伤率 ×0.50，同一组权重分别 ×1.50、×2.20、×3.50，有效原版上限 +1。
- 超限（>100%）常规受伤率 ×0.75，同一组权重分别 ×1.75、×3、×5，有效原版上限 +1。每次原版主表抽取优先判定 3% 原版违禁扩展池，再按剩余机会判定 12% 合法扩展池，即每抽 11.64%。其余 85.36% 按已调整的原版权重抽取。原版额外抽取机会和每次抽取产量保留。
- 扩展池中违禁物为 `restricted_chemical`（权重 3）和 `unlicensed_phagimycin_pill`（2），两者在实机目录中均为原版中级违禁（等级 2）。合法池为 `metal_scanner`（2）、`printer_module_metal`（3）、`common_ore`（5）。物品均经原版物品目录生成。
- 每次成功搜索，非超限扣 2 完好度，尚有完好度时有 1% 直接报废概率，报废有 8% 轻伤概率。令 `O = R−100`，超限扣 `4+floor(O/10)`，直接报废率为 `min(100,6+floor(O/2))%`，报废轻伤率为 `min(100,12+floor(O/2))%`。每件实际报废的义肢清除启用，只判一次报废轻伤。常规伤势先走原版的独立分支。
