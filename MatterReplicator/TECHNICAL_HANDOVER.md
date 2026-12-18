# 物质复制器 (Matter Replicator) 技术接管报告

本报告基于本地实际安装的游戏程序集与官方 Modding 仓库文档完成，作为「物质复制器 Matter Replicator」正式开发的技术基线参考。

---

## 1. 本地实际游戏版本与程序集位置

- **游戏安装根目录**：`F:\SteamLibrary\steamapps\common\Probably Stolen`（包含 `Probably Stolen.exe` 与 `dev.txt`）
- **原版程序集目录**：`F:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed`
  - 核心程序集：`Assembly-CSharp.dll`、`Assembly-CSharp-firstpass.dll`、`0Harmony.dll`、`DseCecil.dll`、`UnityEngine.CoreModule.dll`、`UnityEngine.UI.dll`、`Newtonsoft.Json.dll`
- **实际游戏版本**：
  - `PlayerStore.VERSION_NUMBER` 常量值为 `"VERSION 100-Rev13"`。
  - `ModScanner.VERSION` 为 `4`（包含 `ModReflect` 等 2026-11-08 更新内容，但尚未更新至 GitHub `main` 分支 11-09 记载的 `100-Rev14` beta 分支，故不存在 `ModGameVersion` 或 `ModHelper.GetGameVersion()`）。
  - 在 `100-Rev13` 中，原版 Mod 菜单仍将 `<GameVersions>` 与 `0.46` / `0.46D` 比对；同时为兼容后续 `1.0.0`，可在 `manifest.xml` 中并列声明 `<Version>0.46</Version>` 与 `<Version>1.0.0</Version>`。

---

## 2. 官方 Mod 文档阅读状态

已完整拉取并阅读官方仓库 `dragonpan2/probably-stolen-modding` 最新文档（副本已保存于 `MatterReplicator/_tmp/ModdingGuide.md`）：
- `README.md`
- `ModdingGuide.md`
- `APIChanges.md`

已定位文档与本地 `100-Rev13` 程序集的边界差异：不调用 `100-Rev14` 新增的 `ModHelper.GetGameVersion()`、`AddEnding`、`AddDebugPanel` 等尚未实装在本地 DLL 中的接口。

---

## 3. 采用的 .NET Framework Target

- **TargetFramework**：`netstandard2.1`
- **LangVersion**：`latest`
- **SDK**：本地工作区自带 `.tools\dotnet\dotnet.exe`（.NET SDK 8.0.427），引用游戏 `Managed` 目录下的原版程序集并设置 `Private="false"`，不打包任何原版、Unity 或 Harmony DLL。

---

## 4. Mod 入口及 manifest 结构

- **入口接口**：实现 `IMod` 接口（`Init(ModManifest)`、`OnEnable()`、`OnDisable()`），Harmony 补丁通过 `[HarmonyPatch]` 特性声明，由原版 `ModLoader` 自动扫描并应用（无需手动调用 `PatchAll`）。
- **`manifest.xml` 结构**：
  ```xml
  <?xml version="1.0" encoding="utf-8"?>
  <Manifest>
    <ID>matter_replicator</ID>
    <Name>物质复制器 | Matter Replicator</Name>
    <Author>...</Author>
    <ModVersion>1.0.0</ModVersion>
    <Description>...</Description>
    <GameVersions>
      <Version>0.46</Version>
      <Version>1.0.0</Version>
    </GameVersions>
    <Prerequisites />
    <Assemblies>
      <Assembly>MatterReplicator.dll</Assembly>
    </Assemblies>
    <Capabilities />
  </Manifest>
  ```

---

## 5. 官方扫描工具运行方式

- **游戏内控制台**：启用 `dev.txt` 后按 `F8` 运行 `mod-scan matter_replicator`。
- **离线原生扫描**：通过 `.tools\dotnet` 或与 `netstandard2.1` 兼容的宿主加载 `DseCecil.dll`、`0Harmony.dll`、`UnityEngine.CoreModule.dll` 与 `Assembly-CSharp.dll`，填充 `ModLoader.gameAssemblyNames` 后调用 `ModScanner.Scan(paths, listedNames, folder, true)`，验证 `Refused == false`、`Capabilities.Count == 0`、`HardFlags.Count == 0`。
  - *注*：Windows PowerShell 5.1 (.NET Framework 4.8) 直接反射调用 `netstandard2.1` 编译的 `DseCecil.dll` 会因缺少 `String.Split(Char, StringSplitOptions)` 重载报错，离线扫描需通过 `.tools\dotnet\dotnet.exe` 运行在 .NET 8 宿主上调用 `ModScanner.Scan`。

---

## 6. 物质复制器涉及的原版关键类型与调用链

1. **机器注册 (`ModHook.OnModItemDirectoryInit`)**：
   - 在 `ModItemDirectory.Add(id, factory)` 注册工厂方法。
   - 使用 `ItemDirectory.CreateEmptyItem(id)` 创建 `GameItem`，调用 `SetSpriteAndShapeFromMod(modId, spriteKey)` 绑定 `Textures/Items/` 下的图标并生成或覆盖 3×3 形状 (`new GridShapeBuilder(3, 3).SetDataFill(1).Build()`)。
   - 调用 `MachineryHelper.InitMachinery(machine, drawnPower, isTogglable)`（设置 `MACHINE` 类型、`machinery` / `IMPORTANT_TAG`、`machinery_drawn_power`、`MACHINERY_DRAWN_POWER_BASE`、`is_machinery_powered` 及开关回调）与 `MachineProgressHelper.InitProgressTypeMachine(machine, baseSpeed, useDefaultTooltip)`。
   - 启用 `CONTAINER_TAG`、`STANDARD_MACHINE_TAG`（支持原版模块仓扩容阶段 `MachineHelper.LoadUpgrade`）。
2. **机器窗口与库存 (`MachineHelper` / `GameGridInventory` / `GameSlotInventory`)**：
   - 使用 `MachineHelper.CreateMachineryWindow(true, panels...)` 构建标准机器面板行（`MachineryPanelRow`）：
     - Node 0：`MachineHelper.PowerPanel(batterySlot)` + `MachineHelper.SetupBatterySlot(batterySlot, machine)`
     - Node 1：`MachineHelper.Panel(label, moduleGrid, "module")` + `MachineHelper.SetupModuleBay(moduleGrid, machine, onChanged, allowedModuleTypes)`
     - 输入/输出库存：`GameGridInventory` 或 `GameSlotInventory`，通过 `mayInventoryAddItemFunc` 校验可放入的物品（排除机器、`CONTAINER_TAG`、`GameCharacterItem` 等禁止类型），通过 `onSlotAddItemEndFunc` / `onSlotRemoveItemEndFunc` 刷新状态。
     - 说明便签槽：`MachineHelper.NotePanel(manualSlot)` + `MachineHelper.SetupManualSlot(manualSlot)`。
3. **机器运行与每日生产 (`PlayerStore.EndNight`)**：
   - 夜间结算 `PlayerStore.EndNight()` 依次执行 `onCycleEndEarlySlotItemFunc` → 夜间服务 (`OnHandlingNightlyServicesEarly/Late`) → `HopperHelper.RunWindow(1)` → `onCycleEndSlotItemFunc` → `HopperHelper.RunWindow(2)` → `onCycleEndLateSlotItemFunc` → `HopperHelper.RunWindow(3)`。
   - 机器生产逻辑挂载在 `machine.onCycleEndSlotItemFunc`：检查开关状态 (`MachineryHelper.IsMachineryToggleOn`)、电池供电 (`MachineHelper.CanPower` / `MachineHelper.TryDrawCyclePower` 或 `PowerHelper.DrawPowerSource`)，推进进度并调用 `MachineHelper.OnMachineActioned(machine, moduleGrid)` 触发模块使用效果。
4. **机器模组 (`ModuleHelper` / `ModuleEffectHelper`)**：
   - 模块装卸与机器动作触发 `ModuleHelper.ComputeModuleEffect` 与 `ModuleHelper.ApplyBasicModuleEffect`。
   - 汇总标签：`TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT`（性能）、`TOTAL_PERCENTAGE_POWER_BONUS_INT`（效率）、`TOTAL_PERCENTAGE_QUALITY_BONUS_INT`（质量）。
   - 原版换算比率标签：`MACHINE_PERFORMANCE_RATIO_INT`、`MACHINE_EFFICIENCY_RATIO_INT`、`MACHINE_QUALITY_RATIO_INT`（注意 `MachineHelper.MACHIME_QUALITY_RATIO_INT` 常量名有拼写笔误，但字符串值为 `"MACHINE_QUALITY_RATIO_INT"`）。
   - `ApplyBasicModuleEffect` 自动按比率更新 `CURRENT_PROCESSING_SPEED_TAG` 和 `machinery_drawn_power`（最低耗电为 1）。
5. **物品创建与状态继承 (`GameItem.CloneLinked` / `DirectoryMaster.Item`)**：
   - 原版 `DirectoryMaster.Item(id, true)` 通过注册工厂创建全新实例。
   - 原版 `GameItem.CloneLinked()` 会调用 `DirectoryMaster.Item(identifier, true)` 创建新实例，并深拷贝 `state` / `modifiedState`、`shape` / `modifiedShape`、`unitValue` / `unitBaseValue` / `lateUnitValue` / `backupUnitValue`、`name` / `shortDescription` / `customText`、委托回调与音效，且**不会**复制原物品的 `uniqueId`（新物品 `uniqueId` 为 0，按需通过 `GetUniqueID()` 分配），同时对带 `contentWindow` / `examineWindow` 的复杂容器直接拒绝。
   - 注意：`CloneLinked()` 不会自动复制 `itemTypes` 与 `itemFeatures`。复制后需同步 `itemTypes`（或 `TransferGameItemTypeFrom`）以及克隆合法的 `ItemFeature`（将 `feature.parentItemUniqueId` 绑定到新物品的 `GetUniqueID()`），并清理不应继承的临时交易/事件特征。
6. **超科技交易 (`StoreClientListSupplier.CreateHypertechSmuggler`)**：
   - 解锁条件：在 Wild's Network 购买 `HYPERTECH_SMUGGLER` 升级（解锁 `HYPERTECH_SMUGGLER_SERVICE` 服务），并在日历/服务面板启用该服务；当天开店 `StoreClientManager.HandleServiceClient()` 检查 `StoreService.GetHypertechSmugglerService().IsActive()` 为真时将 `hypertech_smuggler` 加入访客队列。
   - 进货与交易机制：超科技走私犯具有 `clientIntent = SELL`、`isBargainAvailable = false`、`clientItemFeatureBuying = ["premiumBuyHypertech"]`、`chargesContrabandMarkup = true`。对话结束回调 `<CreateHypertechSmuggler>b__32_0` 从 `StoreClientListSupplier.HYPERTECH_SMUGGLER_STOCK` 随机抽取最多 5 件商品（其中 `HYPERTECH_SMUGGLER_ONE_PER_VISIT` 内的商品每次到访最多 1 件），调用 `PlayerStore.Instance.AddDirectSellingItemToTable(id, false, false, false, 0)` 摆上谈判前台柜台，随后走原版成交 (`BuyItem` / `BuyAllItemFromTable` / `OnWholesaleClick`) 与交付流程。
7. **葡萄酒久酿 (`WineHelper.OnAgeWine` / `AgableHelper.OnAge`)**：
   - 葡萄酒增值并非按日期差值计算，而是**每日夜间结算**：
     1. 酿成后的酒瓶自身 `onCycleEndSlotItemFunc` (`WineHelper.<>c.<InitWineBottle>b__38_2`) 在 `WINE_CONTAINER_STATE == 2` 时每晚调用 1 次 `WineHelper.OnAgeWine(item)`。
     2. 原版酒架 `MachineWineRack` 的 `onCycleEndSlotItemFunc` 对其内部酒瓶额外调用 `GetAgingDays(machine)` 次 `WineHelper.OnAgeWine(item)`。
   - `WineHelper.OnAgeWine(item)` 对非假酒调用 `AgableHelper.OnAge(item)`，使 `AGE_INT` 加 1 且 `unitValue` 增加 `AGE_VALUE_MOD_PER_DAY_INT`（默认 3）。
   - **局部暂停方案**：仅对 `[HarmonyPatch(typeof(WineHelper), nameof(WineHelper.OnAgeWine))]` 做轻量 Prefix 拦截，检查 `item?.parentInventory?.GetParentItem()` 是否为物质复制器实例；若是则返回 `false` 跳过本次久酿，完全不影响玩家背包、储物箱或酒架中的葡萄酒。
8. **保存与加载 (`SaveManager.EncodeNodes` / `DecodeNodes`)**：
   - 原版保存时，`SaveManager.EncodeNodes` 按广度优先遍历机器的 `GraphNodeStorage` 子节点（面板中的各 `GameInventory` 按面板顺序编号为 0, 1, 2...），将机器自身的 `state` (`TagSystem`) 和各槽位内的子物品完整序列化到存档 JSON 中，并将 `itemFeatures` 存入 `PlayerStore.savedItemFeatureList`。
   - 读档时，`PlayerStore.DecodeSaveItem` 调用 `SaveManager.DecodeNodes` 还原机器、恢复 `state` 标签、将子物品通过 `UncheckedAccept` 放回对应序号的 `GameInventory`，随后依次调用 `MachineHelper.LoadUpgrade`、`MachineHelper.OnLoad` 及 `item.onLoaded`。
   - 因此，物质复制器的运行状态、当前工作量进度、目标工作量等直接存储在**机器实例或关联物品的 `state` (`TagSystem`) 标签**中，天然随原版机器实例与存档槽位持久化，无需动用跨存档 `ModData`，也绝不会干扰原版保存事务。

---

## 7. 可直接复用原版的部分

- 机器 3×3 占格、窗口 UI 构建 (`MachineHelper.CreateMachineryWindow`)、电池槽 (`SetupBatterySlot`)、模块仓及两阶段扩容 (`SetupModuleBay` + `STANDARD_MACHINE_TAG` + `LoadUpgrade`)、说明便签槽 (`SetupManualSlot`)。
- 模块属性汇总与基础能耗/速度折算 (`ModuleHelper.ComputeModuleEffect` / `ApplyBasicModuleEffect`)、悬停 Tooltip 模块加成显示 (`MachineryHelper.CreateMachineryTooltip`)。
- 机器开关切换 (`MachineryHelper.InitMachinery`)、电力扣除 (`PowerHelper.DrawPowerSource` / `CanDrawPowerSource`)、夜间周期驱动 (`onCycleEndSlotItemFunc`)、漏斗溢出路由 (`GraphUtils.EmporiumTryAdd`)。
- 超科技走私犯商品抽选池 (`StoreClientListSupplier.HYPERTECH_SMUGGLER_STOCK` / `HYPERTECH_SMUGGLER_ONE_PER_VISIT`) 与原版柜台交易结算。
- 机器实例、输入/输出库存及 `TagSystem` 状态的存档序列化与反序列化。

---

## 8. 需要新增逻辑的部分

- 物质复制器物品定义、3×3 机器图标资源 (`Textures/Items/`)、中英文本地化 (`Localization/en.csv`, `zh.csv`) 及说明书文本。
- 输入槽物品过滤规则（拒绝禁止复制的复杂容器、机器、活体角色或特殊唯一物品）与工作量/能耗/质量计算逻辑。
- 基于原版工厂与 `CloneLinked` + `ItemFeature` / `itemTypes` 同步的安全复制生成链。
- 超科技走私犯库存注入（或限购/补货控制）。
- 针对物质复制器内部库存的 `WineHelper.OnAgeWine` 暂停补丁。

---

## 9. 预计需要的 Capability

- **`<Capabilities />`（空，0 权限）**。
- 所有功能均通过官方 `ModHook`、`ModHelper`、原版公开 API 及针对 `Assembly-CSharp` 游戏类型的 Harmony 补丁实现，不涉及 `files`、`network`、`process`、`reflection-external`、`threads`、`native` 或 `dynamic-code`。

---

## 10. 目前发现的真实技术阻碍

1. **离线扫描器宿主运行时差异**：Windows PowerShell 5.1 (.NET Framework 4.8) 无法直接运行 `netstandard2.1` 的 `DseCecil.dll` 方法，已确认可通过工作区 `.tools\dotnet\dotnet.exe` 编译/运行 .NET 8 扫描宿主直接调用原版 `ModScanner.Scan` 解决。
2. **「物质复制器 Matter Replicator」的具体业务数值与规则文本缺失**：
   - 当前会话是全新的对话上下文（Conversation ID `b1cfede8-881f-4317-ab37-bd8f4d9e7046`），且工作区 `D:\project\temp_project\modder\Probably Stolen` 及本机历史记录中均未存有此前对话中的「物质复制器完整功能需求」文档（例如：具体的机器 ID/价格、输入输出网格尺寸、基础耗电与基础工作量公式、效率/性能/质量三类模组的具体数值公式、禁止复制的具体物品清单、超科技走私犯上架数量/限购条件等）。
   - 按照规范「不虚构需求、不猜测业务规则」，需请用户将此前的「物质复制器完整功能需求」粘贴或提供文件后即可立即进入编码与扫描验证。
