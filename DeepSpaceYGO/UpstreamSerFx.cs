using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeepSpaceYGO
{
    /// <summary>
    /// Shared upstream rarity renderer for ranks 2-7.
    /// </summary>
    internal static class UpstreamSerFx
    {
        const float CardAspect = 59f / 86f;
        static readonly Dictionary<int, Baked> Cache = new Dictionary<int, Baked>();

        internal sealed class Baked
        {
            public Texture2D Mask;
            public float ContentAspect;
            public int Width;
            public int Height;
        }

        internal sealed class Session
        {
            public Material Mat;
            public RenderTexture Rt;
            public Baked Bake;
            public Texture Source;
            public int Rank;
            public int Print;
        }

        public static bool TryCreate(Shader shader, Texture source, Texture stamp, int rank, out Session session)
        {
            return TryCreate(shader, source, stamp, rank, 0, out session);
        }

        public static bool TryCreate(Shader shader, Texture source, Texture stamp, int rank, int print, out Session session)
        {
            session = null;
            if (shader == null || source == null || !shader.isSupported) return false;
            if (!UpstreamFoilRecipe.UsesUpstream(rank)) return false;
            var bake = Bake(source);
            if (bake == null) return false;
            int w = Mathf.Max(64, source.width);
            int h = Mathf.Max(64, source.height);
            var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = "YgoUpstreamFoil",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            rt.Create();
            var mat = new Material(shader) { name = "YgoUpstreamFoil" };
            mat.SetTexture("_MainTex", source);
            mat.SetTexture("_MaskTex", bake.Mask);
            if (stamp != null) mat.SetTexture("_StampTex", stamp);
            session = new Session { Mat = mat, Rt = rt, Bake = bake, Source = source, Rank = rank, Print = print };
            return true;
        }

        public static void Draw(Session session, float tiltX, float tiltY, float time)
        {
            if (session == null || session.Mat == null || session.Rt == null) return;
            int width = session.Rt.width;
            int height = session.Rt.height;
            float quadH = height;
            float quadW = quadH * (session.Bake.Width / (float)session.Bake.Height);
            float cx = width * 0.5f;
            float cy = height * 0.5f;
            float mx = Mathf.Clamp01(0.5f + tiltX * 0.5f);
            float my = Mathf.Clamp01(0.5f - tiltY * 0.5f);
            float nx = (mx - 0.5f) * 2f;
            float ny = (my - 0.5f) * 2f;
            float maxT = 0.62f * 0.45f;
            // Card geometry is owned by the zoom RectTransform. The RT stays a
            // flat card; mouse tilt only updates the optical view used by foil.
            Vector2 tilt = Vector2.zero;
            Vector2 view = Vector2.zero;
            if (Mathf.Abs(tiltX) > 0.0001f || Mathf.Abs(tiltY) > 0.0001f)
            {
                Vector2 optical = new Vector2(ny * maxT, -nx * maxT);
                view = new Vector2(
                    Mathf.Clamp(optical.y / 0.62f, -1.6f, 1.6f),
                    Mathf.Clamp(optical.x / 0.62f, -1.6f, 1.6f));
            }

            var prev = RenderTexture.active;
            RenderTexture.active = session.Rt;
            GL.Clear(true, true, Color.clear);
            Bind(session, width, height, cx, cy, tilt, view, time, quadH);
            DrawLayer(session.Mat, cx, cy, quadW, quadH, 0, false, Vector4.zero, Vector4.zero, Vector4.zero, Vector4.one);
            var layers = UpstreamFoilRecipe.For(session.Rank, session.Print);
            for (int i = 0; i < layers.Length; i++)
            {
                var layer = layers[i];
                DrawLayer(session.Mat, cx, cy, quadW, quadH, layer.Mode, layer.Additive, layer.P0, layer.P1, layer.P2, layer.Col);
            }
            RenderTexture.active = prev;
        }

        public static void Release(Session session)
        {
            if (session == null) return;
            if (session.Rt != null)
            {
                session.Rt.Release();
                UnityEngine.Object.Destroy(session.Rt);
            }
            if (session.Mat != null) UnityEngine.Object.Destroy(session.Mat);
        }

        static void Bind(Session session, int width, int height, float cx, float cy, Vector2 tilt, Vector2 view, float time, float cardHpx)
        {
            var mat = session.Mat;
            mat.SetVector("_Resolution", new Vector4(width, height, 0, 0));
            mat.SetVector("_Center", new Vector4(cx, cy, 0, 0));
            mat.SetVector("_Tilt", new Vector4(tilt.x, tilt.y, 0, 0));
            mat.SetFloat("_Dist", height * 1.75f);
            mat.SetFloat("_Focal", height * 1.75f);
            mat.SetVector("_Content", new Vector4(0, 0, 1, 1));
            mat.SetFloat("_Margin", 0f);
            mat.SetFloat("_TimeSec", time);
            mat.SetVector("_View", new Vector4(view.x, view.y, 0, 0));
            mat.SetVector("_ViewPt", new Vector4(0.5f - view.x * 0.32f, 0.5f - view.y * 0.30f, 0, 0));
            mat.SetVector("_Mouse", new Vector4(0.5f - view.x * 0.32f, 0.5f - view.y * 0.30f, 0, 0));
            mat.SetFloat("_Aspect", session.Bake.ContentAspect);
            mat.SetFloat("_Seed", 0f);
            mat.SetVector("_CardRound", new Vector4(5f / session.Bake.Height, 1.5f / Mathf.Max(1f, cardHpx), 0, 0));
            mat.SetVector("_RectArtOuter", new Vector4(0.1009f, 0.1673f, 0.9003f, 0.7180f));
            mat.SetVector("_RectArtInner", new Vector4(0.1180f, 0.1813f, 0.8855f, 0.7033f));
            mat.SetVector("_RectTextBox", new Vector4(0.0510f, 0.7420f, 0.9480f, 0.9467f));
            mat.SetVector("_RectStar", new Vector4(0.0320f, 0.1200f, 0.9350f, 0.1800f));
            mat.SetVector("_CircleAttr", new Vector4(0.8831f, 0.0759f, 0.0320f, 0.0015f));
            mat.SetVector("_Col", new Vector4(1, 1, 1, 1));
        }

        static void DrawLayer(Material mat, float cx, float cy, float w, float h, int mode, bool additive, Vector4 p0, Vector4 p1, Vector4 p2, Vector4 col)
        {
            mat.SetFloat("_Mode", mode);
            mat.SetVector("_P0", p0);
            mat.SetVector("_P1", p1);
            mat.SetVector("_P2", p2);
            mat.SetVector("_Col", col);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            // Craft coverage may be partial. It must not become the card's opacity.
            bool writeCardAlpha = mode == 0;
            mat.SetFloat("_SrcBlendA", writeCardAlpha ? (float)BlendMode.SrcAlpha : (float)BlendMode.Zero);
            mat.SetFloat("_DstBlendA", writeCardAlpha ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.One);
            mat.SetPass(0);
            float x0 = cx - w * 0.5f, x1 = cx + w * 0.5f;
            float y0 = cy - h * 0.5f, y1 = cy + h * 0.5f;
            var mesh = new Mesh();
            mesh.vertices = new[]
            {
                new Vector3(x0, y0, 0), new Vector3(x1, y0, 0), new Vector3(x1, y1, 0),
                new Vector3(x0, y0, 0), new Vector3(x1, y1, 0), new Vector3(x0, y1, 0)
            };
            mesh.uv = new[]
            {
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1),
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 1)
            };
            mesh.triangles = new[] { 0, 1, 2, 3, 4, 5 };
            Graphics.DrawMeshNow(mesh, Matrix4x4.identity);
            UnityEngine.Object.Destroy(mesh);
        }

        static Baked Bake(Texture source)
        {
            int id = source.GetInstanceID();
            if (Cache.TryGetValue(id, out var cached) && cached.Mask != null) return cached;
            int w = source.width, h = source.height;
            if (w < 8 || h < 8) return null;
            Color32[] top = ReadTopOrigin(source, w, h);
            if (top == null) return null;
            Detect(top, w, h, out int x0, out int y0, out int x1, out int y1);
            float contentAspect = (x1 - x0) / (float)Mathf.Max(1, y1 - y0);
            var maskTop = BuildMask(top, w, h, x0, y0, x1, y1);
            var mask = new Texture2D(w, h, TextureFormat.RGBA32, true, false)
            {
                name = "YgoUpstreamMask",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear
            };
            var unityOrder = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int src = y * w;
                int dst = (h - 1 - y) * w;
                Array.Copy(maskTop, src, unityOrder, dst, w);
            }
            mask.SetPixels32(unityOrder);
            mask.Apply(true, true);
            var baked = new Baked { Mask = mask, ContentAspect = contentAspect, Width = w, Height = h };
            Cache[id] = baked;
            return baked;
        }

        static Color32[] ReadTopOrigin(Texture source, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var prev = RenderTexture.active;
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply(false, false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var bottom = tex.GetPixels32();
            UnityEngine.Object.Destroy(tex);
            var top = new Color32[w * h];
            for (int y = 0; y < h; y++)
                Array.Copy(bottom, (h - 1 - y) * w, top, y * w, w);
            return top;
        }

        static void Detect(Color32[] sp, int w, int h, out int x0, out int y0, out int x1, out int y1)
        {
            int xa = Mathf.RoundToInt(w * 0.20f), xb = Mathf.RoundToInt(w * 0.80f);
            int ya = Mathf.RoundToInt(h * 0.20f), yb = Mathf.RoundToInt(h * 0.80f);
            var rowEdge = new float[h];
            var colEdge = new float[w];
            float maxRow = 0f, maxCol = 0f;
            for (int y = 1; y < h; y++)
            {
                int n = 0;
                for (int x = xa; x < xb; x++)
                    if (Mathf.Abs(Luma(sp, w, x, y) - Luma(sp, w, x, y - 1)) > 26f) n++;
                rowEdge[y] = n / (float)Mathf.Max(1, xb - xa);
                if (rowEdge[y] > maxRow) maxRow = rowEdge[y];
            }
            for (int x = 1; x < w; x++)
            {
                int n = 0;
                for (int y = ya; y < yb; y++)
                    if (Mathf.Abs(Luma(sp, w, x, y) - Luma(sp, w, x - 1, y)) > 26f) n++;
                colEdge[x] = n / (float)Mathf.Max(1, yb - ya);
                if (colEdge[x] > maxCol) maxCol = colEdge[x];
            }
            float rowTh = Mathf.Max(0.5f, maxRow * 0.75f);
            float colTh = Mathf.Max(0.5f, maxCol * 0.75f);
            int top = -1, bot = -1, left = -1, right = -1;
            for (int y = 1; y < h && top < 0; y++) if (rowEdge[y] >= rowTh) top = y;
            for (int y = h - 1; y > 0 && bot < 0; y--) if (rowEdge[y] >= rowTh) bot = y;
            for (int x = 1; x < w && left < 0; x++) if (colEdge[x] >= colTh) left = x;
            for (int x = w - 1; x > 0 && right < 0; x--) if (colEdge[x] >= colTh) right = x;
            bool detected = top > 0 && left > 0 && right > left && bot > top;
            if (detected)
            {
                int cw = right + 1 - left, ch = bot + 1 - top;
                float ar = cw / (float)ch;
                float area = (cw * ch) / (float)(w * h);
                if (Mathf.Abs(ar - CardAspect) > 0.03f)
                {
                    int bestArea = 0, bt = top, bb = bot, bl = left, br = right;
                    bool found = false;
                    for (int mv = 0; mv < 2; mv++)
                    for (int mh = 0; mh < 2; mh++)
                    {
                        int t2 = top, b2 = bot, l2 = left, r2 = right;
                        if (mv == 1) { if (rowEdge[top] >= rowEdge[bot]) b2 = h - 1 - top; else t2 = h - 1 - bot; }
                        if (mh == 1) { if (colEdge[left] >= colEdge[right]) r2 = w - 1 - left; else l2 = w - 1 - right; }
                        int cw2 = r2 + 1 - l2, ch2 = b2 + 1 - t2;
                        if (cw2 <= 0 || ch2 <= 0) continue;
                        float d2 = Mathf.Abs(cw2 / (float)ch2 - CardAspect);
                        if (d2 > 0.03f || d2 >= Mathf.Abs(ar - CardAspect)) continue;
                        if (!found || cw2 * ch2 > bestArea)
                        {
                            found = true; bestArea = cw2 * ch2; bt = t2; bb = b2; bl = l2; br = r2;
                        }
                    }
                    if (found) { top = bt; bot = bb; left = bl; right = br; }
                    else
                    {
                        float vStrength = Mathf.Min(colEdge[left], colEdge[right]);
                        float hStrength = Mathf.Min(rowEdge[top], rowEdge[bot]);
                        if (vStrength >= hStrength)
                        {
                            int newH = Mathf.RoundToInt(cw / CardAspect);
                            if (rowEdge[top] >= rowEdge[bot]) bot = top + newH - 1;
                            else top = bot - newH + 1;
                        }
                        else
                        {
                            int newW = Mathf.RoundToInt(ch * CardAspect);
                            if (colEdge[left] >= colEdge[right]) right = left + newW - 1;
                            else left = right - newW + 1;
                        }
                    }
                    cw = right + 1 - left; ch = bot + 1 - top;
                    ar = cw / (float)Mathf.Max(1, ch);
                    area = (cw * ch) / (float)(w * h);
                }
                if (top < 0 || left < 0 || right >= w || bot >= h) detected = false;
                else if (ar < 0.60f || ar > 0.78f || area < 0.12f) detected = false;
            }
            if (!detected) { x0 = 0; y0 = 0; x1 = w; y1 = h; }
            else { x0 = left; y0 = top; x1 = right + 1; y1 = bot + 1; }
        }

        static Color32[] BuildMask(Color32[] cp, int dw, int dh, int cardX0, int cardY0, int cardX1, int cardY1)
        {
            int cw0 = cardX1 - cardX0, ch0 = cardY1 - cardY0;
            RectBand name = Map(cardX0, cardY0, cw0, ch0, dw, dh, 0.030f, 0.020f, 0.848f, 0.088f);
            RectBand artInner = Map(cardX0, cardY0, cw0, ch0, dw, dh, 0.0920f, 0.1580f, 0.9093f, 0.7162f);
            RectBand textBox = Map(cardX0, cardY0, cw0, ch0, dw, dh, 0.0380f, 0.7533f, 0.9620f, 0.9806f);
            var ink = new byte[dw * dh];
            int bx0 = Mathf.Max(0, Mathf.FloorToInt(name.x0)), bx1 = Mathf.Min(dw, Mathf.CeilToInt(name.x1));
            int by0 = Mathf.Max(0, Mathf.FloorToInt(name.y0)), by1 = Mathf.Min(dh, Mathf.CeilToInt(name.y1));
            var hist = new float[256];
            int bandN = 0;
            for (int y = by0; y < by1; y++)
            for (int x = bx0; x < bx1; x++)
            {
                var c = cp[y * dw + x];
                if (c.a < 8) continue;
                float l = (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;
                hist[Mathf.Clamp(Mathf.RoundToInt(l * 255f), 0, 255)]++;
                bandN++;
            }
            float total = 0f;
            for (int k = 0; k < 256; k++) total += k * hist[k];
            float wB = 0f, sumB = 0f, bestVar = -1f;
            int best = 128;
            for (int k = 0; k < 256; k++)
            {
                wB += hist[k];
                if (wB == 0f) continue;
                float wF = bandN - wB;
                if (wF == 0f) break;
                sumB += k * hist[k];
                float mB = sumB / wB, mF = (total - sumB) / wF;
                float v = wB * wF * (mB - mF) * (mB - mF);
                if (v > bestVar) { bestVar = v; best = k; }
            }
            int nDark = 0;
            for (int k = 0; k <= best; k++) nDark += Mathf.RoundToInt(hist[k]);
            bool inkIsDark = nDark <= bandN - nDark;
            float otsuL = best / 255f;
            const float ramp = 0.045f;
            for (int y = by0; y < by1; y++)
            for (int x = bx0; x < bx1; x++)
            {
                var c = cp[y * dw + x];
                if (c.a < 8) continue;
                float l = (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;
                float t = inkIsDark ? (otsuL + ramp - l) : (l - (otsuL - ramp));
                t /= 2f * ramp;
                ink[y * dw + x] = (byte)Mathf.RoundToInt(Mathf.Clamp01(t) * 255f);
            }
            var dilated = ink;
            for (int pass = 0; pass < 2; pass++)
            {
                var next = new byte[dw * dh];
                for (int y = 0; y < dh; y++)
                for (int x = 0; x < dw; x++)
                {
                    byte m = 0;
                    for (int j = -1; j <= 1; j++)
                    {
                        int yy = y + j; if (yy < 0 || yy >= dh) continue;
                        for (int i = -1; i <= 1; i++)
                        {
                            int xx = x + i; if (xx < 0 || xx >= dw) continue;
                            byte vv = dilated[yy * dw + xx];
                            if (vv > m) m = vv;
                        }
                    }
                    next[y * dw + x] = m;
                }
                dilated = next;
            }
            var g = new float[dw * dh];
            var b = new float[dw * dh];
            var a = new float[dw * dh];
            for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
            {
                int k = y * dw + x;
                if (cp[k].a < 8) continue;
                g[k] = Inside(artInner, x, y) ? 1f : 0f;
                b[k] = Inside(textBox, x, y) ? 1f : 0f;
                a[k] = 1f;
            }
            g = Feather(g, dw, dh);
            b = Feather(b, dw, dh);
            a = Feather(a, dw, dh);
            var mask = new Color32[dw * dh];
            for (int k = 0; k < mask.Length; k++)
            {
                if (cp[k].a < 8) { mask[k] = new Color32(0, 0, 0, 0); continue; }
                mask[k] = new Color32(dilated[k], (byte)Mathf.RoundToInt(g[k] * 255f), (byte)Mathf.RoundToInt(b[k] * 255f), (byte)Mathf.RoundToInt(a[k] * 255f));
            }
            return mask;
        }

        static float[] Feather(float[] src, int dw, int dh)
        {
            return Blur(Blur(src, dw, dh), dw, dh);
        }

        static float[] Blur(float[] src, int dw, int dh)
        {
            var dst = new float[dw * dh];
            for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
            {
                float sum = 0f; int n = 0;
                for (int j = -1; j <= 1; j++)
                {
                    int yy = y + j; if (yy < 0 || yy >= dh) continue;
                    for (int i = -1; i <= 1; i++)
                    {
                        int xx = x + i; if (xx < 0 || xx >= dw) continue;
                        sum += src[yy * dw + xx]; n++;
                    }
                }
                dst[y * dw + x] = sum / n;
            }
            return dst;
        }

        struct RectBand { public float x0, y0, x1, y1; }

        static RectBand Map(int cardX0, int cardY0, int cw0, int ch0, int dw, int dh, float rx0, float ry0, float rx1, float ry1)
        {
            return new RectBand
            {
                x0 = (cardX0 + rx0 * cw0) / dw * dw,
                y0 = (cardY0 + ry0 * ch0) / dh * dh,
                x1 = (cardX0 + rx1 * cw0) / dw * dw,
                y1 = (cardY0 + ry1 * ch0) / dh * dh
            };
        }

        static bool Inside(RectBand r, int x, int y) => x >= r.x0 && x < r.x1 && y >= r.y0 && y < r.y1;

        static float Luma(Color32[] sp, int w, int x, int y)
        {
            var c = sp[y * w + x];
            return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
        }
    }
}
