using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DeepSpaceTCG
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
            return RectTransformUtility.RectangleContainsScreenPoint(rect,point,cam);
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

        [HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventPress")]
        private static class BinderPickupGuard
        {
            private static bool Prefix(bool ___isDragging) => ___isDragging || Active?.activeAlbumUI==null ||
                (BinderCardDragHandler.DragSource==null && !Active.PointerOnBinder(Input.mousePosition));
        }
    }
}
