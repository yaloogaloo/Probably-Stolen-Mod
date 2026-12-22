using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTCG
{
    // Replaces the old timed Glint overlays. Keep one material per visible face:
    // pooled cards and their stencil material variants must never share a tilt.
    internal sealed class PtcgFoil : MonoBehaviour
    {
        const string Path = "Bundles/ptcg_foil.bundle";
        const string TuningFile = "foil_tuning.json";
        const string EvoIconsFile = "Data/r_evo_icons.json";
        const string MaskFolder = "Data/FoilMasks/";
        const string Prefix = "[DeepSpaceTCG/Foil] ";
        static AssetBundle bundle;
        static Material template;
        static bool attempted;
        static readonly HashSet<PtcgFoil> bound = new HashSet<PtcgFoil>();
        static readonly Dictionary<string, Texture2D> maskCache = new Dictionary<string, Texture2D>();
        static readonly HashSet<string> missingMasks = new HashSet<string>();
        static readonly Dictionary<string, Func<string, byte[]>> expansionMaskReaders =
            new Dictionary<string, Func<string, byte[]>>(StringComparer.OrdinalIgnoreCase);

        internal static void RegisterMaskReader(string expansionId, Func<string, byte[]> reader)
        {
            if (!string.IsNullOrEmpty(expansionId) && reader != null)
                expansionMaskReaders[expansionId] = reader;
        }
        Graphic face;
        Material instance, original;
        Vector2 tilt;
        int rank = -1;
        string cardId;
        bool preview, loggedOffset, loggedRotation;
        float hover;
        static string owner;
        static bool tuningLoaded;
        static FoilTuning tuning = new FoilTuning(null);
        static bool evoIconsLoaded;
        static HashSet<string> evoIconIds;

        static void LoadEvoIconsOnce()
        {
            if (evoIconsLoaded || owner == null) return;
            evoIconsLoaded = true;
            try
            {
                var json = ModHelper.ReadModFileText(owner, EvoIconsFile);
                if (string.IsNullOrWhiteSpace(json)) return;
                var obj = JObject.Parse(json);
                if (obj["ids"] is JArray arr)
                {
                    var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var tok in arr)
                    {
                        var id = tok?.ToString();
                        if (!string.IsNullOrWhiteSpace(id)) set.Add(id);
                    }
                    evoIconIds = set;
                    Debug.Log($"{Prefix}r_evo_icons loaded once from {EvoIconsFile} count={evoIconIds.Count}");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{Prefix}r_evo_icons failed to load {EvoIconsFile} ({e.Message}); evo cutout disabled");
            }
        }

        float HasEvoIcon() =>
            rank == 2 && !string.IsNullOrEmpty(cardId) && evoIconIds != null && evoIconIds.Contains(cardId) ? 1f : 0f;

        static void LoadTuningOnce()
        {
            if (tuningLoaded || owner == null) return;
            tuningLoaded = true;
            try
            {
                var json = ModHelper.ReadModFileText(owner, TuningFile);
                if (string.IsNullOrWhiteSpace(json)) return;
                tuning = new FoilTuning(json);
                var ur = tuning.Values(7);
                Debug.Log($"{Prefix}foil_tuning loaded once from {TuningFile} UR _HoloBlend={ur[5]} _EtchStrength={ur[0]}");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{Prefix}foil_tuning rejected {TuningFile} ({e.Message}); using baked defaults");
            }
        }

        void SetParameters(Material target)
        {
            if (target == null || rank < 2) return;
            var values = tuning.Values(rank);
            for (int i=0; i<values.Length; i++) target.SetFloat(FoilTuning.Fields[i], values[i]);
            target.SetFloat("_HasEvoIcon", HasEvoIcon());
        }

        void ApplyTuning()
        {
            SetParameters(instance);
            BindCustomMask(instance);
            // UI stencil/mask clones are separate Material instances; push floats to every live copy.
            PushToDrawnMaterials();
            if (preview && instance != null)
                Debug.Log($"{Prefix}preview rank={rank} _EtchStrength={instance.GetFloat("_EtchStrength")} _HoloBlend={instance.GetFloat("_HoloBlend")} custom={instance.GetFloat("_UseCustomFoil")}");
        }

        void PushToDrawnMaterials()
        {
            if (face == null || instance == null) return;
            var draw = face.materialForRendering;
            if (draw != null && draw != instance && draw.shader == instance.shader)
            {
                SetParameters(draw);
                draw.SetFloat("_Rank", rank);
                BindCustomMask(draw);
            }
            var renderer = face.canvasRenderer;
            if (renderer == null) return;
            int n = renderer.materialCount;
            for (int i = 0; i < n; i++)
            {
                var active = renderer.GetMaterial(i);
                if (active == null || active == instance || active.shader != instance.shader) continue;
                SetParameters(active);
                active.SetFloat("_Rank", rank);
                BindCustomMask(active);
            }
        }

        static Texture2D LoadMask(string id)
        {
            if (string.IsNullOrEmpty(id) || owner == null) return null;
            if (maskCache.TryGetValue(id, out var cached) && cached != null) return cached;
            if (missingMasks.Contains(id)) return null;
            string rel = MaskFolder + id + ".png";
            try
            {
                byte[] bytes = null;
                int dot = id.IndexOf('.');
                if (dot > 0 && expansionMaskReaders.TryGetValue(id.Substring(0, dot), out var reader))
                {
                    bytes = reader(rel);
                    if (bytes == null || bytes.Length < 16)
                    {
                        string shortRel = MaskFolder + id.Substring(dot + 1) + ".png";
                        bytes = reader(shortRel);
                        if (bytes != null && bytes.Length >= 16) rel = shortRel;
                    }
                }
                else
                {
                    bytes = ModHelper.ReadModFileBytes(owner, rel);
                }
                if (bytes == null || bytes.Length < 16)
                {
                    missingMasks.Add(id);
                    return null;
                }
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, bytes, true))
                {
                    UnityEngine.Object.Destroy(tex);
                    missingMasks.Add(id);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                maskCache[id] = tex;
                Debug.Log($"{Prefix}custom mask loaded {rel} {tex.width}x{tex.height}");
                return tex;
            }
            catch (Exception e)
            {
                missingMasks.Add(id);
                Debug.LogWarning(Prefix + rel + " " + e.Message);
                return null;
            }
        }

        void BindCustomMask(Material target)
        {
            if (target == null) return;
            var mask = LoadMask(cardId);
            if (mask != null)
            {
                target.SetFloat("_UseCustomFoil", 1f);
                target.SetTexture("_CustomFoilMask", mask);
            }
            else
            {
                target.SetFloat("_UseCustomFoil", 0f);
                target.SetTexture("_CustomFoilMask", Texture2D.blackTexture);
            }
        }

        public static void Load(string modId)
        {
            if (attempted) return;
            attempted = true;
            owner = modId;
            LoadTuningOnce();
            LoadEvoIconsOnce();
            try
            {
                bundle = ModHelper.LoadModAssetBundle(modId, Path);
                if (bundle != null) template = bundle.LoadAsset<Material>("Assets/Foil/PTCG.mat");
                if (template != null && (template.shader == null || !template.shader.isSupported ||
                    template.shader.name != "DeepSpaceTCG/PtcgFoilUI")) template = null;
            }
            catch (Exception e) { template = null; Debug.LogError(Prefix + e); }
            Debug.Log($"{Prefix}path={Path} bundleLoaded={bundle != null} shader.name={template?.shader?.name ?? "none"} material != null: {template != null}");
            if (template == null) Debug.LogError(Prefix + "Foil unavailable; using original card image.");
        }

        public static void Bind(Graphic image, int value, bool preview = false, string cardId = null)
        {
            if (image == null) return;
            var fx = image.GetComponent<PtcgFoil>();
            bool coated = value >= 2 && template != null;
            if (!preview && !coated)
            {
                if (fx != null) fx.Clear();
                return; // C/U use the game's original UI material.
            }
            if (fx == null) fx = image.gameObject.AddComponent<PtcgFoil>();
            fx.preview = preview;
            fx.face = image;
            bool sameCard = fx.cardId == cardId;
            fx.cardId = cardId;
            if (preview)
            {
                fx.loggedOffset = fx.loggedRotation = false;
                Debug.Log($"{Prefix}preview attached={fx.isActiveAndEnabled} _Rank={value} card={cardId} node={image.name} pitch/yaw=7 roll=2.45 coated={coated}");
            }
            if (!coated)
            {
                fx.rank = value;
                fx.enabled = true;
                bound.Add(fx);
                return;
            }
            if (fx.instance == null)
            {
                fx.original = image.material == image.defaultMaterial ? null : image.material;
                fx.instance = new Material(template);
                bound.Add(fx);
            }
            else if (fx.rank == value && sameCard && image.material == fx.instance)
            {
                fx.ApplyTuning();
                fx.Apply();
                return;
            }
            fx.rank = value;
            fx.instance.SetFloat("_Rank", value);
            image.material = fx.instance;
            fx.enabled = true;
            fx.ApplyTuning();
            fx.Apply();
            Debug.Log($"{Prefix}{image.name} shader.name={fx.instance.shader.name} material != null: {image.material == fx.instance} _Rank={fx.instance.GetFloat("_Rank")} custom={fx.instance.GetFloat("_UseCustomFoil")}");
        }

        void Apply()
        {
            Vector4 v = new Vector4(tilt.x, tilt.y, 0, 0);
            instance.SetVector("_Tilt", v);
            BindCustomMask(instance);
            // MaskableGraphic clones materials for stencil tests; retune floats too, not only tilt.
            PushToDrawnMaterials();
            var renderer = face.canvasRenderer;
            int n = renderer != null ? renderer.materialCount : 0;
            for (int i = 0; i < n; i++)
            {
                var active = renderer.GetMaterial(i);
                if (active != null && active != instance && active.shader == instance.shader)
                    active.SetVector("_Tilt", v);
            }
        }

        void Update()
        {
            if (face == null || !face.isActiveAndEnabled) return;
            var rect = face.rectTransform;
            if (preview)
            {
                // Resolve rootCanvas camera so ScreenSpaceCamera (e.g. LetterboxManager on non-16:9 monitors) maps pointer accurately.
                var previewCanvas = face.canvas != null ? face.canvas.rootCanvas : null;
                var previewCam = previewCanvas != null && previewCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? previewCanvas.worldCamera : null;
                bool hit = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rect, Input.mousePosition, previewCam, out var local);
                if (!loggedOffset && hit && rect.rect.Contains(local) && local.sqrMagnitude > 1f)
                {
                    loggedOffset = true;
                    Debug.Log($"{Prefix}preview pointer local={local} size={rect.rect.size}");
                }
                rect.localRotation = FoilTilt.Preview(ref tilt, ref hover, local, rect.rect, hit, Time.unscaledDeltaTime);
                if (instance != null)
                {
                    if (face.material != instance)
                    {
                        face.material = instance;
                        face.SetMaterialDirty();
                        ApplyTuning();
                    }
                    Apply();
                }
                if (!loggedRotation && Quaternion.Angle(rect.localRotation, Quaternion.identity) > .05f)
                {
                    loggedRotation = true;
                    string actual = instance == null ? "uncoated" : instance.GetVector("_Tilt").ToString("F3");
                    Debug.Log($"{Prefix}preview _Rank={rank} localRotation={rect.localEulerAngles.ToString("F3")} _Tilt={actual}");
                }
                return;
            }
            var canvas = face.canvas;
            if (canvas == null || face.canvasRenderer.cull) return;
            var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            bool tracking = RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, Input.mousePosition, cam, out var point);
            var next = FoilTilt.Step(tilt, point, rect.rect, tracking, Time.unscaledDeltaTime);
            if (next == tilt) return;
            tilt = next;
            if (instance != null) Apply();
        }

        void Clear()
        {
            if (preview && face != null) face.rectTransform.localRotation = Quaternion.identity;
            if (instance != null && face != null && face.material == instance) face.material = original;
            if (instance != null) Destroy(instance);
            instance = null;
            tilt = Vector2.zero;
            rank = -1;
            cardId = null;
            enabled = false;
            bound.Remove(this);
        }

        void OnDestroy() => Clear();

        public static void Release()
        {
            foreach (var fx in new List<PtcgFoil>(bound)) if (fx != null) fx.Clear();
            bound.Clear();
            foreach (var tex in maskCache.Values)
                if (tex != null) UnityEngine.Object.Destroy(tex);
            maskCache.Clear();
            missingMasks.Clear();
            template = null;
            if (!ReferenceEquals(bundle, null)) bundle.Unload(true);
            bundle = null;
            owner = null;
            tuningLoaded = false;
            tuning = new FoilTuning(null);
            evoIconsLoaded = false;
            evoIconIds = null;
            attempted = false;
        }
    }
}
