每次修改 DeepSpaceYGO 均须递增版本号，同步更新 DeepSpaceYGO.csproj、manifest.xml、README.md 和发布包 releases/DeepSpaceYGO-{version}.zip。不得覆盖同版本发布包。启动日志与扫描报告写入 logs/，不要放在项目根目录。安装目录：`F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\deep_space_ygo\`。

## ASSET FIRST

美术、特效、纹理、粒子、光效、立绘、图标、场景、UI 装饰和动画必须现成资产优先。写实现代码前依次检查仓库资产、原版可合法复用资产、免费开源及合法第三方资产，并实际下载、查看候选的真实效果后再集成。禁止默认用噪声、Voronoi、Perlin、哈希碎晶或程序绘制核心材质。找不到合适资产时报告检索结果并等待，不得自行回退到算法生成。用户视觉验收前不得把候选特效写入正式版本、部署或上传创意工坊。

## Foil Workbench

- 箔膜中间开发默认常驻 Foil Workbench。首条命令在项目根执行 `pwsh -File scripts/preview-foil.ps1 -Resident -Size Zoom`，默认青眼光龙 Rank 5。后续 CLI 请求自动复用，结束或正式构建前用 `-StopResident`。交互模式用 `-Open`，交互 Editor 需正常关闭。
- 优先 CLI GPU 截图，仅分析卡牌区域，默认不读桌面。按需指定 `-Size Normal|Zoom|Detail`、姿态和 Debug View，不重复读取未变化的截图。需四姿态时加 `-Sheet`，需同姿态开关差异时加 `-CompareFoil`。禁止另写模拟 Shader。
- 仅修改工作台、测试或文档时不升级 Mod。普通参数或纹理调整不构建正式 Mod、不改安装。只有正式候选阶段执行完整构建、扫描、安装和游戏验收。
- 用 `-Candidate` 指定已适配的 V3 数据 PNG，用 `-Config` 指定临时 JSON。禁止为预览覆盖正式资产。结果默认在 `logs/foil-workbench/<任务ID>/`。先检查退出码、result.json 的 GPU、Shader、纹理哈希和姿态，再按需查看 PNG。预览不能代替游戏验收。
