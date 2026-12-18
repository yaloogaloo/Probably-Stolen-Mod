using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace GameCalendarFramework
{
    internal static class CalendarDisplay
    {
        private const string HeaderName = "GameCalendarFramework_HeaderDateTMP";
        private static bool assetsLoaded;
        private static bool localeSubscribed;
        private static GameObject panel;
        private static TextMeshProUGUI header;
        private static long wallDay;
        private static string wallLocale;
        private static string wallVanillaText;
        private static string wallCombinedText;

        internal static void Enable()
        {
            CalendarEvents.DayChanged += OnDayChanged;
            CalendarEvents.StateSynced += OnStateSynced;
        }

        internal static void Disable()
        {
            CalendarEvents.DayChanged -= OnDayChanged;
            CalendarEvents.StateSynced -= OnStateSynced;
            if (localeSubscribed)
            {
                LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
                localeSubscribed = false;
            }

            Invalidate();
            panel = null;
            header = null;
        }

        internal static void Invalidate()
        {
            wallCombinedText = null;
            wallVanillaText = null;
            if (!ReferenceEquals(header, null))
                HideHeader();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void HideHeader()
        {
            if (header != null)
                header.gameObject.SetActive(false);
        }

        internal static void OnAssetsLoaded(LoadedMod mod)
        {
            if (mod?.Manifest?.ID != CalendarFrameworkInfo.ModId)
                return;

            assetsLoaded = true;
            wallCombinedText = null;
        }

        internal static string FormatToday(bool compact) => CalendarService.TryGetToday(out CalendarDate today)
            ? Format(today, CurrentLocale()?.Identifier.Code, compact) : string.Empty;

        internal static string WallText(CalendarDate today, string vanillaText)
        {
            string localeCode = CurrentLocale()?.Identifier.Code;
            if (wallCombinedText == null || wallDay != today.VanillaDay || wallLocale != localeCode || wallVanillaText != vanillaText)
            {
                wallDay = today.VanillaDay;
                wallLocale = localeCode;
                wallVanillaText = vanillaText;
                wallCombinedText = string.IsNullOrEmpty(vanillaText)
                    ? Format(today, localeCode, true)
                    : Format(today, localeCode, true) + "\n" + vanillaText;
            }

            return wallCombinedText;
        }

        internal static void OnCalendarOpened(GameObject openedPanel)
        {
            if (openedPanel == null)
                return;

            if (panel != openedPanel)
            {
                panel = openedPanel;
                header = null;
            }

            if (!localeSubscribed)
            {
                LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
                localeSubscribed = true;
            }

            RefreshHeader();
        }

        private static void OnDayChanged(CalendarDate _) => RefreshHeader();
        private static void OnStateSynced(CalendarSyncInfo _)
        {
            var manager = AdvCalendarUIManager.Instance;
            if (!ReferenceEquals(manager, null))
                RefreshCurrentPanel(manager);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RefreshCurrentPanel(AdvCalendarUIManager manager)
        {
            if (manager != null && manager.UIPanel != null && manager.UIPanel.activeInHierarchy)
                OnCalendarOpened(manager.UIPanel);
        }

        private static void OnLocaleChanged(Locale _) => RefreshHeader();

        private static void RefreshHeader()
        {
            if (ModEntry.Enabled && !ReferenceEquals(panel, null))
                RefreshUnityHeader();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RefreshUnityHeader()
        {
            if (panel == null || !panel.activeInHierarchy || !CalendarService.TryGetToday(out CalendarDate today))
                return;

            if (header == null)
            {
                Transform existing = panel.transform.Find(HeaderName);
                header = existing != null ? existing.GetComponent<TextMeshProUGUI>() : CreateHeader();
            }

            if (header == null)
                return;

            Locale locale = CurrentLocale();
            FontLoader loader = FontLoader.Instance;
            if (loader != null && locale != null)
            {
                TMP_FontAsset font = loader.GetFontByRole(FontLoader.FontRole.Tektur, locale);
                if (font != null && header.font != font)
                    header.font = font;
            }

            header.text = Format(today, locale?.Identifier.Code, false);
            header.gameObject.SetActive(true);
        }

        private static TextMeshProUGUI CreateHeader()
        {
            var child = new GameObject(HeaderName, typeof(RectTransform));
            child.transform.SetParent(panel.transform, false);
            var rect = (RectTransform)child.transform;
            rect.anchorMin = rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-105f, -36.87f);
            rect.sizeDelta = new Vector2(560f, 44f);

            var label = child.AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            label.alignment = TextAlignmentOptions.Right;
            label.enableWordWrapping = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 16f;
            label.fontSizeMax = 26f;
            label.fontSize = 26f;

            var original = panel.transform.Find("HeaderTMP")?.GetComponent<TextMeshProUGUI>();
            if (original != null)
            {
                label.font = original.font;
                label.color = original.color;
            }

            return label;
        }

        internal static Locale CurrentLocale()
        {
            try
            {
                return ModHelper.GetCurrentLocale();
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string Format(CalendarDate today, string localeCode, bool compact)
        {
            // This build loads zh.csv under the literal identifier zh.
            if (assetsLoaded && (!CalendarDate.IsChineseLocale(localeCode) || localeCode == "zh"))
            {
                try
                {
                    string monthKey = "month_" + today.Month.ToString(CultureInfo.InvariantCulture);
                    string weekdayKey = "weekday_" + today.Weekday.ToString(CultureInfo.InvariantCulture);
                    string formatKey = compact ? "date_compact" : "date_full";
                    string month = ModHelper.GetLocalized(CalendarFrameworkInfo.ModId, monthKey);
                    string weekday = compact ? string.Empty : ModHelper.GetLocalized(CalendarFrameworkInfo.ModId, weekdayKey);
                    if (month != monthKey && weekday != weekdayKey)
                    {
                        string text = ModHelper.GetLocalized(CalendarFrameworkInfo.ModId, formatKey, today.Year, month, today.Day, weekday);
                        if (!string.IsNullOrEmpty(text) && text != formatKey)
                            return text;
                    }
                }
                catch (Exception error)
                {
                    ModEntry.ReportError("Read calendar localization", error);
                }
            }

            return today.Format(localeCode, compact);
        }
    }

    [HarmonyPatch(typeof(StoreCalendar), "Update")]
    internal static class StoreCalendarTextPatch
    {
        private static void Postfix(StoreCalendar __instance)
        {
            if (ModEntry.Enabled && CalendarService.TryGetToday(out CalendarDate today) && __instance.dayTMP != null)
                __instance.dayTMP.text = CalendarDisplay.WallText(today, __instance.dayTMP.text);
        }
    }

    [HarmonyPatch(typeof(StoreCalendar), nameof(StoreCalendar.GetTooltip))]
    internal static class StoreCalendarTooltipPatch
    {
        private static void Postfix(ref string __result)
        {
            if (!ModEntry.Enabled)
                return;

            string date = CalendarDisplay.FormatToday(false);
            if (date.Length != 0)
                __result = string.IsNullOrEmpty(__result) ? date : __result + "\n" + date;
        }
    }

    [HarmonyPatch(typeof(AdvCalendarUIManager), nameof(AdvCalendarUIManager.OpenUI))]
    internal static class CalendarOpenPatch
    {
        private static void Postfix(AdvCalendarUIManager __instance)
        {
            if (ModEntry.Enabled)
                CalendarDisplay.OnCalendarOpened(__instance.UIPanel);
        }
    }
}
