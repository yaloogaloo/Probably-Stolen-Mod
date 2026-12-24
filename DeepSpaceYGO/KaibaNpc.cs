using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        internal const string KaibaId = "deep_space_ygo.kaiba";
        internal const string KaibaSpriteKey = "deep_space_ygo.kaiba";
        private Texture2D kaibaTexture;
        private Sprite kaibaSprite;
        private bool kaibaSettling;

        internal Sprite KaibaSprite => kaibaSprite;

        internal void BindKaibaSprite()
        {
            if (!enabled || string.IsNullOrEmpty(id)) return;
            if (kaibaSprite == null)
            {
                Texture2D texture = null;
                try
                {
                    var bytes = ModHelper.ReadModFileBytes(id, "Textures/npc/kaiba.png");
                    if (!CardImages.HasImageHeader(bytes))
                    {
                        log.Warning("海马濑人立绘缺失。");
                        return;
                    }
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(texture, bytes, true))
                    {
                        log.Warning("海马濑人立绘无法解码。");
                        UnityEngine.Object.Destroy(texture);
                        return;
                    }
                    if (texture.width != 288 || texture.height != 211)
                        log.Warning($"海马濑人立绘尺寸 {texture.width}x{texture.height}，合同为 288x211。");
                    texture.name = "Textures/npc/kaiba.png";
                    texture.filterMode = FilterMode.Point;
                    texture.wrapMode = TextureWrapMode.Clamp;
                    kaibaTexture = texture;
                    kaibaSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                        new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
                    kaibaSprite.name = KaibaSpriteKey;
                }
                catch (System.Exception ex)
                {
                    log.Error("海马濑人立绘注册失败: " + ex.Message);
                    if (texture != null && texture != kaibaTexture) UnityEngine.Object.Destroy(texture);
                    return;
                }
            }
            var dict = SpriteDict.Instance;
            if (dict?.spriteDictionary != null && kaibaSprite != null)
                dict.spriteDictionary[KaibaSpriteKey] = kaibaSprite;
        }

        internal void ClearKaibaSprite()
        {
            var dict = SpriteDict.Instance;
            if (dict?.spriteDictionary != null)
                dict.spriteDictionary.Remove(KaibaSpriteKey);
            if (kaibaSprite != null) UnityEngine.Object.Destroy(kaibaSprite);
            if (kaibaTexture != null) UnityEngine.Object.Destroy(kaibaTexture);
            kaibaSprite = null;
            kaibaTexture = null;
        }

        private StoreClient MakeKaiba() => MakeKaiba(Visit.Create(Role.Kaiba, pool, random, archetypes));

        internal StoreClient MakeKaibaFromSave()
        {
            var order = league?.agenda?.visits?.FirstOrDefault(v => v?.role == Role.Kaiba)
                ?? Visit.Create(Role.Kaiba, pool, random, archetypes);
            return MakeKaiba(order);
        }

        internal bool TryGetKaibaOrder(out Visit order)
        {
            order = null;
            var client = PlayerStore.HasInstance
                ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()
                : null;
            return client?.identifier == KaibaId && profiles.TryGetValue(client, out order);
        }

        internal void ShowKaibaStatus(Visit order)
        {
            if (order == null) return;
            string text = KaibaOrder.StatusText(order, TableCards().Select(ResolveKaibaCard));
            var ui = NegociationUIManager.Instance;
            var frame = ui == null ? null : AccessTools.Field(typeof(NegociationUIManager), "frame")?.GetValue(ui) as NegotiationTabletFrame;
            if (frame?.clientSubtitle != null)
            {
                frame.clientSubtitle.text = text;
                frame.clientSubtitle.gameObject.SetActive(true);
            }
            log.Log(text);
        }

        private StoreClient MakeKaiba(Visit order)
        {
            BindKaibaSprite();
            var visitor = CreateUpperKaibaTemplate();
            visitor.identifier = KaibaId;
            visitor.AddTag(visitor.identifier);
            visitor.displayName = "海马濑人";
            visitor.clientFaction = UpperFaction;
            visitor.spriteName = KaibaSpriteKey;
            if (visitor.possibleSprites == null) visitor.possibleSprites = new List<string>();
            else visitor.possibleSprites.Clear();
            ModHelper.SetClientSource(visitor, id);
            ConfigureKaiba(visitor, order ?? Visit.Create(Role.Kaiba, pool, random, archetypes));
            return visitor;
        }

        internal void ConfigureKaiba(StoreClient client, Visit order)
        {
            client.clientBuyingTagList.Clear();
            client.clientBuyingTagList.Add(Category);
            client.clientBuyingIdList.Clear();
            client.useClientBudget = false;
            client.SetClientBudget(order.budget);
            client.isRequireVariety = false;
            client.mainDialogue = KaibaDialogue(client.displayName, order);
            client.tryInterceptDismiss = () => InterceptKaibaDismiss(client, order);
            profiles[client] = order;
        }

        private Dialogue KaibaDialogue(string speaker, Visit order)
        {
            var first = new Dialogue().SetText(speaker, dialogues.FormatKaibaPay(order.budget));
            var second = new Dialogue().SetText(speaker, dialogues.FormatKaibaMonster(order.atkNeed));
            first.nextDialogue = second;
            if (KaibaOrder.NeedsExtra(order))
            {
                var extra = new Dialogue().SetText(speaker, dialogues.FormatKaibaExtra(order.extraType, order.extraCount));
                second.nextDialogue = extra;
            }
            return first;
        }

        private bool InterceptKaibaDismiss(StoreClient client, Visit order)
        {
            if (order == null || order.orderDone) return true;
            var line = new Dialogue().SetText(client.displayName, dialogues.kaiba_fail)
                .SetEndAction(() =>
                {
                    if (PlayerStore.HasInstance &&
                        PlayerStore.Instance.currentClientInstance?.GetClientBlueprint() == client)
                        PlayerStore.Instance.DismissCurrentClient(true, true, true);
                });
            DialogUIManager.Instance?.StartDialogue(line, false);
            return false;
        }

        internal bool KaibaAccepts(GameItem item)
        {
            var client = PlayerStore.HasInstance
                ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()
                : null;
            if (client?.identifier != KaibaId || !profiles.TryGetValue(client, out var order) || order.orderDone)
                return false;
            var table = TableCards();
            var selected = KaibaOrder.Select(table, ResolveKaibaCard, order);
            if (selected.Contains(item)) return true;
            var card = ResolveKaibaCard(item);
            if (card == null) return false;
            bool hasMonster = selected.Any(i => KaibaOrder.QualifiesMonster(ResolveKaibaCard(i), order));
            int extras = selected.Count(i => KaibaOrder.QualifiesExtra(ResolveKaibaCard(i), order));
            if (!hasMonster && KaibaOrder.QualifiesMonster(card, order)) return true;
            return KaibaOrder.NeedsExtra(order) && extras < order.extraCount && KaibaOrder.QualifiesExtra(card, order);
        }

        internal List<GameItem> TableCards()
        {
            var list = new List<GameItem>();
            var back = EmporiumEntry.Instance?.backInvinvElement;
            if (back?.childItems == null) return list;
            foreach (var item in back.childItems)
                if (item != null) list.Add(item);
            return list;
        }

        internal bool TryCompleteKaiba()
        {
            if (kaibaSettling || !PlayerStore.HasInstance) return false;
            var client = PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
            if (client?.identifier != KaibaId || !profiles.TryGetValue(client, out var order) || order.orderDone)
                return false;
            var table = TableCards();
            var selected = KaibaOrder.Select(table, ResolveKaibaCard, order);
            if (!KaibaOrder.Satisfied(selected.Select(ResolveKaibaCard), order)) return false;
            kaibaSettling = true;
            try
            {
                foreach (var item in selected)
                {
                    if (item == null || !GeneralHelper.IsItemOwned(item)) return false;
                }
                foreach (var item in selected)
                    PlayerStore.Instance.SellItem(item);
                ModHelper.AddCredit(order.budget, false);
                order.orderDone = true;
                SaveLeague();
                client.CompleteBusiness();
                var ui = NegociationUIManager.Instance;
                ui?.RefreshUI();
                AccessTools.Method(typeof(NegociationUIManager), "PlayAcceptDealDialogueOnce")
                    ?.Invoke(ui, new object[] { client });
                return true;
            }
            finally { kaibaSettling = false; }
        }

        private void ForceKaiba()
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance.storeClientManager == null)
            {
                Report("商店尚未就绪。");
                return;
            }
            var manager = PlayerStore.Instance.storeClientManager;
            var queue = manager.GetClientStack();
            if (RentClosed(queue))
            {
                Report("原版队列未接收该访客。");
                return;
            }
            BindKaibaSprite();
            if (kaibaSprite == null)
            {
                Report("海马濑人立绘尚未就绪。");
                return;
            }
            if (HasKaiba(queue))
            {
                Report("海马濑人已在访客队列中。");
                return;
            }
            var visit = Visit.Create(Role.Kaiba, pool, random, archetypes);
            if (league?.agenda != null && (league.agenda.visits == null ||
                !league.agenda.visits.Any(v => v?.role == Role.Kaiba)))
            {
                var visits = (league.agenda.visits ?? Array.Empty<Visit>()).ToList();
                visits.Add(visit);
                league.agenda.visits = visits.ToArray();
                SaveLeague();
            }
            bool added = Queue(manager, visit, true);
            Report(added ? "海马濑人已排在下一位，当前交易不会中断。" : "原版队列未接收该访客。");
        }
    }

    [HarmonyPatch(typeof(SpriteDict), nameof(SpriteDict.GetSprite))]
    internal static class KaibaSpriteLookup
    {
        private static void Prefix()
        {
            Entry.Active?.BindKaibaSprite();
        }

        private static void Postfix(string key, ref Sprite __result)
        {
            if (key != Entry.KaibaSpriteKey) return;
            var sprite = Entry.Active?.KaibaSprite;
            if (sprite != null) __result = sprite;
        }
    }

    [HarmonyPatch(typeof(SpriteDict), "InitializeDictionary")]
    internal static class KaibaSpriteDictInit
    {
        private static void Postfix() => Entry.Active?.BindKaibaSprite();
    }

    [HarmonyPatch(typeof(NegociationUIManager), "SellMultiple")]
    internal static class KaibaSellMultiple
    {
        private static bool Prefix(List<GameItem> __0)
        {
            var entry = Entry.Active;
            if (entry == null) return true;
            var client = PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint();
            if (client?.identifier != Entry.KaibaId) return true;
            entry.TryCompleteKaiba();
            return false;
        }
    }

    [HarmonyPatch(typeof(NegociationUIManager), "TrySellItem")]
    internal static class KaibaTrySell
    {
        private static bool Prefix()
        {
            var entry = Entry.Active;
            if (entry == null) return true;
            var client = PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint();
            if (client?.identifier != Entry.KaibaId) return true;
            entry.TryCompleteKaiba();
            return false;
        }
    }

    [HarmonyPatch(typeof(NegociationUIManager), "GetMultiSellValue")]
    internal static class KaibaOfferTotal
    {
        private static void Postfix(ref int __result)
        {
            var entry = Entry.Active;
            var client = PlayerStore.HasInstance
                ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()
                : null;
            if (entry == null || client?.identifier != Entry.KaibaId) return;
            if (!entry.TryGetKaibaOrder(out var order) || order.orderDone) { __result = 0; return; }
            var selected = KaibaOrder.Select(entry.TableCards(), entry.ResolveKaibaCard, order);
            __result = KaibaOrder.Satisfied(selected.Select(entry.ResolveKaibaCard), order) ? order.budget : 0;
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.CanSellThisItem), new[] { typeof(GameItem), typeof(bool) })]
    internal static class KaibaCanSell
    {
        private static void Postfix(GameItem __0, ref bool __result)
        {
            var entry = Entry.Active;
            var client = PlayerStore.HasInstance
                ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()
                : null;
            if (entry == null || client?.identifier != Entry.KaibaId) return;
            if (!entry.TryGetKaibaOrder(out var order) || order.orderDone) { __result = false; return; }
            var selected = KaibaOrder.Select(entry.TableCards(), entry.ResolveKaibaCard, order);
            __result = selected.Contains(__0) && KaibaOrder.Satisfied(selected.Select(entry.ResolveKaibaCard), order);
        }
    }

    [HarmonyPatch(typeof(GameItem), nameof(GameItem.GetNegociatedValue))]
    internal static class KaibaCardQuote
    {
        private static void Postfix(ref long __result)
        {
            var client = PlayerStore.HasInstance
                ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()
                : null;
            if (client?.identifier == Entry.KaibaId) __result = 0;
        }
    }

    [HarmonyPatch(typeof(NegociationUIManager), "RefreshClientHeader")]
    internal static class KaibaHeader
    {
        private static void Postfix(StoreClient __0)
        {
            var entry = Entry.Active;
            if (entry == null || __0?.identifier != Entry.KaibaId) return;
            if (!entry.TryGetKaibaOrder(out var order)) return;
            entry.ShowKaibaStatus(order);
        }
    }
}
