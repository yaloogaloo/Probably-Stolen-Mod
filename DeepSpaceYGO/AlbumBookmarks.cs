using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepSpaceYGO
{
    /// <summary>
    /// Procedural 9-slice sprites for the left-edge physical binder bookmarks and pager pills.
    /// Cached statically so textures are generated at most once per session.
    /// </summary>
    internal static class BookmarkSprites
    {
        private static Sprite fillSprite;
        private static Sprite borderSprite;
        private static Sprite pillSprite;

        public static Sprite Fill => fillSprite != null ? fillSprite : (fillSprite = BuildTabSprite(false));
        public static Sprite Border => borderSprite != null ? borderSprite : (borderSprite = BuildTabSprite(true));
        public static Sprite Pill => pillSprite != null ? pillSprite : (pillSprite = BuildPillSprite());

        private static Sprite BuildTabSprite(bool borderOnly)
        {
            const int size = 64;
            const float radius = 9f;
            const float stroke = 1.5f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            // Extend right edge past texture bounds so the right side is flush and open.
            const float rightExt = size + radius + 8f;
            const float cx = rightExt * 0.5f;
            const float hx = rightExt * 0.5f;
            const float cy = size * 0.5f;
            const float hy = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float acc = 0f;
                    for (int sy = 0; sy < 2; sy++)
                    {
                        float py = y + (sy == 0 ? 0.25f : 0.75f);
                        for (int sx = 0; sx < 2; sx++)
                        {
                            float px = x + (sx == 0 ? 0.25f : 0.75f);
                            float qx = Mathf.Abs(px - cx) - (hx - radius);
                            float qy = Mathf.Abs(py - cy) - (hy - radius);
                            float dist = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) +
                                                    Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                                         + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                            bool inside = borderOnly ? (dist <= 0f && dist >= -stroke) : (dist <= 0f);
                            if (inside) acc += 0.25f;
                        }
                    }
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(acc) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(14, 14, 4, 14));
        }

        private static Sprite BuildPillSprite()
        {
            const int size = 32;
            const float radius = 6f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            const float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float acc = 0f;
                    for (int sy = 0; sy < 2; sy++)
                    {
                        float py = y + (sy == 0 ? 0.25f : 0.75f);
                        for (int sx = 0; sx < 2; sx++)
                        {
                            float px = x + (sx == 0 ? 0.25f : 0.75f);
                            float qx = Mathf.Abs(px - half) - (half - radius);
                            float qy = Mathf.Abs(py - half) - (half - radius);
                            float dist = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) +
                                                    Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                                         + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                            if (dist <= 0f) acc += 0.25f;
                        }
                    }
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(acc) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));
        }
    }

    /// <summary>
    /// Interactive physical binder bookmark tab with smooth EaseOut slide-out and state tinting.
    /// </summary>
    internal sealed class AlbumBookmarkTab : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public RectTransform Target;
        public Image Bg;
        public Image Art;
        public Image Border;
        public TMP_Text TitleText;
        public TMP_Text CountText;
        public Image BarBg;
        public Image BarFill;

        private static readonly Color32 BgDefault = new Color32(0x25, 0x29, 0x32, 245);
        private static readonly Color32 BorderDefault = new Color32(0x7A, 0x65, 0x42, 180);
        private static readonly Color32 TitleDefault = new Color32(0xED, 0xE6, 0xD6, 255);
        private static readonly Color32 CountDefault = new Color32(0xB3, 0xA9, 0x96, 255);
        private static readonly Color32 BarBgDefault = new Color32(0x14, 0x17, 0x1E, 210);
        private static readonly Color32 BarFillDefault = new Color32(0xB8, 0x98, 0x5E, 230);

        private static readonly Color32 BgHover = new Color32(0x2E, 0x33, 0x40, 250);
        private static readonly Color32 BorderHover = new Color32(0xD4, 0xA8, 0x57, 245);

        private static readonly Color32 BgActive = new Color32(0xE2, 0xC0, 0x7D, 255);
        private static readonly Color32 BorderActive = new Color32(0xF7, 0xE1, 0xA8, 255);
        private static readonly Color32 TitleActive = new Color32(0x1A, 0x1C, 0x22, 255);
        private static readonly Color32 CountActive = new Color32(0x2F, 0x29, 0x1E, 255);
        private static readonly Color32 BarBgActive = new Color32(0x9E, 0x7B, 0x3E, 140);
        private static readonly Color32 BarFillActive = new Color32(0x3D, 0x2B, 0x10, 230);

        private static readonly Color32 CountComplete = new Color32(0xFF, 0xD0, 0x6A, 255);
        private static readonly Color32 BarFillComplete = new Color32(0xFF, 0xD0, 0x6A, 255);
        private static readonly Color32 CountCompleteActive = new Color32(0x5C, 0x3B, 0x00, 255);
        private static readonly Color32 BarFillCompleteActive = new Color32(0x9E, 0x6B, 0x10, 255);

        private float baseX;
        private float currentX;
        private bool initialized;
        private bool hovered;
        private bool selected;
        private bool completed;
        private Sprite artGray;
        private Sprite artColor;

        public void SetBaseX(float x)
        {
            baseX = x;
            currentX = x;
            initialized = true;
        }

        public void SetArt(Sprite gray, Sprite color)
        {
            artGray = gray;
            artColor = color;
            ApplyVisuals();
        }

        public void ApplyState(string title, int owned, int total, bool isSelected, bool snap = false)
        {
            selected = isSelected;
            completed = total > 0 && owned >= total;
            if (TitleText != null) TitleText.text = title ?? "";
            if (CountText != null)
                CountText.text = completed ? $"★ {owned} / {total}" : $"{owned} / {total}";
            if (BarFill != null)
            {
                float ratio = total > 0 ? Mathf.Clamp01((float)owned / total) : 0f;
                var rt = BarFill.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = new Vector2(ratio, 1f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            ApplyVisuals();
            if (snap && Target != null && initialized)
            {
                currentX = TargetX();
                var pos = Target.anchoredPosition;
                pos.x = currentX;
                Target.anchoredPosition = pos;
            }
        }

        public void OnPointerEnter(PointerEventData eventData) { hovered = true; ApplyVisuals(); }
        public void OnPointerExit(PointerEventData eventData) { hovered = false; ApplyVisuals(); }
        private void OnDisable() { hovered = false; }

        private float TargetX() => selected ? baseX - 13f : (hovered ? baseX - 7f : baseX);

        private void ApplyVisuals()
        {
            if (Bg != null) Bg.color = selected ? BgActive : (hovered ? BgHover : BgDefault);
            if (Border != null) Border.color = selected ? BorderActive : (hovered ? BorderHover : BorderDefault);
            if (TitleText != null) TitleText.color = selected ? TitleActive : TitleDefault;
            if (CountText != null)
                CountText.color = selected
                    ? (completed ? CountCompleteActive : CountActive)
                    : (completed ? CountComplete : CountDefault);
            if (BarBg != null) BarBg.color = selected ? BarBgActive : BarBgDefault;
            if (BarFill != null)
                BarFill.color = selected
                    ? (completed ? BarFillCompleteActive : BarFillActive)
                    : (completed ? BarFillComplete : BarFillDefault);
            if (Art != null)
            {
                bool hasArt = artGray != null || artColor != null;
                Art.enabled = hasArt;
                if (hasArt)
                {
                    Art.sprite = selected ? (artColor != null ? artColor : artGray) : (artGray != null ? artGray : artColor);
                    float alpha = selected ? 0.95f : (hovered ? 0.78f : 0.58f);
                    Art.color = new Color(1f, 1f, 1f, alpha);
                }
            }
        }

        private void Update()
        {
            if (Target == null || !initialized) return;
            float targetX = TargetX();
            if (Mathf.Approximately(currentX, targetX)) return;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            float t = 1f - Mathf.Exp(-24f * dt);
            currentX = Mathf.Lerp(currentX, targetX, t);
            if (Mathf.Abs(currentX - targetX) < 0.05f) currentX = targetX;
            var pos = Target.anchoredPosition;
            pos.x = currentX;
            Target.anchoredPosition = pos;
        }
    }
}
