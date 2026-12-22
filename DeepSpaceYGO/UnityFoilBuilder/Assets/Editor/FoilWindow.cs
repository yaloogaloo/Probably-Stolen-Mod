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
        string stamp, error, saved;
        double last;
        float hover;
        Vector2 scroll;
        Rect left,right;
        static readonly string[] Views={"Config","0  Final","1  UV","2  Structure","3  Mask",
            "4  Tilt","5  Weight","6  Foil source","7  Contribution","8  Legacy stroke","9  Stroke","10  Silver"};
        [MenuItem("Tools/DeepSpaceYGO/Foil Workbench")]
        static void Open() => OpenJob(Request.Default());
        internal static Result ActiveInfo => GetWindow<FoilWindow>().b.info;
        internal static void OpenJob(Request job)
        {
            var w=GetWindow<FoilWindow>("Foil Workbench");
            w.minSize=new Vector2(640,520);
            w.q=job;
            w.compare=!string.IsNullOrEmpty(job.candidate);
            w.mouse=false;
            w.Show();
            w.Reload();
            if(w.error!=null) throw new InvalidOperationException(w.error);
        }
        void OnEnable()
        {
            wantsMouseMove=true;
            if(q==null) q=Request.Default();
            stamp=null;
        }
        void OnDisable() { Release(); }
        void Release() { a?.Dispose(); b?.Dispose(); a=b=null; }

        string Stamp()
        {
            string value=AssetDatabase.GetAssetDependencyHash(Render.MatPath).ToString();
            foreach(string f in new[]{q.card,q.tuning,q.candidate,Path.Combine(Contract.Root,"YgoFoilFx.cs"),
                                        Path.Combine(Contract.Root,"FoilTuning.cs")})
                if(!string.IsNullOrEmpty(f)) value+=":"+File.GetLastWriteTimeUtc(f).Ticks;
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
            a?.Draw(tilt,mouse?hover:1);
            b.Draw(tilt,mouse?hover:1);
        }

        void Update()
        {
            double now=EditorApplication.timeSinceStartup;
            if(!mouse || b==null || now-last<1.0/40) return;
            float dt=Mathf.Min(.1f,(float)(now-last));
            last=now;
            PointerStep(dt,mouseOverWindow==this);
        }
        void PointerStep(float dt,bool inside)
        {
            Rect bounds=compare && left.Contains(pointer)?left:right;
            var local=b.ToLocal(new Vector2(pointer.x-bounds.center.x,bounds.center.y-pointer.y));
            if(!inside) local=new Vector2(-99999,0);
            var prev=new Vector3(q.x,q.y,hover);
            Contract.Step(new Rect(-bounds.size*.5f,bounds.size),local,dt,ref hover,ref q.x,ref q.y);
            if((prev-new Vector3(q.x,q.y,hover)).sqrMagnitude<1e-10f) return;
            Draw();
            Repaint();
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
            GUILayout.BeginArea(new Rect(10,10,230,position.height-20));
            scroll=EditorGUILayout.BeginScrollView(scroll);
            EditorGUI.BeginChangeCheck();
            FileField("Card",ref q.card,"");
            FileField("Config",ref q.tuning,"json");
            FileField("Foil V3 candidate",ref q.candidate,"png");
            if(GUILayout.Button("Reset inputs")){q=Request.Default();GUI.changed=true;}
            q.rank=EditorGUILayout.IntSlider("Rank",q.rank,0,7);
            if(q.rank<5) { q.candidate=""; if(q.view>0) q.view=0; }
            if(q.rank!=5 && q.view>7) q.view=0;
            q.view=EditorGUILayout.Popup(q.view+1,Views)-1;
            compare=GUILayout.Toggle(compare,"A/B   ·   Project / Preview");
            bool changed=EditorGUI.EndChangeCheck();
            if(GUILayout.Button("Reload from disk") || changed) Reload();
            if(error!=null) EditorGUILayout.HelpBox(error,MessageType.Error);
            if(b!=null)
            {
                EditorGUI.BeginChangeCheck();
                mouse=GUILayout.Toggle(mouse,"Mouse tilt   ·   Space to freeze");
                if(Event.current.type==EventType.KeyDown && Event.current.keyCode==KeyCode.Space)
                { mouse=!mouse; Event.current.Use(); GUI.changed=true; }
                EditorGUI.BeginDisabledGroup(mouse);
                q.x=EditorGUILayout.Slider("Tilt X",q.x,-1,1);
                q.y=EditorGUILayout.Slider("Tilt Y",q.y,-1,1);
                EditorGUI.EndDisabledGroup();
                var v=b.info;
                if(v.rank>=5)
                {
                    GUILayout.Label("Preview only",EditorStyles.boldLabel);
                    float strength=EditorGUILayout.Slider("Strength",v.strength,0,2);
                    float tiling=EditorGUILayout.Slider("Tiling",v.tiling,0,12);
                    float rainbow=EditorGUILayout.Slider("Rainbow",v.rainbow,0,2);
                    float rest=EditorGUILayout.Slider("Rest mix",v.restMix,0,1);
                    b.Adjust(strength,tiling,rainbow,rest);
                }
                if(EditorGUI.EndChangeCheck()) Draw();
                if(GUILayout.Button("Save fixed pose PNG")) Save();
                if(saved!=null && GUILayout.Button("Show output")) EditorUtility.RevealInFinder(saved);
                GUILayout.Label(v.gpu+"\n"+v.width+" × "+v.height+"   "+v.colorSpace,EditorStyles.wordWrappedMiniLabel);
            }
            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
            if(b==null) return;
            float w=(position.width-260)/(compare?2:1);
            if(compare) left=Panel(a,new Rect(250,8,w-4,position.height-16),"A    PROJECT");
            right=Panel(b,new Rect(250+(compare?w:0),8,w-4,position.height-16),"B    PREVIEW");
        }
    }
}
