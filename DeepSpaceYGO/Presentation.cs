using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using HarmonyLib;
using UnityEngine.UI;
using static DeepSpaceYGO.CardUI;

namespace DeepSpaceYGO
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

        private TearShow playing;
        internal int openingPointerUntil = -1;
        internal bool openingAwaitLeftRelease;
        internal int openingSerial;
        internal int openingClaimed;
        internal int binderDragFrame = -1;

        internal static bool DragBlocksOpen(bool dragging, int frame, int dragFrame) =>
            dragging || frame <= dragFrame;

        internal bool BinderDragBlocksOpen() =>
            DragBlocksOpen(ItemMouseDragHandler.current?.IsDraggingItem == true,
                UnityEngine.Time.frameCount, binderDragFrame);
        // Pixel inventory raycasts bypass Unity's UI blocker.
        private static bool AllowTooltip => Active == null || !Active.OpeningShowActive;

        internal bool OpeningShowActive => playing != null && !playing.Closed;

        // CloseOverlay destroys the tray before Dispose, so the lock cannot depend on ResultVisible.
        // Hold the close frame and the next frame: Button.onClick is pointer-up, and InputActionManager
        // can still see the same Mouse0 after the overlay is gone.
        // After a result-button click, keep blocking world Mouse0 until that same gesture ends.
        internal bool OpeningPointerLocked =>
            PointerLockActive(OpeningShowActive, openingPointerUntil, Time.frameCount) ||
            openingAwaitLeftRelease;

        internal static bool PointerLockActive(bool showActive, int untilFrame, int frame) =>
            showActive || frame <= untilFrame;

        internal static bool AllowOpeningSelectPress(bool locked, bool secondaryPressed) =>
            !locked || secondaryPressed;

        internal static bool OpeningLeftGestureLive(bool mouse0Held, bool mouse0Up, bool mouse0Pressed, bool mouse0Released) =>
            mouse0Held || mouse0Up || mouse0Pressed || mouse0Released;

        internal static bool KeepOpeningLeftReleaseGuard(bool armed, bool mouse0Held, bool mouse0Up) =>
            armed && OpeningLeftGestureLive(mouse0Held, mouse0Up, false, false);

        internal static bool KeepOpeningLeftReleaseGuard(
            bool armed, bool mouse0Held, bool mouse0Up, bool mouse0Pressed, bool mouse0Released) =>
            armed && OpeningLeftGestureLive(mouse0Held, mouse0Up, mouse0Pressed, mouse0Released);

        internal void HoldOpeningPointer(int extraFrames = 1)
        {
            int until = Time.frameCount + extraFrames;
            if (until > openingPointerUntil) openingPointerUntil = until;
        }

        internal void ArmOpeningLeftReleaseGuard() => openingAwaitLeftRelease = true;

        internal void ConsumeOpeningLeftGesture(ISet<KeyCode> pressed, ISet<KeyCode> released)
        {
            if (!openingAwaitLeftRelease) return;
            bool pressed0 = pressed != null && pressed.Contains(KeyCode.Mouse0);
            bool released0 = released != null && released.Contains(KeyCode.Mouse0);
            openingAwaitLeftRelease = KeepOpeningLeftReleaseGuard(
                true, Input.GetMouseButton(0), Input.GetMouseButtonUp(0), pressed0, released0);
        }

        internal void LogOpeningInput(string action, string button)
        {
            bool albumOpen = opened != null;
            log?.Log($"opening-input session={openingSerial} frame={Time.frameCount} button={button} action={action} show={OpeningShowActive} lock={OpeningPointerLocked} awaitLeft={openingAwaitLeftRelease} album={albumOpen}");
        }

        internal void LogOpeningTiming(string phase, long ms, string detail)
        {
            log?.Log($"opening-timing session={openingSerial} frame={Time.frameCount} phase={phase} ms={ms} {detail}");
        }

        internal int BeginOpeningSession() => ++openingSerial;

        internal bool ClaimOpeningSession(int session)
        {
            if (session <= 0 || session == openingClaimed) return false;
            openingClaimed = session;
            return true;
        }

        internal static void BlockResultLeftClick(ISet<KeyCode> pressed, ISet<KeyCode> released)
        {
            pressed?.Remove(KeyCode.Mouse0);
            released?.Remove(KeyCode.Mouse0);
        }

        // Native inventory reads its own key sets independently of Unity UI raycasts.
        [HarmonyPatch(typeof(InputActionManager), "UpdateKeys")]
        private static class ResultPointerGate
        {
            private static void Postfix(ISet<KeyCode> ___tempKeysPressed, ISet<KeyCode> ___tempKeysReleased)
            {
                if (Active == null) return;
                Active.ConsumeOpeningLeftGesture(___tempKeysPressed, ___tempKeysReleased);
                if (!Active.OpeningPointerLocked) return;
                BlockResultLeftClick(___tempKeysPressed, ___tempKeysReleased);
            }
        }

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
                log.Log("YGO FX Preview clicked -> closing Debug Panel and opening preview selector.");
                if (!EnsureReady() || CustomUIManager.Instance == null)
                {
                    log.Error("YGO FX Preview aborted: mod or CustomUIManager not ready.");
                    return;
                }
                CloseDebugPanels();
                var panel = Panel("试撕特效预览  /  选择包内最高稀有度");
                int choice = CardPool.Grades.Length - 1;
                panel.AddDropdown(CardPool.Grades, choice, i => choice = i)
                    .AddButton("开始预览", () =>
                    {
                        var cards = Enumerable.Range(0, 5).Select(i =>
                        {
                            int targetRank = Math.Max(0, Math.Min(CardPool.Grades.Length - 1, choice - 4 + i));
                            return pool.Cards.First(c => CardPool.Rank(c) == targetRank);
                        }).ToList();
                        BeginShow(null, new Batch(cards, new HashSet<string>(), "演示模式 · 未消耗卡包", true));
                    })
                    .AddButton("关闭", Close);
                var win = panel.GetWindow();
                ElevateWindow(win, 840);
                win.Show();
            }
            catch (Exception ex)
            {
                log.Error("YGO FX Preview exception: " + ex);
            }
        }

        private void Tear(GameItem pack)
        {
            if (!CanOpen(pack)) { Report("卡包已移走或背包已锁定。"); return; }
            BeginShow(pack, null);
        }

        private void BeginShow(GameItem pack, Batch demo)
        {
            string skin = pack != null ? GetPackSkin(pack) : StarArt.PackSkins[random.Next(StarArt.PackSkins.Length)];
            playing?.Dispose();
            var next = new TearShow(this, pack, skin, demo);
            playing = next;
            next.Show();
        }
    }
}
