using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace FoilWorkbench
{
    // The game assembly depends on ModHelper. Compile just its material contract with
    // Unity's own Mono compiler, outside Assets. Never load a game or mod assembly.
    internal static class Contract
    {
        internal static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
        internal static readonly string Cache = Path.Combine(Root,"UnityFoilBuilder/Library/FoilWorkbench");
        internal static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        static string Slice(string src, string start, string end)
        {
            int a = src.IndexOf(start, StringComparison.Ordinal);
            int b = a < 0 ? -1 : src.IndexOf(end, a + start.Length, StringComparison.Ordinal);
            if (a < 0 || b < 0 || src.IndexOf(start, a+1, StringComparison.Ordinal) >= 0)
                throw new InvalidDataException("Review game source contract: " + start);
            return src.Substring(a, b-a);
        }

        internal delegate void BindMaterial(Material mat, string json, int rank, int finish, Vector2 tilt, float time);
        internal delegate Vector3 StepTilt(Rect rect, Vector2 local, float dt, ref float hover,
                                          ref float tiltX, ref float tiltY);
        internal static BindMaterial Bind;
        internal static StepTilt Step;
        internal static string Digest;

        public static void Load()
        {
            var fx = File.ReadAllText(Path.Combine(Root,"YgoFoilFx.cs"));
            var tuning = File.ReadAllText(Path.Combine(Root,"FoilTuning.cs"));
            var ids = Slice(fx,"static readonly int IdRank =", "int rank;");
            var props = Slice(fx,"void PushFoilProps(Material", "void ClearCpuLayers()");
            var rects = Slice(fx,"public static readonly Vector4 ArtRectBl", "static Texture2D relief");
            var update = Slice(fx,"var rect = tiltRoot.rect;", "if (tiltEnabled && tiltRoot != null)");
            var rotation = Slice(fx,"float tip = 7f * hover;", "}");
            // The injected function takes local coordinates instead of reading Input.mousePosition.
            var src = new StringBuilder(@"using UnityEngine;
namespace DeepSpaceYGO {
public class YgoFoilFx {
    FoilTuning ActiveTuning;
    Material target;
    public static void Bind(Material mat,string json,int rank,int finish,Vector2 tilt,float time) {
        var host=new YgoFoilFx { target=mat, ActiveTuning=new FoilTuning(json) };
        host.PushFoilProps(mat,rank,finish,time,tilt.x,tilt.y);
    }
    public static Vector3 Step(Rect rect,Vector2 local,float dt,ref float hover,ref float tiltX,ref float tiltY) {
        bool over=false;
        {
");
            src.Append(update.Substring(update.IndexOf(';')+1))
               .Append(rotation.Replace("tiltRoot.localEulerAngles =", "return ")).AppendLine("}")
               .Append(rects).Append(ids);
            // Keep the texture references of the cloned YgoFoilMat; the bundle has no stamps.
            foreach (Match m in Regex.Matches(props, @"mat.SetTexture\((IdFoil\w+), YgoFoilFx\.(\w+)\);"))
                src.AppendLine("Texture "+m.Groups[2].Value+" => target.GetTexture("+m.Groups[1].Value+");");
            src.AppendLine("Texture2D Stamp20Tex => null; Texture2D Stamp25Tex => null;")
               .Append(props.Replace("YgoFoilFx.","")).AppendLine("}}");
            string key = Hash(Encoding.UTF8.GetBytes(src.ToString()+tuning+Application.unityVersion));
            if (key == Digest) return;
            Directory.CreateDirectory(Cache);
            var dll = Path.Combine(Cache, "Bindings"+key+".dll");
            string managed = Path.Combine(EditorApplication.applicationContentsPath,"Managed");
            string json = Path.Combine(managed, "Newtonsoft.Json.dll");
            if (!File.Exists(dll))
            {
                string mono = Path.Combine(EditorApplication.applicationContentsPath,"MonoBleedingEdge");
                string generated = dll+".cs";
                File.WriteAllText(generated, src.ToString());
                var start = new System.Diagnostics.ProcessStartInfo {
                    FileName=Path.Combine(mono,"bin/mono.exe"),
                    Arguments="\""+Path.Combine(mono,"lib/mono/4.5/csc.exe")+"\" -nologo -target:library -out:\""+dll+
                        "\" -r:\""+typeof(Material).Assembly.Location+"\" -r:\""+json+"\" \""+generated+
                        "\" \""+Path.Combine(Root,"FoilTuning.cs")+"\"",
                    UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true
                };
                using (var proc=System.Diagnostics.Process.Start(start))
                {
                    string log=proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit();
                    if(proc.ExitCode!=0) throw new InvalidDataException("Binding compile: "+log);
                }
            }
            Assembly.LoadFrom(json);
            var type=Assembly.Load(File.ReadAllBytes(dll)).GetType("DeepSpaceYGO.YgoFoilFx",true);
            Bind=(BindMaterial)Delegate.CreateDelegate(typeof(BindMaterial),type.GetMethod("Bind"));
            Step=(StepTilt)Delegate.CreateDelegate(typeof(StepTilt),type.GetMethod("Step"));
            Digest=key;
        }
    }
}
