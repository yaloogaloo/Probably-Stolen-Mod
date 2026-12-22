# DeepSpaceTCG — STAGE-TOURNAMENT-05 交付报告

- **当前状态**：`IMPLEMENTED / USER_ACCEPTANCE_PENDING`
- **基线版本 → 目标版本**：`v0.6.49` → `v0.6.50`
- **临时测试开关**：`TEMPORARY_TEST_UNLOCK = ENABLED`（`TournamentTestUnlock = true`，保持任意正常外出日可免恩惠进入与重复测试；**禁止上传 Steam Workshop**）
- **本轮修改文件**：
  - `DeepSpaceTCG/TournamentArena.cs`
  - `DeepSpaceTCG/TournamentEntry.cs`
  - `DeepSpaceTCG/Covers.cs`
  - `DeepSpaceTCG/Textures/deck_case.png`（由用户指定源文件 `D:\Temp\复古科幻卡牌收纳盒.png` 预处理替换，原文件未修改）
  - `DeepSpaceTCG/Data/i18n/zh-CN/ui.json`、`DeepSpaceTCG/Data/i18n/en/ui.json`
  - `DeepSpaceTCG/DeepSpaceTCG.csproj`、`DeepSpaceTCG/manifest.xml`、`DeepSpaceTCG/README.md`

---

## 1. 赛场背景消失的实际根因与修复（P0）

- **IL 实证根因**（见 `_tmp/contracts/p0_stage05_audit.md`）：`MapUIManager.ShowStage(loc)` 与 `loc.panelObject` 互相独立，问题并非 `arenaHostPanel` 抑制背景。真正根因是 `ResolveBackground(key)` 调用 `CustomUIManager.Instance.GetSprite(key)`，该方法**仅在 `key` 包含 `':'`（`"modId:spriteKey"` 格式）时才搜索 `ModLoader.Mods` 的 `LoadedMod.Sprites`**。v0.6.49 传入裸键 `"duel_arena"`，导致 `GetSprite` 返回 `null`、`AfterhourStage` 被禁用，画面退回黑色星空。
- **修复**：在 `RegisterArena()` 中将 `backgroundKey` 与 `imageKey` 统一改为 `id + ":duel_arena"`（即 `"deep_space_tcg:duel_arena"`），保持 `stageObject = null` 复用原版外出舞台生命周期，同时保留 `panelObject = arenaHostPanel` 以消除右下角空白返回窗。

## 2. 已投放卡组盒预览为空的实际根因与修复（P0）

- **IL 实证根因（双根因叠加）**：
  1. `GameItemElement` 的物品贴图存于 **`background.image.sprite`**，而 `inner.image` 是空的修饰层容器；v0.6.49 读取 `inner.image.sprite` 恒为 `null`（同时 `ApplyBoxTint` 作用于 `inner.image` 也未着色盒体）。
  2. `GameGridInventory.rectTransform`（`handler.rectTransform`）从未被 `ValidateBackground()` 赋值 `sizeDelta`（仅 `inner` / `background` / `insideBorder` 被设为 `48×32`），导致挂载其下的预览节点尺寸为 `0×0`。
- **修复**：
  - `SyncTablePreview()` 挂载到 `tableSlot.inner.rectTransform`（原生 `48×32` 尺寸），`raycastTarget = false`、`SetAsLastSibling()`，确保仅为只读预览而非第二个实体。
  - `ResolveDeckBoxSprite()` 从 `(selectedBox as GameItemElement)?.background?.image?.sprite` 读取（回退 `CustomUIManager.Instance?.GetSprite(id + ":" + DeckSprite)`），与背包/拖动/商店共享同一份 `mod.Sprites["deck_case"]`。
  - `ApplyBoxTint()` 修正为着色 `(box as GameItemElement)?.background?.image`。

## 3. 最终 UI 布局修改（按用户红框图）

基于 `windowUICanvas` 逻辑分辨率 `960×540` 与动态尺寸定位（非 1080p 物理像素硬编码）：
- **A 区（左上角）**：卡组盒原生 10×12 `contentWindow`（`x=12, y=-12`），未投放时不显示，投放后自动展开，换盒同步切换。
- **B 区（左下角）**：3×2 卡组盒投放区移至原版外出地面左侧空闲区（`x=12, y=-(H-tH-12)`），保留 6 格轮廓、卡组盒预览、简洁摘要与「取回」按钮。
- **C 区（底部中央）**：完整保留原版 `afterhourWindow`（地面库存、口袋、背包），实物奖励直接生成于地面库存。
- **D 区（右下角）**：统一五态赛事面板移至右下角并锚定底边向上扩展（`x=W-rW-12, y=-(H-rH-12)`），包含开赛、8 场播报、加速/跳过、四层结算、领奖与原版返回商店按钮。
- **E 区（中央）**：保持赛场背景、对手与对战桌完整无常驻遮挡，仅在播报单场结束时于顶部中央短暂提示胜负。

## 4. 重复信息清理结果

- 彻底删除 `statusWindow` 字段及左侧独立合法性状态窗。
- 完整合法性明细（张数、同名、本周禁卡、参赛资格、已投放/已锁定状态）统一由卡组盒原生 Tooltip（及投放区摘要链接 `box_tip`）承载。
- 投放区仅显示单行简洁摘要（如 `20/20 · 合法` / `19/20 · 不符合要求` / `20/20 · 存在禁卡` / `20/20 · 比赛中`），右侧赛事窗口仅提示可否开赛，均来自同一套 `DeckCheck`。

## 5. 原版地面奖励交付与资产安全合同

- **交付路径**：新增 `Entry.GiveToGround(string key)`（`TournamentEntry.cs`），生成归属玩家物品后**仅通过 `PlaceOwned(gift, emp.afterhourInventory)` 放置到原版外出地面库存**，绝不直接写入背包或口袋；同时将 `RetryDelivery()` 中待交付奖励自动重试收拢到 `!ModHelper.IsOutsideStore()` 分支（避免外出时越权塞入背包）。
- **满格、部分交付与防重复**：
  - 信用点入账与实物逐件生成解耦；地面满格时 `PlaceOwned` 返回 `false` 并立即销毁未落位实体，`TournamentAward.delivered` 不递增，UI 明确提示「信用点已到账 · 地面空间不足，仍有 N 件待领」并切换为「继续领取」。
  - 已交付完成的奖项不可重复入账或重复生成；全部落位后显示「信用点已到账 · 实物已放置于地面，请拾取」。
- **未拾取离场保护**：`DelegateAfterhourLocation.leaveWarning` 接入本地化提醒 `Duel.leaveGround`，点击原版返回时由原版 `MapUIManager.Return()` → `HiddenStashHelper.HasLooseItemsOnGround()` 自动弹窗确认，不擅自更改原版外出清理或强制塞入背包。
- **九档奖励表**：完整保留（含第 3 名 `1500¢`），零修改。

## 6. 比赛表现层与结算视觉层级修改

- **播报反馈**（零修改 `BattleSimulator`、随机流与赛果）：单场揭晓时触发原版轻提示音（胜 `PlayMatched` / 负 `PlayUnMatched`）并在屏幕顶部中央短暂弹出无遮挡 `toastWindow`（0.62s 自动清除，离场/重置强制销毁）；8 场结束触发 `PlayBeatVictory`（前三名）或 `PlayRegister`。
- **结算四层视觉层级**：第一层 18px 醒目金色最终名次（`最终第 X 名`） → 第二层累计胜负 → 第三层信用点与实物奖励明细 → 第四层明确交付状态、领奖/再赛与返回操作。

## 7. 新卡组盒图标适配与统一资源接入

- **源文件**：`D:\Temp\复古科幻卡牌收纳盒.png`（原文件未修改）— 原始规格 `1536×1024`、`Format32bppArgb`（真实透明背景）。
- **处理过程**（`logs/tournament-05/art.log`）：
  1. 裁切透明外边距（有效主体 `1301×939`），保持原始比例。
  2. 按 `3×2` 原生库存格子（`16px/cell`）适配至 **`48×32` RGBA32 PNG**（有效绘制 `42×30`，居中留 1–3px 安全边距，不透明像素 `1066/1536`）。
  3. 透明加权区域降采样 + 轻微复古工业调色（饱和度 -10%、亮度 -4%）+ 像素轮廓硬边 Alpha 清理（无白边/棋盘格残留）。
- **正式资源路径与统一加载**：替换 `DeepSpaceTCG/Textures/deck_case.png`；更新 `Covers.cs` 对 `48×32` 贴图直接 `FilterMode.Point` + `TextureWrapMode.Clamp` 1:1 创建 `mod.Sprites["deck_case"]`（消除二次双线性模糊），背包、口袋、地面、拖动、商店及左下角 3×2 投放槽均引用同一份 `Sprite`。
- **离线美术对照图（非实机截图）**：`logs/tournament-05/deck_box_art_comparison.png`（明确标注 `NON-LIVE OFFLINE PREVIEW — NOT IN-GAME SCREENSHOT`）。

## 8. 定向验证与离线布局预览（非实机）

- **Stage 05 定向断言**（`logs/tournament-05/verify.log`）：**`15/15 PASS, 0 FAIL`**，覆盖：去重 `statusWindow`、命名空间 `backgroundKey`、`background.image` + `tableSlot.inner` 预览契约、新图标打包 SHA-256 一致、地面部分交付（2/5）→ 满格重试不重复 → 清空后续领（5/5）→ 完成后防重复、拖放拒绝/双盒切换/离场清理、`TestMode=true`、255 项双语键及占位符 100% 一致。
- **四态离线布局预览**（`logs/tournament-05/layout.log`，`LAYOUT_CHECK=PASS`，明确标注非实机截图）：
  - `logs/tournament-05/preview_unplaced.png` / `preview_placed.png` / `preview_broadcast.png` / `preview_settled.png`（四态均 `overlap=False, inBounds=True`）。

## 9. Release、Scanner V5 与本地部署结果

- **Release 构建**（`logs/tournament-05/build.log`）：`0 errors, 0 warnings`。
- **Scanner V5**（`logs/tournament-05/scan.log`）：`VERSION=5, MethodsScanned=1106, Refused=False, FINDINGS=none`。
- **备份与部署**（`logs/tournament-05/delivery.log`）：
  - 备份 `v0.6.49` 至 `DeepSpaceTCG/backups/pre-tournament-0649`。
  - 打包 `DeepSpaceTCG/releases/DeepSpaceTCG-0.6.50.zip`（726 文件）。
  - 镜像部署至 `F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_tcg`（726/726 文件，`SHA256_MISMATCH=0`）。
  - 关键文件 SHA-256 核验通过：`DeepSpaceTCG.dll`、`manifest.xml`、`Textures\deck_case.png`、`Textures\duel_arena.png`、`Data\i18n\zh-CN\ui.json`、`Data\i18n\en\ui.json`。

## 10. 尚待用户实机验收事项（`RUNTIME_PENDING`）

1. 进入决斗大赛场景后 `duel_arena.png` 完整显示（不再黑屏星空），且离场再进生命周期正常。
2. 背包、拖动及左下角 3×2 投放槽均统一显示新卡组盒像素图标（无黑块/白边/空白）；取回与换盒预览同步刷新。
3. 最终四区布局（左上 10×12 容器、左下 3×2 投放区、底部原版地面与背包、右下角向上扩展的赛事面板、无左侧重复状态窗）在实机 1920×1080 下无重叠、无裁切。
4. 赛中单场胜负提示条与轻音效克制自然；结算名次视觉层级清晰。
5. 领取奖励后信用点直接入账、普通卡包/宝可币准确出现在底部原版外出地面库存，可正常拾取；未拾取点返回时触发原版地面物品丢失确认。
