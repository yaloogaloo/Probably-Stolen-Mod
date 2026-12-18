using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace PreviousTenantGift
{
    [Serializable]
    internal sealed class GiftBatch
    {
        public string id;
        public string items;
        public string features;
        public int count;
        [JsonIgnore]
        public bool IsValid => Guid.TryParseExact(id, "N", out _) && count > 0 &&
            !string.IsNullOrEmpty(items) && !string.IsNullOrEmpty(features);
    }

    [Serializable]
    internal sealed class GiftSubmission
    {
        public string run;
        public int targetDay;
        public string previousBatch;
        public GiftBatch batch;
    }

    internal static class GiftLedger
    {
        internal const string SubmissionKey = "submission";
        private const string Prefix = "latest-";
        private const string Suffix = ".json";
        private static readonly object Sync = new object();

        private static string[] Records() => ModHelper.ListModDataFiles(ModEntry.Id)
            .Where(file => file.Length == Prefix.Length + 19 + 1 + 32 + Suffix.Length &&
                file.StartsWith(Prefix, StringComparison.Ordinal) &&
                file.EndsWith(Suffix, StringComparison.Ordinal))
            .OrderByDescending(file => file, StringComparer.Ordinal)
            .ToArray();

        private static string Digest(string payload)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        }

        private static GiftBatch ReadRecord(string file)
        {
            try
            {
                var record = ModHelper.ReadModDataFileText(ModEntry.Id, file);
                var split = record?.IndexOf('\n') ?? -1;
                if (split < 0)
                    return null;
                var payload = record.Substring(split + 1);
                if (record.Substring(0, split) != Digest(payload))
                    return null;
                var batch = JsonConvert.DeserializeObject<GiftBatch>(payload);
                return batch?.IsValid == true && file.EndsWith("-" + batch.id + Suffix, StringComparison.Ordinal)
                    ? batch : null;
            }
            catch (IOException)
            {
                // Another game process may still be writing this record.
                return null;
            }
        }

        private static (string file, GiftBatch batch) Latest()
        {
            foreach (var file in Records())
            {
                var batch = ReadRecord(file);
                if (batch != null)
                    return (file, batch);
            }
            return (null, null);
        }

        internal static GiftBatch ReadLatest() => Latest().batch;
        internal static void Recover() => Publish(PlayerStore.Instance);

        // Only a successful slot write, or loading its receipt, can publish a gift.
        internal static void Publish(PlayerStore store)
        {
            var receipt = ModHelper.GetModData(ModEntry.Id, SubmissionKey);
            if (string.IsNullOrEmpty(receipt))
                return;
            try
            {
                var submission = JsonConvert.DeserializeObject<GiftSubmission>(receipt);
                if (submission?.batch?.IsValid != true || submission.run != store.runID ||
                    submission.targetDay != StoreStation.GetDayCounter())
                    return;

                lock (Sync)
                {
                    var current = Latest();
                    if (current.batch?.id != submission.batch.id &&
                        (current.batch?.id ?? "") == (submission.previousBatch ?? ""))
                    {
                        var ticks = DateTime.UtcNow.Ticks;
                        if (current.file != null && long.TryParse(current.file.Substring(Prefix.Length, 19), out var prior))
                            ticks = Math.Max(ticks, prior + 1);
                        var file = Prefix + ticks.ToString("D19", CultureInfo.InvariantCulture) + "-" +
                            submission.batch.id + Suffix;
                        var payload = JsonConvert.SerializeObject(submission.batch);

                        // Leave the previous complete file readable until the new one passes verification.
                        ModHelper.WriteModDataFileText(ModEntry.Id, file, Digest(payload) + "\n" + payload);
                        if (ReadRecord(file)?.id != submission.batch.id)
                            throw new IOException("Could not verify the new gift record");

                        foreach (var old in Records().Where(name => string.CompareOrdinal(name, file) < 0))
                            ModHelper.DeleteModDataFile(ModEntry.Id, old);
                        ModEntry.Warn($"Committed gift {submission.batch.id} ({submission.batch.count} items).");
                    }
                }
                ModHelper.RemoveModData(ModEntry.Id, SubmissionKey);
            }
            catch (Exception error)
            {
                ModEntry.Warn($"Gift remains in the saved submission receipt: {error.Message}");
            }
        }
    }
}

