using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilWorkbench
{
    // Statistics only. Both inputs are final RGB8 readbacks from the same GPU camera.
    [Serializable] internal sealed class FoilMeasurements
    {
        public string method="View 0 on minus strength=0. RGB8. ArtRect UV grid, top-left first. Bright: delta luma >= 24. Hue: positive RGB delta, neutral if spread < 12. Change fractions refer to all art samples.";
        public string[] bins={"neutral","red","yellow","green","cyan","blue","magenta"};
        public int gridWidth,gridHeight;
        [Serializable] public class Pose
        {
            public string name;
            public Vector3 meanAbsRGB;
            public float brightFraction,newBright,lostBright,brightIoU;
            public int[] brightByHue=new int[7];
            public float[] brightMap8x8=new float[64];
        }
        public List<Pose> poses=new List<Pose>();
        [NonSerialized] bool[] reference;

        public void Add(string name,Result info,Color32[] on,Color32[] off,Quaternion rotation)
        {
            var art=info.artRect;
            Vector2 size=info.cardPixels;
            gridWidth=8*Mathf.Max(1,Mathf.FloorToInt(size.x*(art.z-art.x)/8));
            gridHeight=8*Mathf.Max(1,Mathf.FloorToInt(size.y*(art.w-art.y)/8));
            int count=gridWidth*gridHeight;
            bool first=reference==null;
            if(first) reference=new bool[count];
            var p=new Pose {name=name};
            int bright=0,added=0,lost=0,both=0;
            // Reproject the same card locations into each frame. Do not compare
            // screen positions: the physical rotation would move the underlying art.
            for(int y=0;y<gridHeight;y++)
            for(int x=0;x<gridWidth;x++)
            {
                float u=Mathf.Lerp(art.x,art.z,(x+.5f)/gridWidth);
                float v=Mathf.Lerp(art.w,art.y,(y+.5f)/gridHeight);
                Vector3 offset=rotation*new Vector3((u-.5f)*size.x,(v-.5f)*size.y,0);
                int sx=Mathf.FloorToInt(info.width*.5f+offset.x);
                int sy=Mathf.FloorToInt(info.height*.5f+offset.y);
                if(sx<0 || sy<0 || sx>=info.width || sy>=info.height)
                    throw new InvalidOperationException("ArtRect outside capture");
                int i=sy*info.width+sx, j=y*gridWidth+x;
                int r=on[i].r-off[i].r,g=on[i].g-off[i].g,b=on[i].b-off[i].b;
                p.meanAbsRGB+=new Vector3(Math.Abs(r),Math.Abs(g),Math.Abs(b));
                bool lit=.2126f*r+.7152f*g+.0722f*b>=24;
                if(first) reference[j]=lit;
                if(lit)
                {
                    bright++;
                    if(reference[j]) both++; else added++;
                    int cell=(y*8/gridHeight)*8+x*8/gridWidth;
                    p.brightMap8x8[cell]++;
                    Color c=new Color(Math.Max(0,r),Math.Max(0,g),Math.Max(0,b))/255f;
                    Color.RGBToHSV(c,out float hue,out float saturation,out float value);
                    int bin=saturation*value*255f<12 ? 0 : 1+Mathf.FloorToInt(hue*6+.5f)%6;
                    p.brightByHue[bin]++;
                }
                else if(reference[j]) lost++;
            }
            p.meanAbsRGB/=count;
            p.brightFraction=(float)bright/count;
            p.newBright=(float)added/count;
            p.lostBright=(float)lost/count;
            p.brightIoU=bright+lost==0 ? -1 : (float)both/(bright+lost);
            for(int k=0;k<64;k++) p.brightMap8x8[k]*=64f/count;
            poses.Add(p);
        }
    }
}
