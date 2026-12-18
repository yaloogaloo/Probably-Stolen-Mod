using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine.SceneManagement;

namespace SharedStorageChest;

internal static class SharedInventory
{
    private static GameItem chest;
    private static Dictionary<int, GameItem> baselineMembers;
    private static GameGridInventory[] sheets;
    private static SavedInventory loadedInventory;
    private static string baseline;
    private static long revision;
    private static SharedLedger loadLedger;
    private static SharedSession session;
    private static bool sessionClean;
    private static string suspendedSession;

    internal static void Reset()
    {
        chest = null;
        baselineMembers = null;
        sheets = null;
        loadedInventory = null;
        baseline = null;
        loadLedger = null;
        session = null;
        sessionClean = false;
        suspendedSession = null;
    }

    internal static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "EmporiumMenu") EndSession();
    }

    internal static void EndSession()
    {
        try
        {
            if (sessionClean) session?.Release();
        }
        catch (Exception error) { Pause(error.Message); }
        finally { Reset(); }
    }

    internal static void NewGame(string _) => EndSession();

    internal static void LoadEarly()
    {
        EndSession();
        try
        {
            var store = PlayerStore.Instance;
            var data = NewGameData.Instance;
            bool latest = string.IsNullOrEmpty(data.saveFile) || data.saveFile == $"save_{data.saveSlot}.es3";
            var held = SharedSession.Read();
            if (held?.Slot == store.saveSlotId) suspendedSession = held.Id;
            string purchase = ModEntry.Get(store, ModEntry.ReceiptKey);
            if (string.IsNullOrEmpty(purchase) && held == null && string.IsNullOrEmpty(ModEntry.Get(store, ModEntry.LocalOnlyKey))) return;
            bool localOnly = !string.IsNullOrEmpty(ModEntry.Get(store, ModEntry.LocalOnlyKey));
            if (held != null && (held.Run != store.runID || held.Slot != store.saveSlotId || !latest || localOnly))
                throw new IOException($"Shared recovery is paused in slot {held.Slot}. Its native save remains available.");
            var ledger = SharedLedger.Read();
            var pending = ledger.Pending;
            if (pending?.Slot == store.saveSlotId)
            {
                // Historical saves may continue natively, without being mistaken for the
                // current on-disk state that can complete or cancel an earlier transfer.
                suspendedSession ??= pending.Id;
                if (pending.Run == store.runID && pending.Purchase == purchase && latest && !localOnly)
                {
                    ledger.Resolve(store, true);
                    suspendedSession = null;
                }
            }
            if (held != null && ledger.Pending == null)
            {
                held.Release();
                suspendedSession = null;
            }
            loadLedger = ledger;
        }
        catch (Exception error) { Pause("Transfer recovery: " + error.Message); }
    }

    internal static void LoadLate()
    {
        if (loadLedger == null || string.IsNullOrEmpty(ModEntry.Get(PlayerStore.Instance, ModEntry.ReceiptKey))) return;
        var candidates = SavedRoots(EmporiumEntry.Instance)
            .Where(root => root != null)
            .SelectMany(root => GraphUtils.FindAllChildrenType<GameItem>(root, null, null))
            .Where(SharedChestItem.IsPurchased).Distinct().ToArray();
        if (candidates.Length == 1) Attach(candidates[0], true);
        else if (candidates.Length > 1) Pause("More than one native chest has the purchase receipt.");
        loadLedger = null;
    }

    private static IEnumerable<GameInventory> SavedRoots(EmporiumEntry e)
    {
        yield return e.invElement;
        yield return e.backInvinvElement;
        yield return e.hiddenElement;
        yield return e.showcaseElement;
        yield return e.soldElement;
        yield return e.hirelingWindow?.child as GameInventory;
        yield return e.vendingMachineElement;
        yield return e.vendingFountainElement;
        yield return e.trashcan?.contentWindow?.child as GameInventory;
        yield return e.dossier?.contentWindow?.child as GameInventory;
        yield return e.cassettePlayerElement;
    }

    internal static void Attach(GameItem item, bool loading = false)
    {
        if (chest != null) return;
        chest = item;
        var store = PlayerStore.Instance;
        try
        {
            var native = SharedChestItem.Sheets(item.contentWindow)
                ?? throw new IOException("The native Hypertech sheets are missing.");
            if (!string.IsNullOrEmpty(ModEntry.Get(store, ModEntry.LocalOnlyKey)))
                throw new IOException("This slot has a local-only save from an interrupted shared session. Both versions are preserved.");
            var ledger = loading ? loadLedger : SharedLedger.Read();
            if (ledger == null) return;
            if (ledger.Pending != null)
                throw new IOException($"Load the latest save in slot {ledger.Pending.Slot} to recover its shared transfer.");
            var purchase = ModEntry.Get(store, ModEntry.ReceiptKey);
            var transaction = ModEntry.Get(store, ModEntry.TransactionKey);
            var saved = SavedInventory.Read(store, purchase);
            ledger.Runs.TryGetValue(store.runID, out var receipt);
            if (receipt != null && (receipt.Slot != store.saveSlotId || receipt.Purchase != purchase) ||
                receipt == null && !string.IsNullOrEmpty(transaction))
                throw new IOException("The purchase receipt does not match the ledger's original save slot.");
            if (long.TryParse(ModEntry.Get(store, ModEntry.HistoryRevisionKey), out long seen) && seen > ledger.Revision)
                throw new IOException("The native snapshot is newer than the verified shared ledger.");
            if (ModEntry.Get(store, ModEntry.HistoryConflictKey) == "1" || receipt?.Conflicts(store, saved.Outside) == true)
            {
                ModEntry.Set(store, ModEntry.HistoryConflictKey, "1");
                throw new IOException(ModEntry.Chinese
                    ? "此历史分支可能恢复了已转出的物品，或旧账本缺少归属记录。保留本档库存与全局数据。请加载归属已确认的存档以恢复共享。"
                    : "This branch may restore previously transferred items, or its older ledger lacks ownership evidence. Load a save with verified ownership to resume sharing.");
            }

            var stamp = ModEntry.Get(store, ModEntry.SnapshotKey);
            var current = Fingerprint(Snapshot(native));
            string identities = ModEntry.Get(store, ModEntry.NativeItemsKey);
            if (!string.IsNullOrEmpty(identities) && identities != IdentityStamp(saved.Inside))
                throw new IOException("The saved chest has different item identities or quantities. Both inventories are preserved.");
            if (string.IsNullOrEmpty(stamp) ? native.Any(page => page.childItems.Count != 0) : current != stamp)
                throw new IOException("The native chest differs from its last synchronized snapshot. Both inventories are preserved.");

            session = SharedSession.Begin(store);
            sessionClean = true;
            var members = current != Fingerprint(ledger.Items)
                ? ReplaceContents(native, ledger.Items, out current) : Members(native);
            loadedInventory = saved;
            baseline = current;
            revision = ledger.Revision;
            sheets = native;
            baselineMembers = members;
            ModEntry.Log.Log($"Synchronized the native chest in slot {store.saveSlotId}, revision {revision}, entries {ledger.Items.Count}.");
        }
        catch (Exception error) { Pause(error.Message); }
    }

    private static void Pause(string reason) =>
        ModEntry.Report("Shared sync paused for this session. The native chest remains usable. " + reason);

    private static Dictionary<int, GameItem> Members(GameGridInventory[] grids) =>
        grids.SelectMany(page => GraphUtils.FindAllChildrenType<GameItem>(page, null, null))
            .ToDictionary(item => item.GetUniqueID());

    private static string IdentityStamp(Dictionary<int, int> items) =>
        SharedLedger.Hash(string.Join(",", items.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{pair.Value}")));

    private static List<StoredItem> Snapshot(GameGridInventory[] grids)
    {
        var items = new List<StoredItem>();
        for (int sheet = 0; sheet < grids.Length; sheet++)
        {
            foreach (var item in grids[sheet].childItems)
            {
                if (!ItemCodec.Supported(item))
                    throw new IOException($"'{item.identifier}' cannot be restored across saves. Move it out of the shared chest before saving.");
                var encoded = ItemCodec.Encode(item);
                encoded.Sheet = sheet;
                items.Add(encoded);
            }
        }
        return items;
    }

    private static string Fingerprint(List<StoredItem> items) => SharedLedger.Hash(string.Join("\n",
        items.Select(item => JsonConvert.SerializeObject(item)).OrderBy(text => text, StringComparer.Ordinal)));

    private static Dictionary<int, GameItem> ReplaceContents(GameGridInventory[] native, List<StoredItem> entries, out string fingerprint)
    {
        var previous = native.SelectMany((page, index) => page.childItems.Select(item => (Item: item, Sheet: index))).ToArray();
        var staged = new List<(ItemCodec.Decoded Item, int Sheet)>();
        Dictionary<int, GameItem> members;
        try
        {
            foreach (var entry in entries)
            {
                if (entry.Sheet < 0 || entry.Sheet >= native.Length) throw new IOException("Invalid shared sheet number.");
                staged.Add((ItemCodec.Decode(entry), entry.Sheet));
            }
            foreach (var pair in previous)
                if (!native[pair.Sheet].Expel(pair.Item)) throw new IOException("Could not refresh a native chest slot.");
            foreach (var pair in staged)
            {
                var page = native[pair.Sheet];
                var root = pair.Item.Root;
                if (!page.CheckShapePlacement(root, root.modifiedShape, new List<GameItem>()) || !page.UncheckedAccept(root))
                    throw new IOException("A shared item no longer fits its saved position.");
            }
            foreach (var pair in staged) pair.Item.FinishLoad();
            members = Members(native);
            fingerprint = Fingerprint(Snapshot(native));
        }
        catch
        {
            foreach (var pair in staged)
            {
                try { pair.Item.Root.Destroy(); }
                catch (Exception error) { ModEntry.Report(error.Message); }
            }
            foreach (var pair in previous)
            {
                try
                {
                    if (pair.Item.parentInventory == null) native[pair.Sheet].UncheckedAccept(pair.Item);
                }
                catch (Exception error) { ModEntry.Report(error.Message); }
            }
            sessionClean = previous.All(pair => pair.Item.parentInventory == native[pair.Sheet]) &&
                staged.All(pair => pair.Item.Root.parentInventory == null);
            throw;
        }
        foreach (var pair in previous)
        {
            try { pair.Item.Destroy(); }
            catch (Exception error) { ModEntry.Report("Could not release the detached chest replica: " + error.Message); }
        }
        return members;
    }

    private sealed class SaveAttempt
    {
        internal PendingTransfer Pending;
        internal SharedLedger Ledger;
        internal SavedInventory Native;
        internal string PreviousStamp;
        internal string PreviousRevision;
        internal string PreviousIdentities;
        internal Dictionary<int, GameItem> Members;
        internal bool WroteNative;
        internal bool Prepared;
    }

    private static SaveAttempt saving;

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SaveGame))]
    private static class NativeSave
    {
        private static void Finalizer(PlayerStore __instance)
        {
            var attempt = saving;
            saving = null;
            if (attempt?.Prepared != true || attempt.WroteNative) return;
            try
            {
                ModEntry.Set(__instance, ModEntry.SnapshotKey, attempt.PreviousStamp);
                ModEntry.Set(__instance, ModEntry.HistoryRevisionKey, attempt.PreviousRevision);
                ModEntry.Set(__instance, ModEntry.NativeItemsKey, attempt.PreviousIdentities);
                if (attempt.Pending != null)
                {
                    sessionClean = false;
                    ModEntry.Set(__instance, ModEntry.TransactionKey, attempt.Pending.Previous);
                }
            }
            catch (Exception error) { Pause(error.Message); }
        }
    }

    [HarmonyPatch(typeof(PlayerStore), "WriteSlotFile")]
    private static class NativeWrite
    {
        private static void Prefix(PlayerStore __instance)
        {
            // Rev13 retries only its original I/O. Never throw a Mod error into that path.
            if (saving != null) return;
            try
            {
                if (suspendedSession != null || session != null && !sessionClean)
                {
                    ModEntry.Set(__instance, ModEntry.LocalOnlyKey, suspendedSession ?? session.Id);
                    saving = new SaveAttempt();
                    return;
                }
                var purchase = ModEntry.Get(__instance, ModEntry.ReceiptKey);
                if (string.IsNullOrEmpty(purchase)) return;
                if (session != null)
                {
                    sessionClean = false;
                    ModEntry.Set(__instance, ModEntry.LocalOnlyKey, session.Id);
                }
                Prepare(__instance, purchase);
                if (session != null && saving?.Prepared == true)
                    ModEntry.Set(__instance, ModEntry.LocalOnlyKey, null);
            }
            catch (Exception error)
            {
                if (session != null)
                {
                    sessionClean = false;
                    try { ModEntry.Set(__instance, ModEntry.LocalOnlyKey, session.Id); }
                    catch (Exception markerError) { Pause(markerError.Message); }
                    sheets = null;
                }
                saving = new SaveAttempt();
                Pause($"Original game saving continues. Shared changes were not published. Slot {__instance.saveSlotId}, session {session?.Id ?? suspendedSession ?? "none"}. {error.Message}");
            }
        }

        private static void Postfix(PlayerStore __instance, bool __runOriginal)
        {
            if (saving == null || !__runOriginal) return;
            saving.WroteNative = true;
            if (saving.Native != null) loadedInventory = saving.Native;
            if (saving.Members != null) baselineMembers = saving.Members;
            var pending = saving.Pending;
            if (pending == null)
            {
                if (saving.Prepared) sessionClean = session != null;
                return;
            }
            try
            {
                var ledger = saving.Ledger;
                ledger.Resolve(__instance, true, saving.Native);
                sessionClean = session != null;
                revision = ledger.Revision;
                if (pending.Items != null) baseline = Fingerprint(pending.Items);
            }
            catch (Exception error)
            {
                sessionClean = false;
                // Do not stage another transfer over this evidence. Native play continues.
                sheets = null;
                Pause("The native save succeeded. Reload the latest source slot to finish recovery. " + error.Message);
            }
        }
    }

    private static void Prepare(PlayerStore store, string purchase)
    {
        if (sheets == null && !string.IsNullOrEmpty(ModEntry.Get(store, ModEntry.TransactionKey))) return;

        // A previously saved purchase can continue locally without a journal.
        var ledger = SharedLedger.Read();
        ledger.Runs.TryGetValue(store.runID, out var receipt);
        if (sheets == null && receipt != null) return;
        if (ledger.Pending != null)
            throw new IOException($"Load the latest save in slot {ledger.Pending.Slot} to recover its shared transfer.");
        if (receipt != null && (receipt.Slot != store.saveSlotId || receipt.Purchase != purchase) ||
            sheets != null && ledger.Revision != revision)
            throw new IOException("The shared revision or purchase receipt has changed.");

        var native = SavedInventory.Read(store, purchase);
        bool destroyed = chest is GameItemElement element && element.IsDestroyed();
        var members = sheets == null ? null : destroyed ? new Dictionary<int, GameItem>() : Members(sheets);
        List<StoredItem> items = null;
        if (members != null)
        {
            var unsupported = members.Values.FirstOrDefault(item => !ItemCodec.CanEncode(item) ||
                sheets.Any(page => item.parentInventory == page) && !GeneralHelper.IsItemOwned(item));
            if (unsupported != null)
                throw new IOException($"'{unsupported.identifier}' cannot be restored across saves. The original save retains it.");
            items = destroyed ? new List<StoredItem>() : native.HasChest
                ? native.Snapshot(sheets, members, store.savedItemFeatureList)
                : throw new IOException("Return the shared chest to a saved inventory to synchronize.");
        }
        string stamp = items == null ? null : Fingerprint(items);
        bool changed = items != null && (stamp != baseline || !members.Keys.ToHashSet().SetEquals(baselineMembers.Keys));
        if (changed && baselineMembers.Any(pair => !native.Inside.ContainsKey(pair.Key) &&
                !native.Outside.ContainsKey(pair.Key) && (pair.Value is not GameItemElement savedItem || !savedItem.IsDestroyed())))
            throw new IOException("A withdrawn item is still outside the inventories written by the original save.");
        if (destroyed && !native.HasChest) stamp = null;

        var attempt = new SaveAttempt
        {
            Native = native,
            Prepared = true,
            Ledger = ledger,
            PreviousStamp = ModEntry.Get(store, ModEntry.SnapshotKey),
            PreviousRevision = ModEntry.Get(store, ModEntry.HistoryRevisionKey),
            PreviousIdentities = ModEntry.Get(store, ModEntry.NativeItemsKey),
            Members = members
        };
        if (changed || receipt == null)
        {
            var pending = new PendingTransfer
            {
                Id = Guid.NewGuid().ToString("N"), Run = store.runID, Slot = store.saveSlotId, Purchase = purchase,
                Previous = ModEntry.Get(store, ModEntry.TransactionKey), PreviousHead = receipt?.Head ?? receipt?.Transfer,
                BaseRevision = ledger.Revision, Items = changed ? items : null, NativeInventoryHash = native.ComputeHash(),
                RequiredItems = new Dictionary<int, int>(), RequireChest = stamp != null,
                ChestItems = stamp == null ? null : native.Inside,
                Deposits = changed ? SavedInventory.FindDeposits(loadedInventory, native) : null
            };
            saving = attempt;
            ledger.Pending = pending;
            ledger.Write();
            attempt.Pending = pending;
            ModEntry.Set(store, ModEntry.TransactionKey, pending.Id);
            ModEntry.Log.Log($"Staged shared transaction {pending.Id} before saving slot {pending.Slot}.");
        }
        if (stamp != null)
        {
            ModEntry.Set(store, ModEntry.SnapshotKey, stamp);
            ModEntry.Set(store, ModEntry.NativeItemsKey, IdentityStamp(native.Inside));
            ModEntry.Set(store, ModEntry.HistoryRevisionKey, (ledger.Revision + (changed ? 1 : 0)).ToString());
        }
        saving = attempt;
    }
}
