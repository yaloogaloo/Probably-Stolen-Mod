# BuildID 26496118 原版接口核查

本机主菜单显示 100-Rev12，加载器审计行显示 ModLoader 兼容版本 0.46D。当前程序集独立复核，未沿用旧 BuildID 的反编译结论。

- `Assembly-CSharp.dll` SHA-256 `D9ABC029F6B390619C31175DF5735901AEC6DC071C35C50CE5B3FDF92E3EDE46`
- `0Harmony.dll` SHA-256 `79B7B26CEA9A68DDDFB1C8018AA653787D1125318D82D996D237506F0EAE3CEA`
- 本地 Mods 和本机已订阅创意工坊清单未发现 `hacker_career` 同名 ID。此版未引用 Harmony。

## 定向接口和调用证据

1. **职业与开局。** `ModHelper.AddStartingScenario(string, string, Func<string>, Func<string>, Func<string>[], Action, string, Func<string>, StartingScenario.TagTone, bool, bool)`。原版 `NewGameData.HandleInitialItem()` 读取 `startScenarioId`，运行已注册开局后调用 `ModHook.FireOnNewGameStarted(string)`。本版使用该开局回调，按原版 `GraphUtils.TryAcceptAll(GraphNodeStorage, GameItem, int)` 装入物品。水商开局原版发容器和便携净水设备，化学家发处理与扫描设备。本版沿用原版基础现金 600，按初级设备和两块盘起步。
2. **自定义物品。** `ModHook.OnModItemDirectoryInit` 接收 `ModItemDirectory`。通过继承的 `Add(id, factory)` 注册，`ModHelper.SpawnItem(string)` 转到 `ItemSpawner.Spawn(string)` 与 `DirectoryMaster.Item(string,bool)`。工厂用 `ItemDirectory.CreateEmptyItem(string)`、`GameItem.SetSpriteAndShapeFromMod(string,string)` 及原版名称和说明字段。图标占格由网格 16 像素中心点的透明度计算。直接使用走 `GameItem.ActivateSlotItem()` 的 `onActivateSlotItemFunc`，原版先检查有效所有权。
3. **机器、模组、周期和电力。** `MachineHelper.CreateMachineryWindow(bool, MachineryPanel[])`、`SetupBatterySlot(GameSlotInventory,GameItem)`、`SetupModuleBay(GameInventory,GameItem,Action,string[])`。模组增减回调调用 `ModuleHelper.ComputeModuleEffect` 和 `ApplyBasicModuleEffect(GameInventory,GameItem,GameItem)`，读取三个 `TOTAL_PERCENTAGE_*_BONUS_INT` 标签。原版打印机和本版均在 `PlayerStore.EndNight()` 调用的 `onCycleEndSlotItemFunc` 推进。电力使用 `PowerHelper.DrawPowerSource(GameItem,int)` 和 `CanDrawPowerSource(GameItem,int)`，直接修改原版电池能量。
4. **打印机。** `MachinePrinter.Printer()` 用 `PRINTER_CHIP_TAG` 校验芯片，调用 `MachineProgressHelper.HasRequiredAdditionalItems(GameItem,List<GameItem>)`、`ConsumeRequiredAdditionalItems(GameItem,List<GameItem>)` 和 `StartProgressTypeMachine(GameItem,GameItem)`。 `FinishPrinting(GameItem,GameSlotInventory,GameGridInventory,GameGridInventory)` 调用 `GetFinishedItem(GameItem)`。下一阶段先试用独立配方芯片和原版进度标签，通用 `RecipeManager.AddRecipe(CraftingRecipe)` 不是这条打印机生产链的入口。
5. **水。** `WaterHelper.GetTotalCapacityML(GameItem)`、`GetCurrentCapacityML(GameItem)`、`GetWaterPurity(GameItem)`、`RemoveMl(GameItem,int)` 可接原版容器。`RemoveMl(GameItem,int)` 和 `Remove(GameItem,int)` 都调用 `GetLiquidParts(GameItem)` 和 `SplitProportionally(int[],int)`，按比例扣除液体成分。水冷蒸发应保留非挥发污染物，不能单独调用这两个函数来模拟浓度变化。当前没有接水冷。
6. **标签机。** `LabelerHelper.IsEditableLabelFeature(ItemFeature)` 校验 `ItemConditionList.conditionLookup` 与 `CanEditLabel(ItemFeature)`，允许 `CATEGORY_EQUIPMENT_CONDITION`。 `LabelerElement.OnDropdownValueChanged()` 写 `ItemFeature.fakeCondition`。原版实际和标示品相有独立估值读取方法。下一阶段将原版设备品相特征绑定到显卡，并保留耐久和维修标签作为算力来源。
7. **信用点与交易。** `ModHelper.AddCredit(int,bool)` 直接走 `PlayerStore.ModCash(int,bool)`。 `PlayerStore.SellItem(GameItem)` 依赖当前原版顾客上下文。官方指南列明地下交易所无原生 Mod 交易扩展，本版用 `ModHelper.AddAfterhourLocation(string, string, Func<string>, Action, Action, Action<CustomUIBuilder>, string, string, string, Func<bool>, Func<bool>)` 建夜市掮客，使用 `EmporiumEntry.GetAllAfterhourOwnedItems()` 和原版夜间背包。未修改原版顾客交易流程。
8. **调查、罚款、声望。** `SecData.CommitCrime(string,int)` 更新本次和累计调查值，应用原版天赋修正。 `SecData.CheckSoldContraband(GameItem,StoreClient)` 对照到原版罪名 `CONTRABAND_TRAFFICKING`，本版兑现调用该罪名。现金罚款可经 `PlayerStore.ModCash(int,bool)`，声望经 `StoreReputation.ModReputation(string,int,bool)`。
9. **委托。** `StoreRequest.ActivateRequest(StoreRequest,bool)`、`CanThisItemFillRequest(GameItem)`、`FillRequest()`、`DispenseReward()`、`OnDayStart()`。原版校验所需物品 ID、销毁交付物并发信用点和阵营声望。已定位的公共接口按物品类型交付，尚需核实如何按实例身份交还或允许掉包，不能直接把任意同类盘送入原版结算。
10. **存档。** `SaveManager.EncodeNode(GameItem)` 写入 `SaveItemNode.itemState`、`uniqueId` 和子物品槽位索引。 `DecodeNodesInternal(List<SaveItemNode>)` 用物品目录重建后覆盖状态和身份。硬盘面值、复杂度、进度、实际金额及终端运行标记都走原版标签。工厂在重建时创建的默认值会被存档状态覆盖。机器槽位顺序是存档合同。

官方参考：[Modding Guide](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.zh-CN.md) · [API Changes](https://github.com/dragonpan2/probably-stolen-modding/blob/main/APIChanges.zh-CN.md)

