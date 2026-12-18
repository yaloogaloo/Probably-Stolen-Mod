using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace SharedStorageChestV2
{
    internal sealed class ChestSession
    {
        private static ChestSession connected;
        private static SnapshotFiles files;
        private static bool skipPublish;

        internal readonly GameItem Chest;
        internal readonly ChestSnapshot Local;
        private readonly PlayerStore store;

        private ChestSession(PlayerStore store, GameItem chest, ChestSnapshot local)
        {
            this.store = store;
            Chest = chest;
            Local = local;
        }

        internal static void Reset()
        {
            connected = null;
            files = null;
            skipPublish = false;
        }

        internal static ChestSession ForStore(PlayerStore store) =>
            connected?.Local != null && connected.store == store ? connected : null;

        internal static void BlockPublication() => skipPublish = true;

        internal static GameItem[] FindOwnedChests()
        {
            var entry = EmporiumEntry.Instance;
            return entry.GetAllOwnedItems(false, true)
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(entry.hirelingInv, null, null))
                .Concat(GraphUtils.FindAllChildrenType<GameItem>(entry.trashcanInvElement, null, null))
                .Where(item => ModEntry.IsShared(item) && GeneralHelper.IsItemOwned(item))
                .Distinct().ToArray();
        }

        internal static void OnLoaded()
        {
            var store = PlayerStore.Instance;
            try
            {
                var chests = FindOwnedChests();
                ModEntry.Log($"LOAD game={Application.version} slot={store.saveSlotId} sharedChests={chests.Length}");
                if (chests.Length == 0)
                    ModEntry.Log("CHEST_NOT_FOUND");
                PersistReceipt(store, chests.Length != 0);
                foreach (var owned in chests)
                    ChestSize.TryApply(owned);
                if (chests.Length > 1)
                {
                    skipPublish = true;
                    ModEntry.Warn("本档有多只已购共享箱，保留原版库存。只剩一只后重新读档即可共享");
                    return;
                }
                if (chests.Length == 1)
                    Connect(store, chests[0]);
            }
            catch (Exception error)
            {
                skipPublish = true;
                ModEntry.Warn("APPLY_FAILED 读档时装入共享库存失败", error);
            }
        }

        internal static void OnPurchased(GameItem chest)
        {
            try { Connect(PlayerStore.Instance, chest); }
            catch (Exception error)
            {
                skipPublish = true;
                ModEntry.Warn("APPLY_FAILED 新购箱接入共享库存失败", error);
            }
        }

        private static void Connect(PlayerStore store, GameItem chest)
        {
            if (skipPublish || connected != null)
                return;

            files ??= new SnapshotFiles();
            ChestSnapshot local = null;
            if (files.Latest != null)
            {
                local = ChestGraph.CaptureChest(store, chest);
                ChestGraph.Apply(store, chest, files.Latest.Contents);
            }
            skipPublish = files.Quarantined;

            // A missing revision permits the initial publication. An unreadable or
            // unapplied revision must leave the chest disconnected.
            connected = new ChestSession(store, chest, local);
        }

        internal static void OnSlotWritten(PlayerStore store)
        {
            try
            {
                var chests = FindOwnedChests();
                PersistReceipt(store, chests.Length != 0);
                if (skipPublish || chests.Length == 0)
                    return;
                if (chests.Length > 1)
                {
                    ModEntry.Warn("本档有多只已购共享箱，本次保存保留上一版共享库存");
                    return;
                }

                var chest = chests[0];
                if (connected == null || connected.store != store || !ReferenceEquals(connected.Chest, chest))
                {
                    ModEntry.Warn("原版已保存，共享箱尚未接入，保留上一版共享库存");
                    return;
                }

                var contents = ChestGraph.CaptureChest(store, chest);
                files.Publish(store, contents);
            }
            catch (Exception error) { ModEntry.Warn("原版已保存，共享箱快照未能发布", error); }
        }

        private static void PersistReceipt(PlayerStore store, bool ownsChest)
        {
            try { DoctorSales.PublishReceipt(store, ownsChest); }
            catch (Exception error) { ModEntry.Warn("保存共享箱购买收据失败", error); }
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SaveGame))]
    internal static class NativeSave
    {
        internal static ChestSession Overlay { get; private set; }

        private static void Prefix(PlayerStore __instance, out ChestSession __state)
        {
            __state = Overlay;
            Overlay = ModEntry.Enabled ? ChestSession.ForStore(__instance) : null;
        }

        private static void Finalizer(ChestSession __state) => Overlay = __state;
    }

    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.EncodeNodes))]
    internal static class EncodeChest
    {
        private static void Postfix(GraphNodeStorage __0, ref List<SaveItemNode> __result,
            Dictionary<GameItem, long> ___itemHeap)
        {
            var overlay = NativeSave.Overlay;
            // Mod snapshots encode the chest itself. Native saves encode its containing inventory.
            if (overlay == null || ReferenceEquals(__0, overlay.Chest))
                return;

            try
            {
                var chest = overlay.Chest;
                if (!___itemHeap.TryGetValue(chest, out long rootId))
                    return;

                var store = PlayerStore.Instance;
                var sheetNodes = ChestGraph.Sheets(chest).Select(sheet => sheet.Node).ToArray();
                var live = ChestGraph.FromChest(__result, rootId, sheetNodes);
                var (localNodes, localFeatures) = live.KeepLocal(
                    overlay.Local, __result, store.savedItemFeatureList, ChestGraph.FeaturesIn(chest));
                __result = localNodes;
                store.savedItemFeatureList = localFeatures;
            }
            catch (Exception error)
            {
                ChestSession.BlockPublication();
                ModEntry.Warn("保留共享箱的原版本地库存失败", error);
            }
        }
    }

    [HarmonyPatch(typeof(PlayerStore), "WriteSlotFile")]
    internal static class PublishAfterSlotWrite
    {
        private static void Postfix(PlayerStore __instance, bool __runOriginal)
        {
            if (ModEntry.Enabled && __runOriginal)
                ChestSession.OnSlotWritten(__instance);
        }
    }
}
