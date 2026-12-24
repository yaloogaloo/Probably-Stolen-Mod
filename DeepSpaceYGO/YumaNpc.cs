using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        internal const string YumaSpriteKey = "deep_space_ygo.yuma";
        internal const string YumaPortraitPath = "Textures/npc/yuma_tsukumo.png";
        private Texture2D yumaTexture;
        private Sprite yumaSprite;

        internal Sprite YumaSprite => yumaSprite;

        internal static bool IsYumaVisit(StoreClient client, Visit visit) =>
            visit?.role == Role.Citizen ||
            client?.identifier == "deep_space_ygo.visit.Citizen";

        internal void BindYumaSprite()
        {
            if (!enabled || string.IsNullOrEmpty(id)) return;
            if (yumaSprite == null)
            {
                Texture2D texture = null;
                try
                {
                    var bytes = ModHelper.ReadModFileBytes(id, YumaPortraitPath);
                    if (!CardImages.HasImageHeader(bytes))
                    {
                        log.Warning("九十九游马立绘缺失。");
                        return;
                    }
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(texture, bytes, true))
                    {
                        log.Warning("九十九游马立绘无法解码。");
                        UnityEngine.Object.Destroy(texture);
                        return;
                    }
                    if (texture.width != 288 || texture.height != 211)
                        log.Warning($"九十九游马立绘尺寸 {texture.width}x{texture.height}，合同为 288x211。");
                    texture.name = YumaPortraitPath;
                    texture.filterMode = FilterMode.Point;
                    texture.wrapMode = TextureWrapMode.Clamp;
                    yumaTexture = texture;
                    yumaSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                        new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
                    yumaSprite.name = YumaSpriteKey;
                }
                catch (System.Exception ex)
                {
                    log.Error("九十九游马立绘注册失败: " + ex.Message);
                    if (texture != null && texture != yumaTexture) UnityEngine.Object.Destroy(texture);
                    return;
                }
            }
            var dict = SpriteDict.Instance;
            if (dict?.spriteDictionary != null && yumaSprite != null)
                dict.spriteDictionary[YumaSpriteKey] = yumaSprite;
        }

        internal void ClearYumaSprite()
        {
            var dict = SpriteDict.Instance;
            if (dict?.spriteDictionary != null)
                dict.spriteDictionary.Remove(YumaSpriteKey);
            if (yumaSprite != null) UnityEngine.Object.Destroy(yumaSprite);
            if (yumaTexture != null) UnityEngine.Object.Destroy(yumaTexture);
            yumaSprite = null;
            yumaTexture = null;
        }

        internal void ApplyYumaIdentity(StoreClient client, Visit visit, bool refreshGreeting)
        {
            if (client == null || !IsYumaVisit(client, visit)) return;
            client.displayName = Visit.Title(Role.Citizen);
            BindYumaSprite();
            if (yumaSprite == null) return;
            client.spriteName = YumaSpriteKey;
            if (client.possibleSprites == null) client.possibleSprites = new List<string>();
            else client.possibleSprites.Clear();
            if (refreshGreeting && !client.isMainDialogueStarted)
            {
                client.mainDialogue = new Dialogue().SetText(client.displayName,
                    dialogues.FormatBuyer(visit?.budget ?? client.GetBudget(), Role.Citizen,
                        SeriesLabel(visit?.favorite))).SetEndAction(() => { });
            }
        }
    }

    [HarmonyPatch(typeof(SpriteDict), nameof(SpriteDict.GetSprite))]
    internal static class YumaSpriteLookup
    {
        private static void Prefix()
        {
            Entry.Active?.BindYumaSprite();
            Entry.Active?.BindYugiSprite();
        }

        private static void Postfix(string key, ref Sprite __result)
        {
            if (key != Entry.YumaSpriteKey) return;
            var sprite = Entry.Active?.YumaSprite;
            if (sprite != null) __result = sprite;
        }
    }

    [HarmonyPatch(typeof(SpriteDict), "InitializeDictionary")]
    internal static class YumaSpriteDictInit
    {
        private static void Postfix()
        {
            Entry.Active?.BindYumaSprite();
            Entry.Active?.BindYugiSprite();
        }
    }
}
