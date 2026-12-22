# DeepSpaceTCG — STAGE-TOURNAMENT-04 交付报告

- **当前状态**：`IMPLEMENTED / USER_ACCEPTANCE_PENDING`
- **基线版本 → 目标版本**：`v0.6.48` → `v0.6.49`
- **临时测试开关**：`TEMPORARY_TEST_UNLOCK = ENABLED`（`TournamentTestUnlock = true`，保持任意正常外出日可免恩惠进入并支持重复测试；**禁止上传 Steam Workshop**）
- **本轮修改文件**：
  - `DeepSpaceTCG/TournamentArena.cs`
  - `DeepSpaceTCG/Data/i18n/zh-CN/ui.json`
  - `DeepSpaceTCG/Data/i18n/en/ui.json`
  - `DeepSpaceTCG/DeepSpaceTCG.csproj`
  - `DeepSpaceTCG/manifest.xml`
  - `DeepSpaceTCG/README.md`

---

## 一、P0 卡组盒投放故障实际根因与 IL 证据

通过只读反编译 `Assembly-CSharp.dll`（详见 `_tmp/contracts/p0_stage04_rootcause.md`），确认 v0.6.48 实机录像中「卡组盒投放无响应、从外出背包消失、回店后出现在店内后柜台」由三条串联根因导致：

1. **根因 1：`PixelWindow.rectTransform` 未同步尺寸导致 `DropDeck.Prefix` 恒定漏判**
   - `PixelWindow.get_rectTransform()` 返回 `handler.rectTransform`。
   - `PixelWindow.Validate()` 与 `PixelWindow.MachineryValidate()` 仅设置 `outsideBorder.rectTransform` 与 `background.rectTransform` 的 `sizeDelta`，**从未设置 `handler.rectTransform.sizeDelta`**。
   - v0.6.48 的 `DropDeck.Prefix` 对 `tableWindow.rectTransform` 执行 `RectangleContainsScreenPoint`，始终命中失败。
2. **根因 2：前置拦截漏判后原版 `EndDrag` 执行了真实物理转移**
   - `ItemMouseDragHandler.EndDrag(bool ignoreTabDrop)` 在 `IL_00CC..01D4` 调用 `lastSlot = lastInventory.TryInventorySlot(...)` → `lastSlot.TryAcceptOnce(-1)`。
   - `TryAcceptOnce` 先调用 `oldParent.Expel(item)`（将卡组盒从外出背包移除），再调用 `tableSlot.UncheckedAccept(item)` 触发 `onSlotAddItemLateFunc`。
3. **根因 3：`RescueTableSlot` 误调店内 API `TryAddToPlayerInv`**
   - `EmporiumEntry.TryAddToPlayerInv(GameItem)`（`IL_0000..002D`）按序尝试写入：① `backInvinvElement`（**店内后柜台**）、② `invElement`（白天背包）、③ `showcaseElement`，**从不写入外出背包或外出地面**。
   - 因此 `RescueTableSlot` 把刚落入 `tableSlot` 的卡组盒直接传送回了店内后柜台，造成外出背包中盒体消失、回店后在后柜台重新出现的现象（实体并未销毁，只是归属被错误移回店内后柜台）。

---

## 二、修改前后事件调用链

### 修改前（v0.6.48 故障链）
`拖动卡组盒松手` → `ItemMouseDragHandler.EndDrag` → `DropDeck.Prefix` 检测 `tableWindow.rectTransform`（未缩放，**恒漏判**） → 原版 `TryAcceptOnce(-1)` 执行 `bag.Expel(box)` + `tableSlot.UncheckedAccept(box)` → `onSlotAddItemLateFunc` → `RescueTableSlot` 调用 `EmporiumEntry.TryAddToPlayerInv(box)` → **卡组盒被送回店内后柜台** → `Carried(box)` 变为 `false` → `SelectBox` 未触发、原生 10×12 `contentWindow` 未展开、右侧仍提示未投放。

### 修改后（v0.6.49 修复链）
`拖动卡组盒松手` → `ItemMouseDragHandler.EndDrag` → `DropDeck.Prefix` **优先直接比对 `ReferenceEquals(___lastInventory, e.tableSlot)`**（辅以 `tableSlot.rectTransform` 与子 `Image` 真实尺寸矩形回退命中）→ 在 `TryAcceptOnce(-1)` 执行前清零 `___lastInventory = null; ___lastItem = null; __0 = true; __state = item;` → 原版 `EndDrag` 跳过物理移出，原盒安全保留在外出背包原位 → `DropDeck.Postfix` 调用 `SelectBox(item)` → 绑定引用、着色占用标记、自动展开真实 `selectedBox.contentWindow`（原生 10×12）、刷新合法性与「开始比赛」按钮状态。

- **兜底路径同步修复**：若任何异常路径导致物品物理进入 `tableSlot`，`RescueTableSlot` 立即 `Expel` 并按序归还至：① `GridOf(emp.afterhourPocketSlotInvBackpack.childItem)`（外出背包原网格）、② `emp.TryAddToAfterhourInv(held)`（原版外出方法），外出期间**绝不调用** `TryAddToPlayerInv`。

---

## 三、卡组盒资产归属合同

- **方案**：**安全实体引用绑定（单真实资产）** + 原版 3×2 `GameGridInventory.SetMachineryStyle()`（清晰 6 格轮廓）。
- **单所有权不变式**：任意时刻仅存在 1 个真实卡组盒实体，始终归属玩家随身外出容器（`afterhourPocketSlotInvBackpack` 等），绝不落入会被原版 `TransferAfterhourToInv` 清空的外出地面，也绝不滞留在自定义 `PixelWindow` 中。
- **投放视觉与状态同步**：
  - 未投放：桌面显示清晰 3×2（6 格）原版机械网格与简短「拖入卡组盒」提示；非卡组盒或未随身盒体由 `AcceptTableDrop` 按原版红框拒绝。
  - 已投放：桌面 3×2 槽位覆盖只读 `raycastTarget=false` 卡组盒预览图与数量/Tooltip 链接及「取回」按钮；背包内原盒同步淡蓝占用着色并显示 `状态：已投放至对战桌`。
  - 双盒切换：未开赛时可点击「取回」或直接拖入卡组盒 B 切换绑定，自动关闭盒 A 容器并展开盒 B 原生 10×12 容器，两盒内容完全隔离。
  - 赛中锁定与返还：开赛后调用原版 `grid.LockInv()` 并经 `ProtectRegistration` 拦截 `MayRemove`；播报结束或 `LeaveArena` 时自动 `UnlockInv()` 并清理绑定，保证回店与存档安全。

---

## 四、删除的冗余窗口与 UI 三区重组

| 变更项 | 处理方式 | 原版依据 |
|---|---|---|
| 右下角大面积空白返回窗（`"afterhour_location"`） | **消除** | `MapUIManager.OpenLocationPanel` 在 `loc.PanelObject != null` 时直接返回不创建 `"afterhour_location"`；`RegisterArena` 挂接隐藏 `arenaHostPanel` 并在 `EnterArena` 防御性关闭 `"afterhour_location"`，由右侧主面板统一按钮调用 `MapUIManager.Instance.Return()` |
| 独立第 4 窗口（`opponentWindow`） | **删除** | 对手与当前场次信息并入右侧统一赛事面板，不遮挡中央场景与对手 |
| 未投放时的空白左侧状态窗（`statusWindow`） | **隐藏/延迟创建** | `selectedBox == null` 时既不展开容器也不显示左侧状态窗，彻底消除空白窗口与重复提示 |
| 桌面投放区标题外壳 | **改为无标题紧凑 `PixelWindow(false, null, WindowStyle.Machinery)`** | 直接呈现原版 `GameGridInventory(3, 2).SetMachineryStyle()` 的 6 个 16×16 清晰格子 |
| 禁用按钮低对比文字 | **修复** | `MachineryButton.Disable()` 触发 `#79746e` 灰字叠 `0.6` 灰底；`SetButtonState` 禁用后统一将 `TMP_Text` 设为高对比浅灰 `(0.86, 0.86, 0.86, 1)` |

**最终三区布局（基于 `windowUICanvas` 逻辑分辨率 `960×540` 与动态 `bagTop = H - afterhourWindow.heightPixels`）**：
- **A 区（桌面投放区）**：位于对战桌玩家侧、底部外出背包正上方（`y = -(bagTop - tH - 8)`）。
- **B 区（左侧原生容器与合法性条）**：仅在已投放卡组盒后显示；原生 10×12 `contentWindow` 位于左上（`x=12, y=-12`），紧凑合法性条紧贴其下方并严格位于 `bagTop` 之上。
- **C 区（右侧统一五态赛事面板）**：固定右上（`x = W - rW - 12, y = -12`），同一窗口承载 5 个状态（未投放 / 已投放 / 1–8 场播报 / 待领奖 / 已领奖与测试再赛）及原版返回商店按钮。

---

## 五、四种状态离线布局预览（非实机截图）

> **声明**：以下 4 张图片均由离线脚本按 `960×540 @ 2× = 1920×1080` 逻辑坐标合成于 `Textures/duel_arena.png`，明确标注 **`NON-LIVE OFFLINE LAYOUT PREVIEW — NOT IN-GAME SCREENSHOT`**，用于静态几何防重叠与分区检查，**不代表实机渲染截图**。

| 状态 | 预览文件 | 几何静态检查 |
|---|---|---|
| 未投放（无左侧空白窗、无右下空白返回窗、禁用按钮清晰可读） | `logs/tournament-04/preview_unplaced.png` | `overlap=False, inBounds=True` |
| 已投放合法卡组（桌面 6 格显示卡组盒、左侧展开 10×12 容器 + 合法性条） | `logs/tournament-04/preview_placed.png` | `overlap=False, inBounds=True` |
| 比赛播报（1–8 场逐步推进、当前对手高亮、胜负绿/红、不遮挡中央对手） | `logs/tournament-04/preview_broadcast.png` | `overlap=False, inBounds=True` |
| 最终结算（名次、胜负、信用点+实物奖励、领取与返回按钮） | `logs/tournament-04/preview_settled.png` | `overlap=False, inBounds=True` |

完整几何日志：`logs/tournament-04/layout.log`（`LAYOUT_CHECK=PASS`）。

---

## 六、定向验证结果（非实机）

完整日志：`logs/tournament-04/verify.log`（**18/18 PASS，0 FAIL**）：
- **投放接受/拒绝（5/5 PASS）**：随身卡组盒 A/B 接受、非卡组盒（`booster_pack`）拒绝、未随身店内后柜台盒拒绝、`null` 拒绝。
- **卡组合法性（3/3 PASS）**：20 张合法卡通过、19 张非法拒绝、同名 3 张非法拒绝。
- **引用绑定与单资产归属（3/3 PASS）**：绑定后 `IsSelectedBox=true` 且原盒仍留在外出背包（`tableSlot` 为空、店内后柜台不含该盒）；双盒切换 A→B 后 A 解除选中、B 绑定成功且两盒均安全留存背包。
- **赛中锁定与离场恢复（3/3 PASS）**：`lockedGrid` 生效后 `IsBoxLocked=true` 且拒绝新投放；`LeaveArena()` 自动清空选中与锁并保留双盒在背包。
- **业务保护合同（4/4 PASS）**：`TestMode == true`；9 档奖励表完整保留（含第 3 名 `1500¢`）；重复领取保护（两次 `Deliver` 仅入账 `2000¢` + `1` 实物）；`zh-CN/ui.json` 与 `en/ui.json` 243 项键值与占位符 100% 一致。

---

## 七、构建、扫描与本地部署结果

- **Release 构建**（`logs/tournament-04/build.log`）：`0 errors, 0 warnings`（`BUILD_EXIT=0`）。
- **Scanner V5**（`logs/tournament-04/scan.log`）：`VERSION=5, MethodsScanned=1100, Refused=False, FINDINGS=none`（`SCAN_EXIT=0`）。
- **备份**：`v0.6.48` 完整备份至 `DeepSpaceTCG/backups/pre-tournament-0648`。
- **发布包**：`DeepSpaceTCG/releases/DeepSpaceTCG-0.6.49.zip`（726 文件）。
- **正式部署**：镜像至 `F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_tcg`（726/726 文件，`SHA256_MISMATCH=0`，`DeepSpaceTCG.dll` SHA-256 = `9DC3C58F2D0CF67B796BCE61B66A351EAA9F7245729076AB8756A4709E753126`），详见 `logs/tournament-04/delivery.log`。

---

## 八、尚待用户实机验证事项（`RUNTIME_PENDING`）

本轮严格遵循预算约束未启动游戏，以下事项待用户亲自进入游戏验收：
1. 拖动随身卡组盒至对战桌 6 格槽位并松手：确认原盒不从外出背包消失、桌面显示卡组盒、左侧自动展开原生 10×12 `contentWindow` 与合法性条、右侧「开始比赛」变为可用。
2. 拖动非卡组盒物品至对战桌：确认被红框拒绝且安全留在背包。
3. 双盒切换：未开赛时点击「取回」或直接拖入第二个卡组盒，确认左侧容器与合法性同步切换且不混卡。
4. 完整比赛流程：点击「开始比赛」确认卡组锁定、8 场播报与加速/跳过正常、赛后解锁并成功领取奖励。
5. 返回商店与视觉检查：确认右下角无空白返回窗、1920×1080 下无遮挡、禁用按钮文字清晰、点击「返回商店」后原卡组盒与 20 张卡牌完整保留在店内并可正常过夜存档。
