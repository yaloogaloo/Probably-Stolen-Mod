using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using HarmonyLib;
using UnityEngine.UI;
using static DeepSpaceTCG.CardUI;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        private sealed class Batch
        {
            public readonly List<Card> Cards;
            public readonly HashSet<string> Fresh;
            public readonly string Note;
            public readonly bool Demo;
            public Batch(List<Card> cards, HashSet<string> fresh, string note, bool demo = false)
            { Cards = cards; Fresh = fresh; Note = note; Demo = demo; }
        }

        private interface IOpenShow
        {
            bool Closed { get; }
            void Show();
            void Tick(float dt);
            void Dispose(bool settle = true);
        }

        private IOpenShow playing;
        // Pixel inventory raycasts bypass Unity's UI blocker.
        private static bool AllowTooltip => Active?.playing == null || Active.playing.Closed;

        [HarmonyPatch]
        private static class OpeningTooltipGate
        {
            [HarmonyPrefix, HarmonyPatch(typeof(OverlayHandler), "ShowTooltip", new Type[]{typeof(Vector2),typeof(Vector2),typeof(RichText),typeof(int)})]
            static bool Inventory() => AllowTooltip;
            [HarmonyPrefix, HarmonyPatch(typeof(OverlayHandler), "ShowTooltip2")]
            static bool Alternate() => AllowTooltip;
            [HarmonyPrefix, HarmonyPatch(typeof(TooltipManager), "SetAndShowTooltip", new Type[]{typeof(string),typeof(Component)})]
            static bool Native() => AllowTooltip;
            [HarmonyPrefix, HarmonyPatch(typeof(CustomUIManager), "ShowTooltip")]
            static bool Custom() => AllowTooltip;
        }
        private int resultClosedFrame = -1;
        internal bool openingAwaitLeftRelease;
        internal int binderDragFrame = -1;

        internal bool OpeningShowActive => playing != null && !playing.Closed;

        // Result tray, close frame, and the leftover Mouse0 gesture after the tray is gone.
        internal bool OpeningPointerLocked =>
            OpeningShowActive || Time.frameCount <= resultClosedFrame || openingAwaitLeftRelease;

        internal static bool DragBlocksOpen(bool dragging, int frame, int dragFrame) =>
            dragging || frame <= dragFrame;

        internal bool BinderDragBlocksOpen() =>
            DragBlocksOpen(ItemMouseDragHandler.current?.IsDraggingItem == true,
                Time.frameCount, binderDragFrame);

        internal static bool OpeningLeftGestureLive(bool mouse0Held, bool mouse0Up, bool mouse0Pressed, bool mouse0Released) =>
            mouse0Held || mouse0Up || mouse0Pressed || mouse0Released;

        internal static bool KeepOpeningLeftReleaseGuard(
            bool armed, bool mouse0Held, bool mouse0Up, bool mouse0Pressed, bool mouse0Released) =>
            armed && OpeningLeftGestureLive(mouse0Held, mouse0Up, mouse0Pressed, mouse0Released);

        internal void ArmOpeningLeftReleaseGuard() => openingAwaitLeftRelease = true;

        internal void ConsumeOpeningLeftGesture(ISet<KeyCode> pressed, ISet<KeyCode> released)
        {
            if (!openingAwaitLeftRelease) return;
            bool pressed0 = pressed != null && pressed.Contains(KeyCode.Mouse0);
            bool released0 = released != null && released.Contains(KeyCode.Mouse0);
            openingAwaitLeftRelease = KeepOpeningLeftReleaseGuard(
                true, Input.GetMouseButton(0), Input.GetMouseButtonUp(0), pressed0, released0);
        }

        internal static void BlockResultLeftClick(ISet<KeyCode> pressed, ISet<KeyCode> released)
        {
            // Keep secondary_click available for native tool unequip.
            pressed?.Remove(KeyCode.Mouse0);
            released?.Remove(KeyCode.Mouse0);
        }

        // The native inventory reads its own per-handler sets independently of Unity UI raycasts.
        [HarmonyPatch(typeof(InputActionManager), "UpdateKeys")]
        private static class ResultPointerGate
        {
            private static void Postfix(ISet<KeyCode> ___tempKeysPressed, ISet<KeyCode> ___tempKeysReleased)
            {
                var owner = Active;
                if (owner == null) return;
                owner.ConsumeOpeningLeftGesture(___tempKeysPressed, ___tempKeysReleased);
                if (!owner.OpeningPointerLocked) return;
                BlockResultLeftClick(___tempKeysPressed, ___tempKeysReleased);
            }
        }

        internal event Action<string> RevealSound;

        private void TickPresentation()
        {
            // Album faces use their own queue. Pack opening must not freeze pocket art.
            LoadNextPocket();
            if (playing == null) return;
            if (playing.Closed) { playing.Dispose(); playing = null; return; }
            playing.Tick(Time.unscaledDeltaTime);
        }

        private void ClearPresentation(bool settle=true)
        {
            playing?.Dispose(settle);
            playing = null;
            ClosePreview();
            ReleaseSpread();
            if (CustomUIManager.Instance == null) return;
            foreach (string key in new[] { WindowId, AlbumId, ZoomId, WeeklyId })
                CustomUIManager.Instance.CloseWindow(key);
        }

        internal static void CloseDebugPanels()
        {
            if (CustomUIManager.Instance == null) return;
            foreach (string wid in new[] { "debug_panel", "debug_panel_modding", "debug_panel_marketing", "debug_panel_story" })
                CustomUIManager.Instance.CloseWindow(wid);
        }

        internal static void ElevateWindow(CustomUIWindow window, int sortingOrder = 840)
        {
            if (window == null || window.Rect == null) return;
            window.BringToFront();
            var canvas = window.Rect.GetComponent<Canvas>();
            if (canvas == null) canvas = window.Rect.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = sortingOrder;
            if (window.Rect.GetComponent<GraphicRaycaster>() == null)
                window.Rect.gameObject.AddComponent<GraphicRaycaster>();
        }

        private void PreviewEffects()
        {
            try
            {
                log.Log("TCG FX Preview clicked -> closing Debug Panel and opening preview selector.");
                if (!EnsureReady() || CustomUIManager.Instance == null)
                {
                    log.Error("TCG FX Preview aborted: mod or CustomUIManager not ready.");
                    return;
                }
                CloseDebugPanels();
                var panel = Panel(L.Ui("Presentation.title"));
                int choice = CardPool.Grades.Length - 1;
                panel.AddDropdown(CardPool.Grades.Select(L.Grade).ToArray(), choice, i => choice = i)
                    .AddButton(L.Ui("Presentation.start"), () =>
                    {
                        var cards = Enumerable.Range(0, 5).Select(i =>
                        {
                            int targetRank = Math.Max(0, Math.Min(CardPool.Grades.Length - 1, choice - 4 + i));
                            return pool.Cards.First(c => CardPool.Rank(c) == targetRank);
                        }).ToList();
                        BeginShow(null, new Batch(cards, new HashSet<string>(), L.Ui("Presentation.demo"), true));
                    })
                    .AddButton(L.Ui("Presentation.close"), Close);
                var win = panel.GetWindow();
                ElevateWindow(win, 840);
                win.Show();
            }
            catch (Exception ex)
            {
                log.Error("TCG FX Preview exception: " + ex);
            }
        }

        private void Tear(GameItem pack)
        {
            if (!CanOpen(pack)) { Report(L.Ui("Presentation.locked")); return; }
            BeginShow(pack, null);
        }

        private void BeginShow(GameItem pack, Batch demo)
        {
            string skin = pack != null ? GetPackSkin(pack) : StarArt.PackSkins[random.Next(StarArt.PackSkins.Length)];
            playing?.Dispose();
            var next = new TearShow(this, pack, skin, demo);
            if (next.Closed) return;
            playing = next;
            next.Show();
        }
    }
}
