using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GameCalendarFramework
{
    internal static class CalendarWindowUI
    {
        private const string WindowId = CalendarFrameworkInfo.ModId + ".calendar_window";
        private const float CellWidth = 94f;
        private const float CellHeight = 62f;
        private const float Gap = 6f;
        private const float GridWidth = CalendarCore.DaysPerWeek * CellWidth + (CalendarCore.DaysPerWeek - 1) * Gap;
        private static readonly CalendarViewSession session = new CalendarViewSession();
        private static readonly string[] EnglishWeekdays = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        private static readonly string[] ChineseWeekdays = { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
        private static readonly CustomUIElement[] weekdays = new CustomUIElement[CalendarCore.DaysPerWeek];
        private static readonly CustomUIElement[] cells = new CustomUIElement[CalendarCore.DaysPerMonth];
        private static readonly Outline[] cellOutlines = new Outline[CalendarCore.DaysPerMonth];
        private static readonly Color32 Ink = new Color32(41, 34, 52, 255);
        private static readonly Color32 Paper = new Color32(214, 210, 183, 255);
        private static readonly Color32 Gold = new Color32(224, 208, 155, 255);
        private static readonly Color32 Red = new Color32(156, 55, 56, 255);
        private static CustomUIWindow window;
        private static CustomUIElement previous;
        private static CustomUIElement next;
        private static CustomUIElement heading;
        private static CustomUIElement todayLabel;
        private static CustomUIElement selectedLabel;
        private static RectTransform details;
        private static ScrollRect detailsScroll;
        private static IReadOnlyList<CalendarEventDefinition> displayed = Array.Empty<CalendarEventDefinition>();
        private static int needsRefresh;
        private static float nextVisibilityCheck;

        internal static void Enable()
        {
            CalendarEvents.DayChanged += Sync;
            CalendarEvents.StateSynced += OnStateSynced;
            CalendarEventRegistry.RegistryChanged += MarkDirty;
            ModHook.OnGameLoadedInit += Close;
        }

        internal static void Disable()
        {
            CalendarEvents.DayChanged -= Sync;
            CalendarEvents.StateSynced -= OnStateSynced;
            CalendarEventRegistry.RegistryChanged -= MarkDirty;
            ModHook.OnGameLoadedInit -= Close;
            Close();
        }

        internal static void Open()
        {
            if (!CalendarService.TryGetToday(out CalendarDate today))
                return;

            // Keeping the native manager check separate also leaves the state machine usable in a headless host.
            var manager = CustomUIManager.Instance;
            if (!ReferenceEquals(manager, null))
                OpenWindow(manager, today);
        }

        private static void OpenWindow(CustomUIManager manager, CalendarDate today)
        {
            if (manager == null)
                return;

            if (window != null && !window.IsAlive)
                Close();

            session.Open(today);
            if (window != null)
            {
                window.Show();
                Refresh();
                return;
            }

            var builder = CustomUIManager.Window(WindowId, "Calendar", CustomUIManager.LAYER_PAPER);
            if (builder == null)
            {
                session.Close();
                return;
            }

            window = builder.GetWindow();
            builder.SetSize(760f, 620f).Center().SetDraggable(true).SetCloseOnEscape(true).OnClose(OnWindowClosed);
            try
            {
                Build(builder);
                builder.Show();
                LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
                SceneManager.sceneUnloaded += OnSceneUnloaded;
                Refresh();
            }
            catch (Exception error)
            {
                Close();
                ModEntry.ReportError("Open calendar window", error);
            }
        }

        private static void Build(CustomUIBuilder builder)
        {
            builder.BeginPanel(GridWidth + 16f, 0f, TextAnchor.UpperCenter, 8f, Gap, "calendar");
            builder.BeginRow(Gap, TextAnchor.MiddleCenter).AddButton("<", PreviousMonth, "previous");
            previous = builder.Last.SetPreferredSize(54f, 32f);
            builder.AddLabel("", "month");
            heading = builder.Last.SetPreferredSize(GridWidth - 120f, 32f);
            builder.AddButton(">", NextMonth, "next");
            next = builder.Last.SetPreferredSize(54f, 32f);
            builder.End().AddLabel("", "today");
            todayLabel = builder.Last.SetPreferredSize(GridWidth, 26f);

            builder.BeginGrid(CalendarCore.DaysPerWeek, CellWidth, 22f, Gap);
            for (int i = 0; i < weekdays.Length; i++)
            {
                builder.AddLabel("", "weekday_" + i);
                weekdays[i] = builder.Last;
            }
            builder.End().BeginGrid(CalendarCore.DaysPerWeek, CellWidth, CellHeight, Gap);

            for (int day = 1; day <= cells.Length; day++)
            {
                int capturedDay = day;
                builder.AddButton("", () => SelectDay(capturedDay), "day_" + day);
                var cell = builder.Last;
                cell.button.transition = Selectable.Transition.None;
                cell.image.sprite = null;
                cell.image.type = Image.Type.Simple;
                cellOutlines[day - 1] = cell.root.AddComponent<Outline>();
                cellOutlines[day - 1].effectDistance = new Vector2(1f, -1f);
                cells[day - 1] = cell;
            }

            builder.End().BeginPanel(GridWidth, 180f, TextAnchor.UpperCenter, 6f, Gap, "day_details")
                .AddLabel("", "selected_day");
            selectedLabel = builder.Last.SetPreferredSize(GridWidth - 12f, 28f);
            builder.BeginScroll(134f);
            details = builder.CurrentContainer;
            detailsScroll = details.GetComponentInParent<ScrollRect>();
            if (detailsScroll != null)
                detailsScroll.horizontal = false;
            builder.End().End().End();
        }

        private static void PreviousMonth()
        {
            if (session.MovePreviousMonth())
                Refresh();
        }

        private static void NextMonth()
        {
            if (session.MoveNextMonth())
                Refresh();
        }

        private static void SelectDay(int day)
        {
            if (!session.IsOpen)
                return;
            session.SelectDay(day);
            Refresh();
        }

        private static void MarkDirty() => Interlocked.Exchange(ref needsRefresh, 1);
        private static void OnLocaleChanged(Locale _) => MarkDirty();
        private static void OnSceneUnloaded(Scene _) => Close();
        private static void OnStateSynced(CalendarSyncInfo info) => Sync(info.CurrentDate);
        private static void Sync(CalendarDate today)
        {
            if (!session.IsOpen)
                return;
            session.SyncAuthoritativeToday(today);
            MarkDirty();
        }

        internal static void Tick()
        {
            if (!session.IsOpen)
                return;
            if (!CalendarService.IsReady || window == null || !window.IsAlive)
            {
                Close();
                return;
            }

            if (Interlocked.Exchange(ref needsRefresh, 0) != 0)
                Refresh();
            else if (Time.unscaledTime >= nextVisibilityCheck)
            {
                // A provider can be disabled without explicitly unregistering its events.
                nextVisibilityCheck = Time.unscaledTime + 0.25f;
                var entries = CalendarEventRegistry.GetEventsForMonth(session.ViewedYear, session.ViewedMonth);
                if (!displayed.SequenceEqual(entries))
                    Refresh(entries);
            }
        }

        private static void Refresh(IReadOnlyList<CalendarEventDefinition> entries = null)
        {
            if (window == null || !window.IsAlive || !session.IsOpen)
                return;

            nextVisibilityCheck = Time.unscaledTime + 0.25f;
            Locale locale = CalendarDisplay.CurrentLocale();
            string code = locale?.Identifier.Code;
            bool zh = CalendarDate.IsChineseLocale(code);
            window.SetTitle(zh ? "日历" : "Calendar");
            previous.SetInteractable(session.CanMovePreviousMonth).SetTooltip(zh ? "上个月" : "Previous month");
            next.SetInteractable(session.CanMoveNextMonth).SetTooltip(zh ? "下个月" : "Next month");
            heading.SetText(zh ? $"第{session.ViewedYear}年 · {session.ViewedMonth}月"
                : $"Year {session.ViewedYear} · Month {session.ViewedMonth} ({CalendarDate.EnglishMonthName(session.ViewedMonth)})");
            todayLabel.SetText((zh ? "今日 · " : "Today · ") + session.Today.Format(code));
            FormatText(heading, locale, 23f, Gold);
            FormatText(todayLabel, locale, 16f, Paper);

            for (int i = 0; i < weekdays.Length; i++)
            {
                weekdays[i].SetText((zh ? ChineseWeekdays : EnglishWeekdays)[i]);
                FormatText(weekdays[i], locale, 16f, Paper);
            }

            displayed = entries ?? CalendarEventRegistry.GetEventsForMonth(session.ViewedYear, session.ViewedMonth);
            var byDay = displayed.ToLookup(entry => entry.Day);
            for (int day = 1; day <= cells.Length; day++)
                RenderCell(day, locale, code, zh, byDay[day].ToArray());

            RenderDetails(locale, code, zh, byDay[session.SelectedDay]);
        }

        private static void RenderCell(int day, Locale locale, string code, bool zh, CalendarEventDefinition[] entries)
        {
            var cell = cells[day - 1];
            CalendarDayVisualState state = session.GetDayVisualState(day);
            CalendarDate date = CalendarCore.CreateDate(session.ViewedYear, session.ViewedMonth, day);
            Color32 background;
            Color32 ink;
            switch (state)
            {
                case CalendarDayVisualState.Past:
                    background = new Color32(96, 92, 96, 140);
                    ink = new Color32(182, 178, 174, 210);
                    break;
                case CalendarDayVisualState.Today:
                    background = Gold;
                    ink = Red;
                    break;
                default:
                    background = Paper;
                    ink = Ink;
                    break;
            }

            var outline = cellOutlines[day - 1];
            outline.enabled = state == CalendarDayVisualState.Today || day == session.SelectedDay;
            outline.effectColor = state == CalendarDayVisualState.Today ? Red : new Color32(138, 191, 187, 255);
            cell.SetImageColor(background);
            FormatText(cell, locale, 16f, ink);
            cell.text.richText = true;
            cell.text.enableWordWrapping = false;
            cell.text.overflowMode = TextOverflowModes.Ellipsis;

            string text = day.ToString(CultureInfo.InvariantCulture);
            if (state == CalendarDayVisualState.Today)
                text += zh ? " 今日" : " Today";
            if (entries.Length != 0)
            {
                string caption = entries.Length == 1 ? Plain(Abbreviate(entries[0].ResolveTitle(code), zh ? 4 : 8))
                    : "×" + entries.Length.ToString(CultureInfo.InvariantCulture);
                string markerColor = state == CalendarDayVisualState.Past ? "#E0D09B" : "#853737";
                text += "\n<color=" + markerColor + ">●</color> " + caption;
            }
            cell.SetText(text);

            var tooltip = new StringBuilder(date.Format(code)).Append(" · ").Append(StateLabel(state, zh));
            foreach (CalendarEventDefinition entry in entries)
            {
                tooltip.Append("\n\n").Append(Plain(entry.ResolveTitle(code)));
                string description = entry.ResolveDescription(code);
                if (description.Length != 0)
                    tooltip.Append('\n').Append(Plain(description));
            }
            cell.SetTooltip(tooltip.ToString());
        }

        private static void RenderDetails(Locale locale, string code, bool zh, IEnumerable<CalendarEventDefinition> entries)
        {
            CalendarDate date = CalendarCore.CreateDate(session.ViewedYear, session.ViewedMonth, session.SelectedDay);
            selectedLabel.SetText(date.Format(code) + " · " + StateLabel(session.GetDayVisualState(date.Day), zh));
            FormatText(selectedLabel, locale, 18f, Gold);
            CustomUIBuilder.ClearContainer(details);
            var builder = CustomUIManager.Instance.BuildInto(details, false, "calendar_detail_rows");

            bool hasEntries = false;
            foreach (CalendarEventDefinition entry in entries)
            {
                hasEntries = true;
                string recurrence = entry.Year.HasValue
                    ? (zh ? $"第{entry.Year}年" : $"Year {entry.Year}") : (zh ? "每年" : "Annual");
                AppendDetail(builder, locale, entry.ResolveTitle(code) + " · " + recurrence, 16f, Gold);
                string description = entry.ResolveDescription(code);
                if (description.Length != 0)
                    AppendDetail(builder, locale, description, 15f, Paper);
            }

            if (!hasEntries)
                AppendDetail(builder, locale, zh ? "当日无日程事件" : "No scheduled events", 16f, Paper);
            if (detailsScroll != null)
                detailsScroll.verticalNormalizedPosition = 1;
        }

        private static void AppendDetail(CustomUIBuilder builder, Locale locale, string text, float size, Color32 color)
        {
            builder.AddLabel(text);
            CustomUIElement label = builder.Last;
            FormatText(label, locale, size, color);
            label.text.richText = false;
            label.text.enableWordWrapping = true;
            label.text.alignment = TextAlignmentOptions.TopLeft;
            float width = GridWidth - 62f;
            float height = label.text.GetPreferredValues(text, width, float.PositiveInfinity).y;
            label.SetPreferredSize(width, height + 4f);
        }

        private static void FormatText(CustomUIElement element, Locale locale, float size, Color32 color)
        {
            element.SetTextColor(color);
            if (element.text == null)
                return;
            element.text.richText = false;
            element.text.enableAutoSizing = false;
            element.text.fontSize = size;
            element.text.alignment = TextAlignmentOptions.Center;
            if (FontLoader.Instance != null && locale != null)
            {
                var font = FontLoader.Instance.GetFontByRole(FontLoader.FontRole.Noto_Sans, locale);
                if (font != null)
                    element.text.font = font;
            }
        }

        private static string Plain(string text) => text.Replace('<', '＜').Replace('>', '＞');

        private static string Abbreviate(string title, int limit)
        {
            int[] elements = StringInfo.ParseCombiningCharacters(title);
            return elements.Length <= limit ? title : title.Substring(0, elements[limit - 1]) + "…";
        }

        private static string StateLabel(CalendarDayVisualState state, bool zh) => state switch
        {
            CalendarDayVisualState.Past => zh ? "已过" : "Past",
            CalendarDayVisualState.Today => zh ? "今日" : "Today",
            _ => zh ? "未来" : "Future"
        };

        internal static void Close()
        {
            if (window != null)
                window.Close();
            else
                session.Close();
        }

        private static void OnWindowClosed()
        {
            LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            session.Close();
            window = null;
            previous = next = heading = todayLabel = selectedLabel = null;
            details = null;
            detailsScroll = null;
            Array.Clear(weekdays, 0, weekdays.Length);
            Array.Clear(cells, 0, cells.Length);
            Array.Clear(cellOutlines, 0, cellOutlines.Length);
            displayed = Array.Empty<CalendarEventDefinition>();
        }
    }

    [HarmonyPatch(typeof(CustomUIManager), "Update")]
    internal static class CalendarWindowUpdatePatch
    {
        private static void Postfix() => CalendarWindowUI.Tick();
    }
}
