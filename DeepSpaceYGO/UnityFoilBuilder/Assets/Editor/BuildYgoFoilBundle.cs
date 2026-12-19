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
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null)
                throw new FileNotFoundException("[DeepSpaceYGO] Missing shader at " + ShaderPath);

            EnsureMaterial(shader);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string staging = Path.Combine(projectRoot, "AssetBundles", "StandaloneWindows64");
            Directory.CreateDirectory(staging);

            var builds = new[]
            {
                new AssetBundleBuild
                {
                    assetBundleName = BundleFileName,
                    assetNames = new[] { MatPath, ShaderPath }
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

            // DeepSpaceYGO/UnityFoilBuilder -> DeepSpaceYGO/Assets/Bundles
            string modBundles = Path.GetFullPath(Path.Combine(projectRoot, "..", "Assets", "Bundles"));
            Directory.CreateDirectory(modBundles);
            string dest = Path.Combine(modBundles, BundleFileName);
            File.Copy(built, dest, true);

            // Verify UnityFS magic for ModScanner V5 IsKnownMedia.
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
                EditorUtility.SetDirty(mat);
            }

            mat.SetFloat("_Rank", 6f);
            mat.SetFloat("_FinishType", 0f);
            mat.SetVector("_Tilt", Vector4.zero);
            mat.SetFloat("_TimeParam", 0f);
            mat.SetVector("_ArtRect", new Vector4(0.110f, 0.289f, 0.890f, 0.826f));
            mat.SetVector("_NameRect", new Vector4(0.075f, 0.875f, 0.835f, 0.945f));
            EditorUtility.SetDirty(mat);
        }
    }
}
