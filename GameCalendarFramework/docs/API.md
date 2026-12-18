# Game Calendar Framework API

命名空间为 `GameCalendarFramework`，版本 `0.2.0`，公共 API 主版本为 `2`。

## 日期坐标与兼容性

`AbsoluteDay` 是从零开始的 `long`，`0` 对应第 1 年 1 月 1 日星期一。原版 `StoreStation.dayCounter` 是从 1 开始的 `int`，`1` 对应同一天。原版计数传给 `CalendarCore.FromVanillaDay` 或 `TryFromVanillaDay` 即可。使用 `CalendarService` 时框架已转换，下游无需自行减 1。

每月固定 28 天，每年 6 个月，共 168 天。星期一为 `1`，星期日为 `7`。日历计算可以表达超过原版 `int` 天数上限的日期。局内服务返回的日期始终受原版计数范围约束。旧存档用其已有天数直接计算。

API v2 将一年改为六个月。绝对日和原版天数的对应关系维持原样，年、月坐标按新规则计算。第 169 天为第 2 年 1 月 1 日，第 337 天为第 3 年 1 月 1 日。松耦合消费者通过 `api_version` 检查运行时版本。

## 公共类型与成员

### `CalendarFrameworkInfo`

静态常量 `string ModId = "game_calendar_framework"`、`string ModName = "Game Calendar Framework"`、`string Version = "0.2.0"` 和 `int ApiVersion = 2`。

### `CalendarWeekday`

`Monday = 1`、`Tuesday = 2`、`Wednesday = 3`、`Thursday = 4`、`Friday = 5`、`Saturday = 6`、`Sunday = 7`。

### `CalendarDate`

只读值类型，由 `CalendarCore` 构造。主要成员如下。

- `int Year`、`int Month`、`int Day` 为年、月、月内日。年从 1 起，月为 1–6，日为 1–28。
- `int Weekday` 为星期编号，`CalendarWeekday WeekdayEnum` 为对应枚举。
- `long AbsoluteDay` 为零基日期坐标，`long VanillaDay` 为 `checked(AbsoluteDay + 1L)`。
- `bool IsValid` 检查年月日及星期是否有效。`default(CalendarDate)` 的 `IsValid` 为 `false`，即使其 `AbsoluteDay` 为 `0`。查询失败后先检查成功标记。
- `int WeekOfMonth`、`int WeekOfYear`、`int DayOfYear` 分别为 1–4、1–24、1–168。`int SeasonIndex` 为 1–4，每个季度 42 天，使用 `(DayOfYear - 1) / 42 + 1`。四项在无效日期上均返回 `0`。
- `bool IsFirstDayOfWeek`、`bool IsFirstDayOfMonth`、`bool IsFirstDayOfYear` 分别判断有效日期是否为星期一、月内第 1 天、或 1 月 1 日。
- `bool IsMonthDay(int month, int day)` 检查是否匹配指定月日，校验日期和月日参数。
- `string FormatChinese(bool compact = false)` 输出 `第1年 1月1日 · 周一` 或 `第1年 1月1日`。
- `string FormatEnglish(bool compact = false)` 输出 `Year 1, Jan 1 · Mon` 或 `Y1 · Jan 1`。
- `string Format(string localeCode = "en", bool compact = false)` 对 `zh`、`zh-*`、`zh_*` 选择中文，其余使用英文。三个格式化方法收到无效日期时抛出 `ArgumentOutOfRangeException`。
- `string ToString()` 为完整英文格式，未初始化时返回 `<Uninitialized CalendarDate>`。
- 提供 `Equals(CalendarDate)`、`Equals(object)`、`GetHashCode()`、`CompareTo(CalendarDate)` 和 `==`、`!=`、`<`、`<=`、`>`、`>=`。有效日期按 `AbsoluteDay` 比较，无效默认值排在有效日期之前。

### `CalendarCore`

纯 C# 静态计算类。常量 `DaysPerWeek = 7`、`WeeksPerMonth = 4`、`DaysPerMonth = 28`、`MonthsPerYear = 6`、`DaysPerYear = 168`、`MinYear = 1` 和 `MaxYear = int.MaxValue` 均为 `int`。`MinAbsoluteDay = 0L`，`MaxAbsoluteDay = ((long)MaxYear - 1L) * 168L + 167L`。

- `CalendarDate FromAbsoluteDay(long day)` 将零基天数转换为日期。超出常量范围抛出 `ArgumentOutOfRangeException`。
- `long ToAbsoluteDay(int year, int month, int day)` 和 `CalendarDate CreateDate(int year, int month, int day)` 接受合法年月日。非法输入抛出 `ArgumentOutOfRangeException`。
- `bool IsValidDate(int year, int month, int day)` 检查年月日范围。`bool TryCreateDate(int year, int month, int day, out CalendarDate date)` 在非法输入时返回 `false` 并输出默认值。
- `CalendarDate FromVanillaDay(int vanillaDay)` 和 `bool TryFromVanillaDay(int vanillaDay, out CalendarDate date)` 接受原版正天数。零或负值分别抛出 `ArgumentOutOfRangeException`、或返回 `false` 并输出默认值。
- `CalendarDate AddDays(CalendarDate date, long days)` 返回加减后的日期。加法溢出抛出 `OverflowException`，输入日期无效或结果越界抛出 `ArgumentOutOfRangeException`。
- `int DaysBetween(CalendarDate from, CalendarDate to)` 和 `long DaysBetweenLong(CalendarDate from, CalendarDate to)` 返回有符号的 `to - from`。无效日期抛出 `ArgumentOutOfRangeException`，差值超出 `int` 的场景请用 `long` 版本，`int` 版本会抛出 `OverflowException`。
- `bool IsSameWeek(CalendarDate a, CalendarDate b)`、`IsSameMonth(CalendarDate a, CalendarDate b)`、`IsSameYear(CalendarDate a, CalendarDate b)` 比较两日期是否处于同一连续周、月或年。无效日期抛出 `ArgumentOutOfRangeException`。
- `bool IsBirthday(CalendarDate today, int month, int day)` 对完整日期和月日参数做有效性检查，返回月日是否相同。非法参数抛出 `ArgumentOutOfRangeException`。

### `CalendarService`

静态局内查询服务。通过游戏主线程的 Hook 或 UI 回调调用。

- `bool IsModEnabled` 表示框架已启用。启用后仍可能等待开局或读档。
- `bool IsReady` 表示已绑定当前 `PlayerStore`，并且原版天数有效。
- `CalendarDate Today` 实时读取权威天数。未就绪时抛出 `InvalidOperationException`。
- `bool TryGetToday(out CalendarDate today)` 成功时输出当前日期，未就绪输出默认值。
- `bool TryGetAbsoluteDay(out long absoluteDay)` 成功时输出零基天数，未就绪输出 `-1L`。
- `bool TryGetVanillaDay(out int vanillaDay)` 成功时输出原版天数，未就绪输出 `0`。
- `string FormatToday(bool compact = false)` 按当前游戏语言格式化。未就绪返回空字符串。
- 提供与 `CalendarEvents` 相同的六个静态事件。两处访问的是同一组订阅者，选择一处订阅即可。

进入主菜单、切档的 `OnGameLoadedInit` 与 `OnGameLoadedEarly` 之间、退回主菜单、单例更换且尚未绑定或框架禁用时，`IsReady` 为 `false`。每次成功读档都会以目标存档的实际天数重建基线。同一存档重复读取也会同步状态。这些操作只产生同步通知。

### `CalendarEvents`

事件按下列顺序发布。框架逐个隔离和记录订阅者异常，其他订阅者继续执行。

1. `event Action<CalendarDate> DayChanged`，一次向前变化的落点日期。
2. `event Action<CalendarDayChange> DayAdvanced`，同一次向前变化的起点、落点及跨度。
3. `event Action<CalendarDate> WeekStarted`，落点为星期一时触发。
4. `event Action<CalendarDate> MonthStarted`，落点为月内第 1 天时触发。
5. `event Action<CalendarDate> YearStarted`，落点为 1 月 1 日时触发。

`event Action<CalendarSyncInfo> StateSynced` 单独发布。它表示新开局、读档、重挂接或向后校正后的基线建立。同步不发布上述五个推进事件。

### `CalendarDayChange`

- `CalendarDate PreviousDate` 和 `CalendarDate CurrentDate` 给出变化前后的观测日期。
- `long DaysAdvanced` 是正向跨度，`bool IsMultiDayJump` 在跨度大于 1 时为 `true`。
- `bool EnteredNewWeek`、`EnteredNewMonth`、`EnteredNewYear` 判断落点是否分别为周、月、年的第一天，与对应事件条件一致。
- `bool CrossedMonthBoundary`、`CrossedYearBoundary` 判断整个变化是否越过相应边界。落在新月中途时仍能通过前者识别跨月。
- `bool ContainsMonthDay(int month, int day)` 检查是否至少有一次指定月日落在 `(PreviousDate, CurrentDate]` 内。它排除起点、包含落点，支持跨年，非法月日抛出 `ArgumentOutOfRangeException`。

### `CalendarSyncReason` 与 `CalendarSyncInfo`

`CalendarSyncInfo.CurrentDate` 是同步后的 `CalendarDate`，`Reason` 是下面的 `CalendarSyncReason` 值。

- `NewGameStarted = 0`。新档在 `PlayerStore.StartNewGame()` Postfix 建立基线，早于开局特质和剧本 `onStart`。后续 `ModHook.OnNewGameStarted` 对同一店铺实例和天数去重。
- `SaveLoaded = 1`。在 `ModHook.OnGameLoadedEarly` 恢复，原版此时已经把存档天数读回 `StoreStation`。
- `ExternalRebase = 2`。观测到原版天数向后变化时重新建立基线。
- `LateAttach = 3`。框架启用时接入一个已经可用的当前存档。

## 事件与保存时序

正常睡觉推进时，`PlayerStore.BeginDay()` 先调用 `StoreStation.StartDay()` 将天数加一，再执行原版的各系统 `OnNewDay()`。上述推进事件在 `BeginDay()` Postfix 发出，早于正常路径的 `PlayerStore.SaveGame()` 和 `ModHook.OnWakingUpEarly`。`OnWakingUpEarly` 也会检查外部天数变化，同一天不会重复派发。

公共事件不提供存档事务保障。原版可能在递增后触发结局并跳过自动保存，磁盘锁也可能导致保存失败。框架不回滚下游已提交的外部副作用。需要随存档保存的业务状态可写入 `ModHelper.SetModData` 系列接口，或记录在会写入存档的物品 Tag 上。对外部系统有副作用的业务需要由下游自行保证幂等。

向前跳 N 天时只派发一组落点事件，中间的周、月、年边界不会逐日补发。例如第 25 天跳到第 35 天，有一次 `DayChanged` 和一次 `DayAdvanced`。跨度为 10，`ContainsMonthDay(2, 1)` 为 `true`，落点为 2 月 7 日所以不触发 `MonthStarted`。生日或节日规则可订阅 `DayAdvanced`，用 `PreviousDate`、`CurrentDate`、`DaysAdvanced` 与 `ContainsMonthDay` 判断需要处理的区间。

## 接入方式一 · 强类型前置依赖

在已有的 `<Manifest>` 中加入以下节点。前置列表的子节点名是 `<Mod>`。误写为 `<Dependencies>` 会使加载器忽略该依赖。

```xml
<Prerequisites>
  <Mod>game_calendar_framework</Mod>
</Prerequisites>
```

在下游的 `.csproj` 中加入编译引用。将 `CalendarFrameworkDir` 指向本机框架 DLL 所在目录。下游发布包只打包自身 DLL，游戏从独立安装的前置 Mod 解析框架程序集。

```xml
<ItemGroup>
  <Reference Include="GameCalendarFramework">
    <HintPath>$(CalendarFrameworkDir)\GameCalendarFramework.dll</HintPath>
    <Private>false</Private>
  </Reference>
</ItemGroup>
```

以下 `IMod` 在启用时安全读取当前状态，随同步更新缓存，只在真实月份开始时执行月度回调。

```csharp
using GameCalendarFramework;

public sealed class CalendarConsumer : IMod
{
    private ModLog log;
    private CalendarDate snapshot;

    public void Init(ModManifest manifest) => log = new ModLog(manifest);

    public void OnEnable()
    {
        CalendarEvents.StateSynced += OnStateSynced;
        CalendarEvents.MonthStarted += OnMonthStarted;
        CalendarService.TryGetToday(out snapshot);
    }

    public void OnDisable()
    {
        CalendarEvents.StateSynced -= OnStateSynced;
        CalendarEvents.MonthStarted -= OnMonthStarted;
        snapshot = default;
    }

    private void OnStateSynced(CalendarSyncInfo info) => snapshot = info.CurrentDate;

    private void OnMonthStarted(CalendarDate date)
    {
        snapshot = date;
        log.Log($"Month started at {snapshot}");
    }
}
```

## 接入方式二 · 可选的零引用集成

这一方式只引用游戏的 API。先用 `ModHelper.IsModRunning("game_calendar_framework")` 判断框架是否运行，再用 `ModHelper.Lookup<T>("game_calendar_framework", key)` 取得委托。查询返回 `null` 时按框架不可用处理。

公开查询键如下。

- `api_version` · `Func<int>`，当前返回 `2`。
- `is_ready` · `Func<bool>`，返回日期是否就绪。
- `get_today` · `Func<int[]>`，返回 `[Year, Month, Day, Weekday, VanillaDay]`，未就绪返回 `null`。
- `get_absolute_day` · `Func<long>`，返回 `AbsoluteDay`，未就绪返回 `-1L`。
- `format_today` · `Func<bool, string>`，参数为 `compact`，未就绪返回空字符串。

用 `ModHelper.OnMessage(myModId, "game_calendar_framework:<channel>", handler)` 订阅。处理程序签名为 `Action<string, object>`，首参为发送者 ID。本框架的载荷类型均为 `int[]`，按只读快照处理。

- `day_changed`、`week_started`、`month_started`、`year_started` 使用 `[Year, Month, Day, Weekday, VanillaDay]`。
- `state_synced` 使用 `[Year, Month, Day, Weekday, VanillaDay, Reason]`。最后一个整数对应本页的 `CalendarSyncReason` 数值。
- 需要 `DayAdvanced` 的跨度结构体或区间成员时，使用强类型依赖。

```csharp
using System;

public sealed class OptionalCalendarConsumer : IMod
{
    private const string CalendarId = "game_calendar_framework";
    private const string SyncChannel = CalendarId + ":state_synced";
    private const string DayChannel = CalendarId + ":day_changed";

    private string myModId;
    private ModLog log;

    public void Init(ModManifest manifest)
    {
        myModId = manifest.ID;
        log = new ModLog(manifest);
    }

    public void OnEnable()
    {
        ModHelper.OnMessage(myModId, SyncChannel, OnDate);
        ModHelper.OnMessage(myModId, DayChannel, OnDate);

        if (!ModHelper.IsModRunning(CalendarId))
            return;

        var api = ModHelper.Lookup<Func<int>>(CalendarId, "api_version");
        if (api?.Invoke() != 2)
            return;

        var today = ModHelper.Lookup<Func<int[]>>(CalendarId, "get_today");
        if (today?.Invoke() is int[] date && date.Length == 5)
            LogDate(date);
    }

    public void OnDisable()
    {
        ModHelper.OffMessage(myModId, SyncChannel, OnDate);
        ModHelper.OffMessage(myModId, DayChannel, OnDate);
    }

    private void OnDate(string sender, object payload)
    {
        if (sender == CalendarId && payload is int[] date && (date.Length == 5 || date.Length == 6))
            LogDate(date);
    }

    private void LogDate(int[] date) => log.Log($"Y{date[0]} M{date[1]} D{date[2]}, vanilla day {date[4]}");
}
```

## 常见误用

- 在 `Init` 或 `OnEnable` 立即读取 `Today` 会在主菜单或切档时抛异常。启动时用 `TryGetToday`，需要更新缓存时订阅 `StateSynced`。
- 在 `StateSynced` 或 `OnGameLoaded*` 中做跨月结算会在重复读档时反复执行。对月初落点用 `MonthStarted`，需要跨区间业务规则时用 `DayAdvanced`。
- 启用时注册的事件和消息监听需在 `OnDisable` 使用同一处理程序退订，否则重复启用可能重复处理。
- 下游包内复制框架 DLL 会使游戏按两个来源解析同一程序集。使用 `<Private>false</Private>`，并独立安装前置 Mod。

## 展示事件

`CalendarEventDefinition` 是不可变的展示条目。`CreateAnnual(sourceModId, eventId, title, description, month, day, ...)` 按月日每年重复。`CreateSingleYear(sourceModId, eventId, title, description, year, month, day, ...)` 只显示在指定年份。可选参数包括 `category`、`iconKey`、`displayPriority`、`titleProvider` 和 `descriptionProvider`。两个文本委托接收当前语言代码，返回空值或抛异常时使用静态译文。标题转换为单行，描述保留标准换行，两者均清理控制字符。

`CalendarEventRegistry.Register` 和 `TryRegister` 以全局 `EventId` 定位条目。同一来源可幂等更新，跨来源 ID 冲突分别抛 `InvalidOperationException` 或返回 `false`。为 ID 加上来源 Mod 的前缀可避免冲突。按日、按月或按来源查询返回只读快照，按日期、优先级降序、来源 ID 和事件 ID 排序。游戏加载器中已停用的来源会从查询、`TryGetEvent` 和 `Count` 隐藏。

在 `OnEnable` 注册条目，在 `OnDisable` 调用 `UnregisterAll(sourceModId)`。也可使用 `Unregister(sourceModId, eventId)` 删除一条。无来源参数的 `Unregister(eventId)` 直接使用全局 ID。`RegistryChanged` 逐一通知订阅者，某个订阅者的异常不会中止后续通知。注册和查看日程只处理展示数据。奖励和结算应由业务代码单独订阅真实日期推进事件。

### 松耦合事件接口

- `months_per_year` 和 `days_per_year` 均为 `Func<int>`，分别返回 6 和 168。
- `register_event` 为 `Func<string, string, string, string, int, int, int, int, string, bool>`。参数依次为 `sourceModId, eventId, title, description, yearOrZeroForAnnual, month, day, displayPriority, iconKey`。年份为 0 表示每年重复。正数表示指定年份，负数和其他非法值返回 `false`。此接口注册的类别为 `General`。
- `unregister_event` 为 `Func<string, string, bool>`，参数为来源 ID 和事件 ID。`unregister_mod_events` 为 `Func<string, int>`，返回按来源删除的数量。
- `get_events_on_date` 为 `Func<int, int, int, string[][]>`，参数为年、月、日。每行依次为 `EventId, SourceModId, ResolvedTitle, ResolvedDescription, RecurrenceName, IconKey, DisplayPriority`。缺少图标时用空字符串，优先级为不依赖地区的十进制字符串。每次调用生成独立快照，调用方可将其当作只读。非法日期或框架禁用时返回空数组。

`CalendarViewSession` 可独立用于月份浏览。浏览固定在真实今日所属年份，月份范围为 1–6。选择、浏览和查询不会推进原版日期。
