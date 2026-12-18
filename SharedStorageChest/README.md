# 共享储物箱 | Shared Storage Chest

![共享储物箱创意工坊封面](assets/workshop_cover.png)

完成原版店铺买断或结清按揭并取得房契后，杰克逊博士出售「共享储物箱」。基础价值为 5000 信用点，成交价由原版交易系统按当次加价和折扣计算。每个存档终身限购一次，箱子移走或丢弃后仍有效。

箱体是原版 `hypertech_bay`。占 3×3 格，两个原版 Sheet 各 16×30。带共享标签的箱子显示独立名称和 [科幻存储终端图标](Textures/Items/shared_storage_chest.png)。双击打开箱子自身的原版窗口。

## 保存、冲突和恢复

- 原版完成读档后，Mod 在带共享标记的箱子的两张原版 Sheet 中装入最新已确认的全局库存。核对本档上次同步的物品内容和实例身份后才替换。白天的取放、拆分、消耗和清运全部由原版处理，不睡觉退出会撤销当天修改。
- 过夜时，Mod 从真实箱子库存取快照，并在原版已编码保存物品后暂存事务。原版写入成功返回并通过事务核对后，才发布新的全局修订。
- 历史档沿用原版加载。无归属冲突的历史档读取当前共享库存，也可以睡觉发布新的共享修订。如果历史背包可能恢复已转出物品，或旧账本缺少足够记录，保留本档物品和全局账本，只暂停该分支的共享。这个历史分支仍可本地游玩和保存，原版恢复的本地物品仍可使用。分支的冲突标记会随原版保存，移动其中的物品也不会解除共享保护。回到归属已确认的存档可恢复共享。
- 账本读不到或本地箱发生分歧时，原版箱、窗口和存取仍能使用。v0.4.1 会让原版继续保存进度。已开始的共享会话如果无法安全暂存，会保留全局版本与本地物品，并暂停其他槽位继续共享，以免不明归属物品被再次转移。若原版已保存且待提交事务仍可核对，加载来源档的最新版本可恢复发布。无法核对时，应同时保留原版存档和 ModData，等待人工核对。
- 完全停用后，原版可以使用并保存本档真实原版箱内物品。停用期间，原版无法检查其他档的物品归属。重新启用时如果本地变更没有明确归属，会保留两边数据并暂停共享。两代账本轮换写入并读回校验。原版 ModData 没有强制刷盘接口。

v0.4.0 的已知存档事故与恢复边界见 [P0 根因报告](P0_ROOT_CAUSE.md)。

## 安装与迁移

[v0.4.0 安装包](release/SharedStorageChest-v0.4.0.zip) 仅供复现事故。[v0.4.1 修复包](release/SharedStorageChest-v0.4.1.zip) 已通过隔离验证。该版使用官方 ModData 接口，清单不声明任何能力。手动升级与故障恢复见 [v0.4.1 发布验收](P041_RELEASE.md)。

v0.4.1 面向 100-Rev13，清单声明 `<Version>0.46</Version>`。Rev13 菜单比较的是运行时版本 `0.46D`，并在比较前去掉字母后缀，所以 `0.46` 能正确匹配。升级并验证 100-Rev14 后，应按新的四段版本比较规则将声明改用 `<Version>1.0.0</Version>`，覆盖 `1.0.0` 系列各修订版。 [官方 API 变更记录](https://github.com/dragonpan2/probably-stolen-modding/blob/main/APIChanges.md)

v0.2.0 的 `ledger.json` 和 `ledger.json.previous` 保留。首次成功记账后，使用 `ledger-v3-0.json` 和 `ledger-v3-1.json`，保留旧账本的物品、修订号、购买收据和待处理事务。旧版带共享收据的原版箱可以继续使用。已有本地内容且缺少同步凭证的旧箱继续保留本地内容，暂停该档共享写入。仍是 v0.1.0 自定义物品的旧箱需在启用 Mod 时加载并过夜一次，原版才能在停用后识别。

[v0.3.3 回退包](release/SharedStorageChest-v0.3.3.zip)、[v0.3.1 封面版](release/SharedStorageChest-v0.3.1-cover.zip)、[v0.3.0 安装包](release/SharedStorageChest-v0.3.0.zip) 和 [v0.2.0 回退基线](release/SharedStorageChest-v0.2.0-baseline.zip) 均可用。回退时配套恢复升级前的原版存档与账本。v0.4.0 的隔离实机验收见 [ACCEPTANCE-v0.4.0.log](ACCEPTANCE-v0.4.0.log)。图标和交易验收见 [ACCEPTANCE-v0.3.2.log](ACCEPTANCE-v0.3.2.log)。

## 创意工坊预览

[上传用 PNG](assets/workshop_cover.png) 为 1024×1024。发布包根目录的 `preview.png` 使用同一张图，供本地 Mods 菜单显示。

封面底图由图像生成工具制作，排版源保存在 [render_workshop_cover.ps1](assets/render_workshop_cover.ps1)。在装有 FFmpeg、微软雅黑和 Bahnschrift 的 Windows 环境运行该脚本即可重出 PNG。

更新既有项目时，从 Steam 个人资料的「创意工坊物品」打开原项目，复制地址中的 `id`。在 SteamCMD 的更新 VDF 里使用这个非零 `publishedfileid`，将 `title` 设为「共享储物箱 | Shared Storage Chest」，将 `previewfile` 指向上传用 PNG。仅更新标题与封面时，VDF 填写 `appid`、`publishedfileid`、`title` 和 `previewfile`。游戏的 App ID 是 `4348910`。 [游戏发布指南](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#publishing-with-steamcmd) · [SteamCMD 更新字段](https://partner.steamgames.com/doc/features/workshop/implementation#SteamCmd)

## Rev13 实现

v0.2.0 的 `SharedInventory.cs` 在第 109 行因本地内容跳过同步，第 130 行在双击时替换窗口，第 149 行创建共享载体。v0.3.0 删除载体、窗口替换、双击切换补丁和跨窗口的标签同步。箱子自身的两页由原版保存。v0.4.0 在原版加载结束后同步一次，并移除了对取放、销毁、拆分、清运和双击的共享补丁。

`PlayerStore.SaveGame` 可能捕获 I/O 异常后照常返回，因此普通 Postfix 无法确认保存。Mod 在 `WriteSlotFile` 成功返回后核对原版准备写入的物品数据。Rev13 在该方法中调用 ES3 的 `Save`，后者在文件写入路径调用 `CommitBackup`。重启时，`FireOnGameLoadedEarly` 发生在原版读出 `playerStore` 后、创建物品前，可用来核对当前选中的档。Mod 通过官方 ModData API 处理自身的文件和每档收据，移除了 `File.Replace`、`SaveFiles` 和带路径的 `ES3Settings` 调用。
