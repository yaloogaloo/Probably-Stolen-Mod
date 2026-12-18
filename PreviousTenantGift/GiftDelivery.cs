using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;

namespace PreviousTenantGift
{
    internal static class GiftDelivery
    {
        private const string Perk = ModEntry.Id + ".perk";
        private const string PerkIcon = ModEntry.Id + ":gift";
        private const string Visitor = ModEntry.Id + ".mentor";
        private const string LegacyVisitor = ModEntry.Id + ".sawyer";
        private const string ClaimKey = "claim";
        private static readonly Dictionary<GameItem, int> offers = new Dictionary<GameItem, int>();
        private static int scheduledDay;

        [Serializable]
        private sealed class Claim
        {
            public bool selected;
            public string batchId;
            public GiftBatch snapshot;
            public List<int> delivered = new List<int>();
            public Dictionary<int, int> partial = new Dictionary<int, int>();
            public bool completed;
        }

        internal static void RefreshPerk()
        {
            try
            {
                var batch = GiftLedger.ReadLatest();
                if (batch == null)
                {
                    ModHelper.RemoveStartingPerks(ModEntry.Id);
                    return;
                }

                GiftItems.Parse(batch);
                ModHelper.AddStartingPerk(ModEntry.Id, Perk, cost: 2, type: StartingPerk.StartingPerkType.POSITIVE,
                    () => ModEntry.Local("前任房主的礼物", "Previous Tenant's Gift"),
                    () => ModEntry.Local("第一天，导师会带来前任房主留下的物品。",
                        "On your first day, the Mentor will bring the items left by the previous tenant."),
                    iconKey: PerkIcon, mindEditable: false);
            }
            catch (Exception error)
            {
                ModHelper.RemoveStartingPerks(ModEntry.Id);
                ModEntry.Warn($"Starting perk unavailable: {error.Message}");
            }
        }

        [HarmonyPatch(typeof(StartingPerkIconLoader), nameof(StartingPerkIconLoader.GetIcon))]
        private static class ResolveSavedPerkIcon
        {
            private static void Postfix(StartingPerk __0, ref UnityEngine.Sprite __result)
            {
                // ES3 restores the perk ID but does not serialize its icon key.
                if (__0?.id != Perk || !string.IsNullOrEmpty(__0.iconKey))
                    return;

                var ui = CustomUIManager.Instance;
                if (ui == null)
                    return;

                var sprite = ui.GetSprite(PerkIcon, true);
                if (sprite != null)
                    __result = sprite;
            }
        }

        [HarmonyPatch(typeof(NewGamePerksUI), nameof(NewGamePerksUI.Open))]
        private static class RefreshOnOpen
        {
            private static void Prefix() => RefreshPerk();
        }

        internal static void Bind(string scenario)
        {
            ResetVisit();
            if (!ModHelper.IsStartingPerkActive(Perk))
                return;
            var batch = GiftLedger.ReadLatest();
            if (batch == null)
                return;
            GiftItems.Parse(batch);
            Write(new Claim { selected = true, batchId = batch.id, snapshot = batch });
            ModEntry.Warn($"Bound gift {batch.id} to the new run.");
        }

        private static Claim Read()
        {
            var json = ModHelper.GetModData(ModEntry.Id, ClaimKey);
            return string.IsNullOrEmpty(json) ? null : JsonConvert.DeserializeObject<Claim>(json);
        }

        private static void Write(Claim claim) =>
            ModHelper.SetModData(ModEntry.Id, ClaimKey, JsonConvert.SerializeObject(claim));

        private static bool IsPending(Claim claim) => claim?.selected == true && !claim.completed &&
            claim.snapshot?.IsValid == true && claim.snapshot.id == claim.batchId;

        internal static void Schedule(StoreClientManager manager)
        {
            var queue = manager.GetClientStack();
            queue.RemoveAll(client => client?.identifier == LegacyVisitor);
            var store = PlayerStore.Instance;
            var day = StoreStation.GetDayCounter();
            if (day == scheduledDay || (day == 1 && !store.skipIntro) || !IsPending(Read()) ||
                queue.Any(client => client?.identifier == Visitor))
                return;

            var mentor = StoreClientListStory.CreateMentorClient();
            mentor.identifier = Visitor;
            mentor.nonShootable = true;
            mentor.mainDialogue = GiftLine(mentor, false)
                .SetEndAction(() => store.DismissCurrentClient(false, true, true));

            if (day == 1)
                manager.AddNextClient(mentor);
            else
                manager.AddClient(mentor);
            scheduledDay = day;
            ModEntry.Warn($"Queued Mentor gift visit on day {day} at position {queue.IndexOf(mentor)}.");
        }

        internal static void ResetVisit()
        {
            offers.Clear();
            scheduledDay = 0;
        }

        [HarmonyPatch(typeof(StoreClientListStory), nameof(StoreClientListStory.CreateMentorClient))]
        private static class MentorIntro
        {
            private static void Postfix(StoreClient __result)
            {
                var store = PlayerStore.Instance;
                if (store == null || store.skipIntro || StoreStation.GetDayCounter() != 1 || !IsPending(Read()))
                    return;

                var last = __result.mainDialogue;
                while (last.nextDialogue != null)
                    last = last.nextDialogue;

                // Vanilla's final callback dismisses the Mentor and opens the dialogue settings.
                // Keep it at the end of the extended conversation, once.
                var gift = GiftLine(__result, true).SetEndAction(last.endAction);
                gift.endActionDelay = last.endActionDelay;
                last.SetEndAction(null).SetNextDialogue(gift);
                ModEntry.Warn("Extended the vanilla Mentor introduction.");
            }
        }

        private static Dialogue GiftLine(StoreClient mentor, bool intro) => new Dialogue()
            .SetText(LocHelper.GetLocalizedClientName("name_mentor"), intro
                ? ModEntry.Local("还有，我在你的垃圾桶里找到了上任房主留下的东西，还好没有被清洁工发现，留给你了。",
                    "One more thing. I found something the previous tenant left in your trash. Luckily the cleaner missed it. It's yours.")
                : ModEntry.Local("我在你的垃圾桶里找到了上任房主留下的东西，还好没有被清洁工发现，留给你了。",
                    "I found something the previous tenant left in your trash. Luckily the cleaner missed it. It's yours."))
            .SetStartAction(() => Offer(mentor));

        private static void Offer(StoreClient mentor)
        {
            var store = PlayerStore.Instance;
            if (store.currentClientInstance?.GetClientBlueprint() != mentor)
                return;
            var claim = Read();
            if (!IsPending(claim))
                return;

            try
            {
                using var parcel = GiftItems.Restore(claim.snapshot, store);
                var front = EmporiumEntry.Instance.frontInvinvElement;
                for (var index = 0; index < parcel.Items.Length; index++)
                {
                    if (claim.delivered.Contains(index) || offers.ContainsValue(index))
                        continue;

                    var item = parcel.Items[index];
                    if (claim.partial.TryGetValue(index, out var received))
                        item.SetUnitCount(item.unitCount - received);

                    // Same owned front-counter offer as the vanilla notes, with a full-slot
                    // check first. The default offer API can merge or destroy an unplaced item.
                    GeneralHelper.SetItemOwned(item, true);
                    offers.Add(item, index);
                    try
                    {
                        var slot = front.TryFindOneValidInventorySlot(item);
                        var units = item.unitCount;
                        var placed = slot?.inventory == front && slot.targetItem == null && slot.numTransfer >= units
                            ? slot.TryAcceptOnce(units) : 0;
                        ModEntry.Warn($"Mentor gift [{index}] {item.identifier}: placed {placed}/{units}, front={front.childItems.Count}.");
                    }
                    finally
                    {
                        if (item.parentInventory != front)
                            offers.Remove(item);
                    }
                }
                ModEntry.Warn($"Mentor offered gift {claim.batchId}: {offers.Count} stack(s) on the front counter.");
            }
            catch (Exception error)
            {
                ModEntry.Warn($"Mentor gift {claim.batchId} is still pending: {error.Message}");
            }
        }

        // Transfer All can stage items on the back counter before moving them to stock.
        private static bool OnCounter(GameInventory inventory)
        {
            var entry = EmporiumEntry.Instance;
            return inventory != null && (inventory == entry.frontInvinvElement || inventory == entry.backInvinvElement);
        }

        // The donor's pin must not block pickup. Keep the tag on the actual item.
        [HarmonyPatch(typeof(ItemPinHelper), nameof(ItemPinHelper.IsPinned))]
        private static class AllowGiftPickup
        {
            private static void Postfix(GameItem __0, ref bool __result)
            {
                if (__result && offers.ContainsKey(__0) && OnCounter(__0.parentInventory))
                    __result = false;
            }
        }

        [HarmonyPatch(typeof(GameItem), nameof(GameItem.MayStack))]
        private static class KeepOffersSeparate
        {
            private static bool Prefix(GameItem __instance, GameItem __0, ref bool __result)
            {
                if (offers.Count == 0 || __0 == null ||
                    (!offers.ContainsKey(__0) && !(offers.ContainsKey(__instance) &&
                        OnCounter(__0.parentInventory))))
                    return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(GeneralHelper), nameof(GeneralHelper.MayPlayerInsertInto), typeof(GameItem))]
        private static class ProtectOfferedContents
        {
            private static void Postfix(GameItem __0, ref bool __result)
            {
                if (__result && offers.Count != 0 && __0 != null &&
                    (offers.ContainsKey(__0) || GraphUtils.FindParentType<GameItem>(__0, offers.ContainsKey, null) != null))
                    __result = false;
            }
        }

        // Inspecting a container's contents or using an item from the counter would
        // bypass the native transfer that records the gift. Pick it up first.
        [HarmonyPatch(typeof(ItemMouseDoubleClickHandler), "ClickAction")]
        private static class UseAfterPickup
        {
            private static bool Prefix(GameItem __0) => __0 == null || !offers.ContainsKey(__0);
        }

        [HarmonyPatch(typeof(ItemContextHandler), "TriggerButton")]
        private static class ContextActionAfterPickup
        {
            private static bool Prefix(GameItem ___currentItem) =>
                ___currentItem == null || !offers.ContainsKey(___currentItem);
        }

        [HarmonyPatch(typeof(GameItem), nameof(GameItem.MayTarget))]
        private static class ApplyAfterPickup
        {
            private static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
            {
                if (__result && (offers.ContainsKey(__instance) || (__0 != null && offers.ContainsKey(__0))))
                    __result = false;
            }
        }

        [HarmonyPatch(typeof(SlotMarker), nameof(SlotMarker.TryAcceptOnce))]
        private static class ReceiveOffer
        {
            private static void Prefix(SlotMarker __instance, out GameItem __state)
            {
                var item = __instance.item;
                __state = null;
                if (item == null || !offers.ContainsKey(item))
                    return;

                if (OnCounter(item.parentInventory) &&
                    !OnCounter(__instance.targetItem?.parentInventory ?? __instance.inventory))
                    __state = item;
            }

            private static void Postfix(GameItem __state, int __result)
            {
                if (__state == null || __result <= 0 || !offers.TryGetValue(__state, out var index))
                    return;

                var claim = Read();
                if (!IsPending(claim))
                    return;

                if (OnCounter(__state.parentInventory))
                {
                    claim.partial.TryGetValue(index, out var previous);
                    claim.partial[index] = previous + __result;
                }
                else
                {
                    offers.Remove(__state);
                    claim.partial.Remove(index);
                    claim.delivered.Add(index);
                    claim.completed = claim.delivered.Count == claim.snapshot.count;
                }
                // The vanilla save writes the received items together with this progress.
                Write(claim);
                ModEntry.Warn($"Mentor gift {claim.batchId}: received {__result} unit(s) at index {index}, complete={claim.completed}.");
            }
        }

        [HarmonyPatch(typeof(EmporiumEntry), nameof(EmporiumEntry.ClearFrontInv))]
        private static class WithdrawUnclaimedOffers
        {
            private static void Prefix()
            {
                // The front counter is transient. Leave the unclaimed quantities in the snapshot.
                foreach (var item in offers.Keys.ToArray())
                    if (OnCounter(item.parentInventory))
                        item.Destroy();
                offers.Clear();
            }
        }
    }
}





