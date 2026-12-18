# 共享储物箱原版调查

当前原版 API 无法把玩家库存变更与跨存档库存变更作为一次提交。直接在拖放成功后写入 ModData，会在夜间保存前留下可复现的复制或丢失窗口。原版历史读档还会重新生成转移前的玩家物品，即使共享文件本身从未回退。本次完成原版调查与安全方案设计，交付范围为本报告。

证据来自 Steam build `26525552` 的 `Assembly-CSharp.dll` 和 `Assembly-CSharp-firstpass.dll`。主程序集 SHA-256 为 `725CB999D019DFF1FF31BED353C7F9BB8D81A7605A15DE1F80F5A3A6CF7B1D05`。文档入口见[开发者置顶帖](https://steamcommunity.com/app/4348910/discussions/0/573805072991083000/)。

## 原版调用链

- **容器与尺寸。** `ContainerItemDirectory` 注册了 `sec_box`、`eng_box` 和 `service_box`，各自使用 `DirectoryUtils.CreateInventoryWindow(7, 5, true)` 并接入 `LockHelper.InitLockedContainerItem`。`UnusedDirectory.CardboardBox` 提供无锁纸箱范例，使用 8×8 原版网格和 `Items/itematlas` 中的 `cardboard_box` 图标。这里的 `cardboard_box` 是贴图名，未发现它作为物品 ID 注册。该目录还有 12×12 的 `lootbox_medium` 工厂代码，静态证据只说明原版构造函数支持这种尺寸。专用物品可通过 `OnModItemDirectoryInit` 注册为 `shared_storage_chest`，使用同一个 `PixelWindow` + `GameGridInventory` 工厂，基于原版纸箱图标制作独立的青绿色版本。拟定 12×8 共 96 格，实际显示与操作待游戏验收。[官方物品注册接口](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#adding-items-through-the-item-directory-hook)
- **开箱与移动。** `ItemContextHandler` 和双击入口使用 `ItemMouseDoubleClickHandler.OpenContentAction` 打开 `GameItem.contentWindow`，关闭走 `PixelWindow.Hide`。原版拖放从 `ItemMouseDragHandler.EndDrag` 进入 `SlotMarker.TryAcceptOnce`，部分路径使用 `AcceptUnchecked`。`TryAcceptOnce` 会按原版约束计算数量，调用 `GetSplitItem` 拆分、`StackItemUnchecked` 合并，或执行 `Expel`、设置 `modifiedShape`、`UncheckedAccept`。`GraphUtils.TryAcceptAll` 等快捷转移也使用 `TryAcceptOnce`。库存有增删后和数量变更回调，但这些回调覆盖的是单步变化。例如合并可能在两个数量回调之后才移除空源堆叠。适合在涉及专用箱子的完整操作结束后核对返回值、父库存、数量和位置，再决定是否记账。
- **房契与正式状态。** `PlayerStore.IsPropertyPaid` 是原版所有权字段。房东交易调用 `BuyOutStore`，结清贷款调用 `OnMortgagePaidOff`，两者都先设此字段，再进入 `OnStoreOwned`。`propertyBoughtAt` 在 `TakeMortgage` 设置，代表办理按揭的阶段。房契物品 ID 为 `deed`，由房东后续对话回调 `b__64_12` 或收贷人回调 `b__71_6` 调用 `AddDirectSellingItemToTableMiddle` 发放。前柜放置失败时该方法会销毁未放置物品。房契没有专用移动限制，拥有的物品可以经原版移动检查放入垃圾桶，清运时 `ClearTrash` 也没有房契豁免。未找到单独持久化的发契成功字段。若资格严格要求成功发契，新发契可在原版回调结束后确认放置成功并登记。旧档只有正式产权字段和当前尚可找到的房契可供核对，已丢弃房契和从未成功发契的旧档无法可靠区分。
- **博士交易。** 到店博士经 `CreateInventor` → `PlaceInventorInventory`，博士地点经 `DrJacksonLocation.Arrive` → `PlaceInventorSpecialStock`。这两处都发 `OnPlaceInventorInventoryItemEarly`。`AddDirectSellingItemToTable` → `TryAddDirectSellingItemToTable` 把商品放入前柜，原版商品的去重逻辑常从已有物品的 ID 集合判断。限购需要用本存档独立购买记录和当次在售商品去重。单买经 `BuyItemFromTable` → `BuyItem`，按 `GetNegociatedValue` 计价，通过 `OnItemBought` 转所有权，再扣信用点。`BuyAllItemFromTable` 另有直接转所有权和扣款的分支。记录购买必须覆盖适用的原版成交分支，在交易结束后确认扣款与归属。5000 信用点是目标成交价，实际应在博士交易界面和扣款时验证。[官方博士上架接口](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#available-hooks)
- **物品保存与还原。** `PlayerStore.SaveGame` 经 `EncodeSaveItem` / `EncodeItem` 调用 `SaveManager.EncodeNodes`，使用 `JsonUtility` 将 `SaveState` 编码。`SaveItemNode` 保存物品 ID、堆叠数、标签状态、原始和当前形状、价格、贴图、子节点 ID 与子库存位置。`ItemFeature` 另存入 `PlayerStore.savedItemFeatureList`，原版读档在解码后用 `parentItemUniqueId` 挂回物品。`DecodeSaveItem` 还会执行机器、锁等加载修复。跨档编解码须把特征和节点一起封装，在目标存档重新分配 `uniqueId` 并重绑特征。嵌套库存可通过原版节点保留，但内部链接依赖本档其他对象的物品要逐类验证后放行。未通过往返完整性检查的物品应在存入前由箱子的原版接收条件拒绝。

## 复制和丢失的证据

1. **共享先写。** A 的已保存库存持有 X。A 拖入共享箱后，若 ModData 立即发布 X，B 就能取走 X。A 在夜间保存前退出、崩溃或写档失败，下次原版读档仍持有 X。取出同理。B 从全局移除 X 后若本地未保存，旧 B 档和共享库存都没有 X。
2. **本地先写。** 若先保存 A 已移走 X 的库存，再写全局库存，第二次写入失败就会让 X 从两个位置消失。取出反过来会同时保留 B 已保存的 X 和全局的 X。`SaveGame` 在 `IL_029a` 和 `IL_0304` 可恢复历史文件，之后仍可到达 `IL_0348` 的 `Game Saved in Slot` 日志。返回和日志无法证明本次存档写成。`SaveGame` 的库存编码也没有前柜，不能把任意原版放置结果视作可持久化落点。
3. **两次都写成功仍有旧档风险。** `SaveFiles.ResolveLoadFile` 会使用 `NewGameData.saveFile` 指向的历史文件。`LoadGame` 从其恢复 `PlayerStore`，再通过 `DecodeSaveItem` 重建本地库存。`DuplicateSlot` 原样复制当前档和历史档，包括 `runID` 与 ModData。读取 A 转移前的历史档可以让 X 以普通物品回到 A，单独锁住共享箱也挡不住玩家使用 X。旧箱快照永远不写回全局只能挡住另一类覆盖，无法阻止本地物品复活。
4. **两个持久化入口彼此独立。** 原版槽位经 `WriteSlotFile` → `ES3Writer.Save` 写入。官方 `WriteModDataFileText/Bytes` 校验 Mod 目录后直接 `WriteAllText/Bytes`，没有跨文件提交或原子替换入口。直接覆盖唯一共享文件还会引入中途截断的风险。[官方每档 ModData 与全局文件接口](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#saving-mod-data)

## 最小可行调整

保留原版箱子窗口、博士交易和正常切档。拖放后更新本次游玩的箱内视图，涉及玩家库存的转移以**原版夜间存档确认为跨档生效点**。存档前离开时，未提交操作随本次未保存进度撤销。原版成交并实际拥有箱子后可立即使用，首次购买记录随本档保存，跨档发布也须确认该档已保存购买记录。

- **两份数据的职责。** 专属全局 ModData 保存唯一已发布库存，含格式版本、单调递增的库存修订号、事务 ID、待提交记录和校验值。专用箱子实体在原版档案中的内容始终编码为空壳。每档 ModData 保存发契成功标记、已购标记、专用箱身份和最近提交的事务 ID。按存档槽位和 `runID` 绑定转移进度，原样复制的槽位不能继承跨档访问资格。
- **存入、取出与恢复。** 只记录原版成功完成且落点可保存的操作。夜间先写含转移前后内容的待提交记录，再让原版把对应事务 ID 与本地库存一起保存。读回确认该事务 ID 和预期结果后才发布共享库存。重启时，若确认本地仍是旧版本，保留原共享版本并撤销待提交记录。若确认本地保存了新事务，按同一事务 ID 完成一次发布。读回含糊或文件损坏时保留两边证据，暂停相关访问直到恢复。用分代文件保留上一次已提交版本，先写临时数据并读回校验，再单独写提交记录。任一阶段失败都须保留上一次可验证的已提交版本。开箱只加载已提交的最新修订和当前档待提交变化。堆叠、旋转、位置变化按实际操作结果入账。
- **历史档入口。** 从实际将加载的文件核对 `runID`、槽位与最近已发布事务。对涉及已发布转移的档案，在原版重建玩家库存前拒绝比已发布事务更早的历史档或副本。若原版自动修复只剩旧档，同样需要先恢复已确认的存档。Mod 停用期间原版不会执行这项检查，因此继续游玩此类历史档、手动替换文件或丢失已提交的原版档案，超出可保证的范围。全局库存自身可在重新启用后保留。

## 验收状态

- **PASS（静态调查）** 核对了买房、发契、博士上架与成交、容器操作、库存编码、历史回滚和 ModData 写入入口。失败窗口由上述原版调用链推导。
- **NOT VERIFIED** BUILD、SCAN、INSTALL、PATCH HIT、GAMEPLAY。新增文件只有本报告，Mod 核心代码 0 行，未创建安装包。12×8 的窗口显示、房契资格与真实扣款、注入写入失败后的恢复、停用后恢复，以及 A→B→A 双向转移均待实际验收。正式存档未用于测试。
