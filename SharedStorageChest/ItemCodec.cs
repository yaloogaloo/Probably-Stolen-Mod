using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SharedStorageChest;

internal static class ItemCodec
{
    internal static bool Supported(GameItem item)
    {
        return item != null && GeneralHelper.IsItemOwned(item) && CanEncode(item) &&
            GraphUtils.FindAllChildrenType<GameItem>(item, null, null).All(CanEncode);
    }

    // The original machine loaders may resolve links by run-local IDs. A foreign
    // factory can also be unavailable when another save opens the shared chest.
    internal static bool CanEncode(GameItem item) => !SharedChestItem.IsChest(item) && item.identifier != "deed" &&
        DirectoryMaster.Has<GameItem>(item.identifier) && !item.IsGameItemType("MACHINE") &&
        item.identifier is not ("intake_hopper" or "outlet_hopper" or "storage_coordinator") &&
        string.IsNullOrEmpty(item.GetTagReadonly(ModHelper.MOD_ID_TAG)?.GetString());

    internal static StoredItem Encode(GameItem item)
    {
        var store = PlayerStore.Instance;
        var original = store.savedItemFeatureList;
        store.savedItemFeatureList = new List<ItemFeature>();
        try
        {
            var nodes = SaveManager.EncodeNodes(item);
            var features = CloneFeatures(store.savedItemFeatureList);
            var localIds = nodes.Where(node => node.uniqueId != 0).ToDictionary(node => node.uniqueId, node => checked((int)node.uuid));
            foreach (var feature in features)
                feature.parentItemUniqueId = localIds[feature.parentItemUniqueId];
            foreach (var node in nodes) node.uniqueId = checked((int)node.uuid);

            return new StoredItem
            {
                Nodes = JsonUtility.ToJson(new SaveState { saveItems = nodes }),
                Features = features.Count == 0 ? "" : Convert.ToBase64String(ES3.Serialize(features))
            };
        }
        finally { store.savedItemFeatureList = original; }
    }

    // The nodes came from an independent copy of the native save JSON. Remap
    // their global save indexes to the per-tree indexes used by existing ledgers.
    internal static StoredItem EncodeSavedTree(List<SaveItemNode> nodes, ILookup<int, ItemFeature> features)
    {
        var ids = new Dictionary<long, int>(nodes.Count);
        var itemIds = new Dictionary<int, int>(nodes.Count);
        var storedFeatures = new List<ItemFeature>();
        for (int i = 0; i < nodes.Count; i++)
        {
            ids.Add(nodes[i].uuid, i);
            itemIds.Add(nodes[i].uniqueId, i);
            storedFeatures.AddRange(features[nodes[i].uniqueId]);
        }
        storedFeatures = CloneFeatures(storedFeatures);
        foreach (var feature in storedFeatures) feature.parentItemUniqueId = itemIds[feature.parentItemUniqueId];
        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            node.uuid = i;
            node.uniqueId = i;
            for (int n = 0; n < node.childItems.Count; n++)
                node.childItems[n] = ids[node.childItems[n]];
        }
        return new StoredItem
        {
            Nodes = JsonUtility.ToJson(new SaveState { saveItems = nodes }),
            Features = storedFeatures.Count == 0 ? "" : Convert.ToBase64String(ES3.Serialize(storedFeatures))
        };
    }


    internal sealed class Decoded
    {
        internal GameItem Root;
        internal List<GameItem> Items;
        internal List<ItemFeature> Features;

        internal void FinishLoad()
        {
            var byId = Items.ToDictionary(item => item.uniqueId);
            // Match the Rev13 native DecodeSaveItem initialization and
            // LoadGame feature reconstruction after attaching this item tree.
            foreach (var item in Items)
            {
                MachineHelper.LoadUpgrade(item);
                SpriteHelper.UpdateWaterContainerSprite(item);
                GeneralHelper.LoadLockItem(item);
                PlantTraitList.LoadEdibleProduce(item);
                PlantTraitList.LoadTasteFeature(item);
                GeneralHelper.LoadNonOwnedToolTag(item);
                GeneralHelper.LoadImportantStoryItemTag(item);
                GeneralHelper.LoadHazardousWasteTag(item);
                ScavHelper.LoadScavTokenTag(item);
                LockHelper.LoadLockedContainer(item);
                MachineBrokenHelper.LoadBrokenMachine(item);
                MachineHelper.OnLoad(item);
                MachineTurboBoosterAdv.LoadTurboBoostEligibleTag(item);
                CurrentConverterHelper.OnLoad(item);
                item.onLoaded?.Invoke(item);
                item.RemoveAllFeature();
            }
            foreach (var feature in Features)
                byId[feature.parentItemUniqueId].itemFeatures.Add(feature);
        }
    }

    internal static Decoded Decode(StoredItem encoded)
    {
        var nodes = JsonUtility.FromJson<SaveState>(encoded.Nodes).saveItems;
        if (nodes.Count == 0 || nodes.Any(node => !DirectoryMaster.Has<GameItem>(node.identifier)))
            throw new IOException("A shared item factory is unavailable.");
        var features = string.IsNullOrEmpty(encoded.Features) ? new List<ItemFeature>() :
            ES3.Deserialize<List<ItemFeature>>(Convert.FromBase64String(encoded.Features));

        var ids = new Dictionary<int, int>();
        foreach (var node in nodes)
        {
            int id = PlayerStore.Instance.GetUniqueID();
            ids.Add(node.uniqueId, id);
            node.uniqueId = id;
        }

        var root = SaveManager.DecodeNodes(nodes);
        try
        {
            var items = GraphUtils.FindAllChildrenType<GameItem>(root, null, null);
            if (items.Count + 1 != nodes.Count) throw new IOException("Original item decoder did not restore the entire item tree.");
            items.Insert(0, root);
            foreach (var feature in features)
                feature.parentItemUniqueId = ids[feature.parentItemUniqueId];
            return new Decoded { Root = root, Items = items, Features = features };
        }
        catch
        {
            root?.Destroy();
            throw;
        }
    }

    private static List<ItemFeature> CloneFeatures(List<ItemFeature> features) => features.Count == 0 ?
        new List<ItemFeature>() : ES3.Deserialize<List<ItemFeature>>(ES3.Serialize(features));
}
