# Game Calendar Framework | 游戏日历框架

《Probably Stolen（深空当铺）》的通用日历前置 Mod。它把原版累计天数转换成年、月、日和星期，在原版日历界面显示日期，并为其他 Mod 提供只读查询和日期事件。

- Mod ID · `game_calendar_framework`
- 版本 · `0.2.0`
- 作者 · 自由的海鸥

## 日历规则

原版第 1 天对应第 1 年 1 月 1 日，星期一。每周 7 天，每月固定 4 周共 28 天，每年 6 个月共 168 天。各月等长，无闰年。

原版 `StoreStation.dayCounter` 是唯一日期来源。旧存档读取后按已有天数直接换算，无需迁移或补算历史事件。比如原版第 161 天显示为第 1 年 6 月 21 日，星期日。

## 安装

1. 将 `GameCalendarFramework-v0.2.0.zip` 中的 `game_calendar_framework` 文件夹解压到游戏的 `Mods` 目录。默认目标为 `F:\SteamLibrary\steamapps\common\Probably Stolen\Mods\game_calendar_framework`。
2. 确认 `manifest.xml` 和 `GameCalendarFramework.dll` 直接位于该文件夹内。
3. 在游戏的 **Mods** 菜单启用框架并重启游戏。

## 日期显示

- 店铺墙面日历在原版文字上方增加一行紧凑日期，如 `第1年 1月1日` 或 `Y1 · Jan 1`。原版天数、星期和房租等提示保留。
- 悬停墙面日历时，原版提示末尾会附加完整日期。
- 打开原版日历窗口时，标题栏右侧显示完整日期，如 `第1年 1月1日 · 周一` 或 `Year 1, Jan 1 · Mon`。

日期文案和标题栏字体会随游戏语言适配，提供简体中文和英文。

## 实体日历

常规引导中，Dr. Jackson 在第 6 天引介。玩家没有日历时，原版铺货完成后会尝试追加一本，基础售价 20。Wild’s Network 在第 7 天引介后提供 20 信用点的日历补购订单，每个游戏日可买一次。订单投递走原版库存路径，放置失败返还 20 信用点。

从玩家库存或柜台双击已购买的日历，或使用右键激活，即可打开 7 列 × 4 行月视图。左右箭头可查看当前年份的六个月，点击日期可查看下方事件详情。浏览不推进游戏日期。原版第 168 天是第 1 年 6 月 28 日，第 169 天是第 2 年 1 月 1 日。

## 为其他 Mod 接入日历

1. 在下游 Mod 的 `manifest.xml` 声明 `<Prerequisites><Mod>game_calendar_framework</Mod></Prerequisites>`。
2. 编译时引用 `GameCalendarFramework.dll` 并设置 `<Private>false</Private>`。下游发行包只包含自身 DLL，两个 Mod 独立安装。
3. 用 `CalendarService.TryGetToday` 查询当前日期。需要响应推进时订阅 `CalendarEvents`，并在 `OnDisable` 退订。

[API 文档](docs/API.md)提供强类型和零引用接入示例。源码中的 `Examples/SampleCalendarConsumer` 演示年度生日、指定年份事件、读档恢复和真实跨月回调。示例独立打包。

## 功能范围

API v2 增加事件展示注册和查询。框架包不包含预设生日或节日。奖励、结算和季节效果由相应 Mod 执行。

Release 构建及自动化验证使用本地 `100-Rev13`（`Application.version = 0.46D`）程序集。源码包含离线 `.NET 8` 测试工程，覆盖日期计算、内存生命周期和原版 ModScanner。Unity 内实际挂载、字号和显示效果仍需实机验证。
