using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GameCalendarFramework
{
    public enum CalendarEventRecurrence { Annual = 0, SingleYear = 1 }

    public enum CalendarEventCategory
    {
        General = 0, Birthday = 1, Festival = 2, Activity = 3, Memorial = 4, Settlement = 5
    }

    public sealed class CalendarEventDefinition
    {
        private readonly Func<string, string> titleProvider;
        private readonly Func<string, string> descriptionProvider;

        public CalendarEventDefinition(string sourceModId, string eventId, string title, string description,
            int month, int day, int? year, CalendarEventRecurrence recurrence,
            CalendarEventCategory category = CalendarEventCategory.General, string iconKey = null,
            int displayPriority = 0, Func<string, string> titleProvider = null,
            Func<string, string> descriptionProvider = null)
        {
            SourceModId = RequireText(sourceModId, nameof(sourceModId));
            EventId = RequireText(eventId, nameof(eventId));
            Title = RequireText(NormalizeText(title, false), nameof(title));
            Description = NormalizeText(description, true);
            if (recurrence != CalendarEventRecurrence.Annual && recurrence != CalendarEventRecurrence.SingleYear)
                throw new ArgumentOutOfRangeException(nameof(recurrence));
            if (year < 1 || (recurrence == CalendarEventRecurrence.SingleYear) != year.HasValue)
                throw new ArgumentOutOfRangeException(nameof(year), "Annual events have no year. Single-year events require a positive year.");
            if (category < CalendarEventCategory.General || category > CalendarEventCategory.Settlement)
                throw new ArgumentOutOfRangeException(nameof(category));

            CalendarCore.ToAbsoluteDay(year ?? CalendarCore.MinYear, month, day);
            Month = month;
            Day = day;
            Year = year;
            Recurrence = recurrence;
            Category = category;
            IconKey = string.IsNullOrWhiteSpace(iconKey) ? null : NormalizeText(iconKey, false);
            DisplayPriority = displayPriority;
            this.titleProvider = titleProvider;
            this.descriptionProvider = descriptionProvider;
        }

        public string EventId { get; }
        public string SourceModId { get; }
        public string Title { get; }
        public string Description { get; }
        public int Month { get; }
        public int Day { get; }
        public int? Year { get; }
        public CalendarEventRecurrence Recurrence { get; }
        public CalendarEventCategory Category { get; }
        public string IconKey { get; }
        public int DisplayPriority { get; }

        public static CalendarEventDefinition CreateAnnual(string sourceModId, string eventId, string title,
            string description, int month, int day, CalendarEventCategory category = CalendarEventCategory.General,
            string iconKey = null, int displayPriority = 0, Func<string, string> titleProvider = null,
            Func<string, string> descriptionProvider = null) =>
            new CalendarEventDefinition(sourceModId, eventId, title, description, month, day, null,
                CalendarEventRecurrence.Annual, category, iconKey, displayPriority, titleProvider, descriptionProvider);

        public static CalendarEventDefinition CreateSingleYear(string sourceModId, string eventId, string title,
            string description, int year, int month, int day, CalendarEventCategory category = CalendarEventCategory.General,
            string iconKey = null, int displayPriority = 0, Func<string, string> titleProvider = null,
            Func<string, string> descriptionProvider = null) =>
            new CalendarEventDefinition(sourceModId, eventId, title, description, month, day, year,
                CalendarEventRecurrence.SingleYear, category, iconKey, displayPriority, titleProvider, descriptionProvider);

        public bool AppliesToYear(int year) => year >= CalendarCore.MinYear && (!Year.HasValue || Year == year);
        public bool Matches(CalendarDate date) => date.IsValid && AppliesToYear(date.Year) && Month == date.Month && Day == date.Day;
        public string ResolveTitle(string localeCode = null) => Resolve(titleProvider, localeCode, Title, false);
        public string ResolveDescription(string localeCode = null) => Resolve(descriptionProvider, localeCode, Description, true);

        internal bool HasSameContent(CalendarEventDefinition other) =>
            Month == other.Month && Day == other.Day && Year == other.Year && Category == other.Category &&
            Title == other.Title && Description == other.Description && IconKey == other.IconKey &&
            DisplayPriority == other.DisplayPriority && titleProvider == other.titleProvider &&
            descriptionProvider == other.descriptionProvider;

        private static string Resolve(Func<string, string> provider, string localeCode, string fallback, bool multiline)
        {
            if (provider == null)
                return fallback;

            try
            {
                string value = NormalizeText(provider(localeCode), multiline);
                return value.Length == 0 ? fallback : value;
            }
            catch (Exception error)
            {
                ModEntry.ReportError("Resolve calendar event text", error);
                return fallback;
            }
        }

        private static string RequireText(string value, string parameterName) => !string.IsNullOrWhiteSpace(value)
            ? value : throw new ArgumentException("Value must contain text.", parameterName);

        private static string NormalizeText(string value, bool multiline)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            value = value.Replace("\r\n", "\n").Replace('\r', '\n');
            var text = new StringBuilder(value.Length);
            foreach (char c in value)
            {
                if (c == '\n' || c == '\u0085' || c == '\u2028' || c == '\u2029')
                    text.Append(multiline ? '\n' : ' ');
                else if (c == '\t')
                    text.Append(' ');
                else if (!char.IsControl(c))
                    text.Append(c);
            }

            return text.ToString().Trim();
        }
    }

    public static class CalendarEventRegistry
    {
        private static readonly Dictionary<string, CalendarEventDefinition> definitions =
            new Dictionary<string, CalendarEventDefinition>(StringComparer.Ordinal);

        public static event Action RegistryChanged;
        public static int Count { get { lock (definitions) return definitions.Values.Count(entry => IsActive(entry.SourceModId)); } }

        public static void Register(CalendarEventDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            if (!TryRegister(definition, out string error))
                throw new InvalidOperationException(error);
        }

        public static bool TryRegister(CalendarEventDefinition definition, out string error)
        {
            if (definition == null)
            {
                error = "Calendar event definition is required.";
                return false;
            }

            error = null;
            lock (definitions)
            {
                if (definitions.TryGetValue(definition.EventId, out CalendarEventDefinition existing))
                {
                    if (existing.SourceModId != definition.SourceModId)
                    {
                        error = $"Calendar event '{definition.EventId}' already belongs to '{existing.SourceModId}'.";
                        return false;
                    }

                    if (existing.HasSameContent(definition))
                        return true;
                }

                definitions[definition.EventId] = definition;
            }

            NotifyChanged();
            return true;
        }

        public static bool Unregister(string sourceModId, string eventId) =>
            !string.IsNullOrWhiteSpace(sourceModId) && Remove(eventId, sourceModId);

        public static bool Unregister(string eventId) => Remove(eventId, null);

        private static bool Remove(string eventId, string sourceModId)
        {
            if (string.IsNullOrWhiteSpace(eventId))
                return false;

            lock (definitions)
            {
                if (!definitions.TryGetValue(eventId, out CalendarEventDefinition existing) ||
                    (sourceModId != null && existing.SourceModId != sourceModId))
                    return false;

                definitions.Remove(eventId);
            }

            NotifyChanged();
            return true;
        }

        public static int UnregisterAll(string sourceModId)
        {
            if (string.IsNullOrWhiteSpace(sourceModId))
                return 0;

            string[] ids;
            lock (definitions)
            {
                ids = definitions.Values.Where(e => e.SourceModId == sourceModId).Select(e => e.EventId).ToArray();
                foreach (string id in ids)
                    definitions.Remove(id);
            }

            if (ids.Length != 0)
                NotifyChanged();

            return ids.Length;
        }

        public static IReadOnlyList<CalendarEventDefinition> GetEvents(CalendarDate date)
        {
            CalendarCore.ValidateDate(date, nameof(date));
            return Snapshot(e => e.Matches(date));
        }

        public static IReadOnlyList<CalendarEventDefinition> GetEventsForDate(int year, int month, int day) =>
            GetEvents(CalendarCore.CreateDate(year, month, day));

        public static IReadOnlyList<CalendarEventDefinition> GetEventsForMonth(int year, int month)
        {
            CalendarCore.ToAbsoluteDay(year, month, 1);
            return Snapshot(e => e.Month == month && e.AppliesToYear(year));
        }

        public static IReadOnlyList<CalendarEventDefinition> GetEventsByMod(string sourceModId) =>
            Snapshot(e => e.SourceModId == sourceModId);

        public static bool TryGetEvent(string eventId, out CalendarEventDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(eventId))
                return false;

            lock (definitions)
            {
                if (definitions.TryGetValue(eventId, out CalendarEventDefinition existing) && IsActive(existing.SourceModId))
                    definition = existing;
            }

            return definition != null;
        }

        private static IReadOnlyList<CalendarEventDefinition> Snapshot(Func<CalendarEventDefinition, bool> filter)
        {
            lock (definitions)
            {
                return Array.AsReadOnly(definitions.Values.Where(e => filter(e) && IsActive(e.SourceModId))
                    .OrderBy(e => e.Day).ThenByDescending(e => e.DisplayPriority)
                    .ThenBy(e => e.SourceModId, StringComparer.Ordinal).ThenBy(e => e.EventId, StringComparer.Ordinal).ToArray());
            }
        }

        private static bool IsActive(string sourceModId)
        {
            foreach (LoadedMod mod in ModLoader.Mods)
            {
                if (mod?.Manifest?.ID == sourceModId && !mod.IsEnabled)
                    return false;
            }

            return true;
        }

        private static void NotifyChanged()
        {
            Action handlers = RegistryChanged;
            if (handlers == null)
                return;

            foreach (Action handler in handlers.GetInvocationList())
            {
                try { handler(); }
                catch (Exception error) { ModEntry.ReportError("Calendar registry notification", error); }
            }
        }
    }
}
