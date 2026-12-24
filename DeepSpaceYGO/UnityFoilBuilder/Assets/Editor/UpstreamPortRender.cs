using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class UpstreamPortRender
{
    const int Width = 1280;
    const int Height = 860;
    const float CardSize = 0.88f;
    const float TexAspect = 680f / 986f;
    const float ContentAspect = 0.6716259298618491f;
    const float TexH = 986f;
    const float AttrSoft = 0.0015f;

    public struct Layer
    {
        public int Mode;
        public bool Additive;
        public Vector4 P0, P1, P2, Col;
    }

    static readonly Vector4 White = new Vector4(1, 1, 1, 1);
    static readonly Vector4 Gold = new Vector4(1f, 0.80f, 0.34f, 1f);
    static readonly Vector4 GoldLight = new Vector4(1f, 0.90f, 0.58f, 1f);
    static readonly Vector4 Red = new Vector4(0.90f, 0.13f, 0.16f, 1f);
    static readonly Vector4 Silver = new Vector4(0.86f, 0.90f, 0.97f, 1f);

    public static Layer[] Recipe(int rank) => Recipe(rank, 0);

    public static Layer[] Recipe(int rank, int print)
    {
        if (print == 1 && rank == 5) return new[] { Ghost(), EmbossSilver(0.60f, 1, 0.40f) };
        if (print == 2 && rank == 6) return new[] { Rainbow(0.62f, 6, 0.55f), Rainbow(0.26f, 1, 0.45f) };
        if (print == 3 && rank == 7) return new[] { Parallel(0.85f, 0, 120, 1.5708f), ArtHolo(0.45f, 0, 4f), Glitter(0.30f) };
        switch (rank)
        {
            case 2: return new[] { Holo(0.95f, 1), Gloss(0.16f, 1), Holo(0.50f, 13) };
            case 3: return new[] { Holo(1f, 1), Gloss(0.14f, 1), Holo(0.50f, 13), Name(Gold, 1f) };
            case 4: return new[] { Emboss(0.95f, 1, 0.40f), Emboss(0.75f, 3, 0.80f), Emboss(0.45f, 8, 0.80f), Emboss(0.62f, 13, 0.62f) };
            case 6: return new[] { Diagonal(0.90f, 0), Name(Red, 0.5f), Stamp20(), Glitter(0.16f) };
            case 7: return new[] { Metal(0.95f, 6, 55, 0.10f), Metal(0.62f, 1, 70, 0.78f), Diagonal(0.80f, 0), Name(Gold, 1f) };
            default: return new[] { Diagonal(0.95f, 10), Diagonal(0.50f, 13), Glitter(0.22f) };
        }
    }

    static Layer Craft(int mode, bool additive, Vector4 p0, Vector4 p1, Vector4 p2, Vector4 col)
    {
        return new Layer { Mode = mode, Additive = additive, P0 = p0, P1 = p1, P2 = p2, Col = col };
    }

    static Layer Holo(float str, float sel) => Craft(3, false, new Vector4(str, 3.2f, 3f, 0.55f), new Vector4(0, 1.35f, 0.55f, sel), new Vector4(0.05f, 1, 0, 0), White);
    static Layer Gloss(float str, float sel) => Craft(4, true, new Vector4(str, 2.4f, 9f, 0.85f), new Vector4(2.2f, 0, 0, sel), Vector4.zero, White);
    static Layer Name(Vector4 col, float contrast) => Craft(5, false, new Vector4(1, contrast, 0, 0), new Vector4(14, 0.02f, 0, 0), Vector4.zero, col);
    static Layer Emboss(float str, float sel, float metal) => Craft(6, false, new Vector4(str, 2.35f, metal, 0.55f), new Vector4(sel, 52, 0.62f, 0), Vector4.zero, GoldLight);
    static Layer Diagonal(float str, float sel) => Craft(1, false, new Vector4(str, 26, 0.55f, 0.35f), new Vector4(0.7854f, 1.20f, 0.35f, sel), Vector4.zero, White);
    static Layer Glitter(float str) => Craft(2, true, new Vector4(str, 46, 0.30f, 6f), Vector4.zero, Vector4.zero, White);
    static Layer Metal(float str, float sel, float brush, float keep) => Craft(7, false, new Vector4(str, brush, 0.25f, 0.35f), new Vector4(sel, 1.2f, keep, 0), Vector4.zero, Gold);
    static Layer Stamp20() => Craft(8, false, new Vector4(0.85f, 0.115f, 0, 4), new Vector4(1, 0, 0, 0), new Vector4(0.05f, 0.12f, 0, 0), GoldLight);
    static Layer Ghost() => Craft(9, false, new Vector4(1f, 0.55f, 0.85f, 0.85f), new Vector4(1f, 0.85f, 3.2f, 0.15f), new Vector4(1.1f, 0.05f, 0, 0), Silver);
    static Layer EmbossSilver(float str, float sel, float metal) => Craft(6, false, new Vector4(str, 2.35f, metal, 0.55f), new Vector4(sel, 52, 0.62f, 0), Vector4.zero, Silver);
    static Layer Rainbow(float str, float sel, float sat) => Craft(10, false, new Vector4(str, sat, 0.85f, 0), new Vector4(sel, 0, 0, 0), Vector4.zero, White);
    static Layer Parallel(float str, float sel, float freq, float angle) => Craft(11, false, new Vector4(str, freq, 2.2f, 0.35f), new Vector4(1.1f, 1.60f, angle, sel), Vector4.zero, White);
    static Layer ArtHolo(float str, float sel, float scale) => Craft(3, false, new Vector4(str, scale, 3f, 0.55f), new Vector4(0, 1.35f, 0.55f, sel), new Vector4(0.05f, 1, 0, 0), White);

    public static void Measure()
    {
        int code = 1;
        string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
        string outPath = Path.Combine(repo, "logs", "foil-upstream-port-03", "performance.json");
        try
        {
            string card = Path.Combine(repo, "_tmp", "foil_upstream_port", "reference", "inputs", "card.png");
            string mask = Path.Combine(repo, "_tmp", "foil_upstream_port", "reference", "inputs", "mask.png");
            string stamp = Path.Combine(repo, "logs", "foil-upstream-port-02", "inputs", "stamp.png");
            var mat = CreateLiveMaterial(card, mask, stamp);
            var sb = new System.Text.StringBuilder();
            sb.Append("{\"gpu\":\"" + SystemInfo.graphicsDeviceName + "\",\"api\":\"" + SystemInfo.graphicsDeviceType + "\",\"ranks\":[");
            bool first = true;
            foreach (int rank in new[] { 2, 3, 4, 5, 6, 7 })
            {
                int layers = Recipe(rank).Length;
                for (int i = 0; i < 4; i++) RenderLive(mat, rank, 1.5f, null, layers);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                const int frames = 40;
                for (int i = 0; i < frames; i++)
                {
                    var tex = RenderLive(mat, rank, 1.5f + i * 0.01f, null, layers);
                    UnityEngine.Object.DestroyImmediate(tex);
                }
                watch.Stop();
                float withReadback = (float)watch.Elapsed.TotalMilliseconds / frames;

                var rt = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                rt.Create();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                watch.Restart();
                for (int i = 0; i < frames; i++)
                    DrawRecipe(mat, rank, 1.5f + i * 0.01f, layers);
                var sync = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
                sync.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                sync.Apply(false, false);
                UnityEngine.Object.DestroyImmediate(sync);
                watch.Stop();
                RenderTexture.active = prev;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                float drawOnly = (float)watch.Elapsed.TotalMilliseconds / frames;
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"rank\":" + rank + ",\"layers\":" + layers +
                          ",\"msWithReadback\":" + withReadback.ToString("0.000") +
                          ",\"msDrawOnly\":" + drawOnly.ToString("0.000") + "}");
            }
            sb.Append("]}");
            File.WriteAllText(outPath, sb.ToString());
            UnityEngine.Object.DestroyImmediate(mat);
            code = 0;
        }
        catch (Exception e)
        {
            Debug.LogError(e);
            File.WriteAllText(outPath, e.ToString());
        }
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    static void DrawRecipe(Material mat, int rank, float time, int layers)
    {
        float quadH = Height * CardSize;
        float quadW = quadH * TexAspect;
        float cx = Width * 0.5f;
        float cy = Height * 0.5f;
        GL.Clear(true, true, Color.black);
        BindCommon(mat, cx, cy, Vector2.zero, Vector2.zero, time, quadH);
        DrawLayer(mat, cx, cy, quadW, quadH, 0, false, Vector4.zero, Vector4.zero, Vector4.zero, White);
        var recipe = Recipe(rank);
        int n = Mathf.Clamp(layers, 0, recipe.Length);
        for (int i = 0; i < n; i++)
        {
            var layer = recipe[i];
            DrawLayer(mat, cx, cy, quadW, quadH, layer.Mode, layer.Additive, layer.P0, layer.P1, layer.P2, layer.Col);
        }
    }

    public static void RenderLayouts()
    {
        int code = 1;
        string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
        string outDir = Path.Combine(repo, "logs", "foil-upstream-port-02", "layouts");
        try
        {
            Directory.CreateDirectory(outDir);
            string stamp = Path.Combine(repo, "logs", "foil-upstream-port-02", "inputs", "stamp.png");
            foreach (var id in new[] { "ygo_001", "ygo_058", "ygo_059" })
            {
                string card = Path.Combine(repo, "logs", "foil-upstream-port-02", "cards", id + "-card.png");
                string mask = Path.Combine(repo, "logs", "foil-upstream-port-02", "cards", id + "-mask.png");
                var mat = CreateLiveMaterial(card, mask, stamp);
                foreach (int rank in new[] { 2, 3, 4, 6, 7 })
                {
                    var tex = RenderLive(mat, rank, 1.5f, null, Recipe(rank).Length);
                    File.WriteAllBytes(Path.Combine(outDir, id + "-rank" + rank + ".png"), tex.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(tex);
                }
                UnityEngine.Object.DestroyImmediate(mat);
            }
            code = 0;
        }
        catch (Exception e)
        {
            Debug.LogError(e);
            File.WriteAllText(Path.Combine(outDir, "layout-error.txt"), e.ToString());
        }
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    public static void Run()
    {
        int code = 1;
        string outDir = Arg("-foilOut") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "logs", "foil-upstream-port-03", "unity"));
        try
        {
            string cardPath = Arg("-foilCard") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_tmp", "foil_upstream_port", "reference", "inputs", "card.png"));
            string maskPath = Arg("-foilMask") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_tmp", "foil_upstream_port", "reference", "inputs", "mask.png"));
            string stampPath = Arg("-foilStamp") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "logs", "foil-upstream-port-02", "inputs", "stamp.png"));
            string ranksArg = Arg("-foilRanks") ?? "2,3,4,5,6,7";
            Directory.CreateDirectory(outDir);
            foreach (var part in ranksArg.Split(','))
            {
                int rank = int.Parse(part.Trim());
                RenderRank(Path.Combine(outDir, "rank" + rank), rank, 0, cardPath, maskPath, stampPath);
            }
            RenderRank(Path.Combine(outDir, "lookHR"), 5, 1, cardPath, maskPath, stampPath);
            RenderRank(Path.Combine(outDir, "lookCR"), 6, 2, cardPath, maskPath, stampPath);
            RenderRank(Path.Combine(outDir, "lookSTARLIGHT"), 7, 3, cardPath, maskPath, stampPath);
            File.WriteAllText(Path.Combine(outDir, "unity-meta.json"),
                "{\"gpu\":\"" + SystemInfo.graphicsDeviceName + "\",\"api\":\"" + SystemInfo.graphicsDeviceType + "\",\"unity\":\"" + Application.unityVersion + "\",\"colorSpace\":\"" + QualitySettings.activeColorSpace + "\"}");
            code = 0;
        }
        catch (Exception e)
        {
            Debug.LogError(e);
            try { File.WriteAllText(Path.Combine(outDir, "unity-error.txt"), e.ToString()); } catch { }
        }
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    static string Arg(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    public static Texture2D LoadTex(string path)
    {
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, false);
        if (!tex.LoadImage(File.ReadAllBytes(path), false)) throw new Exception("load failed " + path);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 0;
        tex.Apply(true, false);
        return tex;
    }

    static Shader FindShader()
    {
        var shader = Shader.Find("DeepSpaceYGO/UpstreamSer");
        if (shader == null) shader = Shader.Find("Hidden/DeepSpaceYGO/UpstreamSer");
        if (shader == null) throw new Exception("UpstreamSer shader missing");
        return shader;
    }

    static void RenderRank(string outDir, int rank, int print, string cardPath, string maskPath, string stampPath)
    {
        Directory.CreateDirectory(outDir);
        var mat = CreateLiveMaterial(cardPath, maskPath, stampPath);
        var recipe = Recipe(rank, print);
        var cases = new System.Collections.Generic.List<Shot>
        {
            Case("front", 1.5f, null, recipe.Length),
            Case("left", 1.5f, new Vector2(0.22f, 0.50f), recipe.Length),
            Case("right", 1.5f, new Vector2(0.78f, 0.50f), recipe.Length),
            Case("up", 1.5f, new Vector2(0.50f, 0.22f), recipe.Length),
            Case("down", 1.5f, new Vector2(0.50f, 0.78f), recipe.Length),
            Case("t0", 0f, null, recipe.Length),
            Case("t3", 3f, null, recipe.Length),
            Case("sway0", 1.5f, new Vector2(0.30f, 0.50f), recipe.Length),
            Case("sway1", 1.5f, new Vector2(0.40f, 0.50f), recipe.Length),
            Case("sway2", 1.5f, new Vector2(0.60f, 0.50f), recipe.Length),
            Case("sway3", 1.5f, new Vector2(0.70f, 0.50f), recipe.Length),
            Case("layer0_base", 1.5f, null, 0)
        };
        for (int i = 0; i < recipe.Length; i++)
            cases.Add(Case("layer" + (i + 1), 1.5f, null, i + 1));
        foreach (var c in cases) RenderCase(mat, rank, print, outDir, c);
        UnityEngine.Object.DestroyImmediate(mat);
    }

    struct Shot
    {
        public string name;
        public float time;
        public Vector2? mouse;
        public int layers;
    }

    static Shot Case(string name, float time, Vector2? mouse, int layers)
    {
        return new Shot { name = name, time = time, mouse = mouse, layers = layers };
    }

    static void RenderCase(Material mat, int rank, int print, string outDir, Shot shot)
    {
        var tex = RenderLive(mat, rank, print, shot.time, shot.mouse, shot.layers);
        File.WriteAllBytes(Path.Combine(outDir, shot.name + ".png"), tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }

    static Texture2D ReadBack(RenderTexture rt)
    {
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, true);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply(false, false);
        return tex;
    }

    public static Texture2D RenderLive(Material mat, int rank, float time, Vector2? mouse, int layers)
    {
        return RenderLive(mat, rank, 0, time, mouse, layers);
    }

    public static Texture2D RenderLive(Material mat, int rank, int print, float time, Vector2? mouse, int layers)
    {
        float quadH = Height * CardSize;
        float quadW = quadH * TexAspect;
        float cx = Width * 0.5f;
        float cy = Height * 0.5f;
        Vector2 tilt = Vector2.zero;
        Vector2 view = Vector2.zero;
        if (mouse.HasValue)
        {
            float nx = (mouse.Value.x - 0.5f) * 2f;
            float ny = (mouse.Value.y - 0.5f) * 2f;
            float maxT = 0.62f * 0.45f;
            tilt = new Vector2(ny * maxT, -nx * maxT);
            view = new Vector2(
                Mathf.Clamp((tilt.y / 0.62f), -1.6f, 1.6f),
                Mathf.Clamp((tilt.x / 0.62f), -1.6f, 1.6f));
        }

        var rt = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        rt.filterMode = FilterMode.Point;
        rt.Create();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        GL.Clear(true, true, Color.black);
        BindCommon(mat, cx, cy, tilt, view, time, quadH);
        DrawLayer(mat, cx, cy, quadW, quadH, 0, false, Vector4.zero, Vector4.zero, Vector4.zero, White);
        var recipe = Recipe(rank, print);
        int n = Mathf.Clamp(layers, 0, recipe.Length);
        for (int i = 0; i < n; i++)
        {
            var layer = recipe[i];
            DrawLayer(mat, cx, cy, quadW, quadH, layer.Mode, layer.Additive, layer.P0, layer.P1, layer.P2, layer.Col);
        }
        var tex = ReadBack(rt);
        RenderTexture.active = prev;
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);
        return tex;
    }

    public static Texture2D RenderLive(Material mat, float time, Vector2? mouse, int layers)
    {
        return RenderLive(mat, 5, time, mouse, layers);
    }

    public static Material CreateLiveMaterial(string cardPath, string maskPath)
    {
        return CreateLiveMaterial(cardPath, maskPath, null);
    }

    public static Material CreateLiveMaterial(string cardPath, string maskPath, string stampPath)
    {
        var mat = new Material(FindShader());
        mat.SetTexture("_MainTex", LoadTex(cardPath));
        mat.SetTexture("_MaskTex", LoadTex(maskPath));
        if (!string.IsNullOrEmpty(stampPath) && File.Exists(stampPath))
            mat.SetTexture("_StampTex", LoadTex(stampPath));
        return mat;
    }

    static void BindCommon(Material mat, float cx, float cy, Vector2 tilt, Vector2 view, float time, float cardHpx)
    {
        mat.SetVector("_Resolution", new Vector4(Width, Height, 0, 0));
        mat.SetVector("_Center", new Vector4(cx, cy, 0, 0));
        mat.SetVector("_Tilt", new Vector4(tilt.x, tilt.y, 0, 0));
        mat.SetFloat("_Dist", Height * 1.75f);
        mat.SetFloat("_Focal", Height * 1.75f);
        mat.SetVector("_Content", new Vector4(0, 0, 1, 1));
        mat.SetFloat("_Margin", 0f);
        mat.SetFloat("_TimeSec", time);
        mat.SetVector("_View", new Vector4(view.x, view.y, 0, 0));
        mat.SetVector("_ViewPt", new Vector4(0.5f - view.x * 0.32f, 0.5f - view.y * 0.30f, 0, 0));
        mat.SetVector("_Mouse", new Vector4(0.5f - view.x * 0.32f, 0.5f - view.y * 0.30f, 0, 0));
        mat.SetFloat("_Aspect", ContentAspect);
        mat.SetFloat("_Seed", 0f);
        mat.SetVector("_CardRound", new Vector4(5f / TexH, 1.5f / cardHpx, 0, 0));
        mat.SetVector("_RectArtOuter", new Vector4(0.1009f, 0.1673f, 0.9003f, 0.7180f));
        mat.SetVector("_RectArtInner", new Vector4(0.1180f, 0.1813f, 0.8855f, 0.7033f));
        mat.SetVector("_RectTextBox", new Vector4(0.0510f, 0.7420f, 0.9480f, 0.9467f));
        mat.SetVector("_RectStar", new Vector4(0.0320f, 0.1200f, 0.9350f, 0.1800f));
        mat.SetVector("_CircleAttr", new Vector4(0.8831f, 0.0759f, 0.0320f, AttrSoft));
        mat.SetVector("_Col", new Vector4(1, 1, 1, 1));
    }

    static void DrawLayer(Material mat, float cx, float cy, float w, float h, int mode, bool additive, Vector4 p0, Vector4 p1, Vector4 p2, Vector4 col)
    {
        DrawLayerBlend(mat, cx, cy, w, h, mode, additive, p0, p1, p2, col, false);
    }

    static void DrawLayerBlend(Material mat, float cx, float cy, float w, float h, int mode, bool additive, Vector4 p0, Vector4 p1, Vector4 p2, Vector4 col, bool legacyAlpha)
    {
        mat.SetFloat("_Mode", mode);
        mat.SetVector("_P0", p0);
        mat.SetVector("_P1", p1);
        mat.SetVector("_P2", p2);
        mat.SetVector("_Col", col);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        float dst = additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha;
        mat.SetFloat("_DstBlend", dst);
        bool writeCardAlpha = legacyAlpha || mode == 0;
        mat.SetFloat("_SrcBlendA", writeCardAlpha ? (float)BlendMode.SrcAlpha : (float)BlendMode.Zero);
        mat.SetFloat("_DstBlendA", writeCardAlpha ? dst : (float)BlendMode.One);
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
        UnityEngine.Object.DestroyImmediate(mesh);
    }

    public static void DumpTrajectory04()
    {
        int code = 1;
        string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
        string outDir = Arg("-foilOut") ?? Path.Combine(repo, "logs", "foil-upstream-port-04", "trajectory");
        try
        {
            Directory.CreateDirectory(outDir);
            string cardPath = Path.Combine(repo, "logs", "foil-upstream-port-02", "cards", "ygo_001-card.png");
            string maskPath = Path.Combine(repo, "logs", "foil-upstream-port-02", "cards", "ygo_001-mask.png");
            string stampPath = Path.Combine(repo, "logs", "foil-upstream-port-03", "inputs", "stamp.png");
            var mat = CreateLiveMaterial(cardPath, maskPath, stampPath);
            var poses = TrajectoryPoses();
            DumpTrajectorySet(mat, Path.Combine(outDir, "before"), poses, true, true);
            DumpTrajectorySet(mat, Path.Combine(outDir, "after"), poses, false, false);
            UnityEngine.Object.DestroyImmediate(mat);
            code = 0;
        }
        catch (Exception e)
        {
            Debug.LogError(e);
            try { File.WriteAllText(Path.Combine(outDir, "error.txt"), e.ToString()); } catch { }
        }
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    static Vector2?[] TrajectoryPoses()
    {
        var poses = new System.Collections.Generic.List<Vector2?>
        {
            null,
            new Vector2(0.22f, 0.50f),
            new Vector2(0.78f, 0.50f),
            new Vector2(0.50f, 0.22f),
            new Vector2(0.50f, 0.78f),
            new Vector2(0.22f, 0.22f),
            new Vector2(0.78f, 0.22f),
            new Vector2(0.22f, 0.78f),
            new Vector2(0.78f, 0.78f)
        };
        for (int i = 0; i < 16; i++)
        {
            float a = i / 16f * Mathf.PI * 2f;
            poses.Add(new Vector2(0.5f + 0.28f * Mathf.Cos(a), 0.5f + 0.28f * Mathf.Sin(a)));
        }
        poses.Add(new Vector2(0.78f, 0.50f));
        poses.Add(new Vector2(0.22f, 0.50f));
        poses.Add(null);
        return poses.ToArray();
    }

    static void DumpTrajectorySet(Material mat, string dir, Vector2?[] poses, bool geometricTilt, bool legacyAlpha)
    {
        Directory.CreateDirectory(dir);
        for (int i = 0; i < poses.Length; i++)
        {
            var tex = RenderGame(mat, 7, 3, Recipe(7, 3).Length, poses[i], Color.clear, geometricTilt, legacyAlpha);
            File.WriteAllBytes(Path.Combine(dir, "starlight-" + i.ToString("00") + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    public static void DumpPort04()
    {
        int code = 1;
        string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
        string outDir = Arg("-foilOut") ?? Path.Combine(repo, "logs", "foil-upstream-port-04", "gpu-before");
        try
        {
            Directory.CreateDirectory(outDir);
            string cardPath = Path.Combine(repo, "logs", "foil-upstream-port-02", "cards", "ygo_001-card.png");
            string maskPath = Path.Combine(repo, "logs", "foil-upstream-port-02", "cards", "ygo_001-mask.png");
            string stampPath = Path.Combine(repo, "logs", "foil-upstream-port-03", "inputs", "stamp.png");
            var source = LoadTex(cardPath);
            File.WriteAllBytes(Path.Combine(outDir, "source-rgba.png"), source.EncodeToPNG());
            var mat = CreateLiveMaterial(cardPath, maskPath, stampPath);
            var looks = new[]
            {
                new Look("rank2", 2, 0), new Look("rank3", 3, 0), new Look("rank4", 4, 0),
                new Look("rank5", 5, 0), new Look("rank6", 6, 0), new Look("rank7", 7, 0),
                new Look("HR", 5, 1), new Look("CR", 6, 2), new Look("STARLIGHT", 7, 3)
            };
            var meta = new System.Text.StringBuilder();
            meta.Append("{\"gpu\":\"").Append(SystemInfo.graphicsDeviceName)
                .Append("\",\"api\":\"").Append(SystemInfo.graphicsDeviceType)
                .Append("\",\"clear\":\"Color.clear\",\"rt\":\"game-sized\",\"looks\":[");
            for (int i = 0; i < looks.Length; i++)
            {
                if (i > 0) meta.Append(',');
                DumpLook(mat, looks[i], Path.Combine(outDir, looks[i].Name), meta);
            }
            meta.Append("]}");
            File.WriteAllText(Path.Combine(outDir, "meta.json"), meta.ToString());
            UnityEngine.Object.DestroyImmediate(mat);
            UnityEngine.Object.DestroyImmediate(source);
            code = 0;
        }
        catch (Exception e)
        {
            Debug.LogError(e);
            try { File.WriteAllText(Path.Combine(outDir, "error.txt"), e.ToString()); } catch { }
        }
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    struct Look
    {
        public string Name;
        public int Rank;
        public int Print;
        public Look(string name, int rank, int print) { Name = name; Rank = rank; Print = print; }
    }

    static void DumpLook(Material mat, Look look, string dir, System.Text.StringBuilder meta)
    {
        Directory.CreateDirectory(dir);
        var recipe = Recipe(look.Rank, look.Print);
        SaveRgba(RenderGame(mat, look.Rank, look.Print, 0, null, Color.clear, false), Path.Combine(dir, "base.png"));
        for (int i = 0; i < recipe.Length; i++)
        {
            SaveRgba(RenderGameLayer(mat, recipe[i]), Path.Combine(dir, "layer" + (i + 1) + "-alone.png"));
            SaveRgba(RenderGame(mat, look.Rank, look.Print, i + 1, null, Color.clear, false), Path.Combine(dir, "cumul" + (i + 1) + ".png"));
        }
        var front = RenderGame(mat, look.Rank, look.Print, recipe.Length, null, Color.clear, false);
        int alphaMin = AlphaMin(front);
        float alphaMean = AlphaMean(front);
        SaveRgba(front, Path.Combine(dir, "final.png"));
        SaveRgba(RenderGame(mat, look.Rank, look.Print, recipe.Length, new Vector2(0.22f, 0.50f), Color.clear, true), Path.Combine(dir, "tilt-left-geom.png"));
        SaveRgba(RenderGame(mat, look.Rank, look.Print, recipe.Length, new Vector2(0.22f, 0.50f), Color.clear, false), Path.Combine(dir, "tilt-left-view.png"));
        meta.Append("{\"name\":\"").Append(look.Name).Append("\",\"layers\":").Append(recipe.Length)
            .Append(",\"frontAlphaMin\":").Append(alphaMin)
            .Append(",\"frontAlphaMean\":").Append(alphaMean.ToString("0.000"))
            .Append('}');
    }

    static Texture2D RenderGame(Material mat, int rank, int print, int layers, Vector2? mouse, Color clear, bool geometricTilt)
    {
        return RenderGame(mat, rank, print, layers, mouse, clear, geometricTilt, false);
    }

    static Texture2D RenderGame(Material mat, int rank, int print, int layers, Vector2? mouse, Color clear, bool geometricTilt, bool legacyAlpha)
    {
        var main = mat.GetTexture("_MainTex");
        int width = main.width;
        int height = main.height;
        float quadH = height;
        float quadW = quadH * (680f / 986f);
        float cx = width * 0.5f;
        float cy = height * 0.5f;
        Vector2 tilt = Vector2.zero;
        Vector2 view = Vector2.zero;
        if (mouse.HasValue)
        {
            float nx = (mouse.Value.x - 0.5f) * 2f;
            float ny = (mouse.Value.y - 0.5f) * 2f;
            float maxT = 0.62f * 0.45f;
            Vector2 optical = new Vector2(ny * maxT, -nx * maxT);
            if (geometricTilt) tilt = optical;
            view = new Vector2(
                Mathf.Clamp(optical.y / 0.62f, -1.6f, 1.6f),
                Mathf.Clamp(optical.x / 0.62f, -1.6f, 1.6f));
        }
        var rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        rt.filterMode = FilterMode.Point;
        rt.Create();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        GL.Clear(true, true, clear);
        BindGame(mat, width, height, cx, cy, tilt, view, 1.5f, quadH);
        DrawLayerBlend(mat, cx, cy, quadW, quadH, 0, false, Vector4.zero, Vector4.zero, Vector4.zero, White, legacyAlpha);
        var recipe = Recipe(rank, print);
        int n = Mathf.Clamp(layers, 0, recipe.Length);
        for (int i = 0; i < n; i++)
        {
            var layer = recipe[i];
            DrawLayerBlend(mat, cx, cy, quadW, quadH, layer.Mode, layer.Additive, layer.P0, layer.P1, layer.P2, layer.Col, legacyAlpha);
        }
        var tex = ReadBack(rt);
        RenderTexture.active = prev;
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);
        return tex;
    }

    static Texture2D RenderGameLayer(Material mat, Layer layer)
    {
        var main = mat.GetTexture("_MainTex");
        int width = main.width;
        int height = main.height;
        float quadH = height;
        float quadW = quadH * (680f / 986f);
        float cx = width * 0.5f;
        float cy = height * 0.5f;
        var rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        rt.Create();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        GL.Clear(true, true, Color.clear);
        BindGame(mat, width, height, cx, cy, Vector2.zero, Vector2.zero, 1.5f, quadH);
        DrawLayer(mat, cx, cy, quadW, quadH, layer.Mode, layer.Additive, layer.P0, layer.P1, layer.P2, layer.Col);
        var tex = ReadBack(rt);
        RenderTexture.active = prev;
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);
        return tex;
    }

    static void BindGame(Material mat, int width, int height, float cx, float cy, Vector2 tilt, Vector2 view, float time, float cardHpx)
    {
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
        mat.SetFloat("_Aspect", 680f / 986f);
        mat.SetFloat("_Seed", 0f);
        mat.SetVector("_CardRound", new Vector4(5f / 986f, 1.5f / Mathf.Max(1f, cardHpx), 0, 0));
        mat.SetVector("_RectArtOuter", new Vector4(0.1009f, 0.1673f, 0.9003f, 0.7180f));
        mat.SetVector("_RectArtInner", new Vector4(0.1180f, 0.1813f, 0.8855f, 0.7033f));
        mat.SetVector("_RectTextBox", new Vector4(0.0510f, 0.7420f, 0.9480f, 0.9467f));
        mat.SetVector("_RectStar", new Vector4(0.0320f, 0.1200f, 0.9350f, 0.1800f));
        mat.SetVector("_CircleAttr", new Vector4(0.8831f, 0.0759f, 0.0320f, 0.0015f));
        mat.SetVector("_Col", new Vector4(1, 1, 1, 1));
    }

    static void SaveRgba(Texture2D tex, string path)
    {
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }

    static int AlphaMin(Texture2D tex)
    {
        var px = tex.GetPixels32();
        int min = 255;
        for (int i = 0; i < px.Length; i++) if (px[i].a < min) min = px[i].a;
        return min;
    }

    static float AlphaMean(Texture2D tex)
    {
        var px = tex.GetPixels32();
        long sum = 0;
        for (int i = 0; i < px.Length; i++) sum += px[i].a;
        return sum / (float)px.Length;
    }
}
