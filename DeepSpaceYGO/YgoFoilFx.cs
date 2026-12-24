using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static DeepSpaceYGO.CardUI;

namespace DeepSpaceYGO
{
    /// <summary>Pluggable foil render backend. Switch ActiveFoilBackend to swap pipelines.</summary>
    public enum FoilBackend
    {
        TextureDriven = 0,
        LegacyFallback = 1,
        Off = 2
    }

    // Foil craft: texture-driven UI shader from ygo_foil.bundle (default).
    // LegacyFallback: CPU uGUI overlays. Off: no foil.
    // Dynamic tilt is independent of foil rank. Album sleeves and zoom share the same rigid card transform.
    internal static class YgoFoilFx
    {
        /// <summary>Single switch for foil backend — change here (or at runtime) without touching UI call sites.</summary>
        public static FoilBackend ActiveFoilBackend = FoilBackend.TextureDriven;

        const int Size = 256;
        const string StaticRoot = "YgoFoilStatic";
        internal const string DynamicRoot = "YgoFoilDynamic";
        const string ModId = "deep_space_ygo";
        const string BundleName = "ygo_foil.bundle";
        const string ShaderName = "DeepSpaceYGO/YgoFoilUI";
        const string TuningFile = "foil_tuning.json";
        const string TuningPrefix = "[DeepSpaceYGO][FoilTuning] ";

        // Normalized card regions (y measured from TOP of card, matching OCG layout).
        public static readonly Vector4 NameUv = new Vector4(0.07f, 0.84f, 0.05f, 0.13f);
        public static readonly Vector4 ArtUv = new Vector4(0.11f, 0.89f, 0.19f, 0.68f);

        // Unity UV bottom-left: xMin,yMin,xMax,yMax (matches YgoFoilUI.shader defaults).
        public static readonly Vector4 ArtRectBl = new Vector4(0.110f, 0.289f, 0.890f, 0.826f);
        public static readonly Vector4 NameRectBl = new Vector4(0.075f, 0.875f, 0.835f, 0.945f);
        public static readonly Vector4 StampRectBl = new Vector4(0.28f, 0.12f, 0.72f, 0.30f);

        static Texture2D relief, secret, prismatic, sheen, dots, spotlight, rainbow;
        static AssetBundle foilBundle;
        static Shader foilShader;
        internal static Shader upstreamShader;
        static Material foilTemplate;
        static Texture2D stamp20Tex;
        static Texture2D stamp25Tex;
        static Texture2D upstreamStampTex;
        static Texture2D foilCrossTex;
        static Texture2D foilDiagTex;
        static Texture2D foilSparkleTex;
        static Texture2D foilGrainTex;
        static Texture2D foilGoldTex;
        static Texture2D foilRainbowTex;
        static Texture2D foilV2DiagTex;
        static Texture2D foilV2OrthoTex;
        static Texture2D foilV3DiagTex;
        static Texture2D foilV3OrthoTex;
        static Texture2D foilV4GlitterTex;
        static Texture2D foilMosaicTex;
        static Texture2D foilSecret2Tex;
        static Texture2D foilGlintTex;
        static Texture2D foilBurstTex;
        static Texture2D foilSilverMetalTex;
        static bool bundleResolved;
        static bool bundleLogged;

        // Hot-reload foil_tuning.json via ModHelper.ReadModFileText only (Scanner V5: no File.*).
        static string tuningOwner;
        static string lastTuningText;
        static string lastTuningError;
        static float nextTuningPoll;
        static FoilTuning tuning = FoilTuning.Defaults();
        static readonly HashSet<YgoFoilHost> liveHosts = new HashSet<YgoFoilHost>();

        internal static FoilTuning ActiveTuning => tuning;

        public static void BindTuningOwner(string modId)
        {
            if (string.IsNullOrEmpty(modId)) return;
            tuningOwner = modId;
            nextTuningPoll = 0f;
            // Non-zero Defaults already active before first successful ReadModFileText.
            LogTuningState("defaults-before-poll path='" + TuningFile + "'", 0);
            PollFoilTuning(force: true);
        }

        internal static void RegisterHost(YgoFoilHost host)
        {
            if (host != null) liveHosts.Add(host);
        }

        internal static void UnregisterHost(YgoFoilHost host)
        {
            if (host != null) liveHosts.Remove(host);
        }

        internal static void PollFoilTuning(bool force = false)
        {
            if (tuningOwner == null) return;
            float now = Time.unscaledTime;
            if (!force && now < nextTuningPoll) return;
            nextTuningPoll = now + 0.75f;
            try
            {
                // Whitelist API only — do NOT use File.Exists / GetLastWriteTime.
                string json = ModHelper.ReadModFileText(tuningOwner, TuningFile);
                if (string.IsNullOrWhiteSpace(json))
                    throw new FormatException("missing or empty " + TuningFile);
                if (!force && json == lastTuningText)
                {
                    lastTuningError = null;
                    return;
                }
                var next = new FoilTuning(json);
                tuning = next;
                lastTuningText = json;
                lastTuningError = null;
                int n = 0;
                var snapshot = new List<YgoFoilHost>(liveHosts);
                foreach (var host in snapshot)
                {
                    if (host == null) continue;
                    host.ApplyTuningHotReload();
                    n++;
                }
                LogTuningState("applied " + TuningFile, n);
            }
            catch (Exception e)
            {
                // Keep last valid set; do not update lastTuningText so a fixed file retries next poll.
                if (lastTuningError != e.Message)
                {
                    Debug.LogError(TuningPrefix + "ERROR: " + e.Message +
                                   " path='" + TuningFile + "' (keeping previous values)");
                    LogTuningState("fallback-after-error", liveHosts.Count);
                }
                lastTuningError = e.Message;
            }
        }

        static void LogTuningState(string reason, int boundHosts)
        {
            var r5 = tuning.Rank5;
            Debug.Log(TuningPrefix + reason +
                      " enabled=" + tuning.Enabled +
                      " rank5_ser.foilStrength=" + r5.FoilStrength +
                      " rank6_20th.foilStrength=" + tuning.Rank6.FoilStrength +
                      " rank7_25th.foilStrength=" + tuning.Rank7.FoilStrength +
                      " rainbow5=" + r5.RainbowStrength +
                      " sparkle5=" + r5.SparkleStrength +
                      " boundHosts=" + boundHosts +
                      " tex cross=" + TexInfo(foilCrossTex) +
                      " v3diag=" + TexInfo(foilV3DiagTex) +
                      " v3ortho=" + TexInfo(foilV3OrthoTex) +
                      " lut=" + TexInfo(foilRainbowTex));
        }

        internal static Texture2D Stamp20Tex => stamp20Tex;
        internal static Texture2D Stamp25Tex => stamp25Tex;
        internal static Texture2D UpstreamStampTex => upstreamStampTex;

        internal static Texture2D BakePrint(Texture source, int rank, int print)
        {
            if (source == null || !UpstreamFoilRecipe.UsesUpstream(rank)) return null;
            if (!TryGetFoilShader(out _, out _) || upstreamShader == null) return null;
            if (!UpstreamSerFx.TryCreate(upstreamShader, source, upstreamStampTex, rank, print, out var session)) return null;
            UpstreamSerFx.Draw(session, 0f, 0f, 1.5f);
            var prev = RenderTexture.active;
            RenderTexture.active = session.Rt;
            var tex = new Texture2D(session.Rt.width, session.Rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, session.Rt.width, session.Rt.height), 0, 0);
            tex.Apply(false, false);
            tex.name = "YgoPrintBake";
            RenderTexture.active = prev;
            UpstreamSerFx.Release(session);
            return tex;
        }
        internal static Texture2D FoilCrossTex => foilCrossTex;
        internal static Texture2D FoilDiagTex => foilDiagTex;
        internal static Texture2D FoilSparkleTex => foilSparkleTex;
        internal static Texture2D FoilGrainTex => foilGrainTex;
        internal static Texture2D FoilGoldTex => foilGoldTex;
        internal static Texture2D FoilRainbowTex => foilRainbowTex;
        internal static Texture2D FoilV2DiagTex => foilV2DiagTex;
        internal static Texture2D FoilV2OrthoTex => foilV2OrthoTex;
        internal static Texture2D FoilV3DiagTex => foilV3DiagTex;
        internal static Texture2D FoilV3OrthoTex => foilV3OrthoTex;
        internal static Texture2D FoilV4GlitterTex => foilV4GlitterTex;
        internal static Texture2D FoilMosaicTex => foilMosaicTex;
        internal static Texture2D FoilSecret2Tex => foilSecret2Tex;
        internal static Texture2D FoilGlintTex => foilGlintTex;
        internal static Texture2D FoilBurstTex => foilBurstTex;
        internal static Texture2D FoilSilverMetalTex => foilSilverMetalTex;

        public static Texture2D ReliefTex => relief ??= BuildRelief();
        public static Texture2D SecretTex => secret ??= BuildSecret();
        public static Texture2D PrismaticTex => prismatic ??= BuildPrismatic();
        public static Texture2D SheenTex => sheen ??= BuildSheen();
        public static Texture2D DotsTex => dots ??= BuildDots();
        public static Texture2D SpotlightTex => spotlight ??= BuildSpotlight();
        public static Texture2D RainbowTex => rainbow ??= BuildRainbow();

        public static bool TryGetFoilShader(out Shader shader, out Material template)
        {
            EnsureBundle();
            shader = foilShader;
            template = foilTemplate;
            return foilShader != null && foilTemplate != null;
        }

        static void EnsureBundle()
        {
            if (bundleResolved) return;
            bundleResolved = true;
            try
            {
                foilBundle = ModHelper.LoadModAssetBundle(ModId, BundleName);
                Debug.Log("[DeepSpaceYGO][FoilDiag] LoadModAssetBundle('" + BundleName + "') => " +
                          (foilBundle != null ? "OK" : "NULL"));
                if (foilBundle == null)
                {
                    LogFallback("ygo_foil.bundle missing or LoadModAssetBundle returned null; using CPU/uGUI foil.");
                    return;
                }

                upstreamShader = foilBundle.LoadAsset<Shader>("UpstreamSer");
                if (upstreamShader == null)
                {
                    foreach (var s in foilBundle.LoadAllAssets<Shader>())
                    {
                        if (s != null && s.name.IndexOf("UpstreamSer", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            upstreamShader = s;
                            break;
                        }
                    }
                }
                Debug.Log("[DeepSpaceYGO][FoilDiag] upstreamSer=" +
                          (upstreamShader != null ? upstreamShader.name : "NULL") +
                          " supported=" + (upstreamShader != null && upstreamShader.isSupported));

                foilShader = foilBundle.LoadAsset<Shader>("YgoFoilUI");
                if (foilShader == null) foilShader = foilBundle.LoadAsset<Shader>(ShaderName);
                if (foilShader == null)
                {
                    foreach (var s in foilBundle.LoadAllAssets<Shader>())
                    {
                        if (s == null) continue;
                        if (s.name == ShaderName ||
                            s.name.IndexOf("YgoFoil", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            foilShader = s;
                            break;
                        }
                    }
                }

                var mat = foilBundle.LoadAsset<Material>("YgoFoilMat");
                if (mat == null)
                {
                    foreach (var m in foilBundle.LoadAllAssets<Material>())
                    {
                        if (m != null && m.shader != null &&
                            (m.shader == foilShader ||
                             m.name.IndexOf("YgoFoil", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            mat = m;
                            break;
                        }
                    }
                }

                if (foilShader == null && mat != null) foilShader = mat.shader;
                Debug.Log("[DeepSpaceYGO][FoilDiag] shader=" +
                          (foilShader != null ? foilShader.name : "NULL") +
                          " supported=" + (foilShader != null && foilShader.isSupported) +
                          " mat=" + (mat != null ? mat.name : "NULL"));
                if (foilShader == null)
                {
                    LogFallback("ygo_foil.bundle loaded but DeepSpaceYGO/YgoFoilUI shader not found; using CPU/uGUI foil.");
                    return;
                }

                foilTemplate = mat != null ? mat : new Material(foilShader) { name = "YgoFoilMatRuntime" };
                foilTemplate.shader = foilShader;

                // Legacy Rank0-4 maps (CR rim etc). Keep secretfoil on _FoilCross unchanged.
                foilCrossTex = FindBundleTex(foilBundle, "secretfoil");
                foilDiagTex = FindBundleTex(foilBundle, "20thser")
                    ?? FindBundleTex(foilBundle, "parallelfoil");
                foilSparkleTex = LoadBundleTexExact(foilBundle, "glitter") ?? FindBundleTex(foilBundle, "glitter");
                foilGrainTex = FindBundleTex(foilBundle, "grain");
                foilGoldTex = FindBundleTex(foilBundle, "goldfoil");
                foilRainbowTex = FindBundleTex(foilBundle, "foil_rainbow_lut");
                stamp20Tex = FindBundleTex(foilBundle, "stamp_20th");
                stamp25Tex = FindBundleTex(foilBundle, "stamp_25th");
                upstreamStampTex = FindBundleTex(foilBundle, "upstream_stamp");
                // Rank5-7 Foil V3 sparse lightness carriers (exact names). V2 packs optional/retired.
                foilV2DiagTex = LoadBundleTexExact(foilBundle, "foil_v2_diag_pack");
                foilV2OrthoTex = LoadBundleTexExact(foilBundle, "foil_v2_ortho_pack");
                foilV3DiagTex = LoadBundleTexExact(foilBundle, "foil_v3_diag_light");
                foilV3OrthoTex = LoadBundleTexExact(foilBundle, "foil_v3_ortho_light");
                foilV4GlitterTex = LoadBundleTexExact(foilBundle, "ocg_glitter");
                foilMosaicTex = LoadBundleTexExact(foilBundle, "mosaicfoil");
                foilSecret2Tex = LoadBundleTexExact(foilBundle, "secretfoil2");
                foilGlintTex = LoadBundleTexExact(foilBundle, "star_glint");
                foilBurstTex = LoadBundleTexExact(foilBundle, "star_burst");
                foilSilverMetalTex = LoadBundleTexExact(foilBundle, "silver_leaf");
                if (foilTemplate != null)
                {
                    if (foilCrossTex != null) foilTemplate.SetTexture("_FoilCross", foilCrossTex);
                    if (foilDiagTex != null) foilTemplate.SetTexture("_FoilDiag", foilDiagTex);
                    if (foilSparkleTex != null) foilTemplate.SetTexture("_FoilSparkle", foilSparkleTex);
                    if (foilGrainTex != null) foilTemplate.SetTexture("_FoilGrain", foilGrainTex);
                    if (foilGoldTex != null) foilTemplate.SetTexture("_FoilGold", foilGoldTex);
                    if (foilRainbowTex != null) foilTemplate.SetTexture("_FoilRainbow", foilRainbowTex);
                    if (foilV2DiagTex != null) foilTemplate.SetTexture("_FoilV2Diag", foilV2DiagTex);
                    if (foilV2OrthoTex != null) foilTemplate.SetTexture("_FoilV2Ortho", foilV2OrthoTex);
                    if (foilV3DiagTex != null) foilTemplate.SetTexture("_FoilV3Diag", foilV3DiagTex);
                    if (foilV3OrthoTex != null) foilTemplate.SetTexture("_FoilV3Ortho", foilV3OrthoTex);
                    if (foilV4GlitterTex != null) foilTemplate.SetTexture("_FoilV4Glitter", foilV4GlitterTex);
                    if (foilMosaicTex != null) foilTemplate.SetTexture("_FoilMosaic", foilMosaicTex);
                    if (foilSecret2Tex != null) foilTemplate.SetTexture("_FoilSecret2", foilSecret2Tex);
                    if (foilGlintTex != null) foilTemplate.SetTexture("_FoilGlint", foilGlintTex);
                    if (foilBurstTex != null) foilTemplate.SetTexture("_FoilBurst", foilBurstTex);
                    if (foilSilverMetalTex != null) foilTemplate.SetTexture("_FoilSilverMetal", foilSilverMetalTex);
                    foilTemplate.SetFloat("_CardAspect", 140f / 202f);
                }
                Debug.Log("[DeepSpaceYGO][FoilDiag] bundle textures cross=" + TexInfo(foilCrossTex) +
                          " v3diag=" + TexInfo(foilV3DiagTex) +
                          " v3ortho=" + TexInfo(foilV3OrthoTex) +
                          " rainbowLUT=" + TexInfo(foilRainbowTex) +
                          " mosaic=" + TexInfo(foilMosaicTex) +
                          " secret2=" + TexInfo(foilSecret2Tex) +
                          " glint=" + TexInfo(foilGlintTex) +
                          " silverMetal=" + TexInfo(foilSilverMetalTex) +
                          " stamp20=" + (stamp20Tex != null) + " stamp25=" + (stamp25Tex != null));
                if (foilMosaicTex == null || foilSecret2Tex == null || foilGlintTex == null ||
                    foilBurstTex == null || foilSilverMetalTex == null)
                    Debug.LogError(TuningPrefix + "ERROR: Rank 5 silver asset textures NULL after bundle load" +
                                   " mosaic=" + (foilMosaicTex != null) +
                                   " secret2=" + (foilSecret2Tex != null) +
                                   " glint=" + (foilGlintTex != null) +
                                   " burst=" + (foilBurstTex != null) +
                                   " metal=" + (foilSilverMetalTex != null));
                if (foilV3DiagTex == null || foilV3OrthoTex == null)
                    Debug.LogError(TuningPrefix + "ERROR: FoilV3 lightness carriers NULL after bundle load" +
                                   " v3diag=" + (foilV3DiagTex != null) +
                                   " v3ortho=" + (foilV3OrthoTex != null));
            }
            catch (Exception ex)
            {
                foilBundle = null;
                foilShader = null;
                foilTemplate = null;
                stamp20Tex = null;
                stamp25Tex = null;
                upstreamStampTex = null;
                foilCrossTex = foilDiagTex = foilSparkleTex = foilGrainTex = foilGoldTex = foilRainbowTex = null;
                foilV2DiagTex = foilV2OrthoTex = null;
                foilV3DiagTex = foilV3OrthoTex = foilV4GlitterTex = null;
                foilMosaicTex = foilSecret2Tex = foilGlintTex = foilBurstTex = foilSilverMetalTex = null;
                LogFallback("ygo_foil.bundle load failed (" + ex.Message + "); using CPU/uGUI foil.");
            }
        }

        static Texture2D LoadBundleTexExact(AssetBundle bundle, string assetName)
        {
            if (bundle == null || string.IsNullOrEmpty(assetName)) return null;
            var direct = bundle.LoadAsset<Texture2D>(assetName);
            if (direct != null) return direct;
            // Unity sometimes stores by path leaf without extension.
            foreach (var tex in bundle.LoadAllAssets<Texture2D>())
            {
                if (tex == null) continue;
                if (string.Equals(tex.name, assetName, StringComparison.Ordinal))
                    return tex;
            }
            return null;
        }

        internal static string TexInfo(Texture2D tex)
        {
            if (tex == null) return "NULL";
            return tex.name + " " + tex.width + "x" + tex.height;
        }

        static Texture2D FindBundleTex(AssetBundle bundle, string nameHint)
        {
            if (bundle == null) return null;
            var direct = bundle.LoadAsset<Texture2D>(nameHint);
            if (direct != null) return direct;
            foreach (var tex in bundle.LoadAllAssets<Texture2D>())
            {
                if (tex != null && tex.name.IndexOf(nameHint, StringComparison.OrdinalIgnoreCase) >= 0)
                    return tex;
            }
            return null;
        }

        static void LogFallback(string msg)
        {
            if (bundleLogged) return;
            bundleLogged = true;
            Debug.LogWarning("[DeepSpaceYGO] " + msg);
        }

        public static Graphic FindCardGraphic(Transform card)
        {
            if (card == null) return null;
            var raw = card.GetComponent<RawImage>();
            if (raw != null && raw.texture != null) return raw;
            var img = card.GetComponent<Image>();
            if (img != null && img.sprite != null) return img;
            foreach (Transform child in card)
            {
                raw = child.GetComponent<RawImage>();
                if (raw != null && raw.texture != null) return raw;
                img = child.GetComponent<Image>();
                if (img != null && img.sprite != null) return img;
            }
            return null;
        }

        /// <summary>Convert top-origin UV box (x0,x1,yTop0,yTop1) to bottom-left Rect.</summary>
        public static Rect Region(float w, float h, Vector4 uv)
        {
            float x = w * uv.x;
            float width = w * (uv.y - uv.x);
            float yBot = h * (1f - uv.w);
            float yTop = h * (1f - uv.z);
            return new Rect(x, yBot, width, yTop - yBot);
        }

        public static RectTransform MaskedRegion(Transform parent, float w, float h, Vector4 uv, string name)
        {
            var r = Region(w, h, uv);
            var rt = Node(parent, r.x, r.y, r.width, r.height);
            rt.name = name;
            rt.gameObject.AddComponent<RectMask2D>();
            return rt;
        }

        public static void AttachStatic(Transform card, int rank, float w, float h)
        {
            ClearChild(card, StaticRoot);
            ClearChild(card, DynamicRoot);
            if (card == null || rank < 1) return;
            var root = Node(card, 0, 0, w, h);
            root.name = StaticRoot;
            root.SetAsLastSibling();
            if (rank >= 4) Frame(root, w, h, FrameColors(rank), 2.2f);

            if (rank == 6 || rank == 7)
            {
                BuildSecretStatic(root, rank, w, h);
                return;
            }

            var clip = Node(root, 0, 0, w, h);
            clip.name = "FoilClip";
            clip.gameObject.AddComponent<RectMask2D>();
            if (rank == 1)
            {
                Overlay(clip, DotsTex, 0, 0, w, h, new Color(1, 1, 1, 0.08f));
                return;
            }
            var wash = Overlay(clip, SheenTex, w * 0.18f, h * 0.15f, w * 0.12f, h * 0.75f, StaticWash(rank));
            wash.rectTransform.localEulerAngles = new Vector3(0, 0, -28);
            if (rank >= 5)
                Overlay(clip, ReliefTex, 2, 2, w - 4, h - 4, StaticFoil(rank));
            else if (rank == 3)
                Overlay(clip, SheenTex, w * 0.2f, h * 0.22f, w * 0.1f, h * 0.55f, new Color(0.88f, 0.82f, 1f, 0.06f));
        }

        static void BuildSecretStatic(Transform root, int rank, float w, float h)
        {
            var art = MaskedRegion(root, w, h, ArtUv, "ArtMask");
            var ar = Region(w, h, ArtUv);
            // Rank 6 = 20th 红碎, Rank 7 = 25th 金碎
            bool red = rank == 6;
            var grain = red ? PrismaticTex : SecretTex;
            Overlay(art, grain, 0, 0, ar.width, ar.height,
                red ? new Color(1f, 0.72f, 0.78f, 0.11f) : new Color(1f, 0.92f, 0.55f, 0.11f));
            Overlay(art, RainbowTex, 0, 0, ar.width, ar.height,
                red ? new Color(1f, 0.55f, 0.65f, 0.05f) : new Color(1f, 0.88f, 0.45f, 0.05f));

            var name = MaskedRegion(root, w, h, NameUv, "NameMask");
            var nr = Region(w, h, NameUv);
            var title = Overlay(name, SheenTex, nr.width * 0.05f, nr.height * 0.15f, nr.width * 0.2f, nr.height * 0.7f,
                red ? new Color(1f, 0.85f, 0.7f, 0.12f) : new Color(1f, 0.95f, 0.70f, 0.14f));
            title.rectTransform.localEulerAngles = new Vector3(0, 0, -14);

            var ambience = Node(root, 0, 0, w, h);
            ambience.name = "AmbienceClip";
            ambience.gameObject.AddComponent<RectMask2D>();
            Overlay(ambience, SheenTex, w * 0.2f, h * 0.2f, w * 0.1f, h * 0.6f, new Color(1f, 1f, 1f, 0.05f));
        }

        /// <summary>Unified foil entry for zoom / tear. Prefer this over calling BuildShader/Build directly.</summary>
        public static YgoFoilHost ApplyFoil(Transform card, int rank, float w, float h, bool enableTilt = true, int finishType = 0)
        {
            ClearChild(card, StaticRoot);
            ClearChild(card, DynamicRoot);
            if (card == null) return null;
            // Rank 0 has no foil craft. Tilt still uses the same host transform as higher ranks.
            if (rank < 1) return enableTilt ? AttachTilt(card, w, h) : null;

            if (ActiveFoilBackend == FoilBackend.Off)
            {
                var off = card.gameObject.GetComponent<YgoFoilHost>();
                if (off != null) UnityEngine.Object.Destroy(off);
                return null;
            }

            // Rank map: 0平卡 1银字 2面闪 3金闪 4浮雕(CR=1) 5银碎(HR=2) 6红碎 7金碎(GR=3)
            Debug.Log("[DeepSpaceYGO][FoilDiag] ApplyFoil backend=" + ActiveFoilBackend +
                      " rank=" + rank + " finishType=" + finishType + " tilt=" + enableTilt +
                      " graphic=" + (FindCardGraphic(card) != null));

            bool wantShader = ActiveFoilBackend == FoilBackend.TextureDriven
                              && rank >= 1
                              && TryGetFoilShader(out _, out _)
                              && FindCardGraphic(card) != null;

            if (wantShader)
            {
                var hostGo = card.gameObject.GetComponent<YgoFoilHost>();
                if (hostGo == null) hostGo = card.gameObject.AddComponent<YgoFoilHost>();
                hostGo.BuildShader(rank, w, h, enableTilt, finishType);
                return hostGo;
            }

            // LegacyFallback (or TextureDriven missing bundle / rank 1): CPU overlays.
            var stray = card.gameObject.GetComponent<YgoFoilHost>();
            if (stray != null) UnityEngine.Object.Destroy(stray);

            var root = Node(card, 0, 0, w, h);
            root.name = DynamicRoot;
            root.SetAsLastSibling();
            var host = root.gameObject.AddComponent<YgoFoilHost>();
            host.Build(rank, w, h, enableTilt);
            return host;
        }

        /// <summary>Graphic overload — binds foil on the card that owns this UI graphic.</summary>
        public static YgoFoilHost ApplyFoil(Graphic target, int rank, int finishType, float w, float h, bool enableTilt = true)
        {
            if (target == null) return null;
            return ApplyFoil(target.transform, rank, w, h, enableTilt, finishType);
        }

        /// <summary>Legacy name — routes to ApplyFoil.</summary>
        public static YgoFoilHost AttachDynamic(Transform card, int rank, float w, float h, bool enableTilt, int finishType = 0)
            => ApplyFoil(card, rank, w, h, enableTilt, finishType);

        /// <summary>Mouse tilt only. Does not attach foil materials, overlays, or a RenderTexture.</summary>
        public static YgoFoilHost AttachTilt(Transform card, float w, float h)
        {
            if (card == null) return null;
            var host = card.GetComponent<YgoFoilHost>();
            if (host == null) host = card.gameObject.AddComponent<YgoFoilHost>();
            host.BuildTilt(w, h);
            return host;
        }

        /// <summary>Drop the previous card's foil session before a sleeve is rebound.</summary>
        public static void ReleaseCard(Transform card)
        {
            if (card == null) return;
            var hosts = card.GetComponentsInChildren<YgoFoilHost>(true);
            for (int i = 0; i < hosts.Length; i++)
            {
                if (hosts[i] == null) continue;
                hosts[i].ReleaseNow();
                UnityEngine.Object.DestroyImmediate(hosts[i]);
            }
            DestroyChildNow(card, StaticRoot);
            DestroyChildNow(card, DynamicRoot);
            var graphic = FindCardGraphic(card);
            if (graphic != null) graphic.material = null;
        }

        static void ClearChild(Transform parent, string name)
        {
            if (parent == null) return;
            var old = parent.Find(name);
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
        }

        static void DestroyChildNow(Transform parent, string name)
        {
            if (parent == null) return;
            var old = parent.Find(name);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
        }

        internal static RawImage Overlay(Transform parent, Texture2D tex, float x, float y, float w, float h, Color color)
        {
            var im = Node(parent, x, y, w, h).gameObject.AddComponent<RawImage>();
            im.texture = tex;
            im.color = color;
            im.raycastTarget = false;
            return im;
        }

        static void Frame(Transform parent, float w, float h, Color color, float thick)
        {
            Box(parent, 0, 0, w, thick, color);
            Box(parent, 0, h - thick, w, thick, color);
            Box(parent, 0, 0, thick, h, color);
            Box(parent, w - thick, 0, thick, h, color);
        }

        static Color StaticWash(int rank) => rank switch
        {
            2 => new Color(0.90f, 0.94f, 1f, 0.05f),
            3 => new Color(0.90f, 0.84f, 1f, 0.05f),
            4 => new Color(1f, 0.92f, 0.62f, 0.06f),
            5 => new Color(1f, 0.88f, 0.55f, 0.06f),
            _ => new Color(1f, 0.55f, 0.58f, 0.07f)
        };

        static Color StaticFoil(int rank) =>
            rank == 5 ? new Color(1f, 0.86f, 0.55f, 0.12f) : new Color(1f, 0.55f, 0.6f, 0.14f);

        static Color FrameColors(int rank) => rank == 6 ? RGB(0xB91C1C) : RGB(0xD4AF37);

        static Texture2D Make(string name, Func<int, int, Color> sample, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = wrap,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                px[y * Size + x] = sample(x, y);
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        static float Hash(int x, int y)
        {
            uint n = (uint)(x * 374761393 + y * 668265263);
            n = (n ^ (n >> 13)) * 1274126177u;
            return (n & 0xFFFF) / 65535f;
        }

        static Texture2D BuildRelief() => Make("YgoRelief", (x, y) =>
        {
            float u = x / (float)Size, v = y / (float)Size;
            float diag = Mathf.Abs(((u + v) * 18f) % 1f - 0.5f);
            float cx = u - 0.5f, cy = v - 0.5f;
            float ring = Mathf.Abs(Mathf.Sqrt(cx * cx + cy * cy) * 14f % 1f - 0.5f);
            float n = Hash(x, y) * 0.35f;
            float g = Mathf.Clamp01(0.45f + 0.35f * (1f - diag * 2f) + 0.25f * (1f - ring * 2f) + n * 0.2f);
            return new Color(g, g, g, 1f);
        });

        // High-frequency ±45° secret grain with broken sparkles (SER).
        static Texture2D BuildSecret() => Make("YgoSecret", (x, y) =>
        {
            float a = (x + y) / 2.15f;
            float b = (x - y) / 2.15f;
            float la = 1f - Mathf.Abs((a % 1f) - 0.5f) * 14f;
            float lb = 1f - Mathf.Abs((b % 1f) - 0.5f) * 14f;
            float line = Mathf.Clamp01(Mathf.Max(la, lb));
            // Break continuity for grainy foil feel.
            float breakNoise = Hash(x / 2, y / 2);
            if (breakNoise < 0.22f) line *= 0.15f;
            float spark = Hash(x * 5, y * 9) > 0.988f ? 1f : 0f;
            float g = Mathf.Clamp01(line * 0.55f + spark);
            return new Color(g, g, g, g);
        });

        // Dense 0°+90° cross prismatic grain (PSER / 红碎).
        static Texture2D BuildPrismatic() => Make("YgoPrismatic", (x, y) =>
        {
            float hx = 1f - Mathf.Abs((x / 2.4f % 1f) - 0.5f) * 12f;
            float hy = 1f - Mathf.Abs((y / 2.4f % 1f) - 0.5f) * 12f;
            float cross = Mathf.Clamp01(Mathf.Max(hx, hy));
            float breakNoise = Hash(x / 3, y / 3);
            if (breakNoise < 0.18f) cross *= 0.2f;
            float star = Hash(x + 17, y + 29) > 0.985f ? 1f : 0f;
            float g = Mathf.Clamp01(cross * 0.5f + star);
            // Slight rose bias in RGB so additive-looking overlays read crimson.
            return new Color(g, g * 0.88f, g * 0.90f, g);
        });

        static Texture2D BuildSheen() => Make("YgoSheen", (x, y) =>
        {
            float t = (x + y * 0.28f) / Size;
            float band = Mathf.Exp(-Mathf.Pow((t - 0.5f) * 14f, 2f));
            return new Color(1f, 1f, 1f, Mathf.Clamp01(band * 0.9f));
        });

        // Plus-Lighter stand-in: soft radial white with transparent edges.
        static Texture2D BuildSpotlight() => Make("YgoSpotlight", (x, y) =>
        {
            float u = (x + 0.5f) / Size * 2f - 1f;
            float v = (y + 0.5f) / Size * 2f - 1f;
            float d = Mathf.Sqrt(u * u + v * v);
            float a = Mathf.Clamp01(Mathf.Exp(-d * d * 3.2f) - 0.02f);
            return new Color(1f, 1f, 1f, a);
        }, TextureWrapMode.Clamp);

        // Color-Dodge stand-in: low-sat diagonal rainbow streaks on transparent base.
        static Texture2D BuildRainbow() => Make("YgoRainbow", (x, y) =>
        {
            float t = (x * 1.15f + y * 0.55f) / Size;
            float stripe = Mathf.Abs(((t * 7f) % 1f) - 0.5f);
            float mask = Mathf.Clamp01(1f - stripe * 5.5f);
            if (Hash(x, y) < 0.35f) mask *= 0.25f; // broken foil gaps
            float hue = Mathf.Repeat(t * 1.4f + Hash(x / 8, y / 8) * 0.08f, 1f);
            var c = Color.HSVToRGB(hue, 0.42f, 1f);
            c.a = mask * 0.55f;
            return c;
        });

        static Texture2D BuildDots() => Make("YgoDots", (x, y) =>
        {
            float a = Hash(x, y) > 0.992f ? 1f : 0f;
            return new Color(1f, 1f, 1f, a);
        });
    }

    internal sealed class YgoFoilHost : MonoBehaviour
    {
        static readonly int IdRank = Shader.PropertyToID("_Rank");
        static readonly int IdFinish = Shader.PropertyToID("_FinishType");
        static readonly int IdTilt = Shader.PropertyToID("_Tilt");
        static readonly int IdTime = Shader.PropertyToID("_TimeParam");
        static readonly int IdArt = Shader.PropertyToID("_ArtRect");
        static readonly int IdName = Shader.PropertyToID("_NameRect");
        static readonly int IdStamp = Shader.PropertyToID("_StampTex");
        static readonly int IdStampEnabled = Shader.PropertyToID("_StampEnabled");
        static readonly int IdStampRect = Shader.PropertyToID("_StampRect");
        static readonly int IdFoilCross = Shader.PropertyToID("_FoilCross");
        static readonly int IdFoilDiag = Shader.PropertyToID("_FoilDiag");
        static readonly int IdFoilSparkle = Shader.PropertyToID("_FoilSparkle");
        static readonly int IdFoilGrain = Shader.PropertyToID("_FoilGrain");
        static readonly int IdFoilGold = Shader.PropertyToID("_FoilGold");
        static readonly int IdFoilRainbow = Shader.PropertyToID("_FoilRainbow");
        static readonly int IdFoilV2Diag = Shader.PropertyToID("_FoilV2Diag");
        static readonly int IdFoilV2Ortho = Shader.PropertyToID("_FoilV2Ortho");
        static readonly int IdFoilV3Diag = Shader.PropertyToID("_FoilV3Diag");
        static readonly int IdFoilV3Ortho = Shader.PropertyToID("_FoilV3Ortho");
        static readonly int IdFoilV4Glitter = Shader.PropertyToID("_FoilV4Glitter");
        static readonly int IdFoilMosaic = Shader.PropertyToID("_FoilMosaic");
        static readonly int IdFoilSecret2 = Shader.PropertyToID("_FoilSecret2");
        static readonly int IdFoilGlint = Shader.PropertyToID("_FoilGlint");
        static readonly int IdFoilBurst = Shader.PropertyToID("_FoilBurst");
        static readonly int IdFoilSilverMetal = Shader.PropertyToID("_FoilSilverMetal");
        static readonly int IdSilverTarget = Shader.PropertyToID("_SilverTarget");
        static readonly int IdCardAspect = Shader.PropertyToID("_CardAspect");
        static readonly int IdFoilEnabled = Shader.PropertyToID("_FoilEnabled");
        static readonly int IdTiltSensitivity = Shader.PropertyToID("_TiltSensitivity");
        static readonly int IdFoilStrength = Shader.PropertyToID("_FoilStrength");
        static readonly int IdFoilTiling = Shader.PropertyToID("_FoilTiling");
        static readonly int IdRainbowStrength = Shader.PropertyToID("_RainbowStrength");
        static readonly int IdSparkleStrength = Shader.PropertyToID("_SparkleStrength");
        static readonly int IdBandWidth = Shader.PropertyToID("_BandWidth");
        static readonly int IdTextBoxMask = Shader.PropertyToID("_TextBoxMask");
        static readonly int IdNameTintStrength = Shader.PropertyToID("_NameTintStrength");
        static readonly int IdBorderBoost = Shader.PropertyToID("_BorderBoost");
        static readonly int IdCrBorderBoost = Shader.PropertyToID("_CrBorderBoost");
        static readonly int IdAnisoSharpness = Shader.PropertyToID("_AnisoSharpness");
        static readonly int IdSpecStrength = Shader.PropertyToID("_SpecStrength");
        static readonly int IdV4Saturation = Shader.PropertyToID("_V4Saturation");
        static readonly int IdV4Direction = Shader.PropertyToID("_V4Direction");
        static readonly int IdV4Coupling = Shader.PropertyToID("_V4Coupling");
        static readonly int IdRestMix = Shader.PropertyToID("_RestMix");
        static readonly int IdDebugView = Shader.PropertyToID("_DebugView");
        static readonly int IdEnhEnabled = Shader.PropertyToID("_EnhEnabled");
        static readonly int IdEnhSparkleStrength = Shader.PropertyToID("_EnhSparkleStrength");
        static readonly int IdEnhSparkleDensity = Shader.PropertyToID("_EnhSparkleDensity");
        static readonly int IdEnhFleckStrength = Shader.PropertyToID("_EnhFleckStrength");
        static readonly int IdEnhPearlStrength = Shader.PropertyToID("_EnhPearlStrength");
        static readonly int IdEnhEdgeStrength = Shader.PropertyToID("_EnhEdgeStrength");

        int rank;
        int finishType;
        float width, height;
        bool tiltEnabled;
        float age, hover, tiltX, tiltY;
        RectTransform root;
        Rect artRect, nameRect;
        RawImage grain, rainbow, spot, titleSheen, ambience, artSheen, foil, vignette;
        Image[] frame;
        bool secretLayout;
        bool shaderMode;
        bool tiltOnly;
        Graphic targetGraphic;
        Material foilMat;
        RawImage upstreamFace;
        Texture upstreamSource;
        UpstreamSerFx.Session upstream;

        public void BuildTilt(float w, float h)
        {
            if (upstream != null || foilMat != null) RestoreGraphicMaterial();
            ClearCpuLayers();
            rank = 0;
            finishType = 0;
            width = w;
            height = h;
            tiltEnabled = true;
            tiltOnly = true;
            shaderMode = false;
            root = transform as RectTransform;
            targetGraphic = YgoFoilFx.FindCardGraphic(transform);
            tiltX = tiltY = hover = 0f;
            enabled = true;
            if (root != null) root.localEulerAngles = Vector3.zero;
        }

        public void ReleaseNow()
        {
            ResetTiltPose();
            RestoreGraphicMaterial();
            tiltOnly = false;
            tiltEnabled = false;
        }

        internal bool OwnsSource(Texture picture) =>
            picture != null && upstream != null && upstreamSource == picture;

        public void BuildShader(int cardRank, float w, float h, bool enableTilt, int finish = 0)
        {
            if (upstream != null) RestoreGraphicMaterial();
            ClearCpuLayers();
            tiltOnly = false;
            rank = cardRank;
            finishType = finish;
            width = w;
            height = h;
            tiltEnabled = enableTilt;
            root = transform as RectTransform;
            artRect = YgoFoilFx.Region(w, h, YgoFoilFx.ArtUv);
            nameRect = YgoFoilFx.Region(w, h, YgoFoilFx.NameUv);
            secretLayout = rank == 6 || rank == 7;
            shaderMode = false;

            if (!YgoFoilFx.TryGetFoilShader(out var shader, out var template))
            {
                Build(cardRank, w, h, enableTilt);
                return;
            }

            targetGraphic = YgoFoilFx.FindCardGraphic(transform);
            if (targetGraphic == null)
            {
                Build(cardRank, w, h, enableTilt);
                return;
            }

            if (UpstreamFoilRecipe.UsesUpstream(cardRank) && TryBuildUpstream())
                return;

            try
            {
                // Build from the loaded shader (not only the AB material) so props stick on UI.
                foilMat = new Material(shader != null ? shader : template.shader)
                {
                    name = "YgoFoilUI#" + cardRank + "f" + finish
                };
                if (template != null && foilMat.shader == template.shader)
                    foilMat.CopyPropertiesFromMaterial(template);

                PushFoilProps(foilMat, cardRank, finish, 0f, 0f, 0f);
                targetGraphic.material = foilMat;

                var canvas = targetGraphic.canvas;
                if (canvas != null)
                {
                    // worldPosition uses TEXCOORD1 in YgoFoilUI — required for UI clip + custom data.
                    canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
                }

                targetGraphic.SetMaterialDirty();
                targetGraphic.SetVerticesDirty();
                // Unity UI often renders a stencil copy; write props to that instance too.
                var drawMat = targetGraphic.materialForRendering;
                PushFoilProps(drawMat, cardRank, finish, 0f, 0f, 0f);

                float pushedRank = foilMat.GetFloat(IdRank);
                float pushedFinish = foilMat.GetFloat(IdFinish);
                float drawRank = drawMat != null ? drawMat.GetFloat(IdRank) : -1f;
                float drawFinish = drawMat != null ? drawMat.GetFloat(IdFinish) : -1f;
                var tCross = foilMat.GetTexture(IdFoilCross) as Texture2D;
                var tDiag = foilMat.GetTexture(IdFoilDiag) as Texture2D;
                var tSpark = foilMat.GetTexture(IdFoilSparkle) as Texture2D;
                var tGrain = foilMat.GetTexture(IdFoilGrain) as Texture2D;
                var tGold = foilMat.GetTexture(IdFoilGold) as Texture2D;
                var tLut = foilMat.GetTexture(IdFoilRainbow) as Texture2D;
                float pushedStr = foilMat.GetFloat(IdFoilStrength);
                float pushedEn = foilMat.GetFloat(IdFoilEnabled);
                Debug.Log("[DeepSpaceYGO][FoilDiag] BuildShader preview rank=" + cardRank +
                          " finishType=" + finish +
                          " shader.name=" + (foilMat.shader != null ? foilMat.shader.name : "NULL") +
                          " matNull=" + (foilMat == null) +
                          " foilMat._Rank=" + pushedRank + " foilMat._FinishType=" + pushedFinish +
                          " _FoilEnabled=" + pushedEn + " _FoilStrength=" + pushedStr +
                          " drawMatNull=" + (drawMat == null) +
                          " draw._Rank=" + drawRank + " draw._FinishType=" + drawFinish +
                          " _FoilCross=" + YgoFoilFx.TexInfo(tCross) +
                          " _FoilDiag=" + YgoFoilFx.TexInfo(tDiag) +
                          " _FoilSparkle=" + YgoFoilFx.TexInfo(tSpark) +
                          " _FoilGrain=" + YgoFoilFx.TexInfo(tGrain) +
                          " _FoilGold=" + YgoFoilFx.TexInfo(tGold) +
                          " _FoilRainbow=" + YgoFoilFx.TexInfo(tLut));
                if (cardRank >= 5 && (pushedStr < 1e-4f || pushedEn < 0.5f))
                    Debug.LogError("[DeepSpaceYGO][FoilTuning] ERROR: Rank" + cardRank +
                                   " foil uniforms near-zero at BuildShader" +
                                   " _FoilEnabled=" + pushedEn + " _FoilStrength=" + pushedStr);

                if (foilMat.shader == null || !foilMat.shader.isSupported)
                {
                    Debug.LogWarning("[DeepSpaceYGO] YgoFoilUI shader unsupported; CPU fallback. rank=" + cardRank);
                    RestoreGraphicMaterial();
                    Build(cardRank, w, h, enableTilt);
                    return;
                }

                shaderMode = true;
                YgoFoilFx.RegisterHost(this);
                // TextureDriven: shader only — no CPU overlay patches on top.
                Debug.Log("[DeepSpaceYGO] Foil shader on graphic rank=" + cardRank +
                          " finish=" + finish + " shader=" + foilMat.shader.name +
                          " backend=" + YgoFoilFx.ActiveFoilBackend);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DeepSpaceYGO] Foil material apply failed (" + ex.Message + "); CPU fallback.");
                RestoreGraphicMaterial();
                Build(cardRank, w, h, enableTilt);
            }
        }

        /// <summary>Called after foil_tuning.json hot-reload — push to material + materialForRendering.</summary>
        internal void ApplyTuningHotReload()
        {
            if (!shaderMode || foilMat == null || targetGraphic == null) return;
            float foilTime = rank >= 3 ? Time.unscaledTime : 0f;
            PushFoilProps(foilMat, rank, finishType, foilTime, tiltX, tiltY);
            var draw = targetGraphic.materialForRendering;
            if (draw != null && draw != foilMat)
                PushFoilProps(draw, rank, finishType, foilTime, tiltX, tiltY);
            targetGraphic.SetMaterialDirty();
            PushToCanvasRendererCopies();
        }

        void PushToCanvasRendererCopies()
        {
            if (targetGraphic == null || foilMat == null) return;
            var renderer = targetGraphic.canvasRenderer;
            if (renderer == null) return;
            int n = renderer.materialCount;
            for (int i = 0; i < n; i++)
            {
                var active = renderer.GetMaterial(i);
                if (active == null || active == foilMat) continue;
                if (active.shader != foilMat.shader) continue;
                float foilTime = rank >= 3 ? Time.unscaledTime : 0f;
                PushFoilProps(active, rank, finishType, foilTime, tiltX, tiltY);
            }
        }

        void PushFoilProps(Material mat, int cardRank, int finish, float time, float tx, float ty)
        {
            if (mat == null) return;
            mat.SetFloat(IdRank, cardRank);
            mat.SetFloat(IdFinish, finish);
            mat.SetVector(IdTilt, new Vector4(tx, ty, 0f, 0f));
            mat.SetFloat(IdTime, time);
            mat.SetFloat("_CrystalMode", 0f);
            mat.SetFloat("_CrystalStrength", 1f);
            mat.SetFloat("_CrystalDensity", 1f);
            mat.SetFloat("_CrystalSpectrum", 1f);
            mat.SetFloat("_CrystalMetal", 1f);
            mat.SetFloat("_CrystalParticle", 1f);
            mat.SetFloat("_FoilCandidate", cardRank >= 3 ? 1f : 0f);
            mat.SetFloat(IdSilverTarget, cardRank == 5 ? 1f : 0f);
            mat.SetVector(IdArt, YgoFoilFx.ArtRectBl);
            mat.SetVector(IdName, YgoFoilFx.NameRectBl);
            mat.SetVector(IdStampRect, YgoFoilFx.StampRectBl);

            // Force-bind textures every frame (UI material copies can drop them).
            if (YgoFoilFx.FoilCrossTex != null) mat.SetTexture(IdFoilCross, YgoFoilFx.FoilCrossTex);
            if (YgoFoilFx.FoilDiagTex != null) mat.SetTexture(IdFoilDiag, YgoFoilFx.FoilDiagTex);
            if (YgoFoilFx.FoilSparkleTex != null) mat.SetTexture(IdFoilSparkle, YgoFoilFx.FoilSparkleTex);
            if (YgoFoilFx.FoilGrainTex != null) mat.SetTexture(IdFoilGrain, YgoFoilFx.FoilGrainTex);
            if (YgoFoilFx.FoilGoldTex != null) mat.SetTexture(IdFoilGold, YgoFoilFx.FoilGoldTex);
            if (YgoFoilFx.FoilRainbowTex != null) mat.SetTexture(IdFoilRainbow, YgoFoilFx.FoilRainbowTex);
            if (YgoFoilFx.FoilV2DiagTex != null) mat.SetTexture(IdFoilV2Diag, YgoFoilFx.FoilV2DiagTex);
            if (YgoFoilFx.FoilV2OrthoTex != null) mat.SetTexture(IdFoilV2Ortho, YgoFoilFx.FoilV2OrthoTex);
            if (YgoFoilFx.FoilV3DiagTex != null) mat.SetTexture(IdFoilV3Diag, YgoFoilFx.FoilV3DiagTex);
            if (YgoFoilFx.FoilV3OrthoTex != null) mat.SetTexture(IdFoilV3Ortho, YgoFoilFx.FoilV3OrthoTex);
            if (cardRank >= 5 && YgoFoilFx.FoilV4GlitterTex != null) mat.SetTexture(IdFoilV4Glitter, YgoFoilFx.FoilV4GlitterTex);
            if (cardRank == 5)
            {
                if (YgoFoilFx.FoilMosaicTex != null) mat.SetTexture(IdFoilMosaic, YgoFoilFx.FoilMosaicTex);
                if (YgoFoilFx.FoilSecret2Tex != null) mat.SetTexture(IdFoilSecret2, YgoFoilFx.FoilSecret2Tex);
                if (YgoFoilFx.FoilGlintTex != null) mat.SetTexture(IdFoilGlint, YgoFoilFx.FoilGlintTex);
                if (YgoFoilFx.FoilBurstTex != null) mat.SetTexture(IdFoilBurst, YgoFoilFx.FoilBurstTex);
                if (YgoFoilFx.FoilSilverMetalTex != null) mat.SetTexture(IdFoilSilverMetal, YgoFoilFx.FoilSilverMetalTex);
            }
            mat.SetFloat(IdCardAspect, 140f / 202f);

            PushTuningUniforms(mat, cardRank);

            // Stamp ONLY when a real transparent PNG was packed into the bundle. Never SDF-fake.
            Texture2D stamp = null;
            if (cardRank == 6) stamp = YgoFoilFx.Stamp20Tex;
            else if (cardRank >= 7) stamp = YgoFoilFx.Stamp25Tex;
            if (stamp != null)
            {
                mat.SetTexture(IdStamp, stamp);
                mat.SetFloat(IdStampEnabled, 1f);
            }
            else
            {
                mat.SetFloat(IdStampEnabled, 0f);
            }
        }

        void PushTuningUniforms(Material mat, int cardRank)
        {
            var t = YgoFoilFx.ActiveTuning;
            mat.SetFloat(IdFoilEnabled, t.Enabled ? 1f : 0f);
            mat.SetFloat(IdTiltSensitivity, t.TiltSensitivity);
            mat.SetFloat(IdCrBorderBoost, t.Rank4CrBorder);
            mat.SetFloat(IdDebugView, t.DebugView);

            if (cardRank >= 3)
            {
                var enh = t.EnhanceForRank(cardRank);
                mat.SetFloat(IdEnhEnabled, t.EnhancementEnabled ? 1f : 0f);
                mat.SetFloat(IdEnhSparkleStrength, enh.MicroSparkleStrength);
                mat.SetFloat(IdEnhSparkleDensity, enh.MicroSparkleDensity);
                mat.SetFloat(IdEnhFleckStrength, enh.MetallicFlecksStrength);
                mat.SetFloat(IdEnhPearlStrength, enh.PearlescentStrength);
                mat.SetFloat(IdEnhEdgeStrength, enh.EdgeSpecularStrength);
            }
            else
            {
                mat.SetFloat(IdEnhEnabled, 0f);
                mat.SetFloat(IdEnhSparkleStrength, 0f);
                mat.SetFloat(IdEnhSparkleDensity, 1f);
                mat.SetFloat(IdEnhFleckStrength, 0f);
                mat.SetFloat(IdEnhPearlStrength, 0f);
                mat.SetFloat(IdEnhEdgeStrength, 0f);
            }

            var rt = t.ForRank(cardRank);
            // Ranks below 5 still get sensible defaults so uniforms exist; Rank 4 UTR ignores foil strength.
            if (cardRank < 5 && cardRank != 4)
            {
                // keep CR border only; zero high-rank foil knobs
                mat.SetFloat(IdFoilStrength, 0f);
                mat.SetFloat(IdFoilTiling, 1f);
                mat.SetFloat(IdRainbowStrength, 0f);
                mat.SetFloat(IdSparkleStrength, 0f);
                mat.SetFloat(IdBandWidth, 0.07f);
                mat.SetFloat(IdTextBoxMask, 0f);
                mat.SetFloat(IdNameTintStrength, cardRank == 1 ? t.Rank1NameStrength : 1f);
                mat.SetFloat(IdBorderBoost, 0f);
                return;
            }
            if (cardRank == 4)
            {
                mat.SetFloat(IdFoilStrength, 0f);
                mat.SetFloat(IdFoilTiling, 1f);
                mat.SetFloat(IdRainbowStrength, 0f);
                mat.SetFloat(IdSparkleStrength, 0f);
                mat.SetFloat(IdBandWidth, 0.07f);
                mat.SetFloat(IdTextBoxMask, 0f);
                mat.SetFloat(IdNameTintStrength, 1f);
                mat.SetFloat(IdBorderBoost, 0f);
                return;
            }

            mat.SetFloat(IdFoilStrength, rt.FoilStrength);
            mat.SetFloat(IdFoilTiling, rt.FoilTiling);
            mat.SetFloat(IdRainbowStrength, rt.RainbowStrength);
            mat.SetFloat(IdSparkleStrength, rt.SparkleStrength);
            mat.SetFloat(IdBandWidth, rt.BandWidth);
            mat.SetFloat(IdTextBoxMask, rt.TextBoxMask);
            mat.SetFloat(IdNameTintStrength, rt.NameTintStrength);
            mat.SetFloat(IdBorderBoost, rt.BorderBoost);
            mat.SetFloat(IdSpecStrength, rt.SpecStrength);
            mat.SetFloat(IdAnisoSharpness, rt.AnisoSharpness);
            mat.SetFloat(IdV4Saturation, rt.V4Saturation);
            mat.SetFloat(IdV4Direction, rt.V4Direction);
            mat.SetFloat(IdV4Coupling, rt.V4Coupling);
            mat.SetFloat(IdRestMix, rt.RestMix);
        }

        void ClearCpuLayers()
        {
            var dyn = transform.Find(YgoFoilFx.DynamicRoot);
            if (dyn != null) Destroy(dyn.gameObject);
        }

        public void Build(int cardRank, float w, float h, bool enableTilt)
        {
            shaderMode = false;
            tiltOnly = false;
            rank = cardRank;
            width = w;
            height = h;
            tiltEnabled = enableTilt;
            root = transform as RectTransform;
            artRect = YgoFoilFx.Region(w, h, YgoFoilFx.ArtUv);
            nameRect = YgoFoilFx.Region(w, h, YgoFoilFx.NameUv);

            if (rank >= 4) BuildFrame(transform, rank == 6);

            if (rank == 6 || rank == 7)
            {
                secretLayout = true;
                BuildSecretRare(w, h);
                return;
            }

            var clip = Node(transform, 0, 0, w, h);
            clip.name = "FoilClip";
            clip.gameObject.AddComponent<RectMask2D>();

            if (rank == 1)
            {
                foil = YgoFoilFx.Overlay(clip, YgoFoilFx.DotsTex, 0, 0, w, h, new Color(1, 1, 1, 0.08f));
                return;
            }
            if (rank == 2)
            {
                titleSheen = YgoFoilFx.Overlay(clip, YgoFoilFx.SheenTex, nameRect.x, nameRect.y,
                    nameRect.width, nameRect.height, new Color(0.92f, 0.96f, 1f, 0.16f));
                titleSheen.rectTransform.localEulerAngles = new Vector3(0, 0, -12);
                return;
            }
            if (rank >= 5)
                foil = YgoFoilFx.Overlay(clip, YgoFoilFx.ReliefTex, 2, 2, w - 4, h - 4, new Color(1f, 0.84f, 0.48f, 0.12f));
            if (rank >= 3)
            {
                float bandW = w * 0.11f;
                artSheen = YgoFoilFx.Overlay(clip, YgoFoilFx.SheenTex, -bandW, h * 0.12f, bandW, h * 1.05f,
                    new Color(0.92f, 0.88f, 1f, 0.08f));
                artSheen.rectTransform.localEulerAngles = new Vector3(0, 0, -30);
            }
            if (rank == 5)
                vignette = YgoFoilFx.Overlay(clip, YgoFoilFx.ReliefTex, 0, 0, w, h, new Color(0.15f, 0.08f, 0.02f, 0.10f));
        }

        void BuildSecretRare(float w, float h)
        {
            bool red = rank == 6; // 20th 红碎; Rank 7 金碎 uses gold path below

            // --- Art window (core craft) ---
            var artMask = YgoFoilFx.MaskedRegion(transform, w, h, YgoFoilFx.ArtUv, "ArtMask");
            var grainTex = red ? YgoFoilFx.PrismaticTex : YgoFoilFx.SecretTex;
            grain = YgoFoilFx.Overlay(artMask, grainTex, 0, 0, artRect.width, artRect.height,
                red ? new Color(1f, 0.70f, 0.76f, 0.13f) : new Color(1f, 0.92f, 0.55f, 0.13f));
            // Color-Dodge simulation: pastel rainbow only where grain is bright.
            rainbow = YgoFoilFx.Overlay(artMask, YgoFoilFx.RainbowTex, -artRect.width * 0.15f, -artRect.height * 0.1f,
                artRect.width * 1.3f, artRect.height * 1.2f,
                red ? new Color(1f, 0.55f, 0.62f, 0.07f) : new Color(1f, 0.88f, 0.45f, 0.07f));
            // Plus-Lighter simulation: soft spotlight following tilt.
            float spotSize = Mathf.Min(artRect.width, artRect.height) * 0.85f;
            spot = YgoFoilFx.Overlay(artMask, YgoFoilFx.SpotlightTex,
                artRect.width * 0.5f - spotSize * 0.5f, artRect.height * 0.5f - spotSize * 0.5f,
                spotSize, spotSize, new Color(1f, 1f, 1f, 0.0f));

            // --- Name bar ---
            var nameMask = YgoFoilFx.MaskedRegion(transform, w, h, YgoFoilFx.NameUv, "NameMask");
            titleSheen = YgoFoilFx.Overlay(nameMask, YgoFoilFx.SheenTex,
                -nameRect.width * 0.15f, nameRect.height * 0.1f, nameRect.width * 0.28f, nameRect.height * 0.85f,
                red ? new Color(1f, 0.88f, 0.72f, 0.18f) : new Color(1f, 0.95f, 0.70f, 0.20f));
            titleSheen.rectTransform.localEulerAngles = new Vector3(0, 0, -16);

            // --- Whole-card ambience (α ≤ 0.12) ---
            var amb = Node(transform, 0, 0, w, h);
            amb.name = "AmbienceClip";
            amb.gameObject.AddComponent<RectMask2D>();
            ambience = YgoFoilFx.Overlay(amb, YgoFoilFx.SheenTex, w * 0.15f, h * 0.15f, w * 0.12f, h * 0.7f,
                new Color(1f, 1f, 1f, 0.05f));
            ambience.rectTransform.localEulerAngles = new Vector3(0, 0, -26);
        }

        void BuildFrame(Transform parent, bool crimson)
        {
            Color baseCol = crimson ? RGB(0xB91C1C) : RGB(0xD4AF37);
            const float t = 2.6f;
            frame = new[]
            {
                Box(parent, 0, 0, width, t, baseCol),
                Box(parent, 0, height - t, width, t, baseCol),
                Box(parent, 0, 0, t, height, baseCol),
                Box(parent, width - t, 0, t, height, baseCol)
            };
            foreach (var edge in frame) edge.raycastTarget = false;
        }

        RectTransform TiltRoot()
        {
            // Tilt-only and shader hosts sit on the card rect. CPU foil hosts sit on a child and rotate the card.
            if (tiltOnly || shaderMode) return root;
            return root != null ? root.parent as RectTransform : null;
        }

        void ResetTiltPose()
        {
            tiltX = tiltY = hover = 0f;
            var tiltRoot = TiltRoot();
            if (tiltRoot != null) tiltRoot.localEulerAngles = Vector3.zero;
        }

        static Camera TiltCamera(RectTransform tiltRoot)
        {
            var canvas = tiltRoot != null ? tiltRoot.GetComponentInParent<Canvas>() : null;
            if (canvas != null) canvas = canvas.rootCanvas;
            if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay) return null;
            return canvas.worldCamera;
        }

        bool PointerOverCard()
        {
            var tiltRoot = TiltRoot();
            if (tiltRoot == null) return false;
            var cam = TiltCamera(tiltRoot);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(tiltRoot, Input.mousePosition, cam, out var local))
                return false;
            return tiltRoot.rect.Contains(local);
        }

        bool StepTilt(float dt)
        {
            bool over = false;
            var tiltRoot = TiltRoot();
            // Album and zoom sit on the game's camera canvas. A null camera only matches overlay space,
            // so hover tilt would fire on one corner of the card and miss the rest.
            var cam = TiltCamera(tiltRoot);
            if (tiltRoot != null &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(tiltRoot, Input.mousePosition, cam, out var local))
            {
                var rect = tiltRoot.rect;
                over = rect.Contains(local);
                if (over)
                {
                    float nx = Mathf.Clamp((local.x - rect.center.x) / Mathf.Max(1f, rect.width), -0.5f, 0.5f);
                    float ny = Mathf.Clamp((local.y - rect.center.y) / Mathf.Max(1f, rect.height), -0.5f, 0.5f);
                    tiltX = Mathf.Lerp(tiltX, nx * 2f, 1f - Mathf.Exp(-10f * dt));
                    tiltY = Mathf.Lerp(tiltY, ny * 2f, 1f - Mathf.Exp(-10f * dt));
                }
            }
            hover = Mathf.MoveTowards(hover, over ? 1f : 0f, dt * 5.5f);
            if (!over)
            {
                tiltX = Mathf.Lerp(tiltX, 0f, 1f - Mathf.Exp(-8f * dt));
                tiltY = Mathf.Lerp(tiltY, 0f, 1f - Mathf.Exp(-8f * dt));
            }
            tiltX = Mathf.Clamp(tiltX, -1f, 1f);
            tiltY = Mathf.Clamp(tiltY, -1f, 1f);

            if (tiltEnabled && tiltRoot != null)
            {
                float tip = 7f * hover;
                tiltRoot.localEulerAngles = new Vector3(-tiltY * tip, tiltX * tip, -tiltX * tip * 0.35f);
                var pose = tiltRoot.localPosition;
                if (pose.z != 0f) tiltRoot.localPosition = new Vector3(pose.x, pose.y, 0f);
            }
            return over;
        }

        void Update()
        {
            if (tiltOnly)
            {
                if (root == null) return;
                if (!tiltEnabled) return;
                bool settled = hover <= 0.001f && Mathf.Abs(tiltX) < 0.001f && Mathf.Abs(tiltY) < 0.001f;
                // Resting plain and silver cards do not keep writing pose. A cheap hit test wakes the shared tilt.
                if (settled && !PointerOverCard())
                {
                    if (root.localEulerAngles != Vector3.zero) ResetTiltPose();
                    return;
                }
                bool over = StepTilt(Time.unscaledDeltaTime);
                if (!over && settled && hover <= 0.001f && Mathf.Abs(tiltX) < 0.001f && Mathf.Abs(tiltY) < 0.001f)
                    ResetTiltPose();
                return;
            }

            YgoFoilFx.PollFoilTuning();
            if (rank < 1 || root == null) return;
            float dt = Time.unscaledDeltaTime;
            age += dt;
            StepTilt(dt);

            if (shaderMode)
            {
                UpdateShaderUniforms();
                return;
            }

            // Legacy CPU path: tilt/hover only — no time-driven left→right auto sweep.
            float breath = 0.55f + 0.25f * hover;
            Vector2 shift = new Vector2(-tiltX, -tiltY) * (10f + 8f * hover);

            if (secretLayout)
            {
                UpdateSecretRare(breath, shift);
                UpdateFrame(breath);
                return;
            }

            // Legacy ranks 1–5
            if (foil != null)
            {
                var c = foil.color;
                c.a = 0.10f + 0.04f * breath;
                foil.color = c;
                foil.rectTransform.anchoredPosition = new Vector2(2, 2) + shift * 0.35f;
            }
            float sweep = 0.35f + 0.3f * tiltX; // pointer angle only
            if (artSheen != null)
            {
                float bandW = width * 0.11f;
                artSheen.rectTransform.anchoredPosition =
                    new Vector2(-bandW + (width + bandW * 2f) * sweep + shift.x, height * 0.08f + shift.y);
                var c = artSheen.color;
                c.a = 0.06f + 0.04f * breath;
                artSheen.color = c;
            }
            if (titleSheen != null)
            {
                titleSheen.rectTransform.anchoredPosition =
                    new Vector2(nameRect.x + nameRect.width * (0.35f + 0.15f * tiltX) * 0.2f, nameRect.y) + shift * 0.15f;
            }
            if (vignette != null)
            {
                var v = vignette.color;
                v.a = 0.08f + 0.03f * breath;
                vignette.color = v;
            }
            UpdateFrame(breath);
        }

        void UpdateSecretRare(float breath, Vector2 shift)
        {
            bool red = rank == 6;
            if (grain != null)
            {
                grain.color = red
                    ? new Color(1f, 0.68f + 0.08f * breath, 0.74f, 0.10f + 0.05f * breath)
                    : new Color(1f, 0.90f + 0.05f * breath, 0.50f, 0.10f + 0.05f * breath);
                grain.rectTransform.anchoredPosition = shift * 0.55f;
                // Tilt parallax only — no age UV crawl (was auto-scrolling foil).
                grain.uvRect = new Rect(tiltX * 0.05f, -tiltY * 0.05f, 1.35f, 1.35f);
            }
            if (rainbow != null)
            {
                rainbow.color = red
                    ? new Color(1f, 0.5f, 0.58f, 0.045f + 0.03f * hover)
                    : new Color(1f, 0.85f, 0.40f, 0.045f + 0.03f * hover);
                rainbow.rectTransform.anchoredPosition = -shift * 0.85f;
                rainbow.uvRect = new Rect(-tiltX * 0.08f, tiltY * 0.08f, 1.2f, 1.2f);
            }
            if (spot != null)
            {
                float spotSize = Mathf.Min(artRect.width, artRect.height) * 0.85f;
                float cx = artRect.width * (0.5f + tiltX * 0.35f) - spotSize * 0.5f;
                float cy = artRect.height * (0.5f + tiltY * 0.35f) - spotSize * 0.5f;
                spot.rectTransform.anchoredPosition = new Vector2(cx, cy);
                var sc = spot.color;
                sc.a = (0.10f + 0.16f * hover) * (0.7f + 0.3f * breath);
                if (red) sc = new Color(1f, 0.85f, 0.88f, sc.a);
                spot.color = sc;
            }
            if (titleSheen != null)
            {
                float phase = 0.4f + tiltX * 0.25f;
                float bandW = nameRect.width * 0.28f;
                titleSheen.rectTransform.anchoredPosition =
                    new Vector2(-bandW * 0.2f + (nameRect.width + bandW) * phase, nameRect.height * 0.1f);
                var tc = titleSheen.color;
                tc.a = 0.12f + 0.08f * hover;
                titleSheen.color = tc;
            }
            if (ambience != null)
            {
                // Was autoSweep sheenClock L→R; now tilt-only band position.
                float sweep = 0.4f + tiltX * 0.25f;
                float bandW = width * 0.12f;
                ambience.rectTransform.anchoredPosition =
                    new Vector2(-bandW + (width + bandW * 2f) * sweep + shift.x * 0.2f, height * 0.18f);
                var ac = ambience.color;
                ac.a = Mathf.Min(0.12f, 0.04f + 0.04f * breath + 0.03f * hover);
                ambience.color = ac;
            }
        }

        void UpdateFrame(float breath)
        {
            if (frame == null) return;
            Color hi = rank == 6
                ? Color.Lerp(RGB(0xB91C1C), RGB(0xFCA5A5), 0.35f + 0.35f * breath)
                : Color.Lerp(RGB(0xD4AF37), RGB(0xFFF3C4), 0.35f + 0.35f * breath);
            hi.a = 0.85f;
            foreach (var edge in frame) edge.color = hi;
        }

        RawImage EnsureUpstreamFace()
        {
            var face = targetGraphic as RawImage;
            if (face != null && face.texture != null) return face;
            var img = targetGraphic as Image;
            if (img == null || img.sprite == null || img.sprite.texture == null) return null;
            var go = img.gameObject;
            var tex = img.sprite.texture;
            var color = img.color;
            bool raycast = img.raycastTarget;
            UnityEngine.Object.DestroyImmediate(img);
            face = go.AddComponent<RawImage>();
            face.texture = tex;
            face.color = color;
            face.raycastTarget = raycast;
            targetGraphic = face;
            return face;
        }

        bool TryBuildUpstream()
        {
            var face = EnsureUpstreamFace();
            if (face == null || face.texture == null || YgoFoilFx.upstreamShader == null) return false;
            if (!UpstreamSerFx.TryCreate(YgoFoilFx.upstreamShader, face.texture, YgoFoilFx.UpstreamStampTex, rank, finishType, out upstream)) return false;
            upstreamFace = face;
            upstreamSource = face.texture;
            UpstreamSerFx.Draw(upstream, 0f, 0f, 0f);
            face.texture = upstream.Rt;
            face.material = null;
            face.SetMaterialDirty();
            shaderMode = true;
            YgoFoilFx.RegisterHost(this);
            Debug.Log("[DeepSpaceYGO] Rank " + rank + " upstream foil candidate on " + upstreamSource.name);
            return true;
        }

        void UpdateShaderUniforms()
        {
            if (upstream != null && upstreamFace != null)
            {
                UpstreamSerFx.Draw(upstream, tiltX, tiltY, Time.unscaledTime);
                if (upstreamFace.texture != upstream.Rt) upstreamFace.texture = upstream.Rt;
                return;
            }
            if (foilMat == null || targetGraphic == null) return;

            // Re-bind if UI stripped our custom material back to UI/Default.
            var bound = targetGraphic.material;
            if (bound == null || bound.shader == null ||
                bound.shader.name.IndexOf("YgoFoil", StringComparison.OrdinalIgnoreCase) < 0)
            {
                targetGraphic.material = foilMat;
                targetGraphic.SetMaterialDirty();
            }

            float foilTime = rank >= 3 ? Time.unscaledTime : 0f;
            PushFoilProps(foilMat, rank, finishType, foilTime, tiltX, tiltY);
            var draw = targetGraphic.materialForRendering;
            if (draw != null && draw != foilMat)
                PushFoilProps(draw, rank, finishType, foilTime, tiltX, tiltY);
            PushToCanvasRendererCopies();
        }

        void RestoreGraphicMaterial()
        {
            YgoFoilFx.UnregisterHost(this);
            // A rebound sleeve may already show the next card. Only put the old source back
            // while this session still owns the graphic.
            bool ownsFace = upstreamFace != null && upstream != null && upstream.Rt != null &&
                            upstreamFace.texture == upstream.Rt;
            if (ownsFace && upstreamSource != null)
                upstreamFace.texture = upstreamSource;
            UpstreamSerFx.Release(upstream);
            upstream = null;
            upstreamFace = null;
            upstreamSource = null;
            if (targetGraphic != null && foilMat != null && targetGraphic.material == foilMat)
                targetGraphic.material = null;
            if (foilMat != null)
            {
                Destroy(foilMat);
                foilMat = null;
            }
            shaderMode = false;
        }

        void OnDisable()
        {
            if (tiltEnabled && root != null)
                ResetTiltPose();
        }

        void OnDestroy()
        {
            RestoreGraphicMaterial();
        }
    }
}
