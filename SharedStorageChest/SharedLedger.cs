using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace SharedStorageChest;

internal sealed class StoredItem
{
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public int Sheet;
    public string Nodes;
    public string Features;
}

internal sealed class RunReceipt
{
    public int Slot;
    public string Purchase;
    public string Transfer;
    public string Head;
    public string LegacyTransfer;
    public long? HistorySince;
    public List<OwnershipChange> Ownership;

    internal bool Conflicts(PlayerStore store, Dictionary<int, SaveItemNode> outside)
    {
        string transaction = ModEntry.Get(store, ModEntry.TransactionKey);
        if (!long.TryParse(ModEntry.Get(store, ModEntry.HistoryRevisionKey), out long seen))
        {
            var legacy = HistorySince.HasValue ? LegacyTransfer : Transfer;
            if (!string.IsNullOrEmpty(legacy) && transaction != legacy) return true;
            seen = HistorySince ?? 0;
        }

        return Ownership?.Any(change => change.Revision > seen && change.Deposits.Any(deposit =>
            outside.TryGetValue(deposit.Id, out var node) && node.identifier == deposit.Item &&
            node.unitCount > deposit.Remaining)) == true;
    }
}

internal sealed class OwnershipChange
{
    public long Revision;
    public List<DepositWitness> Deposits;
}

internal sealed class DepositWitness
{
    public int Id;
    public string Item;
    public int Remaining;
}

internal sealed class PendingTransfer
{
    public string Id;
    public string Run;
    public int Slot;
    public long BaseRevision;
    public string Previous;
    public string Purchase;
    public List<StoredItem> Items;
    public Dictionary<int, int> RequiredItems;
    public HashSet<int> ExcludedItems { get; set; } // v0.2.0 stored these items only in the ledger
    public Dictionary<int, int> ChestItems; // v0.3.0 verifies the native copy
    public bool RequireChest;
    public string NativeInventoryHash;
    public string PreviousHead;
    public List<DepositWitness> Deposits;
}

internal sealed class SharedSession
{
    private const string FileName = "native-save-session.json";
    public string Id;
    public string Run;
    public int Slot;

    internal static SharedSession Read()
    {
        if (!ModHelper.ModDataFileExists(ModEntry.Id, FileName)) return null;
        var session = JsonConvert.DeserializeObject<SharedSession>(ModHelper.ReadModDataFileText(ModEntry.Id, FileName));
        if (string.IsNullOrEmpty(session?.Id) || string.IsNullOrEmpty(session.Run) || session.Slot < 0)
            throw new IOException("The shared session recovery record is unreadable.");
        return session;
    }

    internal static SharedSession Begin(PlayerStore store)
    {
        if (Read() != null) throw new IOException("An earlier shared session needs recovery.");
        var session = new SharedSession { Id = Guid.NewGuid().ToString("N"), Run = store.runID, Slot = store.saveSlotId };
        string data = JsonConvert.SerializeObject(session);
        ModHelper.WriteModDataFileText(ModEntry.Id, FileName, data);
        if (ModHelper.ReadModDataFileText(ModEntry.Id, FileName) != data)
            throw new IOException("Could not verify shared session recovery data.");
        return session;
    }

    internal void Release()
    {
        if (Read()?.Id == Id) ModHelper.DeleteModDataFile(ModEntry.Id, FileName);
    }
}


internal sealed class SharedLedger
{
    private const string Legacy = "ledger.json";
    private const string Started = "ledger-v3-started";
    private static string Bank(long generation) => $"ledger-v3-{generation % 2}.json";

    public int Format = 1;
    public long Generation;
    public long Revision;
    public List<StoredItem> Items = new();
    public Dictionary<string, RunReceipt> Runs = new(StringComparer.Ordinal);
    public PendingTransfer Pending;
    [JsonIgnore]
    internal bool UncertainHistory;

    private sealed class Envelope
    {
        public string Data;
        public string Checksum;
    }

    internal static string Hash(string payload)
    {
        using var hash = SHA256.Create();
        return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(payload)));
    }

    internal static SharedLedger Read(bool forHistory = false)
    {
        SharedLedger latest = null;
        Exception damaged = null;
        for (int bank = 0; bank < 2; bank++)
        {
            string name = Bank(bank);
            if (!ModHelper.ModDataFileExists(ModEntry.Id, name)) continue;
            try
            {
                var entry = ReadFile(name);
                if (entry.Generation <= 0 || Bank(entry.Generation) != name)
                    throw new IOException("Shared ledger generation is invalid.");
                if (latest == null || entry.Generation > latest.Generation) latest = entry;
            }
            catch (Exception error) { damaged = error; }
        }

        if (damaged != null && !(forHistory || latest?.Pending != null))
            throw new IOException("A shared ledger generation is unreadable. Both versions have been preserved.", damaged);
        if (latest != null)
        {
            latest.UncertainHistory = damaged != null && latest.Pending == null;
            return latest;
        }
        if (ModHelper.ModDataFileExists(ModEntry.Id, Started))
            throw new IOException("The upgraded shared ledger generations are missing.");
        if (ModHelper.ModDataFileExists(ModEntry.Id, Legacy))
        {
            try { return ReadFile(Legacy); }
            catch when (forHistory && ModHelper.ModDataFileExists(ModEntry.Id, Legacy + ".previous"))
            {
                var backup = ReadFile(Legacy + ".previous");
                backup.UncertainHistory = true;
                return backup;
            }
        }
        if (damaged != null || ModHelper.ModDataFileExists(ModEntry.Id, Legacy + ".previous"))
            throw new IOException("No verified shared ledger is available.");
        return new SharedLedger();
    }

    private static SharedLedger ReadFile(string name)
    {
        var envelope = JsonConvert.DeserializeObject<Envelope>(ModHelper.ReadModDataFileText(ModEntry.Id, name));
        if (envelope?.Data == null || envelope.Checksum != Hash(envelope.Data))
            throw new IOException("Shared ledger checksum failed.");
        var ledger = JsonConvert.DeserializeObject<SharedLedger>(envelope.Data);
        if (ledger?.Format != 1 || ledger.Revision < 0 || ledger.Items == null || ledger.Runs == null ||
            (ledger.Pending != null && ledger.Pending.BaseRevision != ledger.Revision))
            throw new IOException("Shared ledger format or revision is invalid.");
        return ledger;
    }

    internal void Write()
    {
        long previous = Generation;
        Generation = checked(previous + 1);
        try
        {
            string bank = Bank(Generation);
            string data = JsonConvert.SerializeObject(this);
            string contents = JsonConvert.SerializeObject(new Envelope { Data = data, Checksum = Hash(data) });
            ModHelper.WriteModDataFileText(ModEntry.Id, bank, contents);
            if (ModHelper.ReadModDataFileText(ModEntry.Id, bank) != contents)
                throw new IOException("Could not verify the new shared ledger generation.");
            if (!ModHelper.ModDataFileExists(ModEntry.Id, Started))
                ModHelper.WriteModDataFileText(ModEntry.Id, Started, "1");
        }
        catch
        {
            Generation = previous;
            throw;
        }
    }

    internal void Resolve(PlayerStore store, bool latestNativeSlot, SavedInventory confirmed = null)
    {
        var pending = Pending;
        if (pending == null) return;
        if (!latestNativeSlot || pending.Run != store.runID || pending.Slot != store.saveSlotId)
            throw new IOException($"Shared transfer awaits verification in the latest save of slot {pending.Slot}.");

        string transaction = ModEntry.Get(store, ModEntry.TransactionKey);
        bool committed = transaction == pending.Id;
        if (committed)
        {
            ConfirmEvidence(store, pending, confirmed);
            if (pending.Items != null)
            {
                Items = pending.Items;
                Revision = checked(Revision + 1);
            }
            Runs.TryGetValue(pending.Run, out var previous);
            var receipt = previous ?? new RunReceipt { Slot = pending.Slot, Purchase = pending.Purchase };
            if (pending.NativeInventoryHash != null)
            {
                if (!receipt.HistorySince.HasValue)
                {
                    receipt.HistorySince = pending.BaseRevision;
                    receipt.LegacyTransfer = receipt.Transfer;
                }
                receipt.Head = pending.Id;
                if (pending.Deposits?.Count > 0)
                    (receipt.Ownership ??= new List<OwnershipChange>()).Add(new OwnershipChange
                    {
                        Revision = Revision, Deposits = pending.Deposits
                    });
            }
            if (pending.Items != null) receipt.Transfer = pending.Id;
            Runs[pending.Run] = receipt;
        }
        else if (transaction != pending.Previous &&
                 (pending.PreviousHead == null || transaction != pending.PreviousHead))
            throw new IOException("The source slot has an unexpected transaction. Both states have been preserved.");

        Pending = null;
        Write();
        ModEntry.Log.Log(committed
            ? $"Confirmed slot {pending.Slot}, transaction {pending.Id}, shared revision {Revision}, entries {Items.Count}."
            : $"Discarded uncommitted transaction {pending.Id} for slot {pending.Slot}.");
    }

    private static void ConfirmEvidence(PlayerStore store, PendingTransfer pending, SavedInventory confirmed)
    {
        if (ModEntry.Get(store, ModEntry.TransactionKey) != pending.Id)
            throw new IOException("The native save does not contain the staged transaction.");
        if (ModEntry.Get(store, ModEntry.VerifiedTransferKey) == pending.Id) return;
        Verify(store, pending, confirmed);
        // A later local-only save can move items after their ownership
        // was proved. Carry the proof forward only with this exact transaction.
        ModEntry.Set(store, ModEntry.VerifiedTransferKey, pending.Id);
    }

    private static void Verify(PlayerStore store, PendingTransfer pending, SavedInventory confirmed)
    {
        if (ModEntry.Get(store, ModEntry.ReceiptKey) != pending.Purchase)
            throw new IOException("The native save did not persist the purchase receipt.");
        if (!pending.RequireChest && pending.RequiredItems.Count == 0 && pending.ExcludedItems?.Count is not > 0 &&
            pending.ChestItems == null && pending.NativeInventoryHash == null) return;

        var native = confirmed ?? SavedInventory.Read(store, pending.Purchase, pending.ExcludedItems);
        if (pending.NativeInventoryHash != null && (confirmed == null
                ? !native.MatchesHash(pending.NativeInventoryHash) : !confirmed.Matches(store)))
            throw new IOException("The native save does not contain the staged inventory snapshot.");
        if ((pending.RequireChest || pending.ChestItems != null) && !native.HasChest)
            throw new IOException("The native save does not contain the shared chest.");
        if (pending.RequiredItems.Any(pair => !native.Outside.TryGetValue(pair.Key, out var node) ||
                node.unitCount != pair.Value) ||
            pending.ChestItems != null && !SameItems(native.Inside, pending.ChestItems))
            throw new IOException("The native save does not match the expected chest and withdrawal quantities.");
    }

    private static bool SameItems(Dictionary<int, int> actual, Dictionary<int, int> expected) =>
        actual.Count == expected.Count && expected.All(pair =>
            actual.TryGetValue(pair.Key, out int count) && count == pair.Value);
}
