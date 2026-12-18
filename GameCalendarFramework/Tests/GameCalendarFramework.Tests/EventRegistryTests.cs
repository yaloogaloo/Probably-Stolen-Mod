using System.Reflection;
using static GameCalendarFramework.Tests.TestRunner;

namespace GameCalendarFramework.Tests;

internal static class EventRegistryTests
{
    public static void Run(TestRunner tests)
    {
        tests.Run("EVENTS: validation, applicability and localized text fallback", Definitions);
        tests.Run("EVENTS: sorting, idempotent update, conflict and isolated notifications", Registry);
        tests.Run("EVENTS: disabled owner filtering", DisabledOwner);
        tests.Run("EVENTS: native Expose and Lookup delegates, snapshots and disabled cache", Bridge);
    }

    private static void Definitions()
    {
        var annual = CalendarEventDefinition.CreateAnnual("unit", "unit.birthday", " Base\r\nTitle\u0001 ",
            "Base\rDescription\u0002", 2, 14, CalendarEventCategory.Birthday,
            titleProvider: code => code == "zh" ? "生日\n活动" : null,
            descriptionProvider: _ => throw new InvalidOperationException("Localization failure"));
        Equal("Base Title", annual.ResolveTitle());
        Equal("生日 活动", annual.ResolveTitle("zh"));
        Equal("Base\nDescription", annual.ResolveDescription("zh"));
        True(annual.AppliesToYear(1));
        True(annual.AppliesToYear(int.MaxValue));
        False(annual.AppliesToYear(0));
        True(annual.Matches(CalendarCore.CreateDate(3, 2, 14)));
        False(annual.Matches(CalendarCore.CreateDate(3, 2, 15)));
        False(annual.Matches(default));
        var single = CalendarEventDefinition.CreateSingleYear("unit", "unit.visit", "Visit", "", 2, 4, 7);
        False(single.AppliesToYear(1));
        True(single.Matches(CalendarCore.CreateDate(2, 4, 7)));
        False(single.Matches(CalendarCore.CreateDate(3, 4, 7)));

        Throws<ArgumentException>(() => CalendarEventDefinition.CreateAnnual("", "id", "Title", "", 1, 1));
        Throws<ArgumentException>(() => CalendarEventDefinition.CreateAnnual("unit", "", "Title", "", 1, 1));
        Throws<ArgumentException>(() => CalendarEventDefinition.CreateAnnual("unit", "id", "\t\u0001", "", 1, 1));
        Throws<ArgumentOutOfRangeException>(() => CalendarEventDefinition.CreateAnnual("unit", "id", "Title", "", 7, 1));
        Throws<ArgumentOutOfRangeException>(() => CalendarEventDefinition.CreateAnnual("unit", "id", "Title", "", 1, 29));
        Throws<ArgumentOutOfRangeException>(() => CalendarEventDefinition.CreateSingleYear("unit", "id", "Title", "", 0, 1, 1));
        Throws<ArgumentOutOfRangeException>(() => new CalendarEventDefinition("unit", "id", "Title", "", 1, 1, 1, CalendarEventRecurrence.Annual));
        Throws<ArgumentOutOfRangeException>(() => new CalendarEventDefinition("unit", "id", "Title", "", 1, 1, null, CalendarEventRecurrence.SingleYear));
        Throws<ArgumentOutOfRangeException>(() => CalendarEventRegistry.GetEventsForDate(1, 7, 1));
        Throws<ArgumentOutOfRangeException>(() => CalendarEventRegistry.GetEventsForMonth(0, 1));
        Throws<ArgumentOutOfRangeException>(() => CalendarEventRegistry.GetEventsForMonth(1, 7));
    }

    private static void Registry()
    {
        const string owner = "unit_registry";
        int originalCount = CalendarEventRegistry.Count;
        int changes = 0;
        void FailingSubscriber() => throw new InvalidOperationException("Intentional notification failure");
        void CountChange() => changes++;
        CalendarEventRegistry.RegistryChanged += FailingSubscriber;
        CalendarEventRegistry.RegistryChanged += CountChange;
        try
        {
            CalendarEventDefinition Make(string id, int priority, string title = "Event") =>
                CalendarEventDefinition.CreateAnnual(owner, id, title, "", 2, 14, displayPriority: priority);
            CalendarEventRegistry.Register(Make("z", 10));
            CalendarEventRegistry.Register(Make("a", 10));
            CalendarEventRegistry.Register(Make("low", 1));
            CalendarEventRegistry.Register(Make("a", 10));
            Equal(3, changes);
            Equal(originalCount + 3, CalendarEventRegistry.Count);
            Equal("a,z,low", string.Join(",", CalendarEventRegistry.GetEventsForDate(3, 2, 14).Select(e => e.EventId)));
            var snapshot = CalendarEventRegistry.GetEventsForDate(3, 2, 14);
            Throws<NotSupportedException>(() => ((IList<CalendarEventDefinition>)snapshot).Clear());

            CalendarEventRegistry.Register(Make("low", 20, "Updated"));
            Equal(4, changes);
            Equal("low,a,z", string.Join(",", CalendarEventRegistry.GetEventsForMonth(1, 2).Select(e => e.EventId)));
            Equal("a", snapshot[0].EventId);
            True(CalendarEventRegistry.TryGetEvent("low", out var updated));
            Equal("Updated", updated.Title);
            var conflict = CalendarEventDefinition.CreateAnnual("other", "low", "Conflict", "", 2, 14);
            False(CalendarEventRegistry.TryRegister(conflict, out var error));
            True(error.Contains(owner));
            Throws<InvalidOperationException>(() => CalendarEventRegistry.Register(conflict));
            False(CalendarEventRegistry.Unregister("other", "low"));
            True(CalendarEventRegistry.Unregister(owner, "low"));
            False(CalendarEventRegistry.Unregister(owner, "low"));
            True(CalendarEventRegistry.Unregister("a"));
            Equal(1, CalendarEventRegistry.UnregisterAll(owner));
            Equal(7, changes);
            Equal(originalCount, CalendarEventRegistry.Count);
        }
        finally
        {
            CalendarEventRegistry.RegistryChanged -= FailingSubscriber;
            CalendarEventRegistry.RegistryChanged -= CountChange;
            CalendarEventRegistry.UnregisterAll(owner);
        }
    }

    private static void DisabledOwner()
    {
        const string owner = "unit_disabled";
        var mod = new LoadedMod { Manifest = new ModManifest { ID = owner }, IsEnabled = true };
        var mods = (List<LoadedMod>)typeof(ModLoader).GetField("mods", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        mods.Add(mod);
        try
        {
            CalendarEventRegistry.Register(CalendarEventDefinition.CreateAnnual(owner, "unit.disabled", "Event", "", 1, 1));
            Equal(1, CalendarEventRegistry.GetEventsForDate(1, 1, 1).Count);
            int activeCount = CalendarEventRegistry.Count;
            mod.IsEnabled = false;
            Equal(activeCount - 1, CalendarEventRegistry.Count);
            Equal(0, CalendarEventRegistry.GetEventsForDate(1, 1, 1).Count);
            Equal(0, CalendarEventRegistry.GetEventsForMonth(1, 1).Count);
            Equal(0, CalendarEventRegistry.GetEventsByMod(owner).Count);
            False(CalendarEventRegistry.TryGetEvent("unit.disabled", out _));
            mod.IsEnabled = true;
            True(CalendarEventRegistry.TryGetEvent("unit.disabled", out _));
        }
        finally
        {
            mods.Remove(mod);
            CalendarEventRegistry.UnregisterAll(owner);
        }
    }

    private static void Bridge()
    {
        const string owner = "unit_bridge";
        const string id = CalendarFrameworkInfo.ModId;
        var mod = new ModEntry();
        mod.OnEnable();
        try
        {
            var register = ModHelper.Lookup<Func<string, string, string, string, int, int, int, int, string, bool>>(id, "register_event");
            var unregister = ModHelper.Lookup<Func<string, string, bool>>(id, "unregister_event");
            var clear = ModHelper.Lookup<Func<string, int>>(id, "unregister_mod_events");
            var query = ModHelper.Lookup<Func<int, int, int, string[][]>>(id, "get_events_on_date");
            Equal(6, ModHelper.Lookup<Func<int>>(id, "months_per_year")());
            Equal(168, ModHelper.Lookup<Func<int>>(id, "days_per_year")());
            True(register(owner, "bridge.annual", "Title", "Body", 0, 2, 14, 3, null));
            True(register(owner, "bridge.annual", "Title", "Body", 0, 2, 14, 3, null));
            True(register(owner, "bridge.single", "Second", "", 2, 2, 14, 4, "icon"));
            False(register(owner, "bridge.invalid", "Title", "", -1, 2, 14, 0, null));
            False(register(owner, "bridge.invalid", "Title", "", 0, 7, 14, 0, null));
            False(register("other", "bridge.annual", "Title", "", 0, 2, 14, 0, null));
            Equal(2, query(2, 2, 14).Length);
            Equal("bridge.annual|unit_bridge|Title|Body|Annual||3", string.Join("|", query(1, 2, 14).Single()));
            Equal("bridge.single|unit_bridge|Second||SingleYear|icon|4", string.Join("|", query(2, 2, 14)[0]));
            query(1, 2, 14)[0][2] = "Edited";
            Equal("Title", query(1, 2, 14)[0][2]);
            Equal(0, query(1, 7, 1).Length);
            True(unregister(owner, "bridge.single"));
            Equal(1, clear(owner));
            Equal(0, query(1, 2, 14).Length);

            mod.OnDisable();
            Equal(null, ModHelper.Lookup<Func<int, int, int, string[][]>>(id, "get_events_on_date"));
            False(register(owner, "bridge.annual", "Title", "", 0, 2, 14, 0, null));
            False(unregister(owner, "bridge.annual"));
            Equal(0, clear(owner));
            Equal(0, query(1, 2, 14).Length);
        }
        finally
        {
            mod.OnDisable();
            CalendarEventRegistry.UnregisterAll(owner);
        }
    }
}
