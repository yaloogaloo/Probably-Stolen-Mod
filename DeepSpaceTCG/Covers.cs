using System;
using UnityEngine;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        private Sprite BuildPaddedSprite(Texture2D source, int targetW, int targetH, float ppu, bool cropFrame = false, Rect frame = default, int padX = 2, int padY = 2)
        {
            if (source == null) return null;
            var tex = new Texture2D(targetW, targetH, TextureFormat.RGBA32, false);
            var pixels = new Color32[targetW * targetH];
            int innerW = Math.Max(1, targetW - 2 * padX);
            int innerH = Math.Max(1, targetH - 2 * padY);

            float srcW = cropFrame ? frame.width * source.width : source.width;
            float srcH = cropFrame ? frame.height * source.height : source.height;
            float scale = Math.Min(innerW / Math.Max(1f, srcW), innerH / Math.Max(1f, srcH));
            int drawW = Math.Max(1, Mathf.RoundToInt(srcW * scale));
            int drawH = Math.Max(1, Mathf.RoundToInt(srcH * scale));
            int offX = (targetW - drawW) / 2;
            int offY = (targetH - drawH) / 2;

            float fx = cropFrame ? frame.x : 0f, fy = cropFrame ? frame.y : 0f;
            float fw = cropFrame ? frame.width : 1f, fh = cropFrame ? frame.height : 1f;

            for (int y = 0; y < drawH; y++)
            for (int x = 0; x < drawW; x++)
            {
                Color sum = Color.clear;
                for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                {
                    float u = (x + (i + 0.5f) * 0.5f) / drawW;
                    float v = (y + (j + 0.5f) * 0.5f) / drawH;
                    sum += source.GetPixelBilinear(fx + u * fw, fy + v * fh);
                }
                pixels[(offY + y) * targetW + (offX + x)] = sum * 0.25f;
            }
            tex.SetPixels32(pixels);
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply(false, false);
            return Sprite.Create(tex, new Rect(0, 0, targetW, targetH), new Vector2(0.5f, 0.5f), ppu);
        }

        private Sprite BuildPackSprite(Texture2D source, int targetW, int targetH, float ppu)
        {
            if (source == null) return null;
            Rect frame = new Rect(0f, 0f, 1f, 1f);
            bool crop = false;
            try
            {
                int sw = source.width, sh = source.height;
                var src = source.GetPixels32();
                int minX = sw, maxX = -1, minY = sh, maxY = -1;
                int[] colCount = new int[sw];
                for (int y = 0; y < sh; y++)
                {
                    int rowOff = y * sw;
                    for (int x = 0; x < sw; x++)
                    {
                        if (src[rowOff + x].a <= 24) continue;
                        colCount[x]++;
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
                if (maxX > minX && maxY > minY)
                {
                    // If a wide product image has a transparent gap separating a small left emblem from the main vertical pack, crop to the main pack.
                    if ((float)(maxX - minX + 1) / (maxY - minY + 1) > 0.72f)
                    {
                        int gapX = -1;
                        int scanStart = minX + (maxX - minX) / 6;
                        int scanEnd = minX + (maxX - minX) * 3 / 5;
                        for (int x = scanEnd; x >= scanStart; x--)
                            if (colCount[x] == 0) { gapX = x; break; }
                        if (gapX > minX)
                        {
                            int rightMinX = gapX + 1;
                            while (rightMinX < maxX && colCount[rightMinX] == 0) rightMinX++;
                            if (maxX - rightMinX + 1 >= (maxY - minY + 1) * 0.35f)
                                minX = rightMinX;
                        }
                    }
                    frame = new Rect((float)minX / sw, (float)minY / sh, (float)(maxX - minX + 1) / sw, (float)(maxY - minY + 1) / sh);
                    crop = true;
                }
            }
            catch (Exception) { }
            // Proportional scale inside 128x192 with 6px top/bottom margin (180/192 = 93.75% height) and centered left/right transparent margins.
            return BuildPaddedSprite(source, targetW, targetH, ppu, crop, frame, padX: 4, padY: 6);
        }

        private void RefreshCovers(LoadedMod mod)
        {
            if (mod == null) return;
            float basePpu = 100f;
            if (mod.Sprites.TryGetValue("card_C", out var cardSp) && cardSp != null)
                basePpu = cardSp.pixelsPerUnit;

            // Native cell = 16px @ ppu=100. 4x supersample => 2x3 = 128x192 @ ppu*4, 4x3 = 256x192 @ ppu*4.
            float hiPpu = basePpu * 4f;
            // The mod loader assigns 100 PPU regardless of the PNG resolution.
            if (mod.Sprites.TryGetValue("lucky_card", out var lucky) && lucky != null &&
                lucky.rect.width == 192 && lucky.rect.height == 128 && lucky.pixelsPerUnit != hiPpu)
                mod.Sprites["lucky_card"] = Sprite.Create(lucky.texture, lucky.rect,
                    new Vector2(.5f,.5f), hiPpu, 0, SpriteMeshType.FullRect);
            // Fit the existing 80x64 artwork into a native 3x2 slot at 16 pixels/cell.
            var scene=art.Arena();
            if(scene!=null)
            {
                scene.filterMode=FilterMode.Point;
                mod.Sprites["duel_arena"]=Sprite.Create(scene,new Rect(0,0,scene.width,scene.height),
                    new Vector2(.5f,.5f),100f*scene.width/960f);
            }
            // 3x supersample (144x96 @ basePpu*3) preserves crisp Pokeball/card outlines on 3x2 slot,
            // while allocating an independent Texture2D immune to StarArt.Clear().
            var boxSprite=BuildPaddedSprite(art.DeckCase(),144,96,basePpu*3f,padX:0,padY:0);
            if(boxSprite!=null) mod.Sprites[DeckSprite]=boxSprite;
            int loadedPacks = 0;
            try
            {
                var defTex = art.PackSkin("pack_01");
                if (defTex != null)
                {
                    var sp = BuildPackSprite(defTex, 128, 192, hiPpu);
                    if (sp != null) mod.Sprites["booster"] = sp;
                }
            }
            catch (Exception ex) { log.Error($"TCG booster: {ex.Message}"); }
            foreach (string skin in System.Linq.Enumerable.Concat(StarArt.PackSkins,art.Expansions.Keys))
            {
                try
                {
                    var tex = art.PackSkin(skin);
                    if (tex != null)
                    {
                        var sp = BuildPackSprite(tex, 128, 192, hiPpu);
                        if (sp != null) { mod.Sprites[skin] = sp; loadedPacks++; }
                    }
                }
                catch (Exception ex) { log.Error($"TCG pack skin {skin}: {ex.Message}"); }
            }
            try
            {
                var premTex = art.PackSkin("premium_pack");
                if (premTex != null)
                {
                    var sp = BuildPackSprite(premTex, 128, 192, hiPpu);
                    if (sp != null) mod.Sprites["premium_pack"] = sp;
                }
            }
            catch (Exception ex) { log.Error($"TCG premium_pack: {ex.Message}"); }
            try
            {
                var srTex = art.PackSkin("sr_pack");
                if (srTex != null)
                {
                    var sp = BuildPackSprite(srTex, 128, 192, hiPpu);
                    if (sp != null) mod.Sprites["sr_pack"] = sp;
                }
            }
            catch (Exception ex) { log.Error($"TCG sr_pack: {ex.Message}"); }
            try
            {
                var tokTex = art.FoilToken();
                if (tokTex != null)
                {
                    var sp = BuildPaddedSprite(tokTex, 128, 128, hiPpu, padX: 4, padY: 4);
                    if (sp != null) mod.Sprites["foil_token"] = sp;
                }
            }
            catch (Exception ex) { log.Error($"TCG foil_token: {ex.Message}"); }
            try
            {
                var backTex = art.CardBack();
                if (backTex != null)
                {
                    var sp = backTex.isReadable ? BuildPaddedSprite(backTex, 128, 192, hiPpu) : null;
                    if (sp == null)
                        sp = Sprite.Create(backTex, new Rect(0, 0, backTex.width, backTex.height),
                            new Vector2(.5f, .5f), hiPpu, 0, SpriteMeshType.FullRect);
                    if (sp != null) mod.Sprites["card_back"] = sp;
                }
            }
            catch (Exception ex) { log.Error($"TCG card_back: {ex.Message}"); }
            bool albumOk = false;
            try
            {
                var albumTex = art.AlbumCover();
                if (albumTex != null)
                {
                    var sp = BuildPaddedSprite(albumTex, 256, 192, hiPpu);
                    if (sp != null) { mod.Sprites["album"] = sp; albumOk = true; }
                }
            }
            catch (Exception ex) { log.Error($"TCG album cover: {ex.Message}"); }
            log.Log($"TCG 封面就绪：{loadedPacks}/{StarArt.PackSkins.Length+art.Expansions.Count} 款卡包皮肤 + 卡册封面={albumOk} (basePpu={basePpu}, hiPpu={hiPpu})");
        }

        internal string EnsureCardItemSprite(Card card)
        {
            if (card == null || ModLoader.Mods == null) return "card_C";
            try
            {
                string key = "card_art_" + card.Id;
                var mod = ModLoader.Mods.Find(m => m.Manifest.ID == id);
                if (mod == null) return "card_C";
                if (mod.Sprites.ContainsKey(key)) return key;
                var tex = art.Picture(card, readable: true);
                if (tex == null) return "card_C";
                float ppu = 100f;
                if (mod.Sprites.TryGetValue("booster", out var baseSp) && baseSp != null) ppu = baseSp.pixelsPerUnit;
                // If booster was already replaced at hiPpu (400), reuse directly; otherwise 4x
                float cardPpu = ppu >= 250f ? ppu : ppu * 4f;
                var sp = BuildPaddedSprite(tex, 128, 192, cardPpu);
                if (sp != null) { mod.Sprites[key] = sp; return key; }
            }
            catch (Exception) { }
            return "card_C";
        }
    }
}
