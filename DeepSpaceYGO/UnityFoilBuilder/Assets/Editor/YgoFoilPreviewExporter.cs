using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace DeepSpaceYGO.UnityFoilBuilder
{
    /// <summary>
    /// Offline 1:1 foil preview via real YgoFoilUI.shader + MSE foil textures (no game launch).
    /// Batchmode: -executeMethod DeepSpaceYGO.UnityFoilBuilder.YgoFoilPreviewExporter.ExportPreviewGrid
    /// IMPORTANT: do not pass -nographics (GPU required). Writes preview_grid.png + animated GIFs.
    /// </summary>
    public static class YgoFoilPreviewExporter
    {
        const string ShaderPath = "Assets/Shaders/YgoFoilUI.shader";
        const string FoilDir = "Assets/Textures/Foil";
        const string RealYgoDir = "Assets/Textures/Foil/real_ygo";
        const string BuildMarker = "PREVIEW_EXPORTER_V4_GIF";

        const int CardW = 421;
        const int CardH = 614;
        const int LabelH = 36;
        const int Pad = 10;
        const int Margin = 20;

        const int GifFrameCount = 28;
        const int GifCardW = 210;
        const int GifCardH = 306;
        const int GifLabelH = 28;
        const int GifPad = 6;
        const int GifMargin = 12;
        const int GifDurationMs = 50;

        struct RowSpec
        {
            public string Id;
            public string Title;
            public float Rank;
            public float Finish;
        }

        static readonly RowSpec[] Rows =
        {
            new RowSpec { Id = "r0_n", Title = "Rank 0 N", Rank = 0f, Finish = 0f },
            new RowSpec { Id = "r3_ur", Title = "Rank 3 UR", Rank = 3f, Finish = 0f },
            new RowSpec { Id = "r4_utr", Title = "Rank 4 UTR", Rank = 4f, Finish = 0f },
            new RowSpec { Id = "r4_cr", Title = "Rank 4 CR", Rank = 4f, Finish = 1f },
            new RowSpec { Id = "r5_ser", Title = "Rank 5 SER", Rank = 5f, Finish = 0f },
            new RowSpec { Id = "r5_hr", Title = "Rank 5 HR", Rank = 5f, Finish = 2f },
            new RowSpec { Id = "r6_20th", Title = "Rank 6 20th", Rank = 6f, Finish = 0f },
            new RowSpec { Id = "r7_25th", Title = "Rank 7 25th/GR", Rank = 7f, Finish = 3f },
        };

        static readonly Vector4[] Tilts =
        {
            new Vector4(-0.45f, 0.25f, 0f, 0f),
            new Vector4(0f, 0f, 0f, 0f),
            new Vector4(0.45f, -0.25f, 0f, 0f),
        };

        static readonly string[] TiltNames = { "L", "Front", "R" };

        [MenuItem("Tools/DeepSpaceYGO/Export Foil Preview Grid")]
        public static void ExportPreviewGridMenu() => ExportInternal(exitOnFinish: false);

        public static void ExportPreviewGrid()
        {
            try
            {
                ExportInternal(exitOnFinish: true);
            }
            catch (Exception ex)
            {
                Debug.LogError("[DeepSpaceYGO] ExportPreviewGrid failed: " + ex);
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                throw;
            }
        }

        static void ExportInternal(bool exitOnFinish)
        {
            Debug.Log("[DeepSpaceYGO] " + BuildMarker + " gfx=" + SystemInfo.graphicsDeviceType +
                      " device=" + SystemInfo.graphicsDeviceName);

            string outRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Previews"));
            string cardsDir = Path.Combine(outRoot, "cards");
            string framesRoot = Path.Combine(outRoot, "gif_frames");
            string gifsDir = Path.Combine(outRoot, "gifs");
            Directory.CreateDirectory(outRoot);
            Directory.CreateDirectory(cardsDir);
            Directory.CreateDirectory(framesRoot);
            Directory.CreateDirectory(gifsDir);

            string cardPath = ResolveTestCardPath();
            Debug.Log("[DeepSpaceYGO] Preview test card: " + cardPath);

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null)
                throw new FileNotFoundException("Missing shader: " + ShaderPath);

            Texture2D cardTex = LoadCardTexture(cardPath);
            Material matTemplate = BuildPreviewMaterial(shader);

            int cellW = CardW;
            int cellH = CardH + LabelH;
            int cols = Tilts.Length;
            int rows = Rows.Length;
            int gridW = Margin * 2 + cols * cellW + (cols - 1) * Pad;
            int gridH = Margin * 2 + rows * cellH + (rows - 1) * Pad;

            var grid = new Texture2D(gridW, gridH, TextureFormat.RGBA32, false);
            Fill(grid, new Color(0.12f, 0.12f, 0.14f, 1f));

            try
            {
                // --- Static tilt grid (preview_grid.png + per-card PNGs) ---
                for (int r = 0; r < rows; r++)
                {
                    var row = Rows[r];
                    for (int c = 0; c < cols; c++)
                    {
                        var tilt = Tilts[c];
                        string label = string.Format("{0} | Tilt({1:0.##}, {2:0.##})",
                            row.Title, tilt.x, tilt.y);

                        using (var mat = new MaterialScope(matTemplate))
                        {
                            Texture2D cardShot = RenderCardUi(mat.Material, cardTex, row.Rank, row.Finish, tilt, CardW, CardH, quiet: false);
                            Texture2D cellShot = ComposeCell(cardShot, label, LabelH);
                            UnityEngine.Object.DestroyImmediate(cardShot);

                            SavePng(cellShot, Path.Combine(cardsDir, string.Format("{0}_tilt{1}.png", row.Id, TiltNames[c])));

                            if (c == 1)
                            {
                                Texture2D big = RenderCardUi(mat.Material, cardTex, row.Rank, row.Finish, tilt, CardW * 2, CardH * 2, quiet: true);
                                SavePng(big, Path.Combine(cardsDir, row.Id + "_front_2x.png"));
                                UnityEngine.Object.DestroyImmediate(big);
                            }

                            int x = Margin + c * (cellW + Pad);
                            int yFromTop = Margin + r * (cellH + Pad);
                            int yCell = gridH - (yFromTop + cellH);
                            Blit(grid, cellShot, x, yCell);
                            UnityEngine.Object.DestroyImmediate(cellShot);
                        }
                    }
                }

                grid.Apply(false, false);
                string gridPath = Path.Combine(outRoot, "preview_grid.png");
                SavePng(grid, gridPath);

                Color probe = grid.GetPixel(Margin + CardW / 2, gridH - Margin - LabelH - CardH / 2);
                Debug.Log("[DeepSpaceYGO] Preview grid written:\n" + gridPath +
                          "\nSize=" + gridW + "x" + gridH +
                          " bytes=" + new FileInfo(gridPath).Length +
                          "\nCenterProbeRGBA=" + probe +
                          "\nMarker=" + BuildMarker +
                          "\nPer-card dir=" + cardsDir);

                // --- Continuous tilt GIF frame sequences ---
                ExportGifFrameSequences(matTemplate, cardTex, framesRoot);
                AssembleGifs(framesRoot, gifsDir);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(grid);
                UnityEngine.Object.DestroyImmediate(cardTex);
                UnityEngine.Object.DestroyImmediate(matTemplate);
            }

            if (exitOnFinish && Application.isBatchMode)
                EditorApplication.Exit(0);
        }

        static Vector4 SampleTiltEllipse(int frame, int frameCount)
        {
            float t = (frame / (float)frameCount) * Mathf.PI * 2f;
            // Full cycle: left → front → right → back (ellipse on tilt X/Y).
            float x = 0.48f * Mathf.Sin(t);
            float y = 0.32f * Mathf.Cos(t);
            return new Vector4(x, y, 0f, 0f);
        }

        static void ExportGifFrameSequences(Material matTemplate, Texture2D cardTex, string framesRoot)
        {
            // All-rarities comparison grid: 2 rows x 4 cols
            int gridCols = 4;
            int gridRows = 2;
            int cellW = GifCardW;
            int cellH = GifCardH + GifLabelH;
            int allW = GifMargin * 2 + gridCols * cellW + (gridCols - 1) * GifPad;
            int allH = GifMargin * 2 + gridRows * cellH + (gridRows - 1) * GifPad;

            string allDir = Path.Combine(framesRoot, "all");
            Directory.CreateDirectory(allDir);
            foreach (var row in Rows)
                Directory.CreateDirectory(Path.Combine(framesRoot, row.Id));

            Debug.Log("[DeepSpaceYGO] Exporting GIF frames: count=" + GifFrameCount +
                      " allGrid=" + allW + "x" + allH + " single=" + GifCardW + "x" + (GifCardH + GifLabelH));

            for (int f = 0; f < GifFrameCount; f++)
            {
                Vector4 tilt = SampleTiltEllipse(f, GifFrameCount);
                var allFrame = new Texture2D(allW, allH, TextureFormat.RGBA32, false);
                Fill(allFrame, new Color(0.10f, 0.10f, 0.12f, 1f));

                try
                {
                    for (int i = 0; i < Rows.Length; i++)
                    {
                        var row = Rows[i];
                        int gc = i % gridCols;
                        int gr = i / gridCols;
                        string label = string.Format("{0}  t({1:0.00},{2:0.00})", row.Title, tilt.x, tilt.y);

                        using (var mat = new MaterialScope(matTemplate))
                        {
                            Texture2D shot = RenderCardUi(mat.Material, cardTex, row.Rank, row.Finish, tilt,
                                GifCardW, GifCardH, quiet: true);
                            Texture2D cell = ComposeCell(shot, label, GifLabelH);
                            UnityEngine.Object.DestroyImmediate(shot);

                            // Per-rarity HD-ish GIF frames (same gif card size + label)
                            SavePng(cell, Path.Combine(framesRoot, row.Id, string.Format("frame_{0:D3}.png", f)));

                            int x = GifMargin + gc * (cellW + GifPad);
                            int yFromTop = GifMargin + gr * (cellH + GifPad);
                            int yCell = allH - (yFromTop + cellH);
                            Blit(allFrame, cell, x, yCell);
                            UnityEngine.Object.DestroyImmediate(cell);
                        }
                    }

                    allFrame.Apply(false, false);
                    SavePng(allFrame, Path.Combine(allDir, string.Format("frame_{0:D3}.png", f)));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(allFrame);
                }

                if (f == 0 || f == GifFrameCount / 2 || f == GifFrameCount - 1)
                    Debug.Log("[DeepSpaceYGO] GIF frame " + f + "/" + GifFrameCount + " tilt=" + tilt);
            }
        }

        static void AssembleGifs(string framesRoot, string gifsDir)
        {
            string modRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string script = Path.Combine(modRoot, "tools", "assemble_foil_gifs.py");
            if (!File.Exists(script))
                throw new FileNotFoundException("Missing GIF assembler: " + script);

            string python = ResolvePython();
            var args = new StringBuilder();
            args.Append('"').Append(script).Append('"');
            args.Append(" --frames \"").Append(framesRoot).Append('"');
            args.Append(" --out \"").Append(gifsDir).Append('"');
            args.Append(" --duration ").Append(GifDurationMs);

            Debug.Log("[DeepSpaceYGO] Assembling GIFs: " + python + " " + args);

            var psi = new ProcessStartInfo
            {
                FileName = python,
                Arguments = args.ToString(),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = modRoot
            };

            using (var proc = Process.Start(psi))
            {
                if (proc == null)
                    throw new InvalidOperationException("Failed to start Python for GIF assembly");
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit(120000);
                if (!string.IsNullOrWhiteSpace(stdout))
                    Debug.Log("[DeepSpaceYGO] GIF assembler stdout:\n" + stdout.Trim());
                if (!string.IsNullOrWhiteSpace(stderr))
                    Debug.LogWarning("[DeepSpaceYGO] GIF assembler stderr:\n" + stderr.Trim());
                if (proc.ExitCode != 0)
                    throw new InvalidOperationException("GIF assembler exit=" + proc.ExitCode + "\n" + stderr);
            }

            foreach (var f in Directory.GetFiles(gifsDir, "*.gif"))
            {
                var fi = new FileInfo(f);
                Debug.Log("[DeepSpaceYGO] GIF ready: " + fi.FullName + " bytes=" + fi.Length);
            }
        }

        static string ResolvePython()
        {
            string env = Environment.GetEnvironmentVariable("YGO_PYTHON");
            if (!string.IsNullOrWhiteSpace(env) && File.Exists(env))
                return env;

            string[] candidates =
            {
                "python",
                "python3",
                @"C:\Python312\python.exe",
                @"C:\Python311\python.exe",
                @"C:\Python310\python.exe",
            };
            foreach (var c in candidates)
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = c,
                        Arguments = "-c \"import PIL; print('ok')\"",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };
                    using (var p = Process.Start(psi))
                    {
                        if (p == null) continue;
                        p.WaitForExit(8000);
                        if (p.ExitCode == 0) return c;
                    }
                }
                catch { /* try next */ }
            }
            throw new InvalidOperationException("Python+PIL not found. Install Pillow or set YGO_PYTHON.");
        }

        sealed class MaterialScope : IDisposable
        {
            public Material Material { get; }
            public MaterialScope(Material template)
            {
                Material = new Material(template) { name = template.name + "_instance" };
            }
            public void Dispose()
            {
                if (Material != null) UnityEngine.Object.DestroyImmediate(Material);
            }
        }

        static string ResolveTestCardPath()
        {
            string env = Environment.GetEnvironmentVariable("YGO_PREVIEW_CARD");
            if (!string.IsNullOrWhiteSpace(env) && File.Exists(env))
                return Path.GetFullPath(env);

            string modRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string preferred = Path.Combine(modRoot, "Textures", "cards", "ygo_001.jpg");
            if (File.Exists(preferred)) return preferred;

            string cardsDir = Path.Combine(modRoot, "Textures", "cards");
            if (Directory.Exists(cardsDir))
            {
                var files = Directory.GetFiles(cardsDir, "*.jpg");
                if (files.Length > 0) return Path.GetFullPath(files[0]);
            }
            throw new FileNotFoundException("No test card. Set YGO_PREVIEW_CARD or add Textures/cards/ygo_001.jpg");
        }

        static Texture2D LoadCardTexture(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            if (!tex.LoadImage(bytes, false))
                throw new InvalidOperationException("LoadImage failed: " + path);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.name = Path.GetFileNameWithoutExtension(path);
            Debug.Log("[DeepSpaceYGO] Loaded card tex " + tex.name + " " + tex.width + "x" + tex.height);
            return tex;
        }

        static Material BuildPreviewMaterial(Shader shader)
        {
            var mat = new Material(shader) { name = "YgoFoilPreviewMat" };
            mat.SetColor("_Color", Color.white);
            mat.SetVector("_TextureSampleAdd", Vector4.zero);
            mat.SetVector("_ArtRect", new Vector4(0.110f, 0.289f, 0.890f, 0.826f));
            mat.SetVector("_NameRect", new Vector4(0.075f, 0.875f, 0.835f, 0.945f));
            mat.SetVector("_StampRect", new Vector4(0.28f, 0.12f, 0.72f, 0.30f));
            mat.SetFloat("_StampEnabled", 0f);
            mat.SetFloat("_TimeParam", 0f);
            mat.SetVector("_ClipRect", new Vector4(-99999f, -99999f, 99999f, 99999f));

            // Prefer real_ygo MSE downloads; fall back to Foil/ copies.
            BindTex(mat, "_FoilCross",
                RealYgoDir + "/secretfoil.png",
                FoilDir + "/secretfoil.png");
            BindTex(mat, "_FoilDiag",
                RealYgoDir + "/20thser.png",
                RealYgoDir + "/parallelfoil.png",
                FoilDir + "/20thser.png",
                FoilDir + "/parallelfoil.png");
            BindTex(mat, "_FoilSparkle",
                RealYgoDir + "/glitter.png",
                FoilDir + "/glitter.png");
            BindTex(mat, "_FoilGrain",
                RealYgoDir + "/grain.png",
                FoilDir + "/grain.png");
            BindTex(mat, "_FoilGold",
                FoilDir + "/goldfoil.png",
                RealYgoDir + "/starfoil.png");
            BindTex(mat, "_FoilRainbow", FoilDir + "/foil_rainbow_lut.png");

            Debug.Log("[DeepSpaceYGO] Preview foil binds (real_ygo preferred):" +
                      " cross=" + TexInfo(mat.GetTexture("_FoilCross")) +
                      " diag=" + TexInfo(mat.GetTexture("_FoilDiag")) +
                      " sparkle=" + TexInfo(mat.GetTexture("_FoilSparkle")) +
                      " grain=" + TexInfo(mat.GetTexture("_FoilGrain")) +
                      " gold=" + TexInfo(mat.GetTexture("_FoilGold")) +
                      " lut=" + TexInfo(mat.GetTexture("_FoilRainbow")));
            return mat;
        }

        static void BindTex(Material mat, string prop, params string[] paths)
        {
            foreach (var p in paths)
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                if (tex != null)
                {
                    mat.SetTexture(prop, tex);
                    Debug.Log("[DeepSpaceYGO] Bound " + prop + " <- " + p + " (" + tex.width + "x" + tex.height + ")");
                    return;
                }
            }
            Debug.LogWarning("[DeepSpaceYGO] Preview missing texture for " + prop);
        }

        static string TexInfo(Texture tex) =>
            tex == null ? "NULL" : tex.name + " " + tex.width + "x" + tex.height;

        /// <summary>
        /// Render via uGUI RawImage + ScreenSpaceCamera — matches in-game UI shader path.
        /// </summary>
        static Texture2D RenderCardUi(Material mat, Texture2D card, float rank, float finish, Vector4 tilt, int w, int h, bool quiet)
        {
            mat.SetTexture("_MainTex", card);
            mat.SetFloat("_Rank", rank);
            mat.SetFloat("_FinishType", finish);
            mat.SetVector("_Tilt", tilt);
            mat.SetColor("_Color", Color.white);
            mat.SetVector("_TextureSampleAdd", Vector4.zero);

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                antiAliasing = 1,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            rt.Create();

            var root = new GameObject("YgoFoilPreviewRoot");
            try
            {
                var camGo = new GameObject("Cam", typeof(Camera));
                camGo.transform.SetParent(root.transform, false);
                var cam = camGo.GetComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.05f, 0.05f, 0.07f, 1f);
                cam.orthographic = true;
                cam.orthographicSize = h * 0.5f;
                cam.aspect = (float)w / h;
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = 100f;
                cam.allowHDR = false;
                cam.allowMSAA = false;
                cam.targetTexture = rt;
                cam.enabled = false;
                cam.transform.position = new Vector3(0f, 0f, -10f);

                var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasGo.transform.SetParent(root.transform, false);
                var canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 1f;
                canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;

                var scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = 1f;

                var canvasRt = canvasGo.GetComponent<RectTransform>();
                canvasRt.sizeDelta = new Vector2(w, h);

                var imgGo = new GameObject("Card", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                imgGo.transform.SetParent(canvasGo.transform, false);
                var imgRt = imgGo.GetComponent<RectTransform>();
                imgRt.anchorMin = Vector2.zero;
                imgRt.anchorMax = Vector2.one;
                imgRt.offsetMin = Vector2.zero;
                imgRt.offsetMax = Vector2.zero;

                var raw = imgGo.GetComponent<RawImage>();
                raw.texture = card;
                raw.color = Color.white;
                raw.material = mat;
                raw.uvRect = new Rect(0, 0, 1, 1);

                Canvas.ForceUpdateCanvases();
                cam.Render();

                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var shot = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
                shot.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                shot.Apply(false, false);
                RenderTexture.active = prev;

                if (!quiet)
                {
                    Color mid = shot.GetPixel(w / 2, h / 2);
                    Color namePx = shot.GetPixel(w / 3, (int)(h * 0.90f));
                    Debug.Log("[DeepSpaceYGO] RenderCardUi rank=" + rank + " finish=" + finish +
                              " " + w + "x" + h + " mid=" + mid + " name=" + namePx);
                }
                return shot;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        static Texture2D ComposeCell(Texture2D card, string label, int labelH)
        {
            int w = card.width;
            int h = card.height + labelH;
            var cell = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            Fill(cell, new Color(0.04f, 0.04f, 0.06f, 1f));
            Blit(cell, card, 0, 0);

            var bg = new Color(0.04f, 0.04f, 0.06f, 1f);
            var fg = new Color(0.92f, 0.93f, 0.95f, 1f);
            for (int py = 0; py < labelH; py++)
                for (int px = 0; px < w; px++)
                    cell.SetPixel(px, card.height + py, bg);
            DrawBitmapText(cell, 6, card.height + Math.Max(6, (labelH - 7) / 2), label, fg);

            cell.Apply(false, false);
            return cell;
        }

        static void DrawBitmapText(Texture2D tex, int x, int y, string text, Color fg)
        {
            int cursor = x;
            for (int i = 0; i < text.Length && cursor < tex.width - 6; i++)
            {
                char ch = text[i];
                if (ch == ' ') { cursor += 4; continue; }
                uint bits = GlyphBits(ch);
                for (int row = 0; row < 7; row++)
                {
                    for (int col = 0; col < 5; col++)
                    {
                        if (((bits >> (row * 5 + col)) & 1u) == 0) continue;
                        int xx = cursor + col;
                        int yy = y + (6 - row);
                        if (xx >= 0 && yy >= 0 && xx < tex.width && yy < tex.height)
                            tex.SetPixel(xx, yy, fg);
                    }
                }
                cursor += 6;
            }
        }

        static uint GlyphBits(char ch)
        {
            switch (char.ToUpperInvariant(ch))
            {
                case '0': return 0x7B6F7u;
                case '1': return 0x249E4u;
                case '2': return 0x73E7Eu;
                case '3': return 0x73CF7u;
                case '4': return 0x5BE49u;
                case '5': return 0x79CF7u;
                case '6': return 0x79EF7u;
                case '7': return 0x72492u;
                case '8': return 0x7BEF7u;
                case '9': return 0x7BCF7u;
                case 'A': return 0x5FEF5u;
                case 'B': return 0x6BAF7u;
                case 'C': return 0x7927Eu;
                case 'D': return 0x6B6F6u;
                case 'E': return 0x79A7Eu;
                case 'F': return 0x79A52u;
                case 'G': return 0x796F7u;
                case 'H': return 0x5DEF5u;
                case 'I': return 0x749E7u;
                case 'K': return 0x5DAF5u;
                case 'L': return 0x4927Eu;
                case 'N': return 0x5F6F5u;
                case 'R': return 0x6BAF5u;
                case 'S': return 0x78CF7u;
                case 'T': return 0x74A52u;
                case 'U': return 0x5B6F7u;
                case '|': return 0x24924u;
                case '(': return 0x32446u;
                case ')': return 0x31113u;
                case ',': return 0x00120u;
                case '.': return 0x00100u;
                case '-': return 0x01C00u;
                case '_': return 0x0003Eu;
                case '/': return 0x12488u;
                default:  return 0x7ADEFu;
            }
        }

        static void Blit(Texture2D dest, Texture2D src, int x, int y)
            => dest.SetPixels32(x, y, src.width, src.height, src.GetPixels32());

        static void Fill(Texture2D tex, Color c)
        {
            var px = new Color[tex.width * tex.height];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            tex.SetPixels(px);
        }

        static void SavePng(Texture2D tex, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            File.WriteAllBytes(path, tex.EncodeToPNG());
        }
    }
}
