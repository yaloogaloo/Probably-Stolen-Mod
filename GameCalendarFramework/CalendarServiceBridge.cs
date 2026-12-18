using System;
using System.Globalization;
using System.Linq;

namespace GameCalendarFramework
{
    internal static class CalendarServiceBridge
    {
        private static readonly (string Key, object Service)[] services =
        {
            ("api_version", (Func<int>)(() => CalendarFrameworkInfo.ApiVersion)),
            ("is_ready", (Func<bool>)(() => CalendarService.IsReady)),
            ("get_today", (Func<int[]>)(() => CalendarService.TryGetToday(out CalendarDate date) ? ModEntry.DatePayload(date) : null)),
            ("get_absolute_day", (Func<long>)(() => CalendarService.TryGetAbsoluteDay(out long day) ? day : -1L)),
            ("format_today", (Func<bool, string>)CalendarService.FormatToday),
            ("months_per_year", (Func<int>)(() => CalendarCore.MonthsPerYear)),
            ("days_per_year", (Func<int>)(() => CalendarCore.DaysPerYear)),
            ("register_event", (Func<string, string, string, string, int, int, int, int, string, bool>)Register),
            ("unregister_event", (Func<string, string, bool>)((source, id) => ModEntry.Enabled && CalendarEventRegistry.Unregister(source, id))),
            ("unregister_mod_events", (Func<string, int>)(source => ModEntry.Enabled ? CalendarEventRegistry.UnregisterAll(source) : 0)),
            ("get_events_on_date", (Func<int, int, int, string[][]>)GetEvents)
        };

        internal static void Publish(bool enabled)
        {
            foreach (var (key, service) in services)
            {
                try { ModHelper.Expose(CalendarFrameworkInfo.ModId, key, enabled ? service : null); }
                catch (UnauthorizedAccessException error) { ModEntry.ReportError("Expose calendar service " + key, error); }
            }
        }

        private static bool Register(string sourceModId, string eventId, string title, string description,
            int yearOrZeroForAnnual, int month, int day, int displayPriority, string iconKey)
        {
            if (!ModEntry.Enabled || yearOrZeroForAnnual < 0)
                return false;

            try
            {
                var definition = yearOrZeroForAnnual == 0
                    ? CalendarEventDefinition.CreateAnnual(sourceModId, eventId, title, description, month, day,
                        iconKey: iconKey, displayPriority: displayPriority)
                    : CalendarEventDefinition.CreateSingleYear(sourceModId, eventId, title, description, yearOrZeroForAnnual,
                        month, day, iconKey: iconKey, displayPriority: displayPriority);
                return CalendarEventRegistry.TryRegister(definition, out _);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static string[][] GetEvents(int year, int month, int day)
        {
            if (!ModEntry.Enabled || !CalendarCore.TryCreateDate(year, month, day, out CalendarDate date))
                return Array.Empty<string[]>();

            string locale = CalendarDisplay.CurrentLocale()?.Identifier.Code;
            return CalendarEventRegistry.GetEvents(date).Select(entry => new[]
            {
                entry.EventId, entry.SourceModId, entry.ResolveTitle(locale), entry.ResolveDescription(locale),
                entry.Recurrence.ToString(), entry.IconKey ?? string.Empty,
                entry.DisplayPriority.ToString(CultureInfo.InvariantCulture)
            }).ToArray();
        }
    }
}
