using System;
using System.IO;
using FoilWorkbench;
using UnityEditor;
using UnityEngine;

public sealed class UpstreamPortWindow : EditorWindow
{
    const int RefW = 1280;
    const int RefH = 860;
    float time = 1.5f;
    Vector2 mouse = new Vector2(0.5f, 0.5f);
    bool live = true;
    string error;
    Material portMat;
    Material cardMat;
    Render formal;
    Texture2D portTex;
    Texture2D cardTex;
    Texture2D webglTex;
    double last;
    string webglKey;
    int rank = 5;
    int print;
    int cardIndex;
    static readonly int[] Ranks = { 2, 3, 4, 5, 6, 7 };
    static readonly string[] RankNames = { "面闪", "金闪", "浮雕", "银碎", "红碎", "金碎" };
    static readonly string[] Cards = { "ygo_007", "ygo_001", "ygo_027", "ygo_037", "ygo_041", "ygo_442", "ygo_720" };

    static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
    static string LogDir => Path.Combine(Repo, "logs", "foil-upstream-port-03");
    static string RefCard => Path.Combine(Repo, "_tmp", "foil_upstream_port", "reference", "inputs", "card.png");
    static string RefMask => Path.Combine(Repo, "_tmp", "foil_upstream_port", "reference", "inputs", "mask.png");
    static string StampPath => Path.Combine(LogDir, "inputs", "stamp.png");
    string GameCard => Path.Combine(Contract.Root, "Textures", "cards", Cards[cardIndex] + ".jpg");
    string CardMask => cardIndex == 0 ? RefMask : Path.Combine(LogDir, "cards", Cards[cardIndex] + "-mask.png");
    string CardFace => cardIndex == 0 ? RefCard : Path.Combine(LogDir, "cards", Cards[cardIndex] + "-card.png");

    [MenuItem("Tools/DeepSpaceYGO/Foil Workbench Upstream Port")]
    public static void Open()
    {
        var w = GetWindow<UpstreamPortWindow>("Foil Upstream Port");
        w.minSize = new Vector2(1280, 720);
        w.Show();
        w.Reload();
    }

    public static void Capture()
    {
        int code = 1;
        string outDir = Path.Combine(LogDir, "workbench");
        try
        {
            Directory.CreateDirectory(outDir);
            var window = CreateInstance<UpstreamPortWindow>();
            window.Reload();
            if (window.error != null) throw new Exception(window.error);
            window.time = 1.5f;
            window.mouse = new Vector2(0.5f, 0.5f);
            window.live = false;
            var meta = new System.Text.StringBuilder();
            meta.Append("{\"gpu\":\"" + SystemInfo.graphicsDeviceName + "\",\"api\":\"" + SystemInfo.graphicsDeviceType +
                "\",\"unity\":\"" + Application.unityVersion + "\",\"ranks\":[");
            for (int i = 0; i < Ranks.Length; i++)
            {
                window.rank = Ranks[i];
                window.Reload();
                window.Redraw();
                string dir = Path.Combine(outDir, "rank" + window.rank);
                Directory.CreateDirectory(dir);
                Save(window.formalTex(), Path.Combine(dir, "A-formal.png"));
                string web = Path.Combine(LogDir, "reference", "rank" + window.rank, "front.png");
                if (File.Exists(web)) File.Copy(web, Path.Combine(dir, "B-webgl-front.png"), true);
                Save(window.portTex, Path.Combine(dir, "C-unity-hlsl.png"));
                Save(CropCard(window.cardTex), Path.Combine(dir, "D-card-candidate.png"));
                WriteSheet(window, dir);
                float ms = window.MeasureMs(30);
                if (i > 0) meta.Append(',');
                meta.Append("{\"rank\":" + window.rank + ",\"frameMs\":" + ms.ToString("0.000") + "}");
            }
            meta.Append("],\"card\":\"ygo_007\"}");
            File.WriteAllText(Path.Combine(outDir, "workbench-meta.json"), meta.ToString());
            File.Copy(Path.Combine(outDir, "rank5", "workbench.png"), Path.Combine(LogDir, "workbench.png"), true);
            window.Release();
            DestroyImmediate(window);
            code = 0;
        }
        catch (Exception e)
        {
            Debug.LogError(e);
            File.WriteAllText(Path.Combine(outDir, "workbench-error.txt"), e.ToString());
        }
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }

    void OnEnable()
    {
        wantsMouseMove = true;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        if (portMat == null) Reload();
    }

    void OnDisable()
    {
        EditorApplication.update -= Tick;
        Release();
    }

    void Reload()
    {
        Release();
        error = null;
        try
        {
            portMat = UpstreamPortRender.CreateLiveMaterial(RefCard, RefMask, StampPath);
            string face = File.Exists(CardFace) ? CardFace : GameCard;
            string mask = File.Exists(CardMask) ? CardMask : RefMask;
            cardMat = UpstreamPortRender.CreateLiveMaterial(face, mask, StampPath);
            formal = new Render();
            var q = Request.Default();
            q.timeDrive = false;
            q.time = time;
            q.rank = rank;
            q.foilCandidate = true;
            q.silverTarget = rank == 5;
            q.width = 464;
            q.height = 673;
            q.card = GameCard;
            formal.Init(q);
            Redraw();
        }
        catch (Exception ex)
        {
            error = ex.GetBaseException().Message;
            Release();
        }
    }

    void Release()
    {
        formal?.Dispose();
        formal = null;
        DestroyOwned(ref portTex);
        DestroyOwned(ref cardTex);
        DestroyOwned(ref webglTex);
        if (portMat != null)
        {
            DestroyOwnedTex(portMat.GetTexture("_MainTex"));
            DestroyOwnedTex(portMat.GetTexture("_MaskTex"));
            DestroyImmediate(portMat);
            portMat = null;
        }
        if (cardMat != null)
        {
            DestroyOwnedTex(cardMat.GetTexture("_MainTex"));
            DestroyOwnedTex(cardMat.GetTexture("_MaskTex"));
            DestroyImmediate(cardMat);
            cardMat = null;
        }
    }

    static void DestroyOwned(ref Texture2D tex)
    {
        if (tex != null) DestroyImmediate(tex);
        tex = null;
    }

    static void DestroyOwnedTex(Texture tex)
    {
        if (tex != null) DestroyImmediate(tex);
    }

    void Tick()
    {
        if (!live || portMat == null) return;
        double now = EditorApplication.timeSinceStartup;
        if (now - last < 1.0 / 30.0) return;
        float dt = Mathf.Min(0.1f, (float)(now - last));
        last = now;
        time += dt;
        if (time > 8f) time = 0f;
        Redraw();
        Repaint();
    }

    void Redraw()
    {
        if (portMat == null || formal == null) return;
        Vector2? tiltMouse = (Mathf.Abs(mouse.x - 0.5f) < 0.001f && Mathf.Abs(mouse.y - 0.5f) < 0.001f) ? (Vector2?)null : mouse;
        DestroyOwned(ref portTex);
        DestroyOwned(ref cardTex);
        int layers = UpstreamPortRender.Recipe(rank, print).Length;
        portTex = UpstreamPortRender.RenderLive(portMat, rank, print, time, tiltMouse, layers);
        cardTex = UpstreamPortRender.RenderLive(cardMat, rank, print, time, tiltMouse, layers);
        formal.SetTime(time);
        formal.Draw(new Vector2((mouse.x - 0.5f) * 2f, (mouse.y - 0.5f) * 2f));
        LoadWebgl();
    }

    Texture2D formalTex()
    {
        var rt = formal.rt;
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply(false, false);
        RenderTexture.active = prev;
        return tex;
    }

    void LoadWebgl()
    {
        string key = rank + ":" + print + ":" + PoseName();
        if (key == webglKey && webglTex != null) return;
        webglKey = key;
        DestroyOwned(ref webglTex);
        string folder = print == 1 ? "lookHR" : print == 2 ? "lookCR" : print == 3 ? "lookSTARLIGHT" : "rank" + rank;
        string path = Path.Combine(LogDir, "reference", folder, PoseName() + ".png");
        if (!File.Exists(path)) path = Path.Combine(LogDir, "reference", folder, "front.png");
        if (!File.Exists(path) && print == 0)
            path = Path.Combine(Repo, "logs", "foil-upstream-port-02", "reference", "rank" + rank, "front.png");
        webglTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (File.Exists(path)) webglTex.LoadImage(File.ReadAllBytes(path), false);
    }

    string PoseName()
    {
        if (mouse.x < 0.36f) return "left";
        if (mouse.x > 0.64f) return "right";
        if (mouse.y < 0.36f) return "up";
        if (mouse.y > 0.64f) return "down";
        if (time < 0.75f) return "t0";
        if (time > 2.25f) return "t3";
        return "front";
    }

    float MeasureMs(int frames)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < frames; i++)
        {
            var tex = UpstreamPortRender.RenderLive(portMat, rank, print, 1.5f + i * 0.01f, null, UpstreamPortRender.Recipe(rank, print).Length);
            DestroyImmediate(tex);
        }
        watch.Stop();
        return (float)watch.Elapsed.TotalMilliseconds / frames;
    }

    void OnGUI()
    {
        GUILayout.BeginHorizontal();
        for (int i = 0; i < Ranks.Length; i++)
        {
            if (GUILayout.Toggle(print == 0 && rank == Ranks[i], RankNames[i], "Button", GUILayout.Width(52)) && (print != 0 || rank != Ranks[i]))
            {
                rank = Ranks[i];
                print = 0;
                Reload();
            }
        }
        if (GUILayout.Toggle(print == 1, "全息", "Button", GUILayout.Width(52)) && print != 1) { rank = 5; print = 1; Reload(); }
        if (GUILayout.Toggle(print == 2, "彩虹闪", "Button", GUILayout.Width(60)) && print != 2) { rank = 6; print = 2; Reload(); }
        if (GUILayout.Toggle(print == 3, "星闪", "Button", GUILayout.Width(52)) && print != 3) { rank = 7; print = 3; Reload(); }
        if (GUILayout.Button(Cards[cardIndex], GUILayout.Width(80)))
        {
            cardIndex = (cardIndex + 1) % Cards.Length;
            Reload();
        }
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        live = GUILayout.Toggle(live, "Live time", GUILayout.Width(90));
        time = GUILayout.HorizontalSlider(time, 0f, 8f);
        GUILayout.Label(time.ToString("0.00"), GUILayout.Width(40));
        mouse.x = GUILayout.HorizontalSlider(mouse.x, 0f, 1f);
        mouse.y = GUILayout.HorizontalSlider(mouse.y, 0f, 1f);
        if (GUILayout.Button("Front", GUILayout.Width(60))) { mouse = new Vector2(0.5f, 0.5f); live = false; Redraw(); }
        if (GUILayout.Button("Reload", GUILayout.Width(70))) Reload();
        GUILayout.EndHorizontal();
        if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
        if (formal == null || portTex == null) return;
        float top = 52f;
        float w = (position.width - 16f) / 4f;
        float h = position.height - top - 8f;
        string label = print == 1 ? "全息" : print == 2 ? "彩虹闪" : print == 3 ? "星闪" : RankNames[System.Array.IndexOf(Ranks, rank)];
        Panel(new Rect(4, top, w - 4, h), formal.rt, "A  formal " + label);
        Panel(new Rect(4 + w, top, w - 4, h), webglTex, "B  upstream WebGL  " + PoseName());
        Panel(new Rect(4 + w * 2, top, w - 4, h), portTex, "C  Unity HLSL port");
        Panel(new Rect(4 + w * 3, top, w - 4, h), cardTex, "D  " + Cards[cardIndex] + " candidate");
        if (Event.current.type == EventType.MouseDrag || Event.current.type == EventType.MouseDown)
        {
            mouse = new Vector2(Mathf.Clamp01(Event.current.mousePosition.x / position.width),
                                Mathf.Clamp01(Event.current.mousePosition.y / position.height));
            live = false;
            Redraw();
        }
    }

    static void Panel(Rect area, Texture tex, string title)
    {
        GUI.Label(new Rect(area.x, area.y, area.width, 20), title, EditorStyles.boldLabel);
        if (tex == null) return;
        var body = new Rect(area.x, area.y + 22, area.width, area.height - 22);
        float s = Mathf.Min(body.width / tex.width, body.height / tex.height);
        var draw = new Rect(body.center.x - tex.width * s * 0.5f, body.center.y - tex.height * s * 0.5f, tex.width * s, tex.height * s);
        GUI.DrawTexture(draw, tex, ScaleMode.StretchToFill, false);
    }

    static void Save(Texture2D tex, string path)
    {
        File.WriteAllBytes(path, tex.EncodeToPNG());
    }

    static Texture2D CropCard(Texture2D src)
    {
        int x = 379, y = 52, w = 522, h = 757;
        var crop = new Texture2D(w, h, TextureFormat.RGB24, false);
        crop.SetPixels(src.GetPixels(x, src.height - y - h, w, h));
        crop.Apply(false, false);
        return crop;
    }

    static void WriteSheet(UpstreamPortWindow window, string outDir)
    {
        string[] poses = { "front", "left", "right", "up", "down" };
        Vector2[] mice =
        {
            new Vector2(0.5f, 0.5f), new Vector2(0.22f, 0.50f), new Vector2(0.78f, 0.50f),
            new Vector2(0.50f, 0.22f), new Vector2(0.50f, 0.78f)
        };
        var sheet = new Texture2D(RefW * 2, RefH * poses.Length, TextureFormat.RGB24, false);
        for (int i = 0; i < poses.Length; i++)
        {
            window.time = 1.5f;
            window.mouse = mice[i];
            window.Redraw();
            var web = new Texture2D(2, 2, TextureFormat.RGB24, false);
            web.LoadImage(File.ReadAllBytes(Path.Combine(LogDir, "reference", "rank" + window.rank, poses[i] + ".png")), false);
            sheet.SetPixels(0, (poses.Length - 1 - i) * RefH, RefW, RefH, web.GetPixels());
            sheet.SetPixels(RefW, (poses.Length - 1 - i) * RefH, RefW, RefH, window.portTex.GetPixels());
            DestroyImmediate(web);
            Save(window.portTex, Path.Combine(outDir, "C-" + poses[i] + ".png"));
            Save(CropCard(window.cardTex), Path.Combine(outDir, "D-" + poses[i] + ".png"));
        }
        sheet.Apply(false, false);
        Save(sheet, Path.Combine(outDir, "workbench-BC-sheet.png"));
        DestroyImmediate(sheet);

        var board = new Texture2D(RefW * 2, RefH * 2, TextureFormat.RGB24, false);
        window.time = 1.5f;
        window.mouse = new Vector2(0.5f, 0.5f);
        window.Redraw();
        var a = window.formalTex();
        var b = new Texture2D(2, 2, TextureFormat.RGB24, false);
        b.LoadImage(File.ReadAllBytes(Path.Combine(LogDir, "reference", "rank" + window.rank, "front.png")), false);
        Blit(board, a, 0, RefH, RefW, RefH);
        Blit(board, b, RefW, RefH, RefW, RefH);
        Blit(board, window.portTex, 0, 0, RefW, RefH);
        Blit(board, window.cardTex, RefW, 0, RefW, RefH);
        board.Apply(false, false);
        Save(board, Path.Combine(outDir, "workbench.png"));
        DestroyImmediate(a);
        DestroyImmediate(b);
        DestroyImmediate(board);
    }

    static void Blit(Texture2D dst, Texture2D src, int x, int y, int w, int h)
    {
        var scaled = Scale(src, w, h);
        dst.SetPixels(x, y, w, h, scaled.GetPixels());
        DestroyImmediate(scaled);
    }

    static Texture2D Scale(Texture2D src, int w, int h)
    {
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        Graphics.Blit(src, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply(false, false);
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        return tex;
    }
}
