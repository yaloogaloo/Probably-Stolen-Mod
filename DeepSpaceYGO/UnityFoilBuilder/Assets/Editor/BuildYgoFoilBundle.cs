using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeepSpaceYGO.UnityFoilBuilder
{
    public static class BuildYgoFoilBundle
    {
        const string ShaderPath = "Assets/Shaders/YgoFoilUI.shader";
        const string MatPath = "Assets/Materials/YgoFoilMat.mat";
        const string BundleFileName = "ygo_foil.bundle";
        const string FoilDir = "Assets/Textures/Foil";
        const string RealYgoDir = "Assets/Textures/Foil/real_ygo";
        const string FoilV2Dir = "Assets/Textures/Foil/foil_v2";
        const string FoilV3Dir = "Assets/Textures/Foil/foil_v3";
        const string SilverAssetDir = "Assets/Textures/Foil/silver_asset";

        // Legacy Rank0-4 assets kept. V4 reuses the packed V3 facet textures.
        static readonly string[] FoilTextures =
        {
            FoilDir + "/secretfoil.png",
            RealYgoDir + "/secretfoil.png",
            FoilDir + "/20thser.png",
            RealYgoDir + "/20thser.png",
            FoilDir + "/parallelfoil.png",
            FoilDir + "/goldfoil.png",
            FoilDir + "/glitter.png",
            FoilDir + "/ocg_glitter.png",
            FoilDir + "/grain.png",
            FoilDir + "/foil_rainbow_lut.png",
            // Foil V2 kept in bundle for regression / rollback only (not used by Rank5-7 path).
            FoilV2Dir + "/foil_v2_diag_pack.png",
            FoilV2Dir + "/foil_v2_ortho_pack.png",
            FoilV3Dir + "/foil_v3_diag_light.png",
            FoilV3Dir + "/foil_v3_ortho_light.png",
            SilverAssetDir + "/mosaicfoil.png",
            SilverAssetDir + "/secretfoil2.png",
            SilverAssetDir + "/star_glint.png",
            SilverAssetDir + "/star_burst.png",
            SilverAssetDir + "/silver_leaf.png",
            FoilDir + "/upstream_stamp.png",
        };

        [MenuItem("Tools/DeepSpaceYGO/Build Foil AssetBundle")]
        public static void Build() => BuildInternal(reveal: true);

        /// <summary>Batchmode entry: Unity.exe -batchmode -quit -executeMethod DeepSpaceYGO.UnityFoilBuilder.BuildYgoFoilBundle.BuildBatch</summary>
        public static void BuildBatch()
        {
            try
            {
                BuildInternal(reveal: false);
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[DeepSpaceYGO] BuildBatch failed: " + ex);
                EditorApplication.Exit(1);
                return;
            }

            string dest = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Assets", "Bundles", BundleFileName));
            if (!File.Exists(dest) || new FileInfo(dest).Length < 32)
            {
                Debug.LogError("[DeepSpaceYGO] BuildBatch: missing or empty bundle at " + dest);
                EditorApplication.Exit(1);
                return;
            }

            EditorApplication.Exit(0);
        }

        static void BuildInternal(bool reveal)
        {
            EnsureFoilTextureImports();
            AssetDatabase.Refresh();

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null)
                throw new FileNotFoundException("[DeepSpaceYGO] Missing shader at " + ShaderPath);

            EnsureMaterial(shader);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string staging = Path.Combine(projectRoot, "AssetBundles", "StandaloneWindows64");
            Directory.CreateDirectory(staging);

            var names = new System.Collections.Generic.List<string> { MatPath, ShaderPath, "Assets/Shaders/UpstreamSer.shader" };
            foreach (var p in FoilTextures)
            {
                if (File.Exists(Path.Combine(Application.dataPath, "..", p)))
                    names.Add(p);
                else if (AssetDatabase.LoadAssetAtPath<Texture2D>(p) != null)
                    names.Add(p);
            }

            var builds = new[]
            {
                new AssetBundleBuild
                {
                    assetBundleName = BundleFileName,
                    assetNames = names.ToArray()
                }
            };

            var manifest = BuildPipeline.BuildAssetBundles(
                staging,
                builds,
                BuildAssetBundleOptions.ChunkBasedCompression,
                BuildTarget.StandaloneWindows64);

            if (manifest == null)
                throw new System.InvalidOperationException("[DeepSpaceYGO] AssetBundle build failed.");

            string built = Path.Combine(staging, BundleFileName);
            if (!File.Exists(built))
            {
                string alt = Path.Combine(staging, BundleFileName.ToLowerInvariant());
                if (File.Exists(alt)) built = alt;
            }

            if (!File.Exists(built))
                throw new FileNotFoundException("[DeepSpaceYGO] Built bundle not found under " + staging);

            string modBundles = Path.GetFullPath(Path.Combine(projectRoot, "..", "Assets", "Bundles"));
            Directory.CreateDirectory(modBundles);
            string dest = Path.Combine(modBundles, BundleFileName);
            File.Copy(built, dest, true);

            byte[] head = new byte[7];
            using (var fs = File.OpenRead(dest))
                fs.Read(head, 0, head.Length);
            string magic = System.Text.Encoding.ASCII.GetString(head);
            if (!magic.StartsWith("UnityFS"))
                Debug.LogWarning("[DeepSpaceYGO] Bundle header is '" + magic + "', expected UnityFS.");

            Debug.Log("[DeepSpaceYGO] Foil AssetBundle written to:\n" + dest + "\nSize=" + new FileInfo(dest).Length + " bytes");
            if (reveal)
                EditorUtility.RevealInFinder(dest);
        }

        static void EnsureFoilTextureImports()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Textures"))
                AssetDatabase.CreateFolder("Assets", "Textures");
            if (!AssetDatabase.IsValidFolder(FoilDir))
                AssetDatabase.CreateFolder("Assets/Textures", "Foil");

            foreach (var path in FoilTextures)
            {
                string abs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", path));
                if (!File.Exists(abs)) continue;

                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    importer = AssetImporter.GetAtPath(path) as TextureImporter;
                }
                if (importer == null) continue;

                bool lut = path.IndexOf("rainbow_lut", System.StringComparison.OrdinalIgnoreCase) >= 0;
                bool glint = path.IndexOf("star_glint", System.StringComparison.OrdinalIgnoreCase) >= 0
                           || path.IndexOf("star_burst", System.StringComparison.OrdinalIgnoreCase) >= 0;
                bool foilData = path.IndexOf("foil_v2_", System.StringComparison.OrdinalIgnoreCase) >= 0
                              || path.IndexOf("/foil_v2/", System.StringComparison.OrdinalIgnoreCase) >= 0
                              || path.IndexOf("foil_v3_", System.StringComparison.OrdinalIgnoreCase) >= 0
                              || path.IndexOf("/foil_v3/", System.StringComparison.OrdinalIgnoreCase) >= 0;
                importer.textureType = TextureImporterType.Default;
                importer.mipmapEnabled = !lut && !glint;
                bool stamp = path.IndexOf("upstream_stamp", System.StringComparison.OrdinalIgnoreCase) >= 0;
                importer.wrapMode = (glint || stamp) ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                importer.filterMode = stamp ? FilterMode.Trilinear : FilterMode.Bilinear;
                if (stamp) importer.mipmapEnabled = true;
                // foil_v2/v3 packs are linear data — never sRGB.
                importer.sRGBTexture = !foilData;
                importer.alphaIsTransparency = !lut && !foilData;
                importer.maxTextureSize = lut ? 1024 : 2048;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.crunchedCompression = false;
                if (foilData)
                    importer.anisoLevel = 2;
                importer.SaveAndReimport();
            }
        }

        static Texture2D LoadTex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        static void EnsureMaterial(Shader shader)
        {
            string matDir = Path.GetDirectoryName(MatPath);
            if (!AssetDatabase.IsValidFolder(matDir))
            {
                if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                    AssetDatabase.CreateFolder("Assets", "Materials");
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "YgoFoilMat" };
                AssetDatabase.CreateAsset(mat, MatPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetFloat("_Rank", 6f);
            mat.SetFloat("_FinishType", 0f);
            mat.SetVector("_Tilt", Vector4.zero);
            mat.SetFloat("_TimeParam", 0f);
            mat.SetVector("_ArtRect", new Vector4(0.110f, 0.289f, 0.890f, 0.826f));
            mat.SetVector("_NameRect", new Vector4(0.075f, 0.875f, 0.835f, 0.945f));
            mat.SetVector("_StampRect", new Vector4(0.28f, 0.12f, 0.72f, 0.30f));
            // Bake non-zero Rank5/6/7 FoilV4 defaults into AB material (never ship as 0).
            mat.SetFloat("_FoilEnabled", 1f);
            mat.SetFloat("_TiltSensitivity", 1f);
            mat.SetFloat("_V4Coupling", 1.0f);
            mat.SetFloat("_V4Direction", 1.0f);
            mat.SetFloat("_V4Saturation", 1.02f);
            mat.SetFloat("_FoilStrength", 1.0f);
            mat.SetFloat("_FoilTiling", 1.3f);
            mat.SetFloat("_RainbowStrength", 1.2f);
            mat.SetFloat("_SparkleStrength", 1.68f);
            mat.SetFloat("_BandWidth", 0.07f);
            mat.SetFloat("_TextBoxMask", 0.35f);
            mat.SetFloat("_NameTintStrength", 1.0f);
            mat.SetFloat("_BorderBoost", 0.0f);
            mat.SetFloat("_CrBorderBoost", 1.0f);
            mat.SetFloat("_SpecStrength", 1.07f);
            mat.SetFloat("_AnisoSharpness", 4.0f);
            mat.SetFloat("_RestMix", 0.42f);
            mat.SetFloat("_DebugView", 0f);
            mat.SetFloat("_CardAspect", 140f / 202f);

            var secret = LoadTex(FoilDir + "/secretfoil.png") ?? LoadTex(RealYgoDir + "/secretfoil.png");
            var ser20 = LoadTex(FoilDir + "/20thser.png") ?? LoadTex(RealYgoDir + "/20thser.png");
            var glitter = LoadTex(FoilDir + "/glitter.png");
            var v4Glitter = LoadTex(FoilDir + "/ocg_glitter.png") ?? throw new FileNotFoundException("ocg_glitter.png");
            var grain = LoadTex(FoilDir + "/grain.png");
            var gold = LoadTex(FoilDir + "/goldfoil.png");
            var rainbow = LoadTex(FoilDir + "/foil_rainbow_lut.png");
            var v2diag = LoadTex(FoilV2Dir + "/foil_v2_diag_pack.png");
            var v2ortho = LoadTex(FoilV2Dir + "/foil_v2_ortho_pack.png");
            var v3diag = LoadTex(FoilV3Dir + "/foil_v3_diag_light.png");
            var v3ortho = LoadTex(FoilV3Dir + "/foil_v3_ortho_light.png");
            var mosaic = LoadTex(SilverAssetDir + "/mosaicfoil.png") ?? throw new FileNotFoundException("mosaicfoil.png");
            var secret2 = LoadTex(SilverAssetDir + "/secretfoil2.png") ?? throw new FileNotFoundException("secretfoil2.png");
            var glintTex = LoadTex(SilverAssetDir + "/star_glint.png") ?? throw new FileNotFoundException("star_glint.png");
            var burstTex = LoadTex(SilverAssetDir + "/star_burst.png") ?? throw new FileNotFoundException("star_burst.png");
            var silverMetal = LoadTex(SilverAssetDir + "/silver_leaf.png") ?? throw new FileNotFoundException("silver_leaf.png");

            if (secret != null) mat.SetTexture("_FoilCross", secret);
            if (ser20 != null) mat.SetTexture("_FoilDiag", ser20);
            if (glitter != null) mat.SetTexture("_FoilSparkle", glitter);
            mat.SetTexture("_FoilV4Glitter", v4Glitter);
            if (grain != null) mat.SetTexture("_FoilGrain", grain);
            if (gold != null) mat.SetTexture("_FoilGold", gold);
            if (rainbow != null) mat.SetTexture("_FoilRainbow", rainbow);
            if (v2diag != null) mat.SetTexture("_FoilV2Diag", v2diag);
            if (v2ortho != null) mat.SetTexture("_FoilV2Ortho", v2ortho);
            if (v3diag != null) mat.SetTexture("_FoilV3Diag", v3diag);
            if (v3ortho != null) mat.SetTexture("_FoilV3Ortho", v3ortho);
            mat.SetTexture("_FoilMosaic", mosaic);
            mat.SetTexture("_FoilSecret2", secret2);
            mat.SetTexture("_FoilGlint", glintTex);
            mat.SetTexture("_FoilBurst", burstTex);
            mat.SetTexture("_FoilSilverMetal", silverMetal);
            mat.SetFloat("_SilverTarget", 0f);
            mat.SetFloat("_CrystalMode", 0f);
            mat.SetTexture("_StampTex", null);
            mat.SetFloat("_StampEnabled", 0f);

            if (v3diag == null || v3ortho == null)
                Debug.LogError("[DeepSpaceYGO] FoilV3 lightness carriers missing at material bake — Rank5-7 will be blank.");

            EditorUtility.SetDirty(mat);
        }
    }
}
