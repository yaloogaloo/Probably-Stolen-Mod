using System;
using System.Collections.Generic;

namespace DeepSpaceTCG
{
    internal static class CardImages
    {
        internal static IEnumerable<string> Paths(Card card)
        {
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const string folder="Textures/cards/";
            var mapped=card.TexturePath.Replace('\\','/');
            if (mapped.Length!=0)
            {
                if (!mapped.StartsWith("Textures/",StringComparison.OrdinalIgnoreCase))
                    mapped=folder+mapped;
                if (Valid(mapped) && seen.Add(mapped)) yield return mapped;
            }
            foreach (var ext in new[]{".png",".jpg",".jpeg"})
            {
                var path=folder+card.Id+ext;
                if (Valid(path) && seen.Add(path)) yield return path;
            }
        }

        // UVs use a bottom-left origin. These two product sheets have a separate logo at left.
        // Match their bytes, not the filename or resolution of future replacement covers.
        internal static (float x,float y,float w,float h) Frame(byte[] bytes,int width,int height,bool pack)
        {
            uint hash=2166136261;
            foreach(byte b in bytes) hash=unchecked((hash^b)*16777619);
            if(pack && hash==0x71ee95e3 && width==296 && height==348)
                return (123f/296,0,173f/296,1);
            if(!pack && hash==0x47cfb6a6 && width==480 && height==360)
                return (146f/480,138f/360,220f/480,165f/360);
            float ratio=(pack?.5f:4f/3f)*height/width;
            float w=Math.Min(1,ratio),h=Math.Min(1,1/ratio);
            return ((1-w)/2,(1-h)/2,w,h);
        }

        internal static bool Valid(string path)
        {
            if(path.Contains(":") || path.Contains("..") || path.Contains("//") || path.Contains("\\")) return false;
            return path.EndsWith(".png",StringComparison.OrdinalIgnoreCase) ||
                   path.EndsWith(".jpg",StringComparison.OrdinalIgnoreCase) ||
                   path.EndsWith(".jpeg",StringComparison.OrdinalIgnoreCase);
        }

        internal static bool HasImageHeader(byte[] bytes) => bytes!=null && bytes.Length>=8 &&
            ((bytes[0]==137 && bytes[1]==80 && bytes[2]==78 && bytes[3]==71 &&
              bytes[4]==13 && bytes[5]==10 && bytes[6]==26 && bytes[7]==10) ||
             (bytes[0]==255 && bytes[1]==216 && bytes[2]==255));

        internal static (float width,float height) Fit(int width,int height,float boxWidth,float boxHeight)
        {
            float scale=Math.Min(boxWidth/width,boxHeight/height);
            return (width*scale,height*scale);
        }
    }
}
