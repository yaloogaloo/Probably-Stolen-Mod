using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SharedStorageChestV2
{
    internal sealed class ChestGraph
    {
        private readonly SaveItemNode root;
        private readonly List<SaveItemNode> descendants;
        private readonly List<long> children = new List<long>();
        private readonly List<int> links = new List<int>();
        private readonly int[] sheetNodes;

        internal static (GameGridInventory Grid, int Node)[] Sheets(GameItem chest)
        {
            var tabs = (chest.contentWindow?.childElement as MachineryPanelRow)
                ?.GetPanel("storage")?.content as MachineryTabs;
            if (tabs == null || tabs.count < 2 ||
                !(tabs.GetTabInventory(0) is GameGridInventory first) ||
                !(tabs.GetTabInventory(1) is GameGridInventory second) ||
                first == second || !IsSheet(first) || !IsSheet(second))
                throw new InvalidOperationException("SHEET_NOT_FOUND：需要两张原版 16×30 Sheet");

            var indices = InventoryNodes(chest);
            if (!indices.TryGetValue(first, out int a) || !indices.TryGetValue(second, out int b))
                throw new InvalidOperationException("SHEET_NOT_FOUND：Sheet 未挂载到原版库存树");
            return new[] { (first, a), (second, b) };
        }

        private static bool IsSheet(GameGridInventory grid) =>
            grid.inventoryShape?.width == 16 && grid.inventoryShape.height == 30;

        private static Dictionary<GraphNodeStorage, int> InventoryNodes(GameItem item)
        {
            // The native codec indexes inventory nodes breadth-first, stopping at child items.
            var queue = new Queue<GraphNodeStorage>(item.children);
            var indices = new Dictionary<GraphNodeStorage, int>();
            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                if (node is GameItem || !indices.TryAdd(node, indices.Count))
                    continue;
                foreach (var child in node.children)
                    queue.Enqueue(child);
            }
            return indices;
        }

        internal static ChestGraph FromChest(List<SaveItemNode> nodes, long rootId, int[] sheetNodes)
        {
            var map = nodes.ToDictionary(node => node.uuid);
            return new ChestGraph(map[rootId], map, sheetNodes);
        }

        private ChestGraph(SaveItemNode root, Dictionary<long, SaveItemNode> map, int[] sheetNodes)
        {
            this.root = root;
            this.sheetNodes = sheetNodes;
            if (root.identifier != ModEntry.ChestId || root.childItems.Count != root.childItemInventoryNode.Count)
                throw new InvalidOperationException("箱子节点无效");

            var queue = new Queue<long>();
            for (int index = 0; index < root.childItems.Count; index++)
            {
                int link = root.childItemInventoryNode[index];
                if (!sheetNodes.Contains(link))
                    continue;
                children.Add(root.childItems[index]);
                links.Add(link);
                queue.Enqueue(root.childItems[index]);
            }

            descendants = new List<SaveItemNode>();
            var seen = new HashSet<long> { root.uuid };
            while (queue.Count != 0)
            {
                var id = queue.Dequeue();
                if (!seen.Add(id) || !map.TryGetValue(id, out var node) ||
                    node.childItems.Count != node.childItemInventoryNode.Count ||
                    string.IsNullOrEmpty(node.identifier))
                    throw new InvalidOperationException("箱内物品节点不完整");
                descendants.Add(node);
                foreach (var child in node.childItems)
                    queue.Enqueue(child);
            }
        }

        internal static List<ItemFeature> FeaturesIn(GameItem chest) =>
            Sheets(chest)
                .SelectMany(sheet => GraphUtils.FindAllChildrenType<GameItem>(sheet.Grid, null, null))
                .SelectMany(item => item.itemFeatures)
                .ToList();

        internal ChestSnapshot Capture(List<ItemFeature> features)
        {
            var owners = descendants.Where(node => node.uniqueId != 0)
                .ToLookup(node => node.uniqueId);
            if (features.Any(feature => owners[feature.parentItemUniqueId].Count() != 1))
                throw new InvalidOperationException("无法确认箱内物品特征的归属");

            var originalChildren = root.childItems;
            var originalLinks = root.childItemInventoryNode;
            try
            {
                root.childItems = children;
                root.childItemInventoryNode = links;
                var graph = new SaveState { saveItems = new List<SaveItemNode> { root } };
                graph.saveItems.AddRange(descendants);
                return new ChestSnapshot
                {
                    Nodes = JsonUtility.ToJson(graph),
                    Features = Convert.ToBase64String(ES3.Serialize(features)),
                    SheetNodes = sheetNodes
                };
            }
            finally
            {
                root.childItems = originalChildren;
                root.childItemInventoryNode = originalLinks;
            }
        }

        internal static ChestSnapshot CaptureChest(PlayerStore store, GameItem chest)
        {
            var originalFeatures = store.savedItemFeatureList;
            try
            {
                var sheets = Sheets(chest);
                store.savedItemFeatureList = new List<ItemFeature>();
                var nodes = SaveManager.EncodeNodes(chest);
                var graph = FromChest(nodes, nodes[0].uuid, sheets.Select(sheet => sheet.Node).ToArray());
                var counts = graph.Counts();
                var items = sheets.SelectMany(sheet => GraphUtils.FindAllChildrenType<GameItem>(sheet.Grid, null, null)).ToArray();
                for (int i = 0; i < sheets.Length; i++)
                    if (counts[i] != sheets[i].Grid.childItems.Count)
                        throw new InvalidOperationException("SNAPSHOT_INVALID：原版编码未包含全部库存");
                if (graph.descendants.Count != items.Length)
                    throw new InvalidOperationException("SNAPSHOT_INVALID：原版编码未包含全部嵌套库存");
                return graph.Capture(items.SelectMany(item => item.itemFeatures).ToList());
            }
            finally
            {
                store.savedItemFeatureList = originalFeatures;
            }
        }

        internal (List<SaveItemNode> Nodes, List<ItemFeature> Features) KeepLocal(
            ChestSnapshot local, List<SaveItemNode> slotNodes, List<ItemFeature> slotFeatures,
            List<ItemFeature> liveFeatures)
        {
            var (saved, features) = Read(local);
            var removed = new HashSet<SaveItemNode>(descendants);
            var removeFeatures = new HashSet<ItemFeature>(liveFeatures);
            var result = slotNodes.Where(node => !removed.Contains(node)).ToList();
            var resultFeatures = slotFeatures.Where(feature => !removeFeatures.Contains(feature)).ToList();

            long nextId = slotNodes.Max(node => node.uuid);
            var ids = saved.descendants.ToDictionary(node => node.uuid, node => ++nextId);
            foreach (var node in saved.descendants)
            {
                node.uuid = ids[node.uuid];
                node.childItems = node.childItems.Select(id => ids[id]).ToList();
            }

            var newChildren = new List<long>();
            var newLinks = new List<int>();
            for (int index = 0; index < root.childItems.Count; index++)
            {
                int link = root.childItemInventoryNode[index];
                if (sheetNodes.Contains(link))
                    continue;
                newChildren.Add(root.childItems[index]);
                newLinks.Add(link);
            }
            newChildren.AddRange(saved.children.Select(id => ids[id]));
            newLinks.AddRange(saved.links.Select(link => sheetNodes[Array.IndexOf(local.SheetNodes, link)]));
            result.AddRange(saved.descendants);
            resultFeatures.AddRange(features);
            root.childItems = newChildren;
            root.childItemInventoryNode = newLinks;
            return (result, resultFeatures);
        }

        internal static void Apply(PlayerStore store, GameItem chest, ChestSnapshot snapshot)
        {
            var (saved, features) = Read(snapshot);
            var realSheets = Sheets(chest);
            var before = realSheets.Select(sheet => sheet.Grid.childItems.Count).ToArray();
            var entry = EmporiumEntry.Instance;
            var occupied = entry.GetAllItems()
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(entry.hirelingInv, null, null))
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(entry.trashcanInvElement, null, null))
                .Select(item => item.uniqueId).ToHashSet();
            // Reserve the snapshot IDs before asking the game to allocate IDs for collisions.
            int highest = Math.Max(store.currentUniqueId,
                saved.descendants.Select(node => node.uniqueId).DefaultIfEmpty().Max());
            if (highest > int.MaxValue - saved.descendants.Count - 10)
                throw new InvalidOperationException("DESERIALIZE_FAILED：物品实例编号超出当前游戏可用范围");
            store.currentUniqueId = highest;
            var rebind = new Dictionary<int, int>();
            foreach (var node in saved.descendants)
            {
                int id = node.uniqueId;
                if (id <= 0 || !occupied.Add(id))
                {
                    node.uniqueId = store.GetUniqueID();
                    if (id > 0)
                        rebind.TryAdd(id, node.uniqueId);
                }
            }
            foreach (var feature in features)
                if (rebind.TryGetValue(feature.parentItemUniqueId, out int id))
                    feature.parentItemUniqueId = id;

            var staging = DirectoryMaster.Item(ModEntry.ChestId, true);
            try
            {
                var staged = Sheets(staging).Select(sheet => sheet.Grid).ToArray();
                saved.DecodeInto(store, staged);
                var decoded = staged.SelectMany(sheet => GraphUtils.FindAllChildrenType<GameItem>(sheet, null, null))
                    .ToDictionary(item => item.uniqueId);
                if (decoded.Count != saved.descendants.Count)
                    throw new InvalidOperationException("DESERIALIZE_FAILED：原版未完整还原共享库存");
                foreach (var node in saved.descendants)
                {
                    if (!decoded.TryGetValue(node.uniqueId, out var item) ||
                        item.identifier != node.identifier || item.unitCount != node.unitCount)
                        throw new InvalidOperationException($"DESERIALIZE_FAILED：原版恢复结果与快照不符，{node.identifier}");
                    item.RemoveAllFeature();
                }
                VerifyNested(saved, decoded);
                foreach (var feature in features)
                    decoded[feature.parentItemUniqueId].itemFeatures.Add(feature);

                var target = realSheets.Select(sheet => sheet.Grid).ToArray();
                SwapSheets(target, staged);
                ModEntry.Log($"RESTORE_SUCCESS Sheets=16×30/16×30 before={string.Join("/", before)} after=" +
                    $"{string.Join("/", target.Select(grid => grid.childItems.Count))} nested={saved.descendants.Count - saved.children.Count}" +
                    $" remapped={rebind.Count}");
            }
            finally
            {
                try { staging?.Destroy(); }
                catch (Exception error) { ModEntry.Warn("清理共享解码箱失败", error); }
            }
        }

        private static void VerifyNested(ChestGraph saved, Dictionary<int, GameItem> decoded)
        {
            var serialized = saved.descendants.ToDictionary(node => node.uuid);
            foreach (var node in saved.descendants.Where(node => node.childItems.Count != 0))
            {
                var indices = InventoryNodes(decoded[node.uniqueId]);
                for (int i = 0; i < node.childItems.Count; i++)
                {
                    var child = decoded[serialized[node.childItems[i]].uniqueId];
                    if (!indices.TryGetValue(child.parentInventory, out int actual) ||
                        actual != node.childItemInventoryNode[i])
                        throw new InvalidOperationException($"DESERIALIZE_FAILED：嵌套物品未回到原版槽位，{child.identifier}");
                }
            }
        }

        private void DecodeInto(PlayerStore store, GameGridInventory[] staged)
        {
            // DecodeSaveItem destroys its carrier, even with a null destination on newer games.
            // Supply the native save bag and let the game move each page to its actual batch destination.
            const string bagId = "save_bag";
            var bag = DirectoryMaster.Item(bagId, true);
            try
            {
                if (!(bag.contentWindow?.child is GameInventory grid) ||
                    !InventoryNodes(bag).TryGetValue(grid, out int inventoryIndex))
                    throw new InvalidOperationException("DESERIALIZE_FAILED：原版存档载体没有库存节点");
                var carrier = SaveManager.EncodeNodes(bag).Single();
                carrier.uuid = root.uuid;
                carrier.uniqueId = store.GetUniqueID();
                var byId = descendants.ToDictionary(node => node.uuid);
                for (int page = 0; page < staged.Length; page++)
                {
                    carrier.childItems = children.Where((_, i) => links[i] == sheetNodes[page]).ToList();
                    if (carrier.childItems.Count == 0)
                        continue;
                    carrier.childItemInventoryNode = Enumerable.Repeat(inventoryIndex, carrier.childItems.Count).ToList();
                    var nodes = new List<SaveItemNode> { carrier };
                    var queue = new Queue<long>(carrier.childItems);
                    while (queue.Count > 0)
                    {
                        var node = byId[queue.Dequeue()];
                        nodes.Add(node);
                        foreach (var child in node.childItems)
                            queue.Enqueue(child);
                    }
                    store.DecodeSaveItem(JsonUtility.ToJson(new SaveState { saveItems = nodes }), staged[page]);
                    if (!staged[page].childItems.Select(item => item.uniqueId).ToHashSet()
                        .SetEquals(carrier.childItems.Select(id => byId[id].uniqueId)))
                        throw new InvalidOperationException($"DESERIALIZE_FAILED：原版未完整还原 Sheet {page + 1}");
                }
            }
            finally { bag.Destroy(); }
        }

        private static void SwapSheets(GameGridInventory[] target, GameGridInventory[] staging)
        {
            var previous = target.Select(grid => grid.childItems.ToArray()).ToArray();
            var incoming = staging.Select(grid => grid.childItems.ToArray()).ToArray();
            try
            {
                for (int i = 0; i < target.Length; i++)
                {
                    foreach (var item in previous[i])
                        if (!target[i].Expel(item))
                            throw new InvalidOperationException("原版未能卸下本地库存");
                    foreach (var item in incoming[i])
                    {
                        if (!staging[i].Expel(item) || !target[i].UncheckedAccept(item))
                            throw new InvalidOperationException("原版未能放置共享库存");
                    }
                }
            }
            catch
            {
                for (int i = 0; i < target.Length; i++)
                {
                    foreach (var item in incoming[i])
                    {
                        if (item.parentInventory == target[i])
                            target[i].Expel(item);
                        if (item.parentInventory == null)
                            staging[i].UncheckedAccept(item);
                    }
                    foreach (var item in previous[i])
                        if (item.parentInventory == null)
                            target[i].UncheckedAccept(item);
                }
                throw;
            }

            foreach (var item in previous.SelectMany(items => items))
            {
                try { item.Destroy(); }
                catch (Exception error) { ModEntry.Warn("清理已卸下的本地物品失败", error); }
            }
        }

        internal static int[] Counts(ChestSnapshot snapshot) => ReadGraph(snapshot).Counts();

        private int[] Counts() => sheetNodes.Select(sheet => links.Count(link => link == sheet)).ToArray();

        private static ChestGraph ReadGraph(ChestSnapshot snapshot)
        {
            var nodes = JsonUtility.FromJson<SaveState>(snapshot.Nodes)?.saveItems;
            if (nodes == null || nodes.Count == 0)
                throw new InvalidOperationException("快照缺少原版节点");
            var graph = FromChest(nodes, nodes[0].uuid, snapshot.SheetNodes);
            if (graph.descendants.Count + 1 != nodes.Count ||
                graph.children.Count != graph.root.childItems.Count)
                throw new InvalidOperationException("Sheet 与原版节点不一致");

            return graph;
        }

        private static (ChestGraph Graph, List<ItemFeature> Features) Read(ChestSnapshot snapshot)
        {
            var graph = ReadGraph(snapshot);
            var features = ES3.Deserialize<List<ItemFeature>>(Convert.FromBase64String(snapshot.Features));
            var owners = graph.descendants.ToLookup(node => node.uniqueId);
            if (features == null || features.Any(feature => owners[feature.parentItemUniqueId].Count() != 1))
                throw new InvalidOperationException("DESERIALIZE_FAILED：无法确认物品特征的归属");
            return (graph, features);
        }
    }
}
