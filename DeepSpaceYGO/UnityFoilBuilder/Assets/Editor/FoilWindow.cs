using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FoilWorkbench
{
    internal sealed class FoilWindow : EditorWindow
    {
        [SerializeField] Request q;
        [SerializeField] bool compare, mouse;
        Render a,b;
        Texture2D[] gifFrames;
        string stamp, error, saved;
        double last;
        float hover;
        Vector2 scroll;
        Rect left,right,mid;
        static readonly string[] Views={"Config","0  Final","1  UV","2  Structure","3  Mask",
            "4  Tilt","5  Weight","6  Foil source","7  Contribution","8  Legacy stroke","9  Stroke","10  Silver"};
        [MenuItem("Tools/DeepSpaceYGO/Foil Workbench")]
        static void Open() => OpenJob(Request.Default());
        internal static Result ActiveInfo => GetWindow<FoilWindow>().b.info;
        internal static void OpenJob(Request job)
        {
            var w=GetWindow<FoilWindow>("Foil Workbench");
            w.minSize=new Vector2(980,600);
            w.position=new Rect(0,0,1500,820);
            w.q=job ?? Request.Default();
            if(w.q.rank<=0) w.q.rank=5;
            w.q.foilCandidate=true;
            w.q.crystalMode=0;
            w.q.silverTarget=w.q.rank==5;
            w.q.timeDrive=true;
            w.q.x=Mathf.Clamp(w.q.x,-1f,1f);
            w.q.y=Mathf.Clamp(w.q.y,-1f,1f);
            w.compare=true;
            w.mouse=true;
            w.Show();
            w.Reload();
            if(w.error!=null) throw new InvalidOperationException(w.error);
        }
        void OnEnable()
        {
            wantsMouseMove=true;
            if(q==null) q=Request.Default();
            stamp=null;
            EditorApplication.update-=Tick;
            EditorApplication.update+=Tick;
        }
        void OnDisable()
        {
            EditorApplication.update-=Tick;
            Release();
        }
        void Release() { a?.Dispose(); b?.Dispose(); a=b=null; }
        void LoadGif()
        {
            if(gifFrames!=null) return;
            string dir=Path.Combine(Contract.Root,"logs/foil-silver-target/reference-frames");
            gifFrames=new Texture2D[12];
            for(int i=0;i<12;i++)
            {
                string path=Path.Combine(dir,"frame_"+i.ToString("00")+".png");
                var tex=new Texture2D(2,2,TextureFormat.RGBA32,false);
                if(File.Exists(path) && tex.LoadImage(File.ReadAllBytes(path),false)) gifFrames[i]=tex;
            }
        }
        Texture2D GifFrame()
        {
            LoadGif();
            if(gifFrames==null || gifFrames[0]==null) return null;
            int i=Mathf.FloorToInt(q.time/0.12f)%12;
            if(i<0) i+=12;
            return gifFrames[i];
        }

        string Stamp()
        {
            string value=AssetDatabase.GetAssetDependencyHash(Render.MatPath).ToString();
            foreach(string f in new[]{q.card,q.tuning,q.candidate,Path.Combine(Contract.Root,"YgoFoilFx.cs"),
                                        Path.Combine(Contract.Root,"FoilTuning.cs"),
                                        "Assets/Shaders/YgoFoilUI.shader","Assets/Shaders/FoilCrystal.cginc",
                                        "Assets/Shaders/FoilV4.cginc","Assets/Shaders/FoilEnhance.cginc",
                                        "Assets/Shaders/FoilSilverTarget.cginc"})
                if(!string.IsNullOrEmpty(f) && File.Exists(f.StartsWith("Assets/")?Path.Combine(Application.dataPath,f.Substring(7)):f))
                    value+=":"+File.GetLastWriteTimeUtc(f.StartsWith("Assets/")?Path.Combine(Application.dataPath,f.Substring(7)):f).Ticks;
            return value;
        }
        void OnInspectorUpdate()
        {
            if(!EditorApplication.isCompiling && !EditorApplication.isUpdating && stamp!=Stamp()) Reload();
        }
        void Reload()
        {
            Release();
            stamp=Stamp();
            error=saved=null;
            try
            {
                b=new Render();
                b.Init(q);
                if(compare)
                {
                    var baseline=JsonUtility.FromJson<Request>(JsonUtility.ToJson(q));
                    baseline.candidate="";
                    baseline.tuning=Request.Default().tuning;
                    baseline.foilCandidate=false;
                    baseline.crystalMode=0;
                    baseline.silverTarget=false;
                    baseline.timeDrive=q.timeDrive;
                    if(q.view<0) baseline.view=b.info.view;
                    a=new Render();
                    a.Init(baseline);
                }
                Draw();
            }
            catch(Exception ex) { Release(); error=ex.GetBaseException().Message; }
            Repaint();
        }
        void Draw()
        {
            var tilt=new Vector2(q.x,q.y);
            a?.SetTime(q.time);
            b.SetTime(q.time);
            a?.Draw(tilt,mouse?hover:1);
            b.Draw(tilt,mouse?hover:1);
        }

        void Update() => Tick();
        void Tick()
        {
            double now=EditorApplication.timeSinceStartup;
            if(b==null || now-last<1.0/40) return;
            float dt=Mathf.Min(.1f,(float)(now-last));
            last=now;
            q.x=Mathf.Clamp(q.x,-1f,1f);
            q.y=Mathf.Clamp(q.y,-1f,1f);
            bool moved=false;
            if(q.timeDrive)
            {
                q.time+=dt;
                moved=true;
            }
            if(mouse) moved|=PointerStep(dt,mouseOverWindow==this);
            if(!moved) return;
            Draw();
            Repaint();
        }
        bool PointerStep(float dt,bool inside)
        {
            Rect bounds=compare && left.Contains(pointer)?left:right;
            var local=b.ToLocal(new Vector2(pointer.x-bounds.center.x,bounds.center.y-pointer.y));
            if(!inside) local=new Vector2(-99999,0);
            var prev=new Vector3(q.x,q.y,hover);
            Contract.Step(new Rect(-bounds.size*.5f,bounds.size),local,dt,ref hover,ref q.x,ref q.y);
            return (prev-new Vector3(q.x,q.y,hover)).sqrMagnitude>=1e-10f;
        }
        Vector2 pointer;
        void FileField(string label,ref string path,string ext)
        {
            EditorGUILayout.LabelField(label,EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(string.IsNullOrEmpty(path)?"(default)":Path.GetFileName(path),EditorStyles.miniLabel);
            if(GUILayout.Button("…",GUILayout.Width(32)))
            {
                string p=EditorUtility.OpenFilePanel(label,Contract.Root,ext);
                if(p.Length>0){path=p;GUI.changed=true;}
            }
            EditorGUILayout.EndHorizontal();
        }
        void Save()
        {
            mouse=false;
            Draw();
            saved=Path.Combine(string.IsNullOrEmpty(q.output)?Path.Combine(Contract.Root,"logs/foil-workbench"):q.output,
                               DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            foreach(var instance in new[]{a,b})
            {
                if(instance==null) continue;
                string name=instance==a?"baseline":"preview";
                instance.info.frames.Clear();
                instance.Save(name,new Vector2(q.x,q.y),saved);
                instance.info.exitCode=0;
                instance.info.status="rendered";
                File.WriteAllText(Path.Combine(saved,name+".json"),JsonUtility.ToJson(instance.info,true));
            }
        }
        Rect Panel(Render r,Rect area,string title)
        {
            GUI.Label(area,title,EditorStyles.boldLabel);
            area.y+=24; area.height-=24;
            float s=Mathf.Min(area.width/q.width,area.height/q.height);
            var bounds=new Rect(area.center-new Vector2(q.width,q.height)*s*.5f,new Vector2(q.width,q.height)*s);
            GUI.DrawTexture(bounds,r.rt,ScaleMode.StretchToFill,false);
            return new Rect(bounds.center-r.info.cardPixels*s*.5f,r.info.cardPixels*s);
        }
        void OnGUI()
        {
            pointer=Event.current.mousePosition;
            GUILayout.BeginArea(new Rect(8,8,220,position.height-16));
            scroll=EditorGUILayout.BeginScrollView(scroll);
            if(b!=null)
            {
                var live=b.info;
                GUILayout.Label("Live material",EditorStyles.boldLabel);
                GUILayout.Label(
                    live.shader+"\n"+
                    "C  "+live.renderMode+"\n"+
                    "_SilverTarget  "+b.GetFloat("_SilverTarget").ToString("0")+"\n"+
                    "_CrystalMode  "+b.GetFloat("_CrystalMode").ToString("0")+"\n"+
                    "_TimeParam  "+b.GetFloat("_TimeParam").ToString("0.00")+"\n"+
                    live.gpu+"   "+live.width+" × "+live.height,
                    EditorStyles.wordWrappedMiniLabel);
                GUILayout.Space(6);
            }
            EditorGUI.BeginChangeCheck();
            FileField("Card",ref q.card,"");
            FileField("Config",ref q.tuning,"json");
            FileField("Foil V3 candidate",ref q.candidate,"png");
            if(GUILayout.Button("Reset inputs")){q=Request.Default();GUI.changed=true;}
            q.rank=EditorGUILayout.IntSlider("Rank",q.rank,0,7);
            if(q.rank<5) { q.candidate=""; if(q.view>0) q.view=0; }
            if(q.rank!=5 && q.view>7) q.view=0;
            q.view=EditorGUILayout.Popup(q.view+1,Views)-1;
            compare=GUILayout.Toggle(compare,"A/B/C   ·   baseline / GIF / silver");
            bool changed=EditorGUI.EndChangeCheck();
            if(GUILayout.Button("Reload from disk") || changed) Reload();
            if(error!=null) EditorGUILayout.HelpBox(error,MessageType.Error);
            if(b!=null)
            {
                EditorGUI.BeginChangeCheck();
                mouse=GUILayout.Toggle(mouse,"Mouse tilt   ·   Space to freeze");
                q.timeDrive=GUILayout.Toggle(q.timeDrive,"Time drive   ·   _TimeParam");
                if(Event.current.type==EventType.KeyDown && Event.current.keyCode==KeyCode.Space)
                { mouse=!mouse; Event.current.Use(); GUI.changed=true; }
                EditorGUI.BeginDisabledGroup(mouse);
                q.x=Mathf.Clamp(EditorGUILayout.Slider("Tilt X",q.x,-1,1),-1f,1f);
                q.y=Mathf.Clamp(EditorGUILayout.Slider("Tilt Y",q.y,-1,1),-1f,1f);
                EditorGUI.EndDisabledGroup();
                if(q.timeDrive) EditorGUILayout.LabelField("_TimeParam",q.time.ToString("0.00"));
                else q.time=EditorGUILayout.Slider("_TimeParam",q.time,0f,8f);
                var v=b.info;
                GUILayout.Space(6);
                GUILayout.Label("Silver Target",EditorStyles.boldLabel);
                bool candidate=EditorGUILayout.Toggle("Candidate Enabled",q.foilCandidate);
                bool silver=q.silverTarget;
                if(q.rank==5) silver=EditorGUILayout.Toggle("_SilverTarget",q.silverTarget);
                if(EditorGUI.EndChangeCheck())
                {
                    q.foilCandidate=candidate;
                    q.silverTarget=silver && q.rank==5;
                    q.crystalMode=0;
                    b.AdjustCrystal(candidate,0,q.crystalStrength,q.crystalDensity,q.crystalSpectrum,q.crystalMetal,q.crystalParticle);
                    b.ApplyCrystal();
                    Draw();
                }
                if(q.rank>=5)
                {
                    EditorGUI.BeginChangeCheck();
                    GUILayout.Label("Preview only",EditorStyles.boldLabel);
                    float foilStrength=EditorGUILayout.Slider("Strength",v.strength,0,2);
                    float tiling=EditorGUILayout.Slider("Tiling",v.tiling,0,12);
                    float rainbow=EditorGUILayout.Slider("Rainbow",v.rainbow,0,2);
                    float rest=EditorGUILayout.Slider("Rest mix",v.restMix,0,1);
                    if(EditorGUI.EndChangeCheck()) { b.Adjust(foilStrength,tiling,rainbow,rest); Draw(); }
                }
                if(GUILayout.Button("Save fixed pose PNG")) Save();
                if(saved!=null && GUILayout.Button("Show output")) EditorUtility.RevealInFinder(saved);
            }
            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
            if(b==null) return;
            int panels=compare && q.rank==5 ? 3 : (compare?2:1);
            float origin=236;
            float ppp=Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
            float viewW=EditorGUIUtility.currentViewWidth / ppp;
            float w=Mathf.Max(120,(viewW-origin-8)/panels);
            if(compare) left=Panel(a,new Rect(origin,8,w-4,position.height-16),"A   0.1.60 BASELINE");
            if(compare && q.rank==5)
            {
                mid=new Rect(origin+w,8,w-4,position.height-16);
                GUI.Label(mid,"B   TARGET GIF",EditorStyles.boldLabel);
                var gif=GifFrame();
                if(gif!=null)
                {
                    var area=new Rect(mid.x,mid.y+24,mid.width,mid.height-24);
                    float s=Mathf.Min(area.width/gif.width,area.height/gif.height);
                    var bounds=new Rect(area.center-new Vector2(gif.width,gif.height)*s*.5f,new Vector2(gif.width,gif.height)*s);
                    GUI.DrawTexture(bounds,gif,ScaleMode.StretchToFill,false);
                }
            }
            right=Panel(b,new Rect(origin+(compare?w:0)+((compare && q.rank==5)?w:0),8,w-4,position.height-16),
                q.silverTarget && q.rank==5 ? "C   ASSET SILVER CANDIDATE" : "C   0.1.60 BASELINE");
            if(GUI.Button(new Rect(origin, position.height-28, 220, 22), "Upstream port A/B/C/D"))
                UpstreamPortWindow.Open();
        }
    }
}
