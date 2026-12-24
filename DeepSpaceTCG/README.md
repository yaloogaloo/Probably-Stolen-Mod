# Deep Space TCG v0.7.17

大图预览中，UR 卡恢复与 SR/SAR 同级的周身光晕、外圈光瓣和边缘粒子；卡面内部箔膜反光保持不变。宝可梦、训练家和竞技场/道具 UR 都走同一套稀有度分支。

# Deep Space TCG v0.7.16

卡牌委员会亮底展示回调到约 1.9 秒。展示结束后立刻让 NPC 向右离场，未买下的卡稍作同步延迟后一起向右滑出并淡出；已买下的卡留在原位。洗牌结束与收牌过程保持静默。

# Deep Space TCG v0.7.15

卡牌委员会回退了上一轮的压低弧线、旋转、高罕双闪光晕和两拍拢牌。洗牌结束与离场收牌改为静默。亮底展示结束后，未买下的卡向右平滑移动并淡出，已买下的卡留在原位。盲选 Tooltip、500/1500 定价和约 3 秒亮底展示保持不变。

# Deep Space TCG v0.7.13

卡牌委员会盲选卡背的悬浮窗改回原版排版，并保证足够宽度，不再把「未知卡牌」和翻牌价格挤成窄条。洗牌加入景深缩放与先慢后快再落位的节奏，结束时播放独立的齐牌落桌声。盲选可悬停上浮；亮底停留约 3.2 秒，未买下的 RR 及以上会闪光回弹；离场时未买下的卡向上收拢淡出，已买下的卡留在原位。

# Deep Space TCG v0.7.12

卡牌委员会工作人员的九卡游戏下调了槽位概率，第一次选牌 500、第二次 1500。盲选期间背面只显示未知卡牌和翻牌价格。点击「玩」后波浪翻面并弧线洗牌；买下后立即翻回正面。选满、钱不够或摇铃时，先把剩余背面翻开亮底，再收回未买下的卡。

# Deep Space TCG v0.7.11

对战党随机 20 张 C/U 卡组会排除当周禁卡。幸运值改为全局 `LuckMath.ApplyWeights`：`finalWeight = baseWeight × (1 + k × luck/100)` 后再归一化，开包每 1 点幸运都会生效。新增访客「卡牌委员会的工作人员」，到店亮出 9 张正面卡，选择「玩」后翻成卡背并洗牌，玩家最多花 500 信用点选两次；离场时背面卡收回，已买下的正面卡留在原位。

# Deep Space TCG v0.7.10

对战党卡背占位会绑定现有卡背贴图，并显示本地化名称。点开卡组盒后，无论原版是单击开窗还是激活开窗，都会分帧翻开真实 C/U 卡面并刷新内容窗。

# Deep Space TCG v0.7.9

对战党卡组盒上台时只放 20 张卡背占位，不再同步生成完整卡面。点开后先看到卡背，再分帧翻开实际 C/U 卡。未点开直接对战仍按同一套确定性卡组结算。

# Deep Space TCG v0.7.8

对战党使用原版 `DIALOGUE` 访客和 `DialogChoiceBubble` 选项。卡组盒在排队时预建，到店后放到前柜台；对话过程不再同步建盒或刷卡图。对话结束后可点开该盒只读查看 20 张 C/U 卡，点开后不会被激活回调立刻关掉。离场或获胜后收回。

# Deep Space TCG v0.7.7

对战党改为原版 `DIALOGUE` 访客，选项继续走 `DialogChoiceBubble`。卡组盒在排队时预建，到店后放到前柜台；对话过程不再同步建盒或刷卡图。对话结束后可点开该盒只读查看 20 张 C/U 卡，离场或获胜后收回。

# Deep Space TCG v0.7.6

对战党改用原版对话选项气泡显示「对战 / 拒绝」。开场会报出本局奖励：500 信用点、若干包卡包、两张 R 卡或一张 RR 卡。拒绝后走原生离场。卡组盒改到首句说完后再放到柜台，避免卡住对话弹出。同一批物品奖励只进入同一个存放位置。

# Deep Space TCG v0.7.5

新增访客「对战党」。到店后在前柜台放下可点开查看的卡组盒，内含随机 20 张 C/U 卡。玩家选择对战后，若交易柜台有就绪卡组盒，则复用现有模拟对战结算。获胜随机获得 500 信用点、3–5 包普通卡包、1 张 R 卡或低概率 1 张 RR 卡；落败不扣卡扣钱。对战党每日到访权重 0.08。

# Deep Space TCG v0.7.4

新增物品「SR卡包」(`deep_space_tcg.sr_booster`)，标价 3000 Cr。第 1–4 张沿用普通混合卡包 `slots.csv` 常规概率，第 5 张必出 SR。本轮不上架商店。现实日期 12 月 24 日与 25 日，导师上门时各赠送一次原版礼物，打开后得到 1 包 SR卡包；每个存档每天最多一次。

# Deep Space TCG v0.7.3

卡牌商人在玩家未拥有且未装备幸运卡片时，到店必定尝试在柜台首位上架幸运卡片；已拥有或已装备时不上架。市场委托每日刷新概率改为 75%，三条规则仍等概率抽取。扩展包继续自行提供 `battle_effects.json`，主 Mod 按已发现扩展包自动注册，不硬编码扩展包 ID。

# Deep Space TCG v0.7.2

对战效果改为单一 `EffectVM` 解释器。`Data/battle_cards.csv` 只保留战斗数值；卡牌效果写在 `Data/battle_effects.json`。未单独配置的卡牌解析到 `__default_*` 默认 DSL。扩展包通过 `EffectCatalog.RegisterPackEffects(packId, jsonText)` 注册自己的 `battle_effects.json`，主 Mod 不硬编码扩展包 ID。先手第 1 回合不能攻击。离线转换工具位于 `Tools/EffectConverter/`，不进入发布包。

# Deep Space TCG v0.7.1

卡册卡槽与卡图加载解耦：冷缓存首次打开会先显示卡槽和卡背，再逐张回填卡图。开包动画不再阻塞卡册卡图队列。卸载扩展包后，未知 Card ID 仍保留在卡册存档中，并以“未知卡 / 缺失扩展”占位显示。页脚收录数、筛选数和卡槽占用不再受卡图是否就绪影响。

# Deep Space TCG v0.7.0

对战改为 Pocket 风格快速规则。宝可梦才能进入战斗位和备战位；训练家、道具、支援者和基本能量留在手牌发动模板效果。进化会保留已受伤害和已贴能量。未写入 `Data/battle_cards.csv` 的卡牌继续走稀有度兜底，`other` 类型按简易功能卡处理。

# Deep Space TCG v0.6.75

修复关闭卡册后再打开只剩空白黑框的问题。关闭时保留的卡册页面会重新挂回新窗口，筛选栏、分页和卡牌列表会完整显示。

# Deep Space TCG v0.6.74

卡册窗口只在玩家主动激活卡册物品时打开。拆包点「加入卡册」、拖卡入册、委托扣卡和行情刷新只写入库存；卡册已经打开时才就地刷新当前窗口。

# Deep Space TCG v0.6.73

修复卡册关闭后无法再次打开的问题，避免旧窗口的关闭回调清空新窗口绑定的卡册。

# Deep Space TCG v0.6.71

卡册库存与锁定状态随实体卡册保存，图鉴保留在玩家存档中。旧库存首次迁入第一本合法持有的卡册。没有卡册时等待取得卡册。

# Deep Space TCG v0.6.70

正式支持 `packs.json` 多系列扩展合集；扩展卡名与粉丝称呼由扩展包动态合并。未安装扩展包时仍独立运行 531 张基础卡。本版同时修复主 Mod 高罕卡浮雕蒙版的矩形分块接缝。

# Deep Space TCG v0.6.69

实体卡基础价值固定取卡表 base_price。赛事行情仅参与估价与议价，旧卡在读档或估价时自动校正。

RR 斜向扫光独立于星芒。foil_tuning.json 中 _RRSweepPeak 为峰值，_RRSweepHalfWidth 为沿斜向投影的半高半宽，_RRSweepTextWeight 为技能区相对权重。

基础卡与 SV10 支持英文和西班牙语卡名。卡册可按当前语言卡名、中文名或卡 ID 搜索。

幸运卡片使用原生框选，速拆累计按存档保存，在幸运卡片悬停信息中显示。手动与速拆共用结算界面，多包支持翻页。卡牌商人每次最多首位上架一张。

新增无 DLL 数据拓展包。当前游戏要求原生 Mod 含程序集，请按[模板说明](docs/DeepSpaceTCG_Expansion_Template/README.md)安装到 ModData。

`TEMPORARY_TEST_UNLOCK = ENABLED`

决斗大赛终版体验与美术整改（STAGE-TOURNAMENT-05）：修复赛场背景因未带命名空间前缀 `"deep_space_tcg:duel_arena"` 导致 `MapUIManager.ResolveBackground` 漏查 `LoadedMod.Sprites` 的根因；修复 3×2 投放槽预览因 `GameItemElement.background.image` 误读 `inner.image` 与 `GameGridInventory.rectTransform` 未同步尺寸导致空白的根因；按用户红框图重构为最终布局（左上原生 10×12 容器、左下 3×2 投放区、底部原版地面与背包、右下角向上扩展的五态合一赛事面板、彻底删除左侧重复合法性窗）；实物奖励改为原版外出地面库存（`afterhourInventory`）交付并补齐满格部分领取与离场地面提醒；新增克制的单场胜负提示条、原版音效与四层结算视觉层级；正式接入用户指定新卡组盒美术资源（48×32 点采样 RGBA32，全游戏统一来源）。临时测试开关保持启用，禁止上传 Steam Workshop。

# Deep Space TCG v0.6.49

`TEMPORARY_TEST_UNLOCK = ENABLED`

决斗大赛卡组盒投放故障修复与原版交互布局整改（STAGE-TOURNAMENT-04）：修复 `ItemMouseDragHandler.EndDrag` 前置拦截因 `PixelWindow.rectTransform` 未同步尺寸导致失效、以及 `RescueTableSlot` 误调 `TryAddToPlayerInv` 将卡组盒送回店内后柜台的根因；对战桌改用原版 3×2 `GameGridInventory.SetMachineryStyle()`（清晰 6 格轮廓 + 投放预览）并优先按 `lastInventory == tableSlot` 精确拦截与安全引用绑定；通过 `panelObject` 宿主消除右下角空白返回窗口；重组为三业务区（桌面投放区 / 投放后展开的左侧原生 10×12 容器与合法性条 / 右侧五态合一赛事面板与高对比禁用按钮）。临时测试开关保持启用，禁止上传 Steam Workshop。

# Deep Space TCG v0.6.48

`TEMPORARY_TEST_UNLOCK = ENABLED`

决斗大赛原生化交互重构（STAGE-TOURNAMENT-03）：删除独立深蓝大弹窗、重复场景图与自定义 5×4 预览；进入赛场直接启用原版 `WindowStyle.Machinery` 分区窗口，对战桌挂载原版 3×2 `GameSlotInventory` 拖放判定与安全引用绑定（背包原盒同步标示已投放/锁定状态），左侧直接复用卡组盒原生 10×12 `contentWindow`（赛中只读锁定、赛后自动解锁），合并单一「开始比赛」按钮，右侧展示 1/8–8/8 逐步播报与结算领奖并统一使用原版外出返回。临时测试开关保持启用，禁止上传 Steam Workshop。

# Deep Space TCG v0.6.47

`TEMPORARY_TEST_UNLOCK = ENABLED`

仅本地测试，禁止上传 Steam Workshop。原版外出地图开放时可免恩惠进入测试赛，同次外出可点击「再赛一场」。每场免费，须携带合法的 20 张卡组盒。测试赛独立结算并发放真实奖励，不占正式周赛名额。未发完的奖励回店后重试。

用户明确要求恢复时，将 `TournamentArena.cs` 的 `TournamentTestUnlock` 改为 `false`，递增版本后重新构建、扫描、部署。恢复恩惠、周日闭店、每周一次及正式联动。

# Deep Space TCG v0.6.45

解锁报名恩惠获赠实体卡组盒。周日闭店后携带盒子外出，免费参加决斗大赛。

# Deep Space TCG v0.6.32

回退 v0.6.31 的 YGO 浮雕叠加层（`ApplyYgoRelief` / `_YgoReliefStrength`），恢复接入前箔膜状态。

# Deep Space TCG v0.6.31

SR/SAR/UR 无损叠加 YGO 风格伪法线浮雕层（`_YgoReliefStrength`，可热关）。不改动既有彩虹/碎钻/暖金与低稀有度路径。

# Deep Space TCG v0.6.30

仅调整 SR、SAR、UR 浮雕明暗边和光带范围，增强高对比文字边缘保护。保留 _EtchStrength 热调参。

# Deep Space TCG v0.6.29

SR、SAR、UR 使用固定在卡面的蚀刻高度梯度生成伪法线，倾角控制反光亮边和背光暗槽。_EtchStrength 为 0 时关闭浮雕，保留原有偏光与闪粉。

# Deep Space TCG v0.6.28

放大预览由卡面直接采样鼠标位置，俯仰与偏航最大 7°，侧倾最大 2.45°，移出回正。游戏运行时编辑本地 Mod 根目录的 foil_tuning.json，有活动卡面时每秒检查一次文件内容，无需重启。错误配置保留上次有效参数，日志搜索 [DeepSpaceTCG/Foil]。

每档可设置 _EtchStrength（蚀刻）、_EtchScale（平铺 0.25–12）、_GlitterStrength（闪粉）、_RainbowStrength（光谱）、_GoldTintStrength（金色）与 _HoloBlend（总混合）。除平铺外均为 0–1。蚀刻仅 SR/SAR/UR，碎钻用于 RR/SAR/UR，暖金仅 UR。缺省字段使用 Shader 默认值。设 _HoloBlend 为 0 可对照原画。

# Deep Space TCG v0.6.27

### 配置与语言

- 游戏语言 zh、zh-Hans 对应 Data/i18n/zh-CN。其他语言优先同名目录，缺文件或空键使用 en。复制 en 目录即可新增语言。卡图不随语言变化。en 的 cards.json 与 decks.json 目前保留繁中模板。
- Data/npcs.json 使用 Role 枚举名作为稳定 ID。Merchant 的 weekly_weight 按周一到周日排列，0 至 1 表示当日到店概率。其他访客的 daily_rate 是日概率。Citizen、Fighter、Fan、Duelist、Bankrupt 互斥，总和不超过 1。Collector 是原版上层区访客在场时对合格顾客的替换概率。原版展示柜预测和剧情队列仍独立生效。已生成的当日访客沿用存档。
- Data/newspapers.json 的 champion、ban、market 对应固定版位。image 只填 Data/NewspaperImages 下的 PNG 文件名，空值隐藏。标题和正文接受 {champion_name}、{champion[0]}、{underdog[1]}、{banned[0]}。无索引取第一项，空值越界留空。无赛果可配 body_key 加 .empty，单张禁卡可配 .single。
- cards.csv 的 name 填卡号键，type 使用 grass/fire/water/lightning/psychic/fighting/dark/steel/dragon/colorless。decks.json 的 name、archetype、key_cards_summary 填语言键。card_download_map_zh.csv 保留原卡名身份供同名判定和旧存档使用，翻译请编辑 i18n 的 cards.json。旧对白保存在项目 legacy/dialogues_zh.json。
- 修改公共配置后重启游戏。切换语言后重新打开已有窗口，已生成对话可能沿用原语言。
- 以下为历史版本记录，字段说明以本节为准。

# Deep Space TCG v0.6.26

卡面使用 Bundles/ptcg_foil.bundle。构建前运行 ./FoilSource/Build.ps1，纹理来源及限制见 FoilSource/NOTICE.md。

拆包受限美化：撕开即藏提示、封口细白芯、R/RR/AR 对比微调、粒子大小分层与阻尼渐隐；不改引导条几何与切场时序。

# Deep Space TCG v0.6.24

拆包溢出光美学微调：UR 去脏提芯+金粒子，SAR 银白统合，SR 中心亮金白，R/RR/AR 可见度上调一档。

# Deep Space TCG v0.6.23

AR 拆包溢出光改为鲜亮翠绿 `#22C55E` / `#4ADE80` / `#ECFDF5`，去掉发闷暗蓝绿。

# Deep Space TCG v0.6.22

拆包溢出光配色升级：R 冰青蓝、AR 极光翡翠、SR 绯红金、SAR 珠光镭射、UR 暗金熔火；SR/SAR/UR 粒子密度 +25%/+40%/+50%。动作时长与轨迹不变。

# Deep Space TCG v0.6.21

宝可梦卡册 ESC 接入店内 `PaperPanelFocusStamp` 焦点栈，与交易窗等同按一次只关最顶层。

# Deep Space TCG v0.6.20

新增以物换物 NPC「破产的牌佬」：用一张 R 及以上卡牌，在原版三档柜台中换梦尘 / 水配给 / 生肉（小）。

# Deep Space TCG v0.6.19

收藏党收购 R 及以上，禁卡仍按 200%。卡牌商人周一固定到店，其余日子为 25%。买家与卖散卡 NPC 合并为 75% 出现率。

展示柜已经预测买卡顾客时，卖散卡的决斗者仍会到店。买卡顾客继续共用原来的名额，卡牌商人逻辑不变。

支付决斗大赛报名费和首次领取奖金时，沿用原版信用点变更音效。

参赛卡组位于右侧桌面、档案箱前方和收音机左侧，与档案箱共用原版物品交互，打开方式取决于游戏的单击交互设置。可直接拖入自有单卡。原版物品提示显示容器信息，附加卡牌数量与报名状态。

决斗通知卡使用 32×16 横版名片贴图，占 2×1 格。上层区卡牌收集党对非禁卡 RR 及以上显示收藏加成，对禁卡仅显示禁卡溢价。

参赛卡组使用原版 Machinery 窄标题栏。数量和同名违规提示独占网格上方一行，报名按钮位于底部独立区域。

参赛卡组改用原生 PixelWindow 和 10×12 GameGridInventory，最多容纳 20 张 2×3 单卡。旧档按原卡号列表恢复，窗口内直接拖放。卡册区域阻断底层物品拾取。

v0.6.7 参赛卡组窗口固定复用 20 个槽位。存取卡牌时保留窗口位置，关闭或隐藏后释放 ESC 焦点。

每次修改均须递增版本号，同步项目、manifest 和发布包文件名。v0.6.6 将收集党的兴趣判定与预算检查分开，拆包停稳后分帧预热卡图。解锁后打开桌面卡盒或拖入卡牌，每周支付 500 Cr，周日闭店后以 20 张、每个卡名最多两张的卡组参加九人单循环。点击交易柜台的通知卡领取本届奖金。

v0.6.5 修复「报名决斗大赛」恩惠因缺少 `state=1` 导致按钮置灰不可解锁及独立分组的问题（现归入「推荐」分组并兼容自愈旧存档），同时将恩惠注册延后至进档就绪后执行，彻底修复 v0.6.4 启动期 NRE 截断读档钩子导致的卡册显示 0 种问题。开包按当前幸运值绝对值百分比至多重抽一次，正值取高，负值取低。冠军热门卡卖给卡牌战力党时额外获得强度加成 +40%。

正式模式使用 Data/dev_test.csv 的 false，未拆封卡包售价 100 Cr，卡位表与 Data/slots.release.csv 一致。每位先决定稀有度，再按档内 weight 抽取。

|卡位|C|U|R|RR|AR|SR|SAR|UR|
|---|---|---|---|---|---|---|---|---|
|1|82%|18%|0%|0%|0%|0%|0%|0%|
|2|76%|24%|0%|0%|0%|0%|0%|0%|
|3|58%|42%|0%|0%|0%|0%|0%|0%|
|4|53.936%|40%|5.5%|0.5%|0.06%|0.004%|0%|0%|
|5|32.7304%|55%|10.5%|1.5%|0.24%|0.026%|0.0035%|0.0001%|

## v0.6.3 经济与操作

无周行情时基础期望为 101.96164 Cr。运行 `dotnet run --project Tests -c Release` 可复现 100 万包配对模拟，种子 61075。首抽均价 102.09590 Cr，幸运 +75 后均价 128.90960 Cr。战力党对冠军热门卡按三倍市价再加 40%，与零售加价在原版同栏相加。

- Ctrl+B 打开卡册。拖动有库存的卡至仓库、背包、前柜台或交易柜台。原生绿格松手取出一张，红格、右键和 Esc 不扣卡。
- 默认左 Alt、左 Shift、Delete 分别配合左键单击送往交易柜台、展示柜、垃圾桶。跟随原版改键。目标缺失、锁定或已满时保留库存。普通单击仍可赏卡。
- 收集党收购预算内的 RR、AR、SR、SAR、UR 和任意稀有度禁卡。只有 SR、SAR、UR 同时属于奢侈品。
- 每天 40% 安排买家，6% 安排散卡卖家，两者互斥。买家按萌新 45%、战力党 25%、情怀党 30% 分配。当天队列有原版上层区访客时，买家有 25% 概率换成收集党。原版展示柜招来的卡牌顾客优先占用名额。卡包商人周一必到，其余天 12%。收租日只允许排在房东之前。
- 卡牌情怀党按本命名字包含匹配。展开交易行，在「市场与商人」查看「-情怀加成 (+75%)」，与零售加价同栏相加，不改变标签和市价。例如皮卡丘覆盖当前卡池 9 张。用买家预算足够的版本验证成交。

## 自测

1. Ctrl+B 底部总价值为册内当前市价乘数量，筛选和分页不影响总额。实体卡册的原生预估价在此基础上加 150 Cr。将单卡移入和取出，对照原生悬停价格。
2. F9 → Command → TCG FX Preview 试撕 SAR 和 UR。达到 88% 时震动并播放 gold_shake.wav，每包一次，爆卡 bloom.wav 最早在 140 毫秒后响起。
3. Ctrl+J 检查本周四名参赛者，F9 → Command → TCG Next Monday 推进一周，查看冠军阵容和行情。仅在测试档使用此按钮，周历偏移会写入存档。相同卡牌 ID 冲突时冠军优先。
4. 周日结算，周一公告。冠军牌组 2 张禁卡、10 张热门卡，第四名牌组 10 张冷门卡。三组按完整卡名互斥。同名各版本共享状态，各自基础价不变。普通版与 ex 等名称不同的卡分别计算，市价倍率依次为 2、3、0.5。升级保留排名和奖金，旧榜同名冲突按禁卡、热门、冷门优先级去重并补齐，未结算周按牌组 ID 更新阵容。

## 牌组说明

Data/decks.json 的 core_cards 逐张列出 20 个卡号，重复表示张数。每套有 16 个独立 ID，同名合计最多两张。每套至少 12 个独立卡名，任意两套合计至少 22 个不同卡名。source 仅供追溯构筑原型。当前卡池缺少多龙梅西亚、索财灵等进化前身。快速赛仅依据 tier_weight 和随机数排名，不模拟能量、进化或官方赛制的合法性。

|牌组与来源|核心卡摘要|权重|
|---|---|---|
|[多龍巴魯托ex · 耿鬼咒擊](https://limitlesstcg.com/decks/list/18917)|多龍巴魯托ex ×2、月月熊 赫月ex ×2、夜間擔架 ×2|1.24|
|[猛雷鼓ex · 碧草增幅](https://limitlesstcg.com/decks/list/18918)|猛雷鼓ex ×2、厄鬼椪 碧草面具ex ×2、古劍豹 ×2|1.23|
|[噴火龍ex · 大比鳥檢索](https://limitlesstcg.com/decks/list/18919)|噴火龍ex ×2、大比鳥ex ×2、皮寶寶 ×1|1.21|
|[賽富豪ex · 波克基斯](https://limitlesstcg.com/decks/list/18922)|賽富豪ex ×2、波克基斯 ×2、夜間擔架 ×2|1.22|
|[賽富豪ex · 雷電引擎](https://limitlesstcg.com/decks/list/18931)|賽富豪ex ×2、鐵臂膀ex ×2、皮卡丘ex ×2|1.12|
|[多龍巴魯托ex · 礎石封鎖](https://limitlesstcg.com/decks/list/18932)|多龍巴魯托ex ×2、厄鬼椪 礎石面具ex ×2、月月熊 赫月ex ×2|1.14|
|[太晶工具箱 · 水井葉伊布](https://limitlesstcg.com/decks/list/18945)|厄鬼椪 水井面具ex ×2、葉伊布ex ×2、太樂巴戈斯ex ×2|1.09|
|[多龍巴魯托ex · 黑炎雙核](https://limitlesstcg.com/decks/list/18954)|多龍巴魯托ex ×2、噴火龍ex ×2、火恐龍 ×2|1.14|
|[未來雷電 · 鐵臂膀](https://limitlesstcg.com/decks/list/18963)|鐵臂膀ex ×2、皮卡丘ex ×2、鐵斑葉ex ×2、夢幻ex ×2|1.08|
|[火伊布ex · 伊布工具箱](https://limitlesstcg.com/decks/list/18969)|火伊布ex ×2、葉伊布ex ×2、伊布ex ×2、厄鬼椪 水井面具ex ×2|1.1|
|[美納斯ex · 礎石壁壘](https://limitlesstcg.com/decks/list/18990)|美納斯ex ×2、醜醜魚 ×2、厄鬼椪 礎石面具ex ×2|0.95|
|[噴火龍ex · 耿鬼奇襲](https://limitlesstcg.com/decks/list/19002)|噴火龍ex ×2、火恐龍 ×2、小火龍 ×2|1.02|
|[太樂巴戈斯ex · 肯泰羅](https://limitlesstcg.com/decks/list/17937)|太樂巴戈斯ex ×2、大比鳥ex ×2、赤松 ×2|1.12|
|[賽富豪ex · 多龍終結](https://limitlesstcg.com/decks/list/17938)|賽富豪ex ×2、多龍巴魯托ex ×2|1.08|
|[轟鳴月ex · 桃歹郎毒攻](https://limitlesstcg.com/decks/list/17969)|轟鳴月ex ×2、桃歹郎ex ×2|1.04|
|[噴火龍ex · 水井奇襲](https://limitlesstcg.com/decks/list/17970)|噴火龍ex ×2、厄鬼椪 水井面具ex ×2、太樂巴戈斯ex ×1|1.01|
|[多龍巴魯托ex · 大比鳥](https://limitlesstcg.com/decks/list/18000)|多龍巴魯托ex ×2、大比鳥ex ×2、月月熊 赫月ex ×1|1.0|
|[賽富豪ex · 巨鉗螳螂](https://limitlesstcg.com/decks/list/18023)|賽富豪ex ×2、巨鉗螳螂 ×2、飛天螳螂 ×2|0.96|
|[卡比獸 · 莉佳封鎖](https://limitlesstcg.com/decks/list/12258)|卡比獸 ×2、枇琶 ×2、厄鬼椪 礎石面具ex ×2、莉佳的招待 ×2|1.04|
|[大比鳥ex · 面具控制](https://limitlesstcg.com/decks/list/12246)|大比鳥ex ×2、厄鬼椪 礎石面具ex ×2、厄鬼椪 水井面具ex ×2、月月熊 赫月ex ×1|1.13|
|[閃電鳥ex · 鐵臂膀快攻](https://limitlesstcg.com/decks/list/12241)|鐵臂膀ex ×2、月月熊 赫月ex ×2、夢幻ex ×2|1.18|
|[蒼炎刃鬼ex · 棄能劍](https://limitlesstcg.com/decks/list/16357)|蒼炎刃鬼ex ×2、夜間擔架 ×2|1.02|
|[破空焰ex · 古代強襲](https://limitlesstcg.com/decks/list/16392)|破空焰ex ×2、夜間擔架 ×2|0.97|
|[三首惡龍ex · 大比鳥](https://limitlesstcg.com/decks/list/14943)|三首惡龍ex ×2、大比鳥ex ×2、月月熊 赫月ex ×2|1.03|
|[鐵武者ex · 赫月收尾](https://limitlesstcg.com/decks/list/15013)|鐵武者ex ×2、月月熊 赫月ex ×2、厄鬼椪 礎石面具ex ×2|0.94|
|[未來工具箱 · 鐵頭殼](https://limitlesstcg.com/decks/list/15245)|鐵頭殼ex ×2、鐵斑葉ex ×2、鐵武者ex ×2、赤松 ×2|1.0|

## v0.5.4 历史说明（测试开关与音效数量已更新）

# Deep Space TCG v0.5.4

[启动日志](logs/startup-0.5.4.log) 中的 ModLoader 版本和 audit 为 0.5.4。封面模块沿用了旧版 0.5.2 日志前缀。独立安装包 DeepSpaceTCG-0.5.4.zip 直接解压到游戏 Mods 目录。更新前保留个人修改的 Data/dialogues_zh.json、Data/dev_test.csv 和本地素材。

## 进店验收

1. 按 Ctrl+B。标题栏可移动窗口。左右各 3×3，合计 18 个透明卡袋。左上箭头切换方向，稀有度、价值、先后、默认分别按档位、行情、当前入册顺序、编号排列。旧存档原来按 ID 写入，历史顺序无法恢复。清空一种后再次入册会排到最后。右上按档位筛选。左下显示匹配种数，右下显示册内全部种数和页码。
2. 把卡册移到仓库旁，拖卡经过背包、前柜台、仓库和自有储物容器。空位应出现六个绿色格，冲突或锁定应出现红色。拖影在格子旁。只在有效落点松手才转移一张，右键、Esc、失焦或在空白处松手均取消。移入、移出后对比册内数量与实物总数，确认窗口没有回中。
3. 悬停查看原版富文本，点击放大。R 冰蓝微星、RR 紫色呼吸十字星、AR 青色萤火、SR 金橙星屑、SAR 彩虹棱镜、UR 金环与金箔。预览没有实心边框。点击背景或 Esc 关闭。
4. 商人处购买 2×3 卡包，左右拉动剪刀后停住。停止拉动时不应继续出声。撕完只响一次，按最高稀有度播放 paper、chime、rise、bloom。5 个音效在 Sounds 下，由原生音效通道播放，遵循游戏音量设置。Data/dev_test.csv 的 temp_test_mode 当前开启，验收完可改 false 并重启。
5. 构建使用 dotnet build -c Release。执行 dotnet run --project Tests -c Release 以及 dotnet run --project Tests/Native -c Release。在项目根目录运行 python tools/BuildMaterials.py，可离线生成插袋底纹和 5 个 WAV。原生测试使用本机游戏程序集，跳过需要 Unity 场景的贴图重建。测试不替代实际拖拽、试听和 1080p 画面验证。

## 以下仅为 v0.4.3 历史记录，商品尺寸、卡池、开包、卡册与快捷键以当前版为准

<details><summary>展开历史记录</summary>

# 深空卡牌 v0.4.3 · 滑动撕封与本地封面

退出游戏，把 DeepSpaceTCG-0.4.3.zip 解压到游戏 Mods 下。更新时一并覆盖 DLL、manifest.xml、Data、Textures。确认 Mods/deep_space_tcg/manifest.xml 和 DLL 同级。旧版卡池的列名、稀有度与权重格式已经变更，不要混用旧 CSV。上一版为 DeepSpaceTCG-0.4.2.zip，勿同时加载。

## 验收后删除或关闭 temp_test_mode

当前安装包默认开启。退出游戏，将 Mods/deep_space_tcg/Data/dev_test.csv 第二行 true 改为 false，或直接删除该文件。重新启动后商人恢复 50 Credits，抽卡自动使用原有 Data/slots.csv。Data/slots.release.csv 是正式概率的相同备份。重新覆盖安装验收包会重新开启测试。

验收时商人的每包参考价为 1 Credit，仍走原生议价。购入后卡包恢复正式市价。Data/slots.test.csv 前三位保持 C/U，第四位 R 20%、RR 50%、SR 15%、SAR 10%、UR 5%，第五位 SR 35%、SAR 35%、UR 30%。每包至少一张 UR 的概率为 33.5%，同档内部权重不变。

## 第一天实机检查

1. 新档保留原版导师顺序。旧档读档时检查赠礼标记和自有卡册，已有卡册时静默补记。未领取且无卡册时安排导师当天到访，房东已到或已闭店则顺延。对话后卡册与笔记优先放谈判柜台，其次背包，满时每 2 秒重试。
2. 购买一包，背包留出 5 格。自有卡包为 1×2，在前柜台或背包右键激活，也可以通过 F9 → Command → TCG Open Packs。选「拆开卡包」，从剪刀处向左拖动，可松手后接着撕。批量合并两处自有卡包，不包含顾客的货物。三包都在背包内时先留 11 格，三包都在柜台时留 15 格。
3. 卡面优先使用[50 张卡图命名对照表](Textures/cards/README.md)对应的自定义图片。安装包已含本地 50 张卡图。缺图时仅显示卡片信息和缺图提示。
4. 在 Textures/cards 替换图片后用 F9 → Command → TCG Reload Art，修改 CSV 后重启。检查卡册网格、详情、撕封、结算的比例和覆膜效果。

## v0.4.3 启动验证

OnEnable 只订阅 OnModAssetsLoaded 和 OnModItemDirectoryInit。自身资源加载完成后读取验收开关、市场、卡池与对应槽位 CSV。若物品目录先初始化，则在注册商品前读取，两条路径共用一次初始化。控制台应显示 TCG ready: 50 cards + 1 booster + 1 album。Player.log 中 audit: deep_space_tcg v0.4.3 应包含 running=True。本次仅打包，未验证游戏启动。

## 卡册与开包

Ctrl+B、周刊底部「打开卡册」或 F9 → Command → TCG Album 均可进入。每页 10 种，点击卡面打开详情。未解锁的卡在列表里标记未解锁，详情可预览，预览不计入解锁。按稀有度、属性、是否持有、每周状态组合筛选。编号、稀有度、持有数量、市价均可切换升序或降序，重置恢复默认。持有数据在开窗、换页、切换筛选或点击刷新持有时重算。

图鉴按存档记录曾获得的单卡 ID，键为 album.unlocked.v1。升级会登记现存的自有单卡，更早版本已卖掉且没有实物的卡无法追溯。图鉴与持有量分开，卖完仍显示解锁。估值是每种卡当前市价乘持有量之和，不含卡包、商人库存或顾客偏好加价。卡册合并显示数量，实际商品仍占用原版格子。

背包或前柜台右键激活自有卡包，选择「拆开卡包」。首次有效左滑或一键跳过时校验所有权、放置五张卡后消耗原包。开始前可取消，出现漏光后关闭不会退包或撤回五张卡。进度由右向左，只增不减。撕完后按抽取顺序横排展示，重复卡只标记第一次新解锁。批量模式仍按稀有度汇总。

## 封面热加载

在 Mod 根目录放入 Textures/booster_pack.png（建议 1:2）和 Textures/album_cover.png（建议 4:3）。两张图片分开读取，按比例居中裁切。本包的两张商品图已单独取景，按文件内容识别，换图后自动恢复居中。缺少有效卡包封面时单包模式会提示并保留卡包。物品纹理内缩留透明边，占格仍为 1×2 与 4×3。替换后按 F9 → Command → TCG Reload Art。该操作关闭当前演示并刷新卡册，不会重复发放。

### 收藏与特效检查

1. 先记下原有进度和余额。在 F9 → Command → TCG FX Preview 选择本包最高稀有度，分别试撕 C、U、R、RR、SR、SAR、UR。检查闪光、高光、流光、彩膜和全屏金光，确认退出后光效消失。再试中途跳过，确认没有获得实物或解锁图鉴。
2. 用 F9 → Spawn → TCG Cards 生成 dstcg_038 共 12 张，确保有足够空格。打开卡册，按 RR、斗、已拥有筛选，确认月岩巨像的数量在原有基础上增加 12，图鉴最多增加一种。检查详情、四种排序的两个方向、翻页和重置。
3. 在测试存档中购买一张未拥有的卡，再卖完该卡。刷新持有后数量应为 0，图鉴仍然解锁。过夜保存并重载，再核对图鉴、持有估值和周赛倍率。
4. F9 生成 3 包，背包预留 15 格。先试单开取消，再撕一半后跳过，验证少 1 包、多 5 张。批量开余下 2 包应直接显示 10 张结算，重复卡合并，首获和 SR 以上分别高亮。
5. 再试只剩 4 格时开包，确认保留卡包、没有新增实体或解锁图鉴。  

## 玩家的第一周

在店内按 Ctrl+J 打开独立《深空 TCG 周刊》，或在背包或前柜台右键激活自有卡包查看周赛。各周从周一到周日，原生日数第 1 天为周一。首周尚无战报与禁卡。周一至周五可在周刊输入正整数，点选手按钮直接下注，每周限一次，立即扣款。四人等概率，押中返还 4 倍（含本金），未中无返还。周日睡前开奖，下一期显示结果。选手每人从卡池独立抽 8 张，同组不重复，组间可重复，最高稀有度卡为展示王牌。

冠军卡组最高稀有度优先禁 2 张，同档随机，其余 6 张热门。第四名卡组去除冠军卡组后为冷门。禁卡优先于热门，热门优先于冷门，第二、第三名不影响价格。新结果覆盖上期。每天的买家画像、预算、心头好和货单，以及卡组、排名、下注、奖金和测试周历偏移通过 league.v1 随原生夜间存档保存。活跃的原生对话和队列由游戏负责。

## 正式模式经济参数

- Data/market.csv 设置未拆封卡包 50 Credits，全体买家接受卡包。原生预算与交易结算保留。散卡市价为 base_price 乘本周倍率，四舍五入到整数，最低 1。普通 ×1.0，禁卡 ×2.0，冠军热门 ×1.5，垫底冷门 ×0.7。无每日随机波动。
- Data/cards.csv 每行使用 id,name,type,rarity,base_price,weight,texture_path。UTF-8 简单逗号分隔，字段内不用逗号、换行或引号。只追加新 ID，保留旧 ID。各档至少一张，每卡权重为正整数，每档总权重不超过 2147483647。卡牌实体 ID 使用 deep_space_tcg.card. 加 id。卡包为 deep_space_tcg.booster。旧卡 dstcg_038 至 040 升为 RR。
- Data/slots.csv 每行 10000 份，先抽稀有度，再按该档内 weight 抽具体卡。前 3 位仅 C/U，第 4、5 位均可低稀有度。每张独立，可以重复。白包指全为 C 或 U，理论概率 94.5% × 77.6% = 73.332%。

| 稀有度 | 张数 | 基础价 | 前三位每位 | 第四位 | 第五位 |
| --- | ---: | ---: | ---: | ---: | ---: |
| C | 18 | 2–6 | 75% | 62% | 37.5% |
| U | 14 | 6–14 | 25% | 32.5% | 40.1% |
| R | 5 | 18–45 | 0 | 5% | 18% |
| RR | 3 | 70–150 | 0 | 0.4% | 3% |
| SR | 5 | 220–800 | 0 | 0.1% | 1% |
| SAR | 3 | 1200–12500 | 0 | 0 | 0.3% |
| UR | 2 | 15000、500000 | 0 | 0 | 0.1% |

银河盘龙与创世白鲸的 UR 内权重为 19999 和 1。只有第五位能出 UR，概率为 0.1%。创世白鲸在 UR 中占 1/20000，单包概率为 1/20000000（0.000005%）。银河盘龙单包概率为 0.099995%。开发者直接生成单卡不走开包概率。

## 来客与交易

每天安排一位买家，普通人、战力党、情怀党、上层区收集党权重依次为 45%、25%、20%、10%。预算分别为 150–500、500–1500、500–1500、2000–4500。四类均接受所有档次的非禁卡，实际可购金额受余额约束。普通人无加成，战力党对热门 ×1.4，情怀党对本次随机心头好 ×1.75，收集党对 SR/SAR/UR ×1.2。只有收集党接受禁卡，再乘 ×1.3。市场与偏好分开计算，买家加成不写回物品。

周一安排卖 6 包的卡牌商人，其余日期每天 20% 机会。决斗者卖家每天独立 10% 机会，带来 5 张可单挑的卡。单张依次按 C 45%、U 35%、R 15%、RR 3.8%、SR 1%、SAR 0.19%、UR 0.01% 和档内权重产生。已撤除旧版 householdTable 注入。第 1 天将导师和同一位周一卡牌商人排在前两位，其他顾客保留相对顺序。周刊列出当日自然到店计划，F9 额外测试访客不计入计划。

## 正式模式实机验收

游戏目录中存在 dev.txt 时，F8 运行 mod-scan deep_space_tcg，启用后入店。F9 控制面板下列按钮无需控制台参数。若 F9 遮挡窗口，先收起 F9。

| 位置 | 按钮 | 操作 |
| --- | --- | --- |
| Command | Reset Intro Album | 重查并补发缺失的实体卡册 |
| Command | TCG Open Packs | 试拆首个可用的自有卡包 |
| Command | TCG Reload Art | 清除卡图缓存，重新按路径读取图片 |
| Command | TCG Album | 打开星图收藏卡册，与 Ctrl+B 相同 |
| Command | TCG FX Preview | 选择 C 至 UR 预览撕封与五卡结算，不扣包、不发卡、不写入图鉴 |
| Command | TCG Weekly | 打开独立周刊，与 Ctrl+J 相同 |
| Command | TCG Next Monday | 结算当前 TCG 周、兑现下注、生成下一周和周一来客。只推进 TCG 日期，偏移随存档保留，不跳过本体日程 |
| Command | TCG Audit | F8 输出画像、预算、心头好与商品 ID、所有权、倍率基点、市价及议价参考值 |
| Command | TCG Pack Preview | F8 预览一包，不生成实物 |
| Spawn | TCG Packs / TCG Cards | 输入 1–100，选择背包、玩家前柜台或当前卖家供货，单卡 ID 留空时等概率随机 |
| Spawn | TCG 卡牌商人 / TCG 决斗者卖家 | 下一位来访，保留正在进行的交易 |
| Spawn | TCG 普通人 / TCG 战力党 / TCG 情怀党 / TCG 上层区收集党 | 各自生成对应模板与预算，下一位来访 |

1. 入店先按 Ctrl+J 检查五个版块。第一个周一开门等待商人，逐包购买，确认市价 50、余额和所有权。测试决斗者卖家时只买一张，其余留在柜台。
2. 生成 3 包，预留 15 个空格。右键激活单开 1 包，再批量开余下 2 包，验证 15 张实物、无保底和汇总。只有 4 格空位时应回滚当包，不扣包。生成 dstcg_038 验证 RR。
3. 周五或之前下注 10，检查立即扣 10 且不能重复，周六封盘。用测试存档执行 TCG Next Monday，或等周日自然结算。押中到账 40，否则 0。重载同周存档检查阵容、禁卡、奖金没有重抽或重复发放。
4. 按周刊里的卡名在 Data/cards.csv 找到 ID，生成热门、冷门和低价禁卡。依次强制四种买家；顾客到店后执行 TCG Audit，按 favorite 生成情怀目标。将自有卡放到交易区，再次执行 TCG Audit，比对 unit 与 offer，试取消和成交。热门与冷门市价不随日变化，换买家后偏好不残留。
5. 让四类买家都试收卡包。禁卡只给预算足够的收集党。例：禁卡若为 dstcg_041，基础价 220，市价 440，收集党偏好系数 1.56，对应约 686。用 dstcg_050 验证日常预算不会自动扩大。夜间保存并重载检查价格和旧卡 ID。

## 构建和依据

在本目录运行 .NET 8 SDK，可按本机安装位置设置环境变量 GameManagedDir 指向 Probably Stolen_Data/Managed。

```powershell
dotnet build -c Release
dotnet run --project Tests -c Release
dotnet run --project Tests/Native -c Release
```

逻辑测试读取构建产物并校验默认数据。Native 测试用无渲染 GameItem 子类和本机游戏的商品目录、SaveManager.EncodeNodes / DecodeNodes、StoreClient 判断及预算方法，直接调用补丁判断，不加载 Unity 场景。未覆盖真实 UI、顾客排队对话、补丁运行时挂载、真实存档落盘和现金结算。

[本地官方指南](../MatterReplicator/_tmp/ModdingGuide.md) 的 Mod Assets、Hook Points、Saving Mod Data、Custom UI、Game Options、Starting Scenarios、Adding your own debug buttons、Harmony Patches 为接入依据。对指南未逐项列出的模板、字段和交易方法，另核对了本机 Assembly-CSharp.dll。Visitors.cs 通过 OnGenerateCustomerVeryLate 引用 StoreClientList.CreateSpacerClientFood、CreateUpperLowerVisitor 及 StoreClientListSupplier.CreateScavHouseholdSeller、CreateScavMaterialSeller，MerchantTemplate 为后续美术扩展入口。Harmony 补充分类名称、买家判断、柜台估价和快捷键。未修改原版报纸。




</details>
