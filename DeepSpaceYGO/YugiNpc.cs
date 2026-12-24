using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        internal const string YugiSpriteKey = "deep_space_ygo.yugi";
        internal const string YugiPortraitPath = "Textures/npcs/yugi_muto.png";
        private Texture2D yugiTexture;
        private Sprite yugiSprite;
        private string lastYugiCue;

        internal Sprite YugiSprite => yugiSprite;

        internal static bool IsYugiVisit(StoreClient client, Visit visit) =>
            visit?.role == Role.Yugi ||
            client?.identifier == "deep_space_ygo.visit.Yugi";

        internal Card ResolveKaibaCard(GameItem item)
        {
            var card = ResolveCard(item);
            if (card == null || pool == null || league == null) return card;
            return league.StatusOf(card, pool) == Status.Banned ? null : card;
        }

        internal bool IsBannedCard(GameItem item)
        {
            var card = ResolveCard(item);
            return card != null && pool != null && league != null &&
                   league.StatusOf(card, pool) == Status.Banned;
        }

        internal void BindYugiSprite()
        {
            if (!enabled || string.IsNullOrEmpty(id)) return;
            if (yugiSprite == null)
            {
                Texture2D texture = null;
                try
                {
                    var bytes = ModHelper.ReadModFileBytes(id, YugiPortraitPath);
                    if (!CardImages.HasImageHeader(bytes))
                    {
                        log.Warning("武藤游戏立绘缺失。");
                        return;
                    }
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(texture, bytes, true))
                    {
                        log.Warning("武藤游戏立绘无法解码。");
                        UnityEngine.Object.Destroy(texture);
                        return;
                    }
                    if (texture.width != 288 || texture.height != 211)
                        log.Warning($"武藤游戏立绘尺寸 {texture.width}x{texture.height}，合同为 288x211。");
                    texture.name = YugiPortraitPath;
                    texture.filterMode = FilterMode.Point;
                    texture.wrapMode = TextureWrapMode.Clamp;
                    yugiTexture = texture;
                    yugiSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                        new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
                    yugiSprite.name = YugiSpriteKey;
                }
                catch (System.Exception ex)
                {
                    log.Error("武藤游戏立绘注册失败: " + ex.Message);
                    if (texture != null && texture != yugiTexture) UnityEngine.Object.Destroy(texture);
                    return;
                }
            }
            var dict = SpriteDict.Instance;
            if (dict?.spriteDictionary != null && yugiSprite != null)
                dict.spriteDictionary[YugiSpriteKey] = yugiSprite;
        }

        internal void ClearYugiSprite()
        {
            var dict = SpriteDict.Instance;
            if (dict?.spriteDictionary != null)
                dict.spriteDictionary.Remove(YugiSpriteKey);
            if (yugiSprite != null) UnityEngine.Object.Destroy(yugiSprite);
            if (yugiTexture != null) UnityEngine.Object.Destroy(yugiTexture);
            yugiSprite = null;
            yugiTexture = null;
            lastYugiCue = null;
        }

        internal void ApplyYugiIdentity(StoreClient client, Visit visit, bool refreshGreeting)
        {
            if (client == null || !IsYugiVisit(client, visit)) return;
            client.displayName = Visit.Title(Role.Yugi);
            BindYugiSprite();
            if (yugiSprite == null) return;
            client.spriteName = YugiSpriteKey;
            if (client.possibleSprites == null) client.possibleSprites = new List<string>();
            else client.possibleSprites.Clear();
            if (refreshGreeting && !client.isMainDialogueStarted)
            {
                client.mainDialogue = new Dialogue().SetText(client.displayName,
                    dialogues.FormatBuyer(visit?.budget ?? client.GetBudget(), Role.Yugi,
                        SeriesLabel(visit?.favorite))).SetEndAction(() => { });
            }
        }

        internal string YugiOfferLine(GameItem item)
        {
            if (item == null) return dialogues.yugi_noncard;
            if (item.identifier == Market.Pack || ResolveCard(item) == null) return dialogues.yugi_noncard;
            if (IsBannedCard(item)) return dialogues.yugi_banned;
            var card = ResolveCard(item);
            if (card != null && archetypes != null && archetypes.Belongs(card.Id, Visit.DarkMagicianSeries))
                return dialogues.yugi_dark_magician;
            return dialogues.yugi_normal;
        }

        internal void CueYugi(StoreClient client, string key, string line, bool speak)
        {
            if (client == null || !IsYugiVisit(client, profiles.TryGetValue(client, out var visit) ? visit : null))
                return;
            var ui = NegociationUIManager.Instance;
            var frame = ui == null ? null : AccessTools.Field(typeof(NegociationUIManager), "frame")?.GetValue(ui) as NegotiationTabletFrame;
            if (frame?.clientSubtitle != null)
            {
                frame.clientSubtitle.text = line;
                frame.clientSubtitle.gameObject.SetActive(true);
            }
            if (!speak || lastYugiCue == key) return;
            lastYugiCue = key;
            DialogUIManager.Instance?.StartDialogue(
                new Dialogue().SetText(client.displayName, line).SetEndAction(() => { }), false);
        }

        internal string YugiDealLineText => dialogues.yugi_deal;
        internal string YugiByeLineText => dialogues.yugi_bye;
    }

    [HarmonyPatch(typeof(SpriteDict), nameof(SpriteDict.GetSprite))]
    internal static class YugiSpriteLookup
    {
        private static void Prefix()
        {
            Entry.Active?.BindYumaSprite();
            Entry.Active?.BindYugiSprite();
        }

        private static void Postfix(string key, ref Sprite __result)
        {
            if (key != Entry.YugiSpriteKey) return;
            var sprite = Entry.Active?.YugiSprite;
            if (sprite != null) __result = sprite;
        }
    }

    [HarmonyPatch(typeof(SpriteDict), "InitializeDictionary")]
    internal static class YugiSpriteDictInit
    {
        private static void Postfix() => Entry.Active?.BindYugiSprite();
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.PlacedItemForBuying))]
    internal static class YugiPlacedItem
    {
        private static void Postfix(GameItem __0)
        {
            var entry = Entry.Active;
            var client = PlayerStore.HasInstance
                ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()
                : null;
            if (entry == null || client == null) return;
            entry.CueYugi(client, "offer:" + (__0?.identifier ?? ""), entry.YugiOfferLine(__0), true);
        }
    }

    [HarmonyPatch(typeof(StoreClient), nameof(StoreClient.IsClientRefusingItem))]
    internal static class YugiRefuseItem
    {
        private static void Postfix(StoreClient __instance, GameItem __0, bool __result)
        {
            if (!__result) return;
            var entry = Entry.Active;
            if (entry == null) return;
            entry.CueYugi(__instance, "refuse:" + (__0?.identifier ?? ""), entry.YugiOfferLine(__0), true);
        }
    }

    [HarmonyPatch(typeof(NegociationUIManager), "PlayAcceptDealDialogueOnce")]
    internal static class YugiDealLine
    {
        private static void Postfix(StoreClient __0)
        {
            var entry = Entry.Active;
            if (entry != null) entry.CueYugi(__0, "deal", entry.YugiDealLineText, false);
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.DismissCurrentClient))]
    internal static class YugiFarewell
    {
        private static void Prefix()
        {
            var entry = Entry.Active;
            var client = PlayerStore.HasInstance
                ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()
                : null;
            if (entry == null || client == null) return;
            entry.CueYugi(client, "bye", entry.YugiByeLineText, true);
        }
    }
}
