using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static DeepSpaceYGO.CardUI;

namespace DeepSpaceYGO
{
    // Lightweight borderless persistent rarity glow & holographic glint on physical R..UR cards in bag/counter.
    internal sealed class PhysicalCardRarityFx : MonoBehaviour
    {
        private RawImage aura;
        private Image glint;
        private RectTransform hostRt;
        private int rank;
        private float age;
        private static readonly Color[] Lights = {
            RGB(0xdcecff), RGB(0xdcecff), RGB(0x63dfff), RGB(0xad62ff),
            RGB(0x38f2e6), RGB(0xff972b), White, RGB(0xffd324)
        };

        public void Clear()
        {
            rank = 0;
            age = 0f;
            if (aura != null)
            {
                aura.color = Color.clear;
                aura.enabled = false;
            }
            if (glint != null)
            {
                glint.color = Color.clear;
                glint.enabled = false;
            }
            enabled = false;
        }

        public void Bind(int cardRank, Texture2D glowTex)
        {
            rank = cardRank;
            hostRt = transform as RectTransform;
            if (hostRt == null || rank < 2)
            {
                Clear();
                return;
            }
            enabled = true;
            if (aura != null) aura.enabled = true;
            if (aura == null && glowTex != null)
            {
                var go = new GameObject("TCG_CardAura", typeof(RectTransform), typeof(RawImage));
                go.transform.SetParent(transform, false);
                go.transform.SetAsFirstSibling();
                var rt = (RectTransform)go.transform;
                rt.anchorMin = new Vector2(-0.14f, -0.10f);
                rt.anchorMax = new Vector2(1.14f, 1.10f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                aura = go.GetComponent<RawImage>();
                aura.texture = glowTex;
                aura.raycastTarget = false;
                aura.color = Color.clear;
            }
            if (glint == null)
            {
                var maskGo = new GameObject("TCG_CardGlintMask", typeof(RectTransform), typeof(RectMask2D));
                maskGo.transform.SetParent(transform, false);
                var mrt = (RectTransform)maskGo.transform;
                mrt.anchorMin = Vector2.zero;
                mrt.anchorMax = Vector2.one;
                mrt.offsetMin = Vector2.zero;
                mrt.offsetMax = Vector2.zero;
                var glintGo = new GameObject("TCG_CardGlint", typeof(RectTransform), typeof(Image));
                glintGo.transform.SetParent(maskGo.transform, false);
                glint = glintGo.GetComponent<Image>();
                glint.raycastTarget = false;
                glint.color = Color.clear;
                glint.rectTransform.localEulerAngles = new Vector3(0, 0, -17);
            }
        }

        private void Update()
        {
            if (rank < 2 || hostRt == null) return;
            age += Time.unscaledDeltaTime;
            int idx = Math.Max(0, Math.Min(Lights.Length - 1, rank));
            Color c = idx == 6 ? Color.HSVToRGB((age * 0.32f) % 1f, 0.72f, 1f) : Lights[idx];
            if (aura != null)
            {
                var a = c;
                a.a = (idx >= 6 ? 0.24f : 0.14f) + 0.08f * Mathf.Sin(3.6f * age);
                aura.color = a;
            }
            // Former L→R holographic glint band (age * 0.42f phase across card) disabled —
            // physical bag cards must not show time-driven sweeps; zoom uses TextureDriven foil.
            if (glint != null)
            {
                glint.color = Color.clear;
                glint.enabled = false;
            }
        }
    }

    public sealed partial class Entry
    {
        [HarmonyPatch(typeof(GameItemElement), nameof(GameItemElement.HandleModSprite))]
        private static class PhysicalRarityAttach
        {
            private static void Postfix(GameItemElement __instance)
            {
                var entry = Active;
                if (entry == null || __instance == null || __instance.inner == null) return;
                var card = entry.ResolveCard(__instance);
                if (card == null) return;
                int rank = CardPool.Rank(card);
                var fx = __instance.inner.gameObject.GetComponent<PhysicalCardRarityFx>();
                if (rank < 2)
                {
                    if (fx != null) fx.Clear();
                    return;
                }
                if (fx == null) fx = __instance.inner.gameObject.AddComponent<PhysicalCardRarityFx>();
                fx.Bind(rank, entry.Art.Glow());
            }
        }
    }
}
