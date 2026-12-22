# Foil Workbench

在 DeepSpaceYGO 根目录执行，默认使用本机 Unity 2021.3.45f2、D3D11、青眼光龙、Rank 5、finish 0 和项目根 foil_tuning.json。可用 `-Unity` 指定同版本 Unity.exe。无需 Steam、存档、Mod DLL 或 AssetBundle。

```powershell
# 交互模式，已打开同一项目时也可用 Tools / DeepSpaceYGO / Foil Workbench
pwsh -File scripts/preview-foil.ps1 -Open
# 单次，四姿态
pwsh -File scripts/preview-foil.ps1 -Size Zoom -Sheet -CompareFoil -OutDir logs/foil-workbench/ref
# 连续预览，先启动后台 Editor，随后自动复用
pwsh -File scripts/preview-foil.ps1 -Size Normal -Resident
pwsh -File scripts/preview-foil.ps1 -Size Detail -Card Textures/cards/ygo_004.jpg -Rank 5 -TiltX 0.83 -TiltY 0 -DebugView 2 -Candidate logs/rank5-material-study/A-stepped-grains.png -Config foil_tuning.json
pwsh -File scripts/preview-foil.ps1 -StopResident
```

- 未指定 `-Suite` 或 `-Sheet` 时输出单张 pose.png。Tilt 输入为 [-1,1] 的稳定值，右、上为正。四姿态默认用 0.83 和 0.81，可改。默认输出 768×864，保持卡图比例和 78% 画高，窄画幅限制卡宽。对照时固定分辨率。Rank 0 用 UI/Default，1～7 走正式 Shader。DebugView 省略时读取配置，0 为正式显示，1～7 限 Rank 5～7，8～10 限 Rank 5。
- 候选必须是已适配的 Foil V3 数据 PNG。Rank 5 替换 Diag，6、7 替换 Ortho。临时导入沿用正式 .meta，单独 GUID，读出后删除。比较 A/B 时左侧使用项目材质和根配置，右侧使用预览输入。滑块仅影响内存，重载后重置。勾选 Mouse tilt 后在卡面移动，空格锁定，Save fixed pose PNG 保存当前姿态。切换 Rank 后要确认候选适用于对应通道。
- CLI 输出 JSON，退出码 0 表示请求成功。渲染结果看 `directory/result.json`，同名输出会被覆盖，建议不同组分目录。交互 Editor 也可接收 CLI 请求，保持非 Play 状态。后台模式须先用 `-StopResident` 再切到交互或正式构建，脚本不会关闭交互 Editor。
- 正式材质与 Shader 直接加载自 Assets。绑定、矩形和鼠标倾斜逻辑从 YgoFoilFx.cs 提取，与 FoilTuning.cs 一起由 Unity 自带编译器缓存到 Library/FoilWorkbench。若提取失败，检查 FoilContract.cs 的源码锚点。调整正式纹理、Shader 或配置后重新请求即可，无需构建 Mod。
- 一致性为 PARTIAL。独立相机渲染正交 Canvas、白色 RawImage、完整 UV、Gamma、透明度 1 和默认 Stencil。卡面外光晕、粒子、背景、上层裁剪、后处理和游戏自身显示缩放未纳入。没有真实印章素材时关闭 stamp。正式候选仍须实机验收。

## 卡面与差异分析

- `-Size Normal` 为 140×202，Zoom 为 464×673，Detail 为 928×1346。按指定尺寸直接渲染，固定视口会裁掉倾斜伸出的角。要看完整外沿可省略 Size，改用 Width 和 Height。加 `-Sheet` 自动执行 Suite，输出单张及无缩放的 sheet.png，按静止、水平、垂直、对角从左至右分两行。
- `-CompareFoil` 仅限 Rank 5～7 正式视图。第二次 GPU 渲染仅将实例 _FoilStrength 设为 0，输出各姿态的 -off.png。保留烫字等独立分支。analysis.json 按原画 UV 对齐，meanAbsRGB 为 8 位通道绝对差均值。亮度增量 ≥24 的样本计为高亮，brightMap8x8 从左上按行记录覆盖率。brightByHue 统计高亮样本正 RGB 增量的色相，通道跨度 <12 计中性，受底图影响，不能直接当作光谱测量。newBright、lostBright 为相对首帧新增和消失的高亮占原画比例，brightIoU 为交并比，空并集记 -1。单帧不用于判断移动。