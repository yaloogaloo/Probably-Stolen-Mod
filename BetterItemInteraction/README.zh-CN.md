# 更好的物品交互 | Better Item Interaction

作者：自由的海鸥。当前版本：1.6.0。适用游戏：Probably Stolen（Steam 4348910），本机验证版本 0.46D，Unity Mono。

围绕物品管理、收纳和日常交互改善操作体验，使用游戏原生 ModLoader 与游戏自带 Harmony。

## 当前功能

- 鉴定报价回车提交：在鉴定服务报价数字输入框中输入价格后，直接按 Enter 或小键盘 Enter 完成输入确认并触发原版「提交估价」按钮逻辑，无需额外点击按钮；不接管全局 Enter，保留原版验证与按钮交互。
- 水壶滤芯直接交换：把一个兼容滤芯拖到已装有滤芯的水壶图标上并松开，装入新滤芯后，换出的滤芯会跟随鼠标。移到有空位的库存，点击放下。空水壶沿用原版拖入方式。
- 储物箱分页收纳：使用扩容道具获得多个分页后，拖到箱子本体的物品存入当前选择的分页；箱子关闭时沿用原版记忆。支持单件和组拖放，所选页放不下时不转存其他页。
- 贩卖机场景快捷存放：无需先打开库存，可直接将单件或多选物品拖到场景贩卖机。复用原生接收、容量、堆叠和提交规则；水等原版禁止物品仍被拒绝。
- 多选 Ctrl / Alt：框选多件物品后，按住原版 Ctrl / Alt 快捷键并点击选中物品，按原版语义处理整个选中集合。目标、合法性、数量及提交仍由原版决定，无法转移的物品保留，不新增按键或 UI。
- 垃圾桶多选：框选多件物品后，按原版「将鼠标指向的物品移入垃圾桶」的当前绑定（默认 Delete），即可逐件尝试移入场景垃圾桶。没有有效多选时按原版方式处理鼠标悬停物品。放不下的部分留在原处。
- ESC 悬停关闭：原版进入窗口关闭流程时，优先关闭鼠标悬停的原生可关闭窗口。没有有效悬停目标时沿用原版候选和返回值；暂停菜单、选择及拖放取消保持原版逻辑。独立 CustomUI 的 ESC 处理保留原版。

主菜单 → 模组 → 本 Mod 详情页齿轮：可调整「ESC优先关闭鼠标悬停窗口」，默认关闭，需要手动开启并点击 Apply（应用）才使用悬停优先。关闭并应用后，完全沿用游戏原版 ESC 关闭顺序。设置立即生效，无需重启游戏进程，并由原生 ModConfig 跨启动保存；已保存的选择沿用玩家设置。当前原生设置面板位于主菜单，可应用后重新进入存档验证。

## 源码与构建

- `ModEntry.cs`：入口、箱子分页与组拖放适配；初始化其他功能。
- `VendingSceneDrop.cs`：识别场景贩卖机并复用原版库存。
- `MultiQuickTransfer.cs`：多选 Ctrl / Alt 适配及选择集合访问。
- `MultiTrash.cs`：将框选集合传给原版垃圾桶动作。
- `HoverEscapeClose.cs`：直接读取原生配置值；开启时仅调整原生窗口关闭候选，不消费 ESC 或接管 CustomUI 输入。关闭时直接保留原版候选。
- `WaterFilterSwap.cs`：复用水壶原版槽位校验和单件拖动处理，将换出的滤芯交给鼠标。
- `AppraisalEnterSubmit.cs`：仅针对鉴定服务报价输入框，在原版输入确认完成后复用原版「提交估价」按钮点击逻辑。
- `manifest.xml`：原生加载清单，声明 `BetterItemInteraction.dll`，不申请额外权限。

使用 .NET SDK 8 或兼容 SDK 构建，目标框架 `netstandard2.1`：

```powershell
dotnet build .\BetterItemInteraction.csproj -c Release -p:GameDir="F:\SteamLibrary\steamapps\common\Probably Stolen"
```

产物为 `bin/Release/netstandard2.1/BetterItemInteraction.dll`。游戏 DLL 和 Harmony 引用均为 `Private=false`，不随 Mod 发布。

发布包输出到本目录 `releases/`，与仓库内其他 Mod 一致：

```powershell
powershell -File .\Pack.ps1
```

封面资源位于 `assets/`。本地验证记录位于 `validation/`，不随发布包或 Git 提交。

## 安装与更新

将 `BetterItemInteraction.dll` 和 `manifest.xml` 放入游戏的 `Mods/BetterItemInteraction/`，正常审核启用并重启，无需开发者模式或额外加载器。更新旧本地版本时先退出游戏，将旧 `Mods/SelectedSheetStorage/` 移到 Mods 之外，避免同时保留两个同 ID 副本。本地 Mod 会覆盖同 ID 的工坊副本；验证工坊版本前需移走本地副本。

显示名称、工程、程序集及命名空间均为 Better Item Interaction。为延续现有启用记录和工坊条目，内部 Mod ID 有意保留 `selected_sheet_storage`；工坊条目 ID 仍为 `3832198508`。这个兼容标识不是对外产品名称。

不新增存档字段。停用后重启可撤销代码效果。测试由玩家使用已有测试存档完成；验证箱子分页时必须使用已通过道具扩容的箱子。

## 本轮改动和验证

1.2.0 新增多选快捷操作；1.2.1 修正反射表达式触发的安全扫描问题。采用明确游戏类型和 Mod 自有委托，不扩大权限。用户已确认 1.2.1 按预期运行；日志确认 Ctrl / Alt 对两件及四件物品实际命中并转移。

1.2.2 统一工程、DLL、命名空间、版本元数据及发布资料，并更新封面，不改物品业务逻辑。重新编译和扫描结果见本地验证记录；重命名后的游戏内加载需单独确认，不能由 1.2.1 实测代替。

原始 IL、运行日志和备份保留于本目录 `validation/`，不随发布包或 Git 提交。
