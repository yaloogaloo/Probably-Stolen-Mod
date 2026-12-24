using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object = UnityEngine.Object;

namespace FoilWorkbench
{
    [Serializable] internal class Request
    {
        public string card, tuning, candidate, output, action;
        public int rank=5, finish, view=-1, width=768, height=864;
        public float x, y, time;
        public int crystalMode=0;
        public bool foilCandidate=true, timeDrive=true, silverTarget=true;
        public float crystalStrength=1f, crystalDensity=1f, crystalSpectrum=1f, crystalMetal=1f, crystalParticle=1f;
        public bool suite, cardOnly, sheet, compareFoil, motion;
        public bool enhOverride, enhEnabled, compareEnhance;
        public float enhSparkle, enhDensity=1f, enhFleck, enhPearl, enhEdge;
        public static Request Default() => new Request {
            card=Path.Combine(Contract.Root,"Textures/cards/ygo_007.jpg"),
            tuning=Path.Combine(Contract.Root,"foil_tuning.json"),
            rank=5, crystalMode=0, foilCandidate=true, silverTarget=true, timeDrive=true
        };
    }

    [Serializable] internal class Frame
    {
        public string name, path;
        public Vector2 tilt;
        public Vector3 rotation;
        public float time;
    }

    [Serializable] internal class Result
    {
        public int exitCode=1, rank, finish, view, width, height;
        public string status="error", error, gpu, api, unity, colorSpace, shader, shaderHash, contractHash,
                      material, card, tuningHash, candidate, structureHash, structure, cardSampler;
        public string sheet, analysis;
        public float strength, rainbow, tiling, restMix, time, gpuDrawMs;
        public int crystalMode;
        public bool foilCandidate, timeDrive;
        public float crystalStrength, crystalDensity, crystalSpectrum, crystalMetal, crystalParticle;
        public string renderMode;
        public bool silverTarget;
        public bool enhEnabled;
        public float enhSparkle, enhDensity, enhFleck, enhPearl, enhEdge;
        public Vector2 cardPixels;
        public Rect uv;
        public Vector4 artRect, nameRect;
        public float cardAspect, tiltSensitivity, stencil, stencilComp, opacity;
        public List<string> textures=new List<string>();
        public List<Frame> frames=new List<Frame>();
    }

    // A preview scene never participates in the active scene or the bundle.
    internal sealed class Render : IDisposable
    {
        internal const string ShaderPath="Assets/Shaders/YgoFoilUI.shader";
        internal const string MatPath="Assets/Materials/YgoFoilMat.mat";
        readonly List<Object> owned=new List<Object>();
        Scene scene;
        Camera camera;
        RawImage face;
        Material mat;
        Request q;
        internal RenderTexture rt;
        internal Result info;
        Texture2D sheet;
        FoilMeasurements measurements;
        T Own<T>(T value) where T:Object { owned.Add(value); return value; }
        static string Describe(Texture t) => t.name+" "+t.width+"x"+t.height+" "+t.graphicsFormat+" "+t.filterMode+
            " "+t.wrapMode+" mips="+t.mipmapCount+" bias="+t.mipMapBias+" aniso="+t.anisoLevel;
        Texture2D LoadCard(string path)
        {
            var tex=Own(new Texture2D(2,2,TextureFormat.RGBA32,false));
            if(!tex.LoadImage(File.ReadAllBytes(path),true)) throw new InvalidDataException(path);
            tex.name=Path.GetFileName(path);
            tex.filterMode=FilterMode.Bilinear;
            return tex;
        }
        Texture2D ImportCandidate(string path,string source)
        {
            // Runtime LoadImage uses different mip generation. Clone the importer's
            // meta with a fresh GUID and keep only an in-memory copy of its output.
            string temp="Assets/Editor/FoilTrial"+Guid.NewGuid().ToString("N")+".png";
            string meta=File.ReadAllText(source+".meta");
            string guid=AssetDatabase.AssetPathToGUID(source);
            if(string.IsNullOrEmpty(guid) || !meta.Contains("guid: "+guid))
                throw new InvalidDataException("Missing data texture importer: "+source);
            try
            {
                // Allow Instantiate to retain imported mips after removing the trial asset.
                File.WriteAllText(temp+".meta",meta.Replace("guid: "+guid,"guid: "+Guid.NewGuid().ToString("N"))
                    .Replace("isReadable: 0","isReadable: 1"));
                File.Copy(path,temp);
                AssetDatabase.ImportAsset(temp,ImportAssetOptions.ForceSynchronousImport);
                var original=AssetDatabase.LoadAssetAtPath<Texture2D>(temp);
                if(!original) throw new InvalidDataException(path);
                var copy=Own(Object.Instantiate(original));
                copy.Apply(false,true);
                copy.name=Path.GetFileName(path);
                return copy;
            }
            finally
            {
                AssetDatabase.DeleteAsset(temp);
                File.Delete(temp);
                File.Delete(temp+".meta");
            }
        }
        GameObject Node(string label)
        {
            var go=new GameObject(label,typeof(RectTransform));
            SceneManager.MoveGameObjectToScene(go,scene);
            return go;
        }
        public void Init(Request request)
        {
            q=request;
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) throw new Exception("GPU unavailable");
            if(q.rank<0 || q.rank>7 || q.view < -1 || q.view>10 || Mathf.Abs(q.x)>1 || Mathf.Abs(q.y)>1 ||
               q.width<64 || q.height<64 || q.width>8192 || q.height>8192) throw new ArgumentException("Invalid render request");
            Contract.Load();
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            var template=AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if(!shader || !template || template.shader!=shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                throw new Exception("Check YgoFoilUI shader compilation or material reference");
            var card=LoadCard(q.card);
            mat=Own(new Material(template));
            string json=File.ReadAllText(q.tuning);
            Contract.Bind(mat,json,q.rank,q.finish,Vector2.zero,q.time);
            ApplyCrystal();
            if(q.enhOverride)
            {
                mat.SetFloat("_EnhEnabled",q.enhEnabled?1f:0f);
                if(q.enhEnabled)
                {
                    mat.SetFloat("_EnhSparkleStrength",q.enhSparkle);
                    mat.SetFloat("_EnhSparkleDensity",q.enhDensity>0f?q.enhDensity:1f);
                    mat.SetFloat("_EnhFleckStrength",q.enhFleck);
                    mat.SetFloat("_EnhPearlStrength",q.enhPearl);
                    mat.SetFloat("_EnhEdgeStrength",q.enhEdge);
                }
            }
            if(q.view>=0) mat.SetFloat("_DebugView",q.view);
            int view=Mathf.RoundToInt(mat.GetFloat("_DebugView"));
            if(q.compareFoil)
            {
                if(view!=0 || q.rank<5 || mat.GetFloat("_FoilEnabled")<.5f || mat.GetFloat("_FoilStrength")<1e-5f)
                    throw new ArgumentException("CompareFoil requires enabled Rank 5-7 foil, positive strength and View 0");
                measurements=new FoilMeasurements();
            }
            if((view>0 && q.rank<5) || (view>7 && q.rank!=5))
                throw new ArgumentException("Views 1-7 require rank 5-7. Views 8-10 require rank 5.");
            var slot=q.rank==5?"_FoilV3Diag":"_FoilV3Ortho";
            string path=AssetDatabase.GetAssetPath(mat.GetTexture(slot));
            if(!string.IsNullOrEmpty(q.candidate))
            {
                if(q.rank<5 || !q.candidate.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Candidate must be a packed Foil V3 PNG for rank 5-7");
                mat.SetTexture(slot,ImportCandidate(q.candidate,path));
                path=q.candidate;
            }
            float h=Mathf.Min(q.height*.78f,q.width*.91f*card.height/card.width);
            scene=EditorSceneManager.NewPreviewScene();
            camera=Node("Workbench camera").AddComponent<Camera>();
            camera.enabled=false;
            camera.scene=scene;
            camera.orthographic=true;
            camera.orthographicSize=q.height/2f;
            camera.transform.position=new Vector3(0,0,-2000);
            camera.nearClipPlane=1;
            camera.farClipPlane=4000;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color32(20,24,32,255);
            camera.allowHDR=false;
            camera.allowMSAA=false;
            rt=Own(new RenderTexture(q.width,q.height,24,RenderTextureFormat.ARGB32));
            if(!rt.Create()) throw new Exception("Cannot create GPU render target");
            camera.targetTexture=rt;
            camera.aspect=(float)q.width/q.height;
            var canvas=Node("Workbench canvas").AddComponent<Canvas>();
            canvas.renderMode=RenderMode.WorldSpace;
            canvas.worldCamera=camera;
            canvas.additionalShaderChannels|=AdditionalCanvasShaderChannels.TexCoord1;
            ((RectTransform)canvas.transform).sizeDelta=new Vector2(q.width,q.height);
            face=Node("Card").AddComponent<RawImage>();
            face.transform.SetParent(canvas.transform,false);
            face.texture=card;
            face.rectTransform.sizeDelta=q.cardOnly ? new Vector2(q.width,q.height) : new Vector2(h*card.width/card.height,h);
            if(q.rank>0) face.material=mat;
            info=new Result {
                width=q.width,height=q.height,rank=q.rank,finish=q.finish,view=view,
                gpu=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString(),
                unity=Application.unityVersion,colorSpace=QualitySettings.activeColorSpace.ToString(),
                card=q.card,cardPixels=face.rectTransform.sizeDelta,cardSampler=Describe(card),
                shader=face.materialForRendering.shader.name,shaderHash=q.rank==0?null:Contract.Hash(File.ReadAllBytes(ShaderPath)),
                material=face.materialForRendering.name,contractHash=Contract.Digest,
                uv=face.uvRect,artRect=mat.GetVector("_ArtRect"),nameRect=mat.GetVector("_NameRect"),
                cardAspect=mat.GetFloat("_CardAspect"),tiltSensitivity=mat.GetFloat("_TiltSensitivity"),
                stencil=face.materialForRendering.GetFloat("_Stencil"),stencilComp=face.materialForRendering.GetFloat("_StencilComp"),
                opacity=face.color.a,
                tuningHash=Contract.Hash(File.ReadAllBytes(q.tuning)),candidate=q.candidate,
                structure=q.rank<5?"none":slot,structureHash=q.rank<5?null:Contract.Hash(File.ReadAllBytes(path)),
                strength=mat.GetFloat("_FoilStrength"),rainbow=mat.GetFloat("_RainbowStrength"),
                tiling=mat.GetFloat("_FoilTiling"),restMix=mat.GetFloat("_RestMix"),
                time=q.time,crystalMode=Mathf.RoundToInt(mat.GetFloat("_CrystalMode")),
                foilCandidate=mat.GetFloat("_FoilCandidate")>0.5f,timeDrive=q.timeDrive,
                crystalStrength=mat.GetFloat("_CrystalStrength"),
                crystalDensity=mat.GetFloat("_CrystalDensity"),
                crystalSpectrum=mat.GetFloat("_CrystalSpectrum"),
                crystalMetal=mat.GetFloat("_CrystalMetal"),
                crystalParticle=mat.GetFloat("_CrystalParticle"),
                silverTarget=mat.GetFloat("_SilverTarget")>0.5f,
                renderMode=mat.GetFloat("_SilverTarget")>0.5f ? "ASSET SILVER CANDIDATE" : "0.1.58 BASELINE",
                enhEnabled=mat.GetFloat("_EnhEnabled")>0.5f,
                enhSparkle=mat.GetFloat("_EnhSparkleStrength"),
                enhDensity=mat.GetFloat("_EnhSparkleDensity"),
                enhFleck=mat.GetFloat("_EnhFleckStrength"),
                enhPearl=mat.GetFloat("_EnhPearlStrength"),
                enhEdge=mat.GetFloat("_EnhEdgeStrength")
            };
            foreach(string key in mat.GetTexturePropertyNames().Where(k=>k.StartsWith("_Foil") && q.rank>0))
            {
                var tex=mat.GetTexture(key);
                if(!tex) throw new Exception("Missing "+key);
                info.textures.Add(key+"="+Describe(tex));
            }
        }

        public void Adjust(float strength,float tiling,float rainbow,float restMix)
        {
            mat.SetFloat("_FoilStrength",info.strength=strength);
            mat.SetFloat("_FoilTiling",info.tiling=tiling);
            mat.SetFloat("_RainbowStrength",info.rainbow=rainbow);
            mat.SetFloat("_RestMix",info.restMix=restMix);
        }

        public void AdjustEnhance(bool enabled,float sparkle,float density,float fleck,float pearl,float edge)
        {
            mat.SetFloat("_EnhEnabled",(info.enhEnabled=enabled)?1f:0f);
            mat.SetFloat("_EnhSparkleStrength",info.enhSparkle=sparkle);
            mat.SetFloat("_EnhSparkleDensity",info.enhDensity=density);
            mat.SetFloat("_EnhFleckStrength",info.enhFleck=fleck);
            mat.SetFloat("_EnhPearlStrength",info.enhPearl=pearl);
            mat.SetFloat("_EnhEdgeStrength",info.enhEdge=edge);
        }

        public void ApplyCrystal()
        {
            bool candidate=q.foilCandidate;
            bool silver=candidate && q.silverTarget && q.rank==5;
            int mode=0;
            mat.SetFloat("_TimeParam", q.time);
            mat.SetFloat("_FoilCandidate", candidate && q.rank>=3 && q.rank<=4 ? 1f : 0f);
            mat.SetFloat("_CrystalMode", mode);
            mat.SetFloat("_SilverTarget", silver ? 1f : 0f);
            mat.SetFloat("_CrystalStrength", q.crystalStrength);
            mat.SetFloat("_CrystalDensity", q.crystalDensity);
            mat.SetFloat("_CrystalSpectrum", q.crystalSpectrum);
            mat.SetFloat("_CrystalMetal", q.crystalMetal);
            mat.SetFloat("_CrystalParticle", q.crystalParticle);
            if(info==null) return;
            info.time=q.time;
            info.crystalMode=mode;
            info.silverTarget=silver;
            info.foilCandidate=candidate && q.rank>=3;
            info.timeDrive=q.timeDrive;
            info.crystalStrength=q.crystalStrength;
            info.crystalDensity=q.crystalDensity;
            info.crystalSpectrum=q.crystalSpectrum;
            info.crystalMetal=q.crystalMetal;
            info.crystalParticle=q.crystalParticle;
            info.renderMode=silver ? "ASSET SILVER CANDIDATE" : "0.1.58 BASELINE";
        }

        public void AdjustCrystal(bool candidate,int mode,float strength,float density,float spectrum,float metal,float particle)
        {
            q.foilCandidate=candidate;
            q.crystalMode=mode;
            q.crystalStrength=strength;
            q.crystalDensity=density;
            q.crystalSpectrum=spectrum;
            q.crystalMetal=metal;
            q.crystalParticle=particle;
            ApplyCrystal();
        }

        public Vector2 ToLocal(Vector2 offset)
        {
            // Invert the current orthographic projection before applying the game's
            // Rect.Contains and hover smoothing, as in ScreenPointToLocalPointInRectangle.
            var t=face.rectTransform;
            var n=t.forward;
            var point=new Vector3(offset.x,offset.y,-(n.x*offset.x+n.y*offset.y)/n.z);
            return Quaternion.Inverse(t.localRotation)*point;
        }

        public void SetTime(float time) { q.time=time; mat.SetFloat("_TimeParam", time); if(info!=null) info.time=time; }
        public float GetFloat(string name) => mat.GetFloat(name);

        public Vector3 Draw(Vector2 tilt, float hover=1)
        {
            if(q.rank==0) tilt=Vector2.zero;
            float x=Mathf.Clamp(tilt.x,-1f,1f), y=Mathf.Clamp(tilt.y,-1f,1f);
            var angles=Contract.Step(face.rectTransform.rect,Vector2.zero,0,ref hover,ref x,ref y);
            face.rectTransform.localEulerAngles=angles;
            mat.SetVector("_Tilt",new Vector4(x,y,0,0));
            mat.SetFloat("_TimeParam", q.time);
            face.SetMaterialDirty();
            Canvas.ForceUpdateCanvases();
            var old=ShaderUtil.allowAsyncCompilation;
            try {
                ShaderUtil.allowAsyncCompilation=false;
                var gpuTimer=System.Diagnostics.Stopwatch.StartNew();
                camera.Render();
                GL.Flush();
                gpuTimer.Stop();
                if(info!=null) info.gpuDrawMs=(float)gpuTimer.Elapsed.TotalMilliseconds;
                if(ShaderUtil.ShaderHasError(face.materialForRendering.shader) || face.canvasRenderer.materialCount==0)
                    throw new Exception("GPU draw failed");
            } finally { ShaderUtil.allowAsyncCompilation=old; }
            return angles;
        }

        public void Save(string name, Vector2 tilt, string directory=null)
        {
            directory=directory??q.output;
            var frame=new Frame { name=name, tilt=q.rank==0?Vector2.zero:tilt, rotation=Draw(tilt),
                path=Path.Combine(directory,name+".png"), time=q.time };
            var old=RenderTexture.active;
            var pixels=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=rt;
                pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);
                pixels.Apply(false);
                var center=(Color32)pixels.GetPixel(rt.width/2,rt.height/2);
                var background=(Color32)pixels.GetPixel(0,0);
                if((!q.cardOnly && center.Equals(background) && background.Equals((Color32)pixels.GetPixel(rt.width/2,rt.height/3))) ||
                   (center.r==255 && center.g==0 && center.b==255))
                    throw new Exception("Empty or invalid card draw");
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(frame.path,pixels.EncodeToPNG());
                if(q.sheet || q.compareFoil)
                {
                    var on=pixels.GetPixels32();
                    if(q.sheet)
                    {
                        if(!sheet) sheet=Own(new Texture2D(rt.width*2,rt.height*2,TextureFormat.RGBA32,false));
                        int n=info.frames.Count;
                        sheet.SetPixels32((n%2)*rt.width,(1-n/2)*rt.height,rt.width,rt.height,on);
                        if(n==3)
                        {
                            sheet.Apply(false);
                            info.sheet=Path.Combine(directory,"sheet.png");
                            File.WriteAllBytes(info.sheet,sheet.EncodeToPNG());
                        }
                    }
                    if(q.compareFoil)
                    {
                        try
                        {
                            mat.SetFloat("_FoilStrength",0);
                            Draw(tilt);
                            RenderTexture.active=rt;
                            pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);
                            pixels.Apply(false);
                            File.WriteAllBytes(Path.Combine(directory,name+"-off.png"),pixels.EncodeToPNG());
                            measurements.Add(name,info,on,pixels.GetPixels32(),face.rectTransform.localRotation);
                        }
                        finally { mat.SetFloat("_FoilStrength",info.strength); }
                        if(!q.suite || info.frames.Count==3)
                        {
                            info.analysis=Path.Combine(directory,"analysis.json");
                            File.WriteAllText(info.analysis,JsonUtility.ToJson(measurements,true));
                        }
                    }
                }
                info.frames.Add(frame);
            }
            finally { RenderTexture.active=old; Object.DestroyImmediate(pixels); }
        }
        public void Dispose()
        {
            if(scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            foreach(var o in owned) if(o) Object.DestroyImmediate(o);
            owned.Clear();
        }
    }
}
