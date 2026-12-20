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

        // YGO-only OSS foils (MSE201) + grain/glitter only from holo-card-studio + OCG rainbow LUT.
        // Intentionally excludes pokemon-style geometric/illusion/cosmos textures.
        static readonly string[] FoilTextures =
        {
            FoilDir + "/secretfoil.png",
            FoilDir + "/secretfoil2.png",
            FoilDir + "/parallelfoil.png",
            FoilDir + "/ultimatefoil.png",
            FoilDir + "/ultrafoil.png",
            FoilDir + "/20thser.png",
            FoilDir + "/goldfoil.png",
            FoilDir + "/glitter.png",
            FoilDir + "/grain.png",
            FoilDir + "/foil_rainbow_lut.png",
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

            var names = new System.Collections.Generic.List<string> { MatPath, ShaderPath };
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
                importer.textureType = TextureImporterType.Default;
                importer.mipmapEnabled = !lut;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.sRGBTexture = true;
                importer.alphaIsTransparency = !lut;
                importer.maxTextureSize = lut ? 1024 : 2048;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.crunchedCompression = false;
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

            var secret = LoadTex(FoilDir + "/secretfoil.png");
            var ser20 = LoadTex(FoilDir + "/20thser.png");
            if (ser20 == null) ser20 = LoadTex(FoilDir + "/parallelfoil.png");
            var glitter = LoadTex(FoilDir + "/glitter.png");
            var grain = LoadTex(FoilDir + "/grain.png");
            var gold = LoadTex(FoilDir + "/goldfoil.png");
            var rainbow = LoadTex(FoilDir + "/foil_rainbow_lut.png");

            if (secret != null) mat.SetTexture("_FoilCross", secret);
            if (ser20 != null) mat.SetTexture("_FoilDiag", ser20);
            if (glitter != null) mat.SetTexture("_FoilSparkle", glitter);
            if (grain != null) mat.SetTexture("_FoilGrain", grain);
            if (gold != null) mat.SetTexture("_FoilGold", gold);
            if (rainbow != null) mat.SetTexture("_FoilRainbow", rainbow);
            mat.SetTexture("_StampTex", null);
            mat.SetFloat("_StampEnabled", 0f);

            EditorUtility.SetDirty(mat);
        }
    }
}
