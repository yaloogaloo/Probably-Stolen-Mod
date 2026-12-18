using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PreviousTenantGift
{
    internal static class GiftItems
    {
        private static DecodeContext decoding;

        internal static GiftBatch Capture(GameItem bag)
        {
            var items = bag.FindAllChildItems();
            if (items.Any(item => item is GameCharacterItem || item.identifier == GiftBag.ItemId ||
                DirectoryMaster.GetFactory<GameItem>(item.identifier)?.Method.DeclaringType?.Assembly !=
                typeof(GameItem).Assembly))
                throw new InvalidDataException("The satchel contains a living character, a gift satchel, or an item without a vanilla factory.");

            foreach (var item in items)
                item.GetUniqueID();

            // The vanilla encoder collects appraisal features in a separate list for ES3.
            // Use that same list format and restore the game's accumulator after capture.
            var store = PlayerStore.Instance;
            var previous = store.savedItemFeatureList;
            var features = new List<ItemFeature>();
            try
            {
                store.savedItemFeatureList = features;
                var batch = new GiftBatch
                {
                    id = Guid.NewGuid().ToString("N"),
                    items = store.EncodeItem(bag),
                    features = Convert.ToBase64String(ES3.Serialize(features)),
                    count = bag.contentWindow.child.children.Count
                };
                if (Parse(batch).saveItems.Count != items.Count + 1)
                    throw new InvalidDataException("Vanilla did not encode the complete satchel.");
                return batch;
            }
            finally
            {
                store.savedItemFeatureList = previous;
            }
        }

        internal static SaveState Parse(GiftBatch batch)
        {
            var state = JsonUtility.FromJson<SaveState>(batch.items);
            if (state?.saveItems == null || state.saveItems.Count <= batch.count ||
                state.saveItems[0].identifier != GiftBag.ItemId ||
                state.saveItems[0].childItems.Count != batch.count)
                throw new InvalidDataException("Incomplete vanilla gift inventory.");
            return state;
        }

        internal static DecodeContext Restore(GiftBatch batch, PlayerStore store)
        {
            var snapshot = Parse(batch);
            var features = ES3.Deserialize<List<ItemFeature>>(Convert.FromBase64String(batch.features));
            var context = new DecodeContext
            {
                Store = store,
                Bag = DirectoryMaster.GetFactory<GameItem>(GiftBag.ItemId)()
            };
            decoding = context;
            try
            {
                // Rev5 destroys the decode carrier in finally, even with a null target.
                // Let vanilla move the contents into a separate, temporary satchel first.
                var staging = (GameInventory)context.Bag.contentWindow.child;
                store.DecodeSaveItem(batch.items, staging);
                var nodes = context.Nodes;
                if (nodes == null || nodes.Count != snapshot.saveItems.Count ||
                    context.Bag.FindAllChildItems().Count != nodes.Count - 1)
                    throw new InvalidDataException("Vanilla could not restore the complete gift.");

                var byUuid = nodes.ToDictionary(node => node.uuid);
                foreach (var parent in nodes)
                {
                    var isCarrier = parent == nodes[0];
                    if (!isCarrier && (parent.tempLink?.identifier != parent.identifier || parent.tempLink.unitCount != parent.unitCount))
                        throw new InvalidDataException("Restored gift item differs from its saved identity or quantity.");

                    foreach (var child in parent.childItems)
                        if (byUuid[child].tempLink?.parentInventory?.GetParentItem() != (isCarrier ? context.Bag : parent.tempLink))
                            throw new InvalidDataException("Vanilla could not restore a nested gift item.");
                }

                foreach (var feature in features)
                {
                    if (!context.ByOldId.TryGetValue(feature.parentItemUniqueId, out var node))
                        throw new InvalidDataException("Saved item feature has no matching gift item.");
                    feature.parentItemUniqueId = node.uniqueId;
                    node.tempLink.itemFeatures.Add(feature);
                }

                context.Items = snapshot.saveItems[0].childItems.Select(uuid => byUuid[uuid].tempLink).ToArray();
                return context;
            }
            catch
            {
                context.Dispose();
                throw;
            }
            finally
            {
                decoding = null;
            }
        }

        internal sealed class DecodeContext : IDisposable
        {
            internal PlayerStore Store;
            internal GameItem Bag;
            internal List<SaveItemNode> Nodes;
            internal GameItem[] Items;
            internal readonly Dictionary<int, SaveItemNode> ByOldId = new Dictionary<int, SaveItemNode>();

            public void Dispose()
            {
                // Offered items have already left the staging bag.
                Bag.Destroy();
            }
        }

        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.DecodeNodes))]
        private static class DecodeGift
        {
            private static void Prefix(List<SaveItemNode> __0)
            {
                if (decoding == null || decoding.Nodes != null)
                    return;
                foreach (var node in __0)
                {
                    if (DirectoryMaster.GetFactory<GameItem>(node.identifier) == null)
                        throw new InvalidDataException($"Gift item factory missing: {node.identifier}");
                    if (node.uniqueId != 0)
                        decoding.ByOldId.Add(node.uniqueId, node);
                    node.uniqueId = decoding.Store.GetUniqueID();
                }
                decoding.Nodes = __0;
            }
        }
    }
}

