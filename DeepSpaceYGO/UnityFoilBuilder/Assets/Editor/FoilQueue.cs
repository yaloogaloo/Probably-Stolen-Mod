using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FoilWorkbench
{
    [InitializeOnLoad]
    public static class Queue
    {
        static string Dir => Contract.Cache;
        static double next;
        static bool busy;
        static bool Dedicated => SessionState.GetBool("Foil.Headless",false);
        static Queue()
        {
            EditorApplication.update+=Poll;
            EditorApplication.quitting+=()=>File.Delete(Path.Combine(Dir,"editor.pid"));
        }

        public static void Run()
        {
            var args=Environment.GetCommandLineArgs();
            string path=args[Array.IndexOf(args,"-foilJob")+1];
            SessionState.SetBool("Foil.Headless",args.Contains("-foilStay"));
            int code=Execute(path);
            if(Application.isBatchMode && (!Dedicated || code!=0)) EditorApplication.Exit(code);
        }

        static void Poll()
        {
            if(busy || (Application.isBatchMode && !Dedicated) || EditorApplication.timeSinceStartup<next ||
                EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            next=EditorApplication.timeSinceStartup+.3;
            Directory.CreateDirectory(Dir);
            string pid=Path.Combine(Dir,"editor.pid");
            if(!File.Exists(pid)) File.WriteAllText(pid,System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
            var job=Directory.GetFiles(Dir,"*.queued").OrderBy(File.GetCreationTimeUtc).FirstOrDefault();
            if(job==null) return;
            string active=Path.ChangeExtension(job,"active");
            File.Move(job,active);
            Execute(active);
        }

        static int Execute(string job)
        {
            busy=true;
            Result result=new Result();
            bool stop=false;
            try
            {
                var q=JsonUtility.FromJson<Request>(File.ReadAllText(job));
                if(q.action=="stop")
                {
                    if(!Dedicated) throw new Exception("Refusing to close an interactive Unity Editor");
                    stop=true;
                }
                else
                {
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    if(q.action=="open")
                    {
                        if(Application.isBatchMode) throw new Exception("Stop the batch worker with -StopResident before -Open.");
                        FoilWindow.OpenJob(q);
                        result=FoilWindow.ActiveInfo;
                    }
                    else using(var render=new Render())
                    {
                        render.Init(q);
                        result=render.info;
                        if(q.motion)
                        {
                            float[] times={0f,0.55f,1.10f,1.65f};
                            for(int i=0;i<times.Length;i++)
                            {
                                render.SetTime(times[i]);
                                render.Save("rest-t"+i,Vector2.zero);
                            }
                            render.SetTime(1.10f);
                            render.Save("tilt",new Vector2(q.x,q.y));
                            render.SetTime(0.35f);
                            render.Save("combo-a",new Vector2(q.x*0.45f,q.y*0.20f));
                            render.SetTime(1.40f);
                            render.Save("combo-b",new Vector2(q.x,q.y));
                        }
                        else if(q.suite)
                        {
                            render.Save("center",Vector2.zero);
                            render.Save("horizontal",new Vector2(q.x,0));
                            render.Save("vertical",new Vector2(0,q.y));
                            render.Save("diagonal",new Vector2(q.x,q.y));
                        }
                        else render.Save("pose",new Vector2(q.x,q.y));

                    }
                }
                result.exitCode=0;
                result.status=stop?"stopping":q.action=="open"?"opened":"rendered";
                if(result.status=="rendered")
                    File.WriteAllText(Path.Combine(q.output,"result.json"),JsonUtility.ToJson(result,true));
            }
            catch(Exception e)
            {
                result.exitCode=1;
                result.status="error";
                result.error=e.GetBaseException().Message;
                Debug.LogException(e);
            }
            finally
            {
                busy=false;
                File.WriteAllText(job+".tmp",JsonUtility.ToJson(result));
                File.Move(job+".tmp",Path.ChangeExtension(job,"done"));
                File.Delete(job);
            }
            if(stop) EditorApplication.Exit(0);
            return result.exitCode;
        }
    }
}
