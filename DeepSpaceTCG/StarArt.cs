using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepSpaceTCG
{
    // File-backed art cache. The radial mask is used only for light, never as a card.
    internal sealed class StarArt
    {
        private readonly Dictionary<string, Texture2D> pictures = new Dictionary<string, Texture2D>();
        private readonly Dictionary<string,Sprite> faces=new Dictionary<string,Sprite>();
        public bool HasFace(Card card) => card != null && (faces.ContainsKey(card.Id) || pictures.ContainsKey(card.Id));
        public bool FaceLoaded(Card card) =>
            card != null && pictures.TryGetValue(card.Id, out var tex) && tex != null;
        public bool FaceFailed(Card card) =>
            card != null && pictures.ContainsKey(card.Id) && pictures[card.Id] == null;
        public void RetryFace(Card card)
        {
            if (card == null || string.IsNullOrEmpty(card.Id)) return;
            if (faces.TryGetValue(card.Id, out var sprite))
            {
                if (sprite != null) UnityEngine.Object.Destroy(sprite);
                faces.Remove(card.Id);
            }
            if (pictures.TryGetValue(card.Id, out var tex) && tex == null)
                pictures.Remove(card.Id);
        }
        public Sprite FaceSprite(Card card)
        {
            if(card==null) return null;
            if(faces.TryGetValue(card.Id,out var sprite)) return sprite;
            var tex=Picture(card);
            return faces[card.Id]=tex==null ? null : Sprite.Create(tex,new Rect(0,0,tex.width,tex.height),
                new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
        }
        Sprite backSprite;
        public Sprite BackSprite()
        {
            if(backSprite!=null) return backSprite;
            var tex=CardBack();
            return tex==null ? null : backSprite=Sprite.Create(tex,new Rect(0,0,tex.width,tex.height),
                new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
        }

        internal readonly Dictionary<string,Expansion> Expansions=new Dictionary<string,Expansion>();
        private string modId;
        public void Bind(string id) => modId=id;

        // Only request pictures for visible cards. A missing picture is a normal state.
        public Texture2D Picture(Card card, bool readable = false)
        {
            if(card==null || modId==null) return null;
            return Load(readable ? card.Id + "@r" : card.Id, CardImages.Paths(card), readable,card.Expansion);
        }

        // The custom covers are independent from all card IDs. Only local files are decoded.
        public static readonly string[] PackSkins = { "pack_01", "pack_02", "pack_03", "pack_04", "pack_05", "pack_06", "pack_07", "pack_08" };
        public Rect PackFrame { get; private set; }
        public Rect AlbumFrame { get; private set; }
        public Texture2D Wrapper() => Load("@pack",new[]{"Textures/booster_pack.png"},true);
        public Texture2D CardBack()
        {
            const string key="@card_back";
            if(pictures.TryGetValue(key,out var cached)) return cached;
            var tex=Load(key,new[]{"Textures/card_back.png"},true);
            if(tex==null) return null;
            // Round only the cached texture, preserving any existing transparent corners.
            int w=tex.width,h=tex.height;
            int radius=Mathf.RoundToInt(Math.Min(w,h)*.045f);
            var pixels=tex.GetPixels32();
            for(int y=0;y<radius;y++)
            for(int x=0;x<radius;x++)
            {
                float dx=radius-x-.5f,dy=radius-y-.5f;
                float a=Mathf.Clamp01(radius+.5f-Mathf.Sqrt(dx*dx+dy*dy));
                void Fade(int index) => pixels[index].a=(byte)(pixels[index].a*a);
                Fade(y*w+x);
                Fade(y*w+w-1-x);
                Fade((h-1-y)*w+x);
                Fade((h-y)*w-1-x);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false,false);
            return tex;
        }
        public Texture2D Arena()=>Load("@arena",new[]{"Textures/duel_arena.png"},true);
        public Texture2D DeckCase()
        {
            var tex=Load("@case",new[]{"Textures/deck_case.png"},true);
            if(tex!=null) tex.filterMode=FilterMode.Point;
            return tex;
        }
        public Texture2D Spread()=>Load("@spread",new[]{"Textures/binder_spread.png"});
        public Texture2D AlbumCover() => Load("@album",new[]{"Textures/album_cover.png"},true);
        public Texture2D FoilToken() => Load("@foil_token",new[]{"Textures/Items/foil_token.png"},true);
        public Texture2D PackSkin(string skin)
        {
            if (string.IsNullOrEmpty(skin)) return Wrapper();
            if(Expansions.TryGetValue(skin,out var e)) return Load("@"+skin,new[]{e.Cover},true,e) ?? Wrapper();
            return Load("@" + skin, new[] { "Textures/packs/" + skin + ".png", "Textures/booster_pack.png" }, true) ?? Wrapper();
        }

        private Texture2D Load(string key,IEnumerable<string> paths,bool readable=false,Expansion source=null)
        {
            if(pictures.TryGetValue(key,out var found)) return found;
            foreach(var path in paths)
            {
                Texture2D texture=null;
                try
                {
                    var bytes=source!=null ? source.Image(path) : ModHelper.ReadModFileBytes(modId,path);
                    if(!CardImages.HasImageHeader(bytes)) continue;
                    texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
                    if(ImageConversion.LoadImage(texture,bytes,!readable))
                    {
                        if(readable && key!="@card_back" && key!="@case")
                        {
                            var area=CardImages.Frame(bytes,texture.width,texture.height,key=="@pack" || key.StartsWith("@pack_"));
                            var rect=new Rect(area.x,area.y,area.w,area.h);
                            if(key=="@album") AlbumFrame=rect; else PackFrame=rect;
                        }
                        texture.name=path;
                        texture.filterMode=FilterMode.Bilinear;
                        return pictures[key]=texture;
                    }
                }
                catch(Exception ex) { Debug.LogWarning($"[DeepSpaceTCG] {path} {ex.Message}"); }
                if(texture!=null) UnityEngine.Object.Destroy(texture);
            }
            return pictures[key]=null;
        }
        private Texture2D glow;
        public Texture2D Glow()
        {
            if(glow!=null) return glow;
            const int size=128;
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float dx=(x-63.5f)/64,dy=(y-63.5f)/64;
                float a=Mathf.Clamp01(1-dx*dx-dy*dy);
                pixels[y*size+x]=new Color(1,1,1,a*a);
            }
            glow=new Texture2D(size,size,TextureFormat.RGBA32,false);
            glow.SetPixels32(pixels);
            glow.Apply(false,true);
            return glow;
        }
        public Texture2D CachedPack(string skin) =>
            pictures.TryGetValue("@"+skin,out var tex) ? tex : null;
        public void Clear(bool keepPacks=false)
        {
            foreach(var face in faces.Values) if(face!=null) UnityEngine.Object.Destroy(face);
            faces.Clear();
            if(backSprite!=null) UnityEngine.Object.Destroy(backSprite);
            backSprite=null;
            foreach(var key in new List<string>(pictures.Keys))
            {
                if(keepPacks && (key.StartsWith("@pack",StringComparison.Ordinal) || key=="@premium_pack" || key=="@sr_pack" || key=="@foil_token" || key=="@arena")) continue;
                if(pictures[key]!=null) UnityEngine.Object.Destroy(pictures[key]);
                pictures.Remove(key);
            }
            if(glow!=null) UnityEngine.Object.Destroy(glow);
            glow=null;
        }
    }
}
