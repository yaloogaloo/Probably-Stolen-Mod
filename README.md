# Probably Stolen 多 Mod 工作区

本仓库是《Probably Stolen》（深空当铺）PC 端的多 Mod 开发与维护工作区。早期曾作为 Better Item Interaction 单 Mod 仓库使用，现已按 Mod 分子目录维护源码、资源和发布约定。

## Mod 清单

| 目录 | 说明 |
|---|---|
| [BetterItemInteraction/](BetterItemInteraction/) | 物品交互与收纳操作改善 |
| [DeepSpaceTCG/](DeepSpaceTCG/) | 深空当铺卡牌经营主 Mod |
| [DeepSpaceTCG_Expansion/](DeepSpaceTCG_Expansion/) | DeepSpaceTCG 数据拓展包合集 |
| [DeepSpaceTCG.ExpansionStub/](DeepSpaceTCG.ExpansionStub/) | 拓展包共用的极简加载程序集源码 |
| [DeepSpaceYGO/](DeepSpaceYGO/) | 游戏王卡牌经营独立 Mod |
| [GameCalendarFramework/](GameCalendarFramework/) | 通用日历前置框架 |
| [HackerCareer/](HackerCareer/) | 义体制造商职业扩展 |
| [MatterReplicator/](MatterReplicator/) | 物质复制器机器 |
| [PreviousTenantGift/](PreviousTenantGift/) | 前任房主的礼物 |
| [SharedStorageChest/](SharedStorageChest/) | 共享储物箱 V1 |
| [SharedStorageChestV2/](SharedStorageChestV2/) | 共享储物箱 V2 |

各 Mod 的功能、安装与版本说明以对应目录内 README 为准。

## 目录约定

```text
Probably Stolen/
  README.md                 工作区总览
  .gitignore
  tools/modscan/            共用 Scanner 离线宿主源码
  <ModName>/
    *.cs / *.csproj         源码与工程
    manifest.xml
    Data/ Textures/ ...     资源（如该 Mod 需要）
    package/                本地构建输出（不提交）
    releases/ 或 dist/      本地发布包（不提交）
    logs/ validation/       本地日志与验证（不提交）
```

约定：

- 每个 Mod 的源码、资源、打包脚本放在自己的子目录，不占用仓库根目录。
- Better Item Interaction 的发布输出为 `BetterItemInteraction/releases/`。
- DeepSpaceTCG、DeepSpaceYGO 使用各自的 `package/` 与 `releases/`。
- 根目录仅保留工作区文档、ignore 规则、公共工具和各 Mod 目录。
- `steam_appid.txt`、`.tools/`、`_tmp/`、`_backups/` 仅本地使用，不纳入 Git。

## 本地构建、扫描与部署

1. 进入目标 Mod 目录，按该 Mod README 执行 `dotnet build -c Release`。
2. 需要发布包时，使用该 Mod 自己的打包脚本或既有 `releases/` 流程。Better Item Interaction：

```powershell
cd .\BetterItemInteraction
powershell -File .\Pack.ps1
```

3. 使用共用 Scanner 宿主校验 DLL 包（详见 [tools/modscan/README.md](tools/modscan/README.md)）：

```powershell
dotnet build .\tools\modscan\scan.csproj -c Release
.\tools\modscan\bin\Release\net8.0\scan.exe `
  "<GameDir>\Probably Stolen_Data\Managed" `
  "<ModPackageDir>"
```

4. 本地部署时，将包内容复制到游戏 `Mods\<mod-folder>\`。发布包、游戏 DLL、日志和验证数据不提交到 Git。创意工坊上传按各 Mod 自己的 `workshop.vdf` 执行，不在本总览中代为发布。
