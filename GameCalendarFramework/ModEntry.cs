using System;
using HarmonyLib;

namespace GameCalendarFramework
{
    public sealed class ModEntry : IMod
    {
        private static ModLog log;
        internal static bool Enabled { get; private set; }

        public void Init(ModManifest manifest) => log = new ModLog(manifest);

        public void OnEnable()
        {
            if (Enabled)
                return;

            Enabled = true;
            ModHook.OnNewGameStarted += OnNewGameStarted;
            ModHook.OnGameLoadedInit += OnLoadStarting;
            ModHook.OnGameLoadedEarly += OnSaveLoaded;
            ModHook.OnWakingUpEarly += CalendarService.ObserveDay;
            ModHook.OnModAssetsLoaded += CalendarDisplay.OnAssetsLoaded;
            CalendarDisplay.Enable();

            CalendarItem.Enable();
            CalendarWindowUI.Enable();
            CalendarServiceBridge.Publish(true);
            CalendarService.Bind(CalendarSyncReason.LateAttach);
        }

        public void OnDisable()
        {
            if (!Enabled)
                return;

            Enabled = false;
            CalendarService.ClearBinding();
            ModHook.OnNewGameStarted -= OnNewGameStarted;
            ModHook.OnGameLoadedInit -= OnLoadStarting;
            ModHook.OnGameLoadedEarly -= OnSaveLoaded;
            ModHook.OnWakingUpEarly -= CalendarService.ObserveDay;
            ModHook.OnModAssetsLoaded -= CalendarDisplay.OnAssetsLoaded;
            CalendarDisplay.Disable();

            CalendarWindowUI.Disable();
            CalendarItem.Disable();
            CalendarServiceBridge.Publish(false);
        }

        private static void OnNewGameStarted(string _) => CalendarService.Bind(CalendarSyncReason.NewGameStarted);
        private static void OnSaveLoaded() => CalendarService.Bind(CalendarSyncReason.SaveLoaded);

        private static void OnLoadStarting()
        {
            CalendarService.BeginLoad();
            CalendarDisplay.Invalidate();
        }

        internal static int[] DatePayload(CalendarDate date) =>
            new[] { date.Year, date.Month, date.Day, date.Weekday, (int)date.VanillaDay };

        internal static void Broadcast(string channel, int[] payload)
        {
            if (!Enabled)
                return;

            try
            {
                ModHelper.SendMessage(CalendarFrameworkInfo.ModId, channel, payload);
            }
            catch (UnauthorizedAccessException error)
            {
                ReportError("Broadcast calendar event " + channel, error);
            }
        }

        internal static void ReportError(string operation, Exception error)
        {
            try
            {
                log?.Error(operation + ": " + error);
            }
            catch (Exception)
            {
                // The standalone test host does not provide Unity's native logger.
            }
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BeginDay))]
    internal static class BeginDayPatch
    {
        private static void Postfix() => CalendarService.ObserveDay();
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.StartNewGame))]
    internal static class StartNewGamePatch
    {
        private static void Postfix() => CalendarService.Bind(CalendarSyncReason.NewGameStarted);
    }
}
