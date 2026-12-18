using System;
using GameCalendarFramework;

namespace SampleCalendarConsumer
{
    public sealed class SampleCalendarConsumerMod : IMod
    {
        private const string ModId = "sample_calendar_consumer";
        private bool enabled;

        public CalendarDate CurrentSnapshot { get; private set; }
        public CalendarDate LastMonthStarted { get; private set; }
        public CalendarSyncInfo LastSync { get; private set; }
        public int MonthlyActionCount { get; private set; }
        public int SyncCount { get; private set; }

        public void Init(ModManifest manifest) { }

        public void OnEnable()
        {
            if (enabled)
                return;
            var apiVersion = ModHelper.Lookup<Func<int>>(CalendarFrameworkInfo.ModId, "api_version");
            if (apiVersion?.Invoke() != 2 || !CalendarService.IsModEnabled)
                return;

            enabled = true;
            CalendarEvents.MonthStarted += OnMonthStarted;
            CalendarEvents.StateSynced += OnStateSynced;
            if (CalendarService.TryGetToday(out CalendarDate today))
                CurrentSnapshot = today;

            CalendarEventRegistry.Register(CalendarEventDefinition.CreateAnnual(ModId, ModId + ".birthday",
                "Sample birthday", "An annual example displayed by the sample mod.", 2, 14,
                CalendarEventCategory.Birthday,
                titleProvider: locale => IsChinese(locale) ? "示例生日" : "Sample birthday"));
            CalendarEventRegistry.Register(CalendarEventDefinition.CreateSingleYear(ModId, ModId + ".station_visit",
                "Sample station visit", "A one-time display event in year two.", 2, 4, 7,
                CalendarEventCategory.Activity,
                titleProvider: locale => IsChinese(locale) ? "示例空间站参观" : "Sample station visit"));
        }

        public void OnDisable()
        {
            if (!enabled)
                return;

            enabled = false;
            CalendarEvents.MonthStarted -= OnMonthStarted;
            CalendarEvents.StateSynced -= OnStateSynced;
            CalendarEventRegistry.UnregisterAll(ModId);
        }

        private static bool IsChinese(string locale) =>
            locale != null && locale.StartsWith("zh", System.StringComparison.OrdinalIgnoreCase);

        private void OnStateSynced(CalendarSyncInfo info)
        {
            CurrentSnapshot = info.CurrentDate;
            LastSync = info;
            SyncCount++;
        }

        private void OnMonthStarted(CalendarDate date)
        {
            CurrentSnapshot = date;
            LastMonthStarted = date;
            MonthlyActionCount++;
        }
    }
}
