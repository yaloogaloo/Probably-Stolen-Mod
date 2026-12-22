# STAGE-TOURNAMENT-01 · v0.6.45 · PARTIAL

本地正式安装已更新。实机跑通双盒外出、报名、播报、领奖、回店、睡觉保存及退出重载。未覆盖全部手工操作与旧档组合，暂不判完整验收。未上传 Workshop。

## 改动范围

- `TournamentEntry.cs`、`Entry.cs`、`Covers.cs`、`BinderDrag.cs`、`CommissionSystem.cs` 实现 3×2 卡组盒、10×12 原版网格、旧档补发、卡册投放及委托保护。保留 250¢ 恩惠。原版补给站使用兑换额度和固定商品界面，增购改用原版可重复恩惠，单价由 `BoxPrice` 控制，当前 150¢。
- 新增 `TournamentArena.cs`、`Textures/duel_arena.png`。后者为独立生成的赛场背景。修改 `StarArt.cs` 和 `Data/i18n/{zh-CN,en}/ui.json`。35 对键及占位符匹配。
- `League.cs`、`LeagueIntegration.cs` 保持同周赛事、周刊、行情及竞猜时序。沿用 `league.v1`，新增赛果、现金和逐件交付进度、旧预缴退款余额和购盒待交付数量。新版不收报名费，不生成奖状。历史实物奖状沿用旧表。
- 同步 `DeepSpaceTCG.csproj`、`manifest.xml`、`README.md`、`Tests/Program.cs`、`Tests/Native/Program.cs`。原版程序集测试中校准了已过期的音效分组、买家兴趣、情怀加成和卡册估值断言，未改这些生产规则。

## 实机与存档

Steam 将副本启动重定向到正式安装，测试前已备份。临时测试构建仅向复制的独立槽 9876 注入周日闭店、解锁状态、旧列表和测试背包，调用原版地图、Travel、EndNight、SaveGame。未向正式槽写入测试数据。测试槽、临时构建和游戏副本已清理，正式 DLL 另行启动验证。

原版 `MoveItemToAfterhours` 指向地面，回店会清空地面。原版背包通过 `InitContainerItem` 检查嵌套，盒使用 `NESTABLE_DEVICE_TAG`。投放槽只绑定随身实体，盒仍在原背包或口袋中。原版记录当晚外出日，赛事不修改全局时间。原版 SaveGame 编码主库存和后柜台，外出地面不在其中。未证明所有外出强制保存入口均被禁止。

[实机日志](logs/tournament-01/game.log) 记录两个盒子进背包，参赛盒为 20 张，报名后不可移动，回店仍为原盒 20 张。睡觉、保存、退出重启后两盒分别为 20、3 张，满盒 ID 逐张核对通过。第二名奖励进度为 5/5，读档背包中有 5 包。另一次实机通过鼠标从背包拖入界面，点击免费报名、开赛及领奖。场景、菜单和窗口遮挡问题已修复。

[合法 Tooltip](logs/tournament-01/valid.jpg) · [非法红字](logs/tournament-01/invalid.jpg) · [周日外出菜单](logs/tournament-01/step3.png) · [赛场](logs/tournament-01/step4.png) · [投放预览](logs/tournament-01/drop.jpg) · [报名锁定](logs/tournament-01/registered.jpg) · [播报中](logs/tournament-01/broadcast.jpg) · [八场及最终排名](logs/tournament-01/ranking.jpg) · [领取后](logs/tournament-01/claimed.jpg)

## 定向回归

[改造前](logs/tournament-01/baseline.log) 与 [改造后](logs/tournament-01/native.log) 均使用本地卡池和首套预设。以下五组全部九人胜场、排名顺序、禁热冷 ID 逐项一致。独立重放每组 36 场，逐场核对玩家 8 个结果。种子 7 先负洛星、南柯，再胜伊芙、白隼、赤砂、灯塔、小满、墨羽，6 胜 2 负，第 2 名，2000¢ 和普通卡包 5 个。

|种子|7|42|644|2026|9001|
|---|---:|---:|---:|---:|---:|
|两版玩家名次|2|9|5|4|6|

- 周日门禁、同名异画、禁卡拒绝、同周睡前防重复、NPC 28 场、竞猜派彩通过。种子 65 玩家夺冠周刊及 2 禁 10 热 10 冷通过。前两页页码回归通过。
- 旧列表 0/7/20 张分别经原版 SaveManager 连续两轮编码解码，ID 和数量一致。解析异常、满格回退、卡册取出投盒、实体卡移出再放回、第 21 张及非卡拒绝通过。旧数据仅在新盒验证并入库后清除，待交付保留旧列表和 pending 标记。
- 九档奖励、现金溢出、分批失败、跨周读档、重复交付、旧九档奖金和历史预缴转换通过。现场退出后未完成奖励由回店或下次读档重试。防重以原版存档提交为界。
- 原版 GetAllOwnedItems 递归遍历容器。未报名盒内可移除卡仍参与委托，可能被扣走。实体去重、排除锁定网格，沿用锁卡保 2 和 1000/20/200。卡册过滤与排序、快速转移、买家、报价、奖状存取通过。[137 项基线哈希](logs/tournament-01/hashes.csv) 无变化，含闪膜包、配置、遮罩、音效、BattleSimulator、AI 预设及备用卡组。

## 发布

[Release](logs/tournament-01/release.log) 0 errors，0 warnings。[Scanner V5](logs/tournament-01/scan.log) 扫描 1069 个方法，Refused=False，FINDINGS=none。部署前检查游戏进程与 DLL 独占访问，备份在 `backups/pre-tournament-0644`。发布包 [DeepSpaceTCG-0.6.45.zip](releases/DeepSpaceTCG-0.6.45.zip) 与 package、正式安装 `F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_tcg` 的 [726 文件 SHA-256](logs/tournament-01/delivery.log) 一致。正式启动日志 `logs/tournament-01/startup.log` 确认 Local v0.6.45、零权限、531 卡、26 套预设、8/8 包皮及闪膜加载。

## 剩余验收

尚未逐项实机覆盖新档付款解锁与重复购买、出售丢弃、未解锁及自然推进至周日、坏档与满柜台反复重载、历史退款实际入账、委托锁卡保 2 全流程、ESC 焦点与各阶段强退、英文切换、普通和高级开包完整动画。赛事实机使用带测试入口的构建，正式发布版验证至启动。未运行百万包经济模拟。
