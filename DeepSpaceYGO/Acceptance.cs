using System;
using System.Collections.Generic;

namespace DeepSpaceYGO
{
    // 验收后删除或关闭 temp_test_mode。删除开关文件也必须恢复正式模式。
    internal static class Acceptance
    {
        internal static bool Enabled(string csv) =>
            csv?.Trim().TrimStart('\uFEFF').Replace("\r","")=="temp_test_mode\ntrue";
        internal static int Price(bool test,int regular) => test ? 1 : regular;
        // slots.csv tracks slots.release.csv (ppm=1e6). slots.test.csv is debug-only via Data/dev_test.csv.
        // Release pack weights:
        // 1–3: 平卡 only
        // 4: 939360,55000,5000,600,40,0,0,0
        // 5: 877303,105000,15000,2400,260,35,1,1  (红碎/金碎极稀)
        internal static string Slots(bool test) => test ? "Data/slots.test.csv" : "Data/slots.csv";
    }

    internal static class Intro
    {
        // The native client manager serves index zero. Move only our opening group.
        internal static void Order<T>(List<T> queue,bool skip,T mentor,T gift,T merchant) where T:class
        {
            int next=0;
            void First(T visitor)
            {
                if(visitor!=null && queue.Remove(visitor)) queue.Insert(next++,visitor);
            }
            if(!skip) First(mentor);
            First(gift);
            First(merchant);
        }

        // intro.album.v1 used 3 for delivered and 2 for pending auto-delivery.
        // A pending legacy save must still meet the mentor before receiving anything.
        internal static bool AlreadyReceived(int legacy,bool marked,bool owned) =>
            legacy==3 || marked || owned;

        internal static bool Complete(bool started,bool binder,bool note,bool lucky=true) =>
            binder && (!started || (note && lucky));

        internal static bool NeedsVisit(int day,bool started,bool done,bool binder) =>
            day>=1 && !started && !done && !binder;

        internal static void Deliver(bool started,bool done,bool binder,bool note,
            Func<bool> giveBinder,Action markBinder,Func<bool> giveNote,Action markNote,
            Func<bool> giveLucky=null,Action markLucky=null,bool lucky=true)
        {
            if(!started || done) return;
            if(!binder && giveBinder()) markBinder();
            if(!note && giveNote()) markNote();
            if(giveLucky!=null && !lucky && giveLucky()) markLucky();
        }
    }
}
