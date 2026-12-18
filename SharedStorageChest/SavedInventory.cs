using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace SharedStorageChest;

internal sealed class SavedInventory
{
    private string[] encoded;
    private Dictionary<long, SaveItemNode> chestNodes;
    private Dictionary<int, SaveItemNode> chestByItemId;
    private const string HashVersion = "v2:";
    internal string ComputeHash() => HashVersion + SharedLedger.Hash(string.Join(".",
        encoded.Select(json => json == null ? "-" : SharedLedger.Hash(json))));

    internal bool MatchesHash(string expected) => expected.StartsWith(HashVersion, StringComparison.Ordinal)
        ? ComputeHash() == expected
        : SharedLedger.Hash(JsonConvert.SerializeObject(encoded)) == expected;
    internal bool HasChest;
    internal Dictionary<int, int> Inside = new();
    internal Dictionary<int, SaveItemNode> Outside = new();

    private static string[] NativeJson(PlayerStore store) => new[] { store.mainInvJSON, store.backInvJSON,
        store.hiddenInvJSON, store.showcaseInvJSON, store.soldInvJSON, store.hirelingInvJSON,
        store.vendingMachineInvJSON, store.vendingFountainInvJSON, store.trashcanInvJSON,
        store.docInvJSON, store.cassettePlayerInvJSON };

    internal bool Matches(PlayerStore store) => encoded.SequenceEqual(NativeJson(store), StringComparer.Ordinal);

    internal static SavedInventory Read(PlayerStore store, string purchase, HashSet<int> excluded = null)
    {
        var encoded = NativeJson(store);
        var inventory = new SavedInventory { encoded = encoded };
        foreach (string json in encoded)
        {
            if (string.IsNullOrEmpty(json)) continue;
            var nodes = JsonUtility.FromJson<SaveState>(json).saveItems;
            Dictionary<long, SaveItemNode> byId = null;
            var descendants = new HashSet<long>();
            foreach (var node in nodes)
            {
                if (excluded?.Contains(node.uniqueId) == true)
                    throw new IOException("A legacy projected item also appears in the native inventory.");
                if (node.identifier is not (SharedChestItem.NativeId or ModEntry.Id) ||
                    !node.itemState.dict.TryGetValue(SharedChestItem.ChestTag, out var tag) || tag.GetString() != purchase) continue;
                if (inventory.HasChest) throw new IOException("The native save contains two chests with the same receipt.");
                inventory.HasChest = true;
                byId = nodes.ToDictionary(entry => entry.uuid);
                var queue = new Queue<long>(node.childItems);
                while (queue.Count > 0)
                {
                    long id = queue.Dequeue();
                    if (descendants.Add(id))
                        foreach (long child in byId[id].childItems) queue.Enqueue(child);
                }
            }

            foreach (var node in nodes)
            {
                if (descendants.Contains(node.uuid))
                {
                    inventory.Inside.Add(node.uniqueId, node.unitCount);
                    (inventory.chestNodes ??= new()).Add(node.uuid, node);
                    (inventory.chestByItemId ??= new()).Add(node.uniqueId, node);
                }
                else if (node.uniqueId != 0) inventory.Outside.TryAdd(node.uniqueId, node);
            }
        }
        return inventory;
    }

    internal List<StoredItem> Snapshot(GameGridInventory[] grids, Dictionary<int, GameItem> members, List<ItemFeature> features)
    {
        if (Inside.Count != members.Count || members.Any(pair =>
            !Inside.TryGetValue(pair.Key, out int count) || count != pair.Value.unitCount))
            throw new IOException("The native encoder did not capture the entire shared chest.");

        var savedFeatures = features.ToLookup(feature => feature.parentItemUniqueId);
        var entries = new List<StoredItem>();
        for (int sheet = 0; sheet < grids.Length; sheet++)
        {
            foreach (var root in grids[sheet].childItems)
            {
                var nodes = new List<SaveItemNode>();
                var pending = new Queue<SaveItemNode>();
                pending.Enqueue(chestByItemId[root.GetUniqueID()]);
                while (pending.Count != 0)
                {
                    var node = pending.Dequeue();
                    nodes.Add(node);
                    foreach (long child in node.childItems) pending.Enqueue(chestNodes[child]);
                }
                var entry = ItemCodec.EncodeSavedTree(nodes, savedFeatures);
                entry.Sheet = sheet;
                entries.Add(entry);
            }
        }
        return entries;
    }

    // A stack can change instance ID when it splits or merges; compare the
    // former outside quantity as well as the IDs that directly entered the box.
    internal static List<DepositWitness> FindDeposits(SavedInventory before, SavedInventory after)
    {
        if (after.chestNodes == null) return new List<DepositWitness>();
        var types = after.chestNodes.Values.Select(node => node.identifier).ToHashSet(StringComparer.Ordinal);
        var deposits = new List<DepositWitness>();
        foreach (var old in before.Outside.Values)
        {
            if (!types.Contains(old.identifier)) continue;
            int remaining = after.Outside.TryGetValue(old.uniqueId, out var node) && node.identifier == old.identifier
                ? node.unitCount : 0;
            if (remaining < old.unitCount)
                deposits.Add(new DepositWitness { Id = old.uniqueId, Item = old.identifier, Remaining = remaining });
        }
        return deposits;
    }
}
