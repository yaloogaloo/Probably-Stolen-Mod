using System;

namespace GameCalendarFramework
{
    public static class CalendarService
    {
        private static PlayerStore boundStoreInstance;
        private static PlayerStore loadingStoreInstance;
        private static int lastObservedVanillaDay;

        public static event Action<CalendarDate> DayChanged { add => CalendarEvents.DayChanged += value; remove => CalendarEvents.DayChanged -= value; }
        public static event Action<CalendarDate> WeekStarted { add => CalendarEvents.WeekStarted += value; remove => CalendarEvents.WeekStarted -= value; }
        public static event Action<CalendarDate> MonthStarted { add => CalendarEvents.MonthStarted += value; remove => CalendarEvents.MonthStarted -= value; }
        public static event Action<CalendarDate> YearStarted { add => CalendarEvents.YearStarted += value; remove => CalendarEvents.YearStarted -= value; }
        public static event Action<CalendarDayChange> DayAdvanced { add => CalendarEvents.DayAdvanced += value; remove => CalendarEvents.DayAdvanced -= value; }
        public static event Action<CalendarSyncInfo> StateSynced { add => CalendarEvents.StateSynced += value; remove => CalendarEvents.StateSynced -= value; }

        public static bool IsModEnabled => ModEntry.Enabled;
        public static bool IsReady => TryGetToday(out _);

        public static CalendarDate Today => TryGetToday(out CalendarDate today) ? today
            : throw new InvalidOperationException("Calendar is not ready. Start or load a game before reading Today.");

        public static bool TryGetToday(out CalendarDate today)
        {
            today = default;
            return IsBoundToCurrentStore() && CalendarCore.TryFromVanillaDay(StoreStation.Instance.dayCounter, out today);
        }

        public static bool TryGetAbsoluteDay(out long absoluteDay)
        {
            bool ready = TryGetToday(out CalendarDate today);
            absoluteDay = ready ? today.AbsoluteDay : -1L;
            return ready;
        }

        public static bool TryGetVanillaDay(out int vanillaDay)
        {
            bool ready = TryGetToday(out CalendarDate today);
            vanillaDay = ready ? (int)today.VanillaDay : 0;
            return ready;
        }

        public static string FormatToday(bool compact = false) => CalendarDisplay.FormatToday(compact);

        internal static void ClearBinding()
        {
            boundStoreInstance = null;
            lastObservedVanillaDay = 0;
        }

        internal static void BeginLoad()
        {
            ClearBinding();
            loadingStoreInstance = PlayerStore.HasInstance ? PlayerStore.Instance : null;
        }

        internal static void Bind(CalendarSyncReason reason)
        {
            if (!ModEntry.Enabled || !PlayerStore.HasInstance)
                return;

            PlayerStore store = PlayerStore.Instance;
            if (reason == CalendarSyncReason.LateAttach && ReferenceEquals(loadingStoreInstance, store))
                return;

            int vanillaDay = StoreStation.Instance.dayCounter;
            if (reason == CalendarSyncReason.NewGameStarted &&
                ReferenceEquals(boundStoreInstance, store) && lastObservedVanillaDay == vanillaDay)
                return;

            loadingStoreInstance = null;
            ClearBinding();
            if (!CalendarCore.TryFromVanillaDay(vanillaDay, out CalendarDate date))
                return;

            boundStoreInstance = store;
            lastObservedVanillaDay = vanillaDay;
            CalendarEvents.PublishSync(new CalendarSyncInfo(date, reason));
        }

        internal static void ObserveDay()
        {
            if (!IsBoundToCurrentStore())
                return;

            int vanillaDay = StoreStation.Instance.dayCounter;
            if (vanillaDay == lastObservedVanillaDay || !CalendarCore.TryFromVanillaDay(vanillaDay, out CalendarDate date))
                return;

            int previousDay = lastObservedVanillaDay;
            lastObservedVanillaDay = vanillaDay;
            if (vanillaDay < previousDay)
                CalendarEvents.PublishSync(new CalendarSyncInfo(date, CalendarSyncReason.ExternalRebase));
            else
                CalendarEvents.PublishAdvance(new CalendarDayChange(CalendarCore.FromVanillaDay(previousDay), date));
        }

        private static bool IsBoundToCurrentStore() => ModEntry.Enabled && boundStoreInstance != null &&
            PlayerStore.HasInstance && ReferenceEquals(boundStoreInstance, PlayerStore.Instance);
    }
}
