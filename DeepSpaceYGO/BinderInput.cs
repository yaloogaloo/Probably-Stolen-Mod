using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        private bool PointerOnBinder(Vector2 point)
        {
            var rect=activeAlbumUI?.Window?.Rect;
            if(rect==null || !rect.gameObject.activeInHierarchy || CustomUIManager.Instance==null ||
               !CustomUIManager.Instance.IsOpen(AlbumId)) return false;
            var canvas=rect.GetComponentInParent<Canvas>()?.rootCanvas;
            var cam=canvas!=null && canvas.renderMode!=RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if(RectTransformUtility.RectangleContainsScreenPoint(rect,point,cam)) return true;
            return bookmarkRailRect!=null && bookmarkRailRect.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint(bookmarkRailRect,point,cam);
        }

        // RenderHandler walks every RaycastAll hit, skipping ordinary uGUI graphics.
        // Mask only game render nodes under the binder. Keep uGUI controls and all outside drop targets.
        [HarmonyPatch(typeof(EventSystem),nameof(EventSystem.RaycastAll))]
        private static class BinderRaycastShield
        {
            private static void Postfix(PointerEventData __0,List<RaycastResult> __1)
            {
                if(Active?.activeAlbumUI==null || __1.Count==0 || !Active.PointerOnBinder(__0.position)) return;
                for(int i=__1.Count-1;i>=0;i--)
                {
                    var hit=__1[i].gameObject;
                    if(hit!=null && hit.GetComponent<TreeNodeRender>()!=null) __1.RemoveAt(i);
                }
            }
        }

        private bool BlockingNativePointerDrag() =>
            OpeningPointerLocked ||
            zoomOverlay != null ||
            BinderCardDragHandler.DragSource != null ||
            PointerOnBinder(Input.mousePosition);

        // ActivateSlotItem is reached from these press handlers, not from TearShow.
        // Lucky-card batch leaves the tool equipped, so ItemSelectHandler stays in the same click.
        [HarmonyPatch(typeof(ItemDefaultActivateHandler), "OnEventPress")]
        private static class OpeningActivateGuard
        {
            private static bool Prefix()
            {
                if (Active == null || !Active.OpeningPointerLocked) return true;
                Active.LogOpeningInput("block-activate", "Mouse0");
                return false;
            }
        }

        [HarmonyPatch(typeof(ItemSelectHandler), "OnEventPress")]
        private static class OpeningSelectGuard
        {
            private static bool Prefix(ItemSelectHandler __instance, ISet<KeyCode> keysPressed)
            {
                bool locked = Active != null && Active.OpeningPointerLocked;
                bool secondary = __instance != null && keysPressed != null && keysPressed.Contains(__instance.secondaryKey);
                bool allow = Entry.AllowOpeningSelectPress(locked, secondary);
                if (locked) Active.LogOpeningInput(allow ? "allow-unequip" : "block-select", secondary ? "Mouse1" : "Mouse0");
                return allow;
            }
        }

        // Single-click activate can land on Mouse0 release, after the result tray has already closed.
        [HarmonyPatch(typeof(ItemMouseDoubleClickHandler), "OnEventPress")]
        private static class OpeningDoubleClickPressGuard
        {
            private static bool Prefix()
            {
                if (Active == null || !Active.OpeningPointerLocked) return true;
                Active.LogOpeningInput("block-dbl-press", "Mouse0");
                return false;
            }
        }

        [HarmonyPatch(typeof(ItemMouseDoubleClickHandler), "OnEventRelease")]
        private static class OpeningDoubleClickReleaseGuard
        {
            private static bool Prefix()
            {
                if (Active == null || !Active.OpeningPointerLocked) return true;
                Active.LogOpeningInput("block-dbl-release", "Mouse0");
                return false;
            }
        }

        [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
        private static class BinderDragOpenGuard
        {
            private static void Postfix()
            {
                if (Active != null) Active.binderDragFrame = UnityEngine.Time.frameCount;
            }
        }

        [HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventPress")]
        private static class BinderPickupGuard
        {
            private static bool Prefix(bool ___isDragging) => ___isDragging || Active==null ||
                !Active.BlockingNativePointerDrag();
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler),"OnEventPress")]
        private static class OverlayMultiSelectGuard
        {
            private static bool Prefix() => Active==null || !Active.BlockingNativePointerDrag();
        }

        // Click / drag brings CustomUI forward; bump the store focus stamp so ESC closes album first.
        [HarmonyPatch(typeof(CustomUIWindow),nameof(CustomUIWindow.BringToFront))]
        private static class AlbumFocusBump
        {
            private static void Postfix(CustomUIWindow __instance)
            {
                if(Active==null || Active.activeAlbumUI?.Window!=__instance) return;
                Active.TouchAlbumFocus();
                Active.RaiseZoomAboveAlbum();
            }
        }

        // Album is not under paperUICanvasObject, so include its PaperPanelFocusStamp in the native topmost race.
        [HarmonyPatch(typeof(StoreUIManager),"CloseTopmostEscapeTarget")]
        private static class AlbumEscapeTarget
        {
            private static bool Prefix(StoreUIManager __instance, ref bool __result)
            {
                if(Active==null) return true;
                // Zoom overlay owns Escape via CardZoomFx; consume the store path so trade/album stay open.
                if(Active.zoomOverlay!=null)
                {
                    __result=true;
                    return false;
                }
                var album=AlbumEscapePanel();
                if(album==null) return true;
                long albumStamp=PaperPanelFocusStamp.GetStamp(album);
                if(albumStamp<=NativeTopEscapeStamp(__instance)) return true;
                CustomUIManager.Instance?.CloseWindow(AlbumId);
                __result=true;
                return false;
            }

            private static long NativeTopEscapeStamp(StoreUIManager store)
            {
                long best=-1;
                var floating=WindowsHandler.current?.visibleWindows;
                if(floating!=null)
                    foreach(var window in floating)
                        if(window!=null && window.canMove && window.focusStamp>best)
                            best=window.focusStamp;
                var paper=store!=null ? store.paperUICanvasObject : null;
                if(paper!=null)
                {
                    var root=paper.transform;
                    for(int i=0;i<root.childCount;i++)
                    {
                        var child=root.GetChild(i).gameObject;
                        if(child==null || !child.activeSelf) continue;
                        long stamp=PaperPanelFocusStamp.GetStamp(child);
                        if(stamp>best) best=stamp;
                    }
                    foreach(var panel in UIDragHandler.GetActiveDockedPanels(root))
                    {
                        if(panel==null) continue;
                        long stamp=PaperPanelFocusStamp.GetStamp(panel);
                        if(stamp>best) best=stamp;
                    }
                }
                return best;
            }
        }
    }
}
