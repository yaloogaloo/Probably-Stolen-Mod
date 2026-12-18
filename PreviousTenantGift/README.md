# 前任房主的礼物

独立 Mod `previous_tenant_gift`，版本 0.2.3。实测游戏为 Steam 版 `101-Rev5`（BuildID 27316719）。

## 安装与玩法

将安装包解压到游戏的 `Mods` 目录，使 `Mods/PreviousTenantGift/manifest.xml` 存在。进入主菜单的 Mods 页面启用后重启游戏。此包通过原版 ModLoader 加载，权限项为 `none`。

杰克逊博士会出售「赠礼挎包」，原版基础价为 150 信用点。把要赠送的物品装进去，再把挎包直接放进垃圾箱。成功过夜保存后，下一次创建角色时可以选择绿色增益特性「前任房主的礼物」，消耗 2 个特性点，占 1 个特性槽位。导师在第一天把礼物摆在谈判柜台。可以拖取物品、使用 Ctrl 加点击，或点击原版「转移所有物品」。当天未取走的数量会留到下个营业日补领。

## 原版入口

- **挎包**　`ContainerItemDirectory.Satchel` 注册原版 ID `satchel`，建立 6×3 的原版库存窗口，带容器和装备行为。原版博士通过玩家已有 ID 去重出售。Mod 通过 `OnModItemDirectoryInit` 注册专用 ID `previous_tenant_gift.satchel`，复用挎包工厂和装备规则。
- **博士**　`StoreClientList.CreateInventor` 创建 `inventor`（Dr. Jackson）。访客与下班后拜访分别从博士对话和 `DrJacksonLocation.Arrive` 进入 `PlaceInventorInventory`。Mod 在 `OnPlaceInventorInventoryItemEarly` 加商品，经 `TryAddDirectSellingItemToTable` 和 `BuyItem` 使用原版报价、扣款和所有权处理。库存扫描包含套叠容器与场景垃圾箱。
- **垃圾箱与过夜**　真实库存取自 `EmporiumEntry.trashcan.contentWindow.child`。原版读档构造临时垃圾箱时会更新 `trashcanInvElement`，所以 Mod 从场景对象读取。原版结算回调依次运行 `EndNight`、`BeginDay` 和 `SaveGame`，在游戏结束分支会跳过保存。`EndNight` 的 `OnHandlingNightlyServicesEarly` 在 `HandleJanitorial → ClearTrash` 前运行。Mod 在这里暂存并取出赠礼挎包，采用同一晚的 `WriteSlotFile → ES3Writer.Save` 成功返回作为发布条件。`SaveGame` 会捕获部分写盘失败，所以单凭它返回无法判断保存成功。
- **特性**　`NewGamePerksUI.Open` 收集并排序特性。Mod 在打开前检查全局批次，通过 `ModHelper.AddStartingPerk` 注册 2 点增益特性（`POSITIVE`），`mindEditable: false`。原版根据类别为白色透明礼物图标着色。`NewGameData.HandleInitialItem → OnNewGameStarted` 通过 `IsStartingPerkActive` 读取选项，在 `InitialSave` 前锁定快照。
- **特性图标**　开局选择、周目总结、`StartingPerkElement` 和心智重编程共用 `StartingPerkIconLoader.GetIcon`。原版 ES3 保存特性 ID，但不保存 `iconKey`。v0.2.2 在原版取图入口识别已读档的 `previous_tenant_gift.perk`，解析原有的 `previous_tenant_gift:gift` 资源。原图是 32×32 的白色透明像素图，主体 24×22，左右各留 4 像素，上下各留 5 像素。原版样本包含 32×32 和 36×36 的特性 Sprite。开局与结算均以 64×64 槽调用 `FitPixelArt`，32×32 图标以 2× 显示。其最低倍率为 1×，所以之前用于回退的 256×256 默认三人图标会越界。
- **正常开场**　`PlayerStore.OnShutterOpened` 在 IL_0037 调用 `GenerateClient`。`HandleClientFromIntro` 在第一天的 IL_006d 调用 `StoreClientListStory.CreateMentorClient`，然后原样入队。原版角色使用 ID 和立绘 `mentor`，由 `StoreClient` 表示。 `MentorIntroDialog` 的第四句回调在 IL_000e 和 IL_0021 调用 `AddDirectSellingItemToTable` 交付两份手记，IL_002b 调用 `TutorialUIManager.OnMentorDone`。最后一句原版回调调用 `DismissCurrentClient` 和 `DialogSettingUIManager.OpenUI`。Mod 把原版末句的离场回调顺延到新增台词结束，其余节点照常运行。
- **跳过开场**　`PlayerStore.HandleSkipIntro` 从 `NewGameData.skipIntro` 设置开场模式，在 IL_00b2 关闭 `enableStoryClient`，并按原版规则放置教程物品。`GenerateClient` 先处理强制访客、跳过开场访客及其他原版队列，IL_010c 运行 `OnGenerateCustomerVeryLate`。Mod 使用同一个导师工厂和一行赠礼台词，经 `AddNextClient` 在 IL_0036 插到队首。原版随后处理的未来访客经 `AddClient` 追加，`GetNextClient` 从队首取人。
- **交接与旧档**　原版手记由 `TryAddDirectSellingItemToTable` 标记所有权并摆上 `EmporiumEntry.frontInvinvElement`。Mod 共用同一柜台和所有权接口，并用完整空位检查避开原版摆放失败时的销毁分支。玩家点击转移按钮时，`StoreTransferButton.OnClick → TransferOwnedItemFrontToInv → GraphUtils.TryAcceptAll → SlotMarker.TryAcceptOnce`。拖取也调用同一个原版槽位接收函数。只有返回正数才记录转移。第一天之后，v0.1.0 未领完的存档会在下一次开店时将简短导师访客排在原版队列之后。仅清理旧 Mod 专用索耶 ID。

## 存档与物品

- 全局批次包含 UUID、原版物品图、原版 ES3 物品特征和直接子物品数量。记录位于该 Mod 的跨存档 ModData 文件夹。写入新文件并校验 SHA-256 后清理旧批次。部分写入不会被读取为最新批次。
- 单存档的 `submission` 记录 run ID、目标日、上一全局批次及新批次。它随成功过夜的原版存档写入，用于游戏中断后恢复发布。较早存档中的回执不能越过已更新的全局批次。原版存档跳过写入时，待提交挎包退回垃圾箱。
- 单存档的 `claim` 保留选中特性、批次 ID、完整快照、已交付序号和完成标记。新增可选的 `partial`，记录部分取走的堆叠数量。柜台是临时库存，原版清理柜台后，未取走的数量仍保留在快照里。已经转移的物品和领取进度一同由原版过夜保存。
- 数量、物品形状、容器层级、标签、品质和耐久等走 `PlayerStore.EncodeItem → SaveManager.EncodeNodes` 与 `PlayerStore.DecodeSaveItem → SaveManager.DecodeNodes`。独立的 `ItemFeature` 列表使用原版 ES3 格式，恢复到相应物品。交付时重新分配本存档内的运行 ID 和库存坐标。仅支持原版可持久化的物品状态，活体角色、第三方物品和套叠的赠礼挎包会保留在垃圾箱供取回。原版运行时状态和对旧存档其他实体的引用没有跨存档恢复保证。

## v0.2.3 柜台交付验收

当前版本的 `PlayerStore.DecodeSaveItem` 在目标为空时跳过转移，并在 finally 中销毁解码容器。恢复时传入独立的临时容器，核对完整性后再摆上前台。已有待领取快照无需重建。

隔离实测原失败批次的 5 件物品全部上柜。使用原版转移按钮时，第一次移到后柜台，第二次收入库存。柜台间转移不计领取，两件固定物品入库后保留标记。过夜重启未重复发放。正常开场另有两件原版奖励，未选特性的两种开场均无额外赠礼。

## v0.2.2 图标验收

- **BUILD / SCAN / INSTALL — PASS**。Release 构建 0 警告、0 错误。原版 `ModScanner.Scan` 扫描 87 个方法，无发现项。独立游戏安装的三个文件与发布包哈希一致，原版加载器运行 v0.2.2 并注册 15 个 Harmony 补丁。
- **GAMEPLAY(UI) — PASS**。同一 v0.2.1 测试存档在周目总结中由溢出的三人图标恢复为槽内绿色礼物图标。新游戏页也显示绿色礼物，选中消耗 2 点并占用 1 个槽位。该旧档的两件待领物品通过原版柜台转移，日志记录领取完成。
- **NOT VERIFIED**。未逐一打开 `StartingPerkElement` 和心智重编程页面，两处均经程序集确认调用同一个取图入口。实机验证使用独立副本。

## v0.2.0 交付验收

- **BUILD / SCAN / INSTALL / PATCH HIT — PASS**。Release 构建 0 警告、0 错误。原版 `ModScanner.Scan` 扫描 86 个方法，无发现项。最终包在独立副本由原版加载器加载，注册 14 个 Harmony 补丁。实测日志确认正常开场拼接、首位访客入队、柜台摆放和转移记录。Steam 正式 `Mods/PreviousTenantGift` 已更新到 0.2.0，三个文件的 SHA-256 与构建一致。
- **GAMEPLAY A — PASS**。第一天原版导师到访，录音机显示完整原版对话和附加中文末句。两份原版手记与一罐肉、一支牙膏摆在同一柜台，玩家点击「转移所有物品」后四件物品实际入库，下一位原版顾客正常到访。
- **GAMEPLAY B — PASS**。跳过开场后，首位访客是导师。录音机只记录指定短台词，柜台出现两件 Mod 礼物与原版本来就有的报纸。转移成功后，原版拾荒客继续到访并打开原版交易面板。
- **GAMEPLAY C — PASS**。未选特性的正常开场只有原版导师对话和两份手记。跳过开场时，第一位访客为原版拾荒客。
- **GAMEPLAY D — PASS**。跳过开场存档领取前后，肉罐头与牙膏各从 2 件增至 3 件。原版过夜保存后 `completed=true`，重载开店后数量保持且未再排赠礼。全局为 G2 时，v0.1.0 的 G1 待领档在第二天接到导师，把礼物留在柜台过夜。重启最终包后在第三天仍可实际接收 G1，保存中两种物品各 3 件，`completed=true`。
- **NOT VERIFIED**。库存满格时的实机重试、单堆分量领取和复杂嵌套属性逐项对照。正式游戏目录已完成安装校验，游戏内测试使用独立副本和测试存档。

## 构建

```powershell
dotnet build -c Release -p:GameManaged="F:/SteamLibrary/steamapps/common/Probably Stolen/Probably Stolen_Data/Managed"
```

构建产物位于 `package/PreviousTenantGift`，包含 manifest、Mod DLL 和特性图标。原版程序集仅作为编译引用。

[游戏 Mod 开发文档](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md)

