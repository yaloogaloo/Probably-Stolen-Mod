# STAGE-TOURNAMENT-03 · v0.6.48

**IMPLEMENTED / USER_ACCEPTANCE_PENDING**

`TEMPORARY_TEST_UNLOCK = ENABLED`（临时测试模式保持启用，禁止上传 Steam Workshop；未启动游戏、未执行实机测试）

## 1. 基线、版本与改动文件
- **开发基线 → 最终版本**：继承本地工作树与安装基线 `v0.6.47`（与预期一致），递增至 **`v0.6.48`**。
- **本轮修改文件**：`TournamentArena.cs`、`Entry.cs`（仅 `AppendCardTooltip` 补充原盒占用/锁定提示）、`Data/i18n/zh-CN/ui.json`、`Data/i18n/en/ui.json`、`DeepSpaceTCG.csproj`、`manifest.xml`、`README.md`。严格保护范围内资产、战斗公式、经济概率、奖励表及 `DeepSpaceYGO` 零改动。

## 2. P0 原版复用清单与删除项
- **已删除的重复自定义组件**：独立深蓝色 `CardUI` 860×466 大型赛事弹窗（`CardUI.Ink`）、弹窗内重复绘制的缩小版 `duel_arena.png`、自定义 5×4 卡牌预览网格、进入赛场后的二次「决斗大赛」按钮、冗余「免费报名」按钮、重复「返回商店」按钮、以及自动选盒 `CycleBox()`。

| 功能 | 原版组件 / 方法 | 原 Mod 实现 | 本轮复用方案 |
|---|---|---|---|
| 赛场场景与返回 | `ModHelper.AddAfterhourLocation` + `afterhour_return_action` | 二次弹窗 + 重复返回按钮 | `onArrive: EnterArena` 直入赛场，`buildPanel: _ => {}` 仅保留原版返回 |
| 窗口、文本、按钮 | `PixelWindow(false, ..., WindowStyle.Machinery)`、`MachineryStack`、`MachineryText`、`MachineryButton`、`RenderHandler.GetColorFromPalette` | `CardUI` 深蓝底 + 亮青按钮 | 全量切换原生 `Machinery` 控件与调色板，不挡中央对手与桌面 |
| 卡组盒投放判定 | `GameSlotInventory(3,2,false,false).SetMachineryStyle()` + `mayInventoryAddItemFunc` | `CardUI.Box` + `CycleBox` 点击循环 | 原生 3×2 槽提供拖放绿/红高亮，配合 `DropDeck` 拦截实现安全引用绑定 |
| 卡组内容预览 | 卡组盒自带 10×12 `selectedBox.contentWindow`（`PixelWindow` + `GameGridInventory`） | 自定义 5×4 缩略网格 | 投放后自动在左侧打开原生 `contentWindow`，直接复用原版卡图/闪膜/Tooltip |
| 赛中只读锁定 | `GameInventory.LockInv()` / `UnlockInv()` + `GameItem.MayRemove` 保护 | 报名时关闭并锁网格 | 赛中保持只读（内存态不入档，零坏档风险），8 场播报结束即自动 `UnlockInv()` |

- **仍需最小自定义的部分及原因**：① `DropDeck`（`ItemMouseDragHandler.EndDrag` 拦截）与背包原盒淡色着色/Tooltip 标示，因原版 `SaveGame` 不序列化自定义 `PixelWindow` 库存；② `tableSlot` 内的非交互 `RawImage` + `CustomUITooltipTrigger` 视觉替身，用于在原盒留驻背包的同时直观呈现桌上已投放卡组盒；③ 8 场播报定时器与跳过按钮。

## 3. 卡组盒资产归属、多卡组切换与交互流程
- **采用方案：安全引用绑定（非物理转移）**。P0 核实 `Assembly-CSharp.dll` 证实：`MapUIManager.OnReturning()` 仅自动带回 3 个 `afterhourPocketSlotInv*` 槽，外出地面与自定义 `PixelWindow` 库存均不被 `SaveGame` 保存。因此真实卡组盒始终留驻原版外出背包/口袋，`DropDeck` 仅拦截投放并绑定引用，另挂 `RescueTableSlot` 作为极端兜底（若误入槽立即 `Expel` 回背包/后柜台）。
- **防误解与多卡组隔离**：背包原盒通过淡色着色与 Tooltip 明确标示「状态：已投放至对战桌 / 比赛中（已锁定）」；禁止创建可操作复制体；未开赛时可点「取回卡组盒」或直接拖入卡组盒 B 切换（同步关闭 A 窗、恢复 A 着色、打开 B 原生 10×12 窗并刷新合法性），互不串改；开赛锁定仅作用于参赛盒的 `lockedGrid`，播报至 8/8 或点击「跳过播报」后立即解锁。
- **最终交互流程**：原版外出地图进入「决斗大赛」→ 直接展示无遮挡 `duel_arena.png` 场景与 4 个原生 `Machinery` 分区 → 玩家从底部原版外出背包拖放随身卡组盒至中央桌面 3×2 投放区 → 左侧自动弹出原生 10×12 卡组窗 + 合法性红绿状态条 → 右侧单按钮点击「开始比赛」（内部原子执行校验→锁盒→提交结算→播报）→ 顶部中央显示当前对手名牌、右侧逐步播报 1/8–8/8（支持加速/跳过）→ 播报结束自动解锁原盒并在右侧展示最终名次与领奖（测试模式支持「再赛一场」），返回统一使用原版外出返回按钮。

## 4. 验证、构建与部署结果
- **静态检查与定向断言**：`zh-CN`/`en` 243 对键与占位符 100% 一致；`TournamentArena.cs` 零禁用 API（无 `System.IO`/`CycleBox`/`CardUI.Ink`）；4 项定向断言全部通过（`TestMode=true` & 无 `CycleBox`、正式周日门禁、`GameGridInventory` 双盒锁/解锁隔离、9 档奖励表与重复领奖防护）。
- **离线布局预览**：[offline-layout.png](logs/tournament-03/offline-layout.png)（1920×1080 合成，确认中央对手头部、对战桌与底部外出背包无遮挡）。
- **Release 构建**：[build.log](logs/tournament-03/build.log) — **0 errors, 0 warnings**。
- **Scanner V5**：[scan.log](logs/tournament-03/scan.log) — **`VERSION=5, MethodsScanned=1089, Refused=False, FINDINGS=none`**。
- **本地部署**：原安装备份于 `backups/pre-tournament-0647`；发布包 `releases/DeepSpaceTCG-0.6.48.zip`、本地 `package/deep_space_tcg` 与正式安装 `F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_tcg` 共 **726 个文件 SHA-256 100% 一致**（[delivery.log](logs/tournament-03/delivery.log)）；未上传 Workshop。

## 5. 尚未实机验证的事项（待用户实机验收）
1. 实际分辨率下 4 个原生 `Machinery` 窗口、左侧原生 10×12 `contentWindow` 与底部原版外出背包/返回面板的精确位置与观感微调。
2. 鼠标从外出背包拖放卡组盒至桌面 3×2 槽时的绿/红高亮、背包原盒淡色着色与 Tooltip 占用提示、以及双盒实时切换。
3. 赛中 10×12 窗口只读锁定、8 场播报与对手名牌联动、跳过/加速、赛后自动解锁、领奖入包、测试模式「再赛一场」及点击原版返回回店睡觉保存全链路。
