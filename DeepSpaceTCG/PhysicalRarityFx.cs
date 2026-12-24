using HarmonyLib;
using UnityEngine;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        [HarmonyPatch(typeof(GameItemElement), nameof(GameItemElement.HandleModSprite))]
        private static class PhysicalRarityAttach
        {
            private static void Postfix(GameItemElement __instance)
            {
                var entry = Active;
                if (entry == null || __instance == null || __instance.inner == null) return;
                // Bind the actual native sprite; no extra moving Image over the card.
                var image = __instance.inner.image;
                if (image == null) return;
                if (entry.IsCommitteeFaceDown(__instance))
                    PtcgFoil.Bind(image, -1);
                else if (entry.TryGetCard(__instance.identifier, out var card))
                    PtcgFoil.Bind(image, CardPool.Rank(card), cardId: card.Id);
                else if (image.GetComponent<PtcgFoil>() != null)
                    PtcgFoil.Bind(image, -1);
            }
        }

        [HarmonyPatch(typeof(GameItemElement), "ValidateSelectLocked")]
        private static class FoilTokenHitboxFix
        {
            private static void Postfix(GameItemElement __instance)
            {
                if (__instance == null || __instance.identifier != Market.FoilToken) return;
                var shape = __instance.modifiedShape;
                int gridSize = UISettings.current != null && UISettings.current.gridSize > 0 ? UISettings.current.gridSize : 16;
                var size = shape != null
                    ? new Vector2(shape.width * gridSize, shape.height * gridSize)
                    : new Vector2(gridSize * 2, gridSize * 2);
                var pos = new Vector2(__instance.modifiedXOrigin * gridSize, __instance.modifiedYOrigin * gridSize);
                var topLeft = new Vector2(0f, 1f);

                if (__instance.background != null)
                {
                    var rt = __instance.background.rectTransform;
                    if (rt != null)
                    {
                        rt.anchorMin = topLeft;
                        rt.anchorMax = topLeft;
                        rt.pivot = topLeft;
                        rt.anchoredPosition = pos;
                        rt.sizeDelta = size;
                    }
                    var img = __instance.background.image;
                    if (img != null)
                    {
                        img.alphaHitTestMinimumThreshold = 0f;
                        img.raycastTarget = true;
                    }
                }

                if (__instance.fakeBackground != null && __instance.fakeBackground.rectTransform != null)
                {
                    var frt = __instance.fakeBackground.rectTransform;
                    frt.anchorMin = topLeft;
                    frt.anchorMax = topLeft;
                    frt.pivot = topLeft;
                    frt.anchoredPosition = pos;
                    frt.sizeDelta = size;
                }

                if (__instance.inner != null && __instance.inner.image != null)
                    __instance.inner.image.raycastTarget = false;
            }
        }
    }
}
