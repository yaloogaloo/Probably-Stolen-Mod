using System;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace SharedStorageChestV2
{
    internal sealed class ChestSnapshot
    {
        public string Nodes;
        public string Features;
        public int[] SheetNodes;
    }

    internal sealed class Revision
    {
        public int Format;
        public long Number;
        public string Parent;
        public string Commit;
        public string Source;
        public ChestSnapshot Contents;
        public bool EmptyConfirmed;
        public bool Pending;
        [JsonIgnore] internal int[] Counts;
    }

    internal sealed class SnapshotFiles
    {
        private const string First = "shared-a.json";
        private const string Second = "shared-b.json";

        private sealed class Envelope
        {
            public string Body;
            public string Digest;
        }

        internal Revision Latest { get; private set; }
        internal bool Quarantined { get; private set; }
        private string latestFile;

        internal SnapshotFiles()
        {
            var first = Read(First, out bool firstExists, out bool firstNewFormat);
            var second = Read(Second, out bool secondExists, out bool secondNewFormat);
            if (first == null && second == null && (firstExists || secondExists))
                throw new InvalidOperationException("QUARANTINE：没有可用的共享快照");
            if (first != null && second != null && first.Number == second.Number && first.Commit != second.Commit)
                throw new InvalidOperationException("QUARANTINE：两份共享快照的修订号冲突");

            bool useSecond = second != null && (first == null || second.Number > first.Number);
            Latest = useSecond ? second : first;
            latestFile = useSecond ? Second : first != null ? First : null;
            Quarantined = firstNewFormat || secondNewFormat;
            if (Latest != null && !Latest.EmptyConfirmed && IsEmpty(Latest))
            {
                var older = useSecond ? first : second;
                if (older != null && !IsEmpty(older))
                {
                    Latest = older;
                    latestFile = useSecond ? First : Second;
                    Quarantined = true;
                }
                else if (older == null && (useSecond ? firstExists : secondExists))
                    throw new InvalidOperationException("QUARANTINE：仅剩未确认的空记录，保留原版本地库存");
            }
            if (Quarantined)
                ModEntry.Warn("QUARANTINE：存在未确认的空记录或不兼容版本，本次只读恢复，暂停共享写入");
            if (Latest != null)
            {
                ModEntry.Log($"SNAPSHOT_SELECTED {latestFile} revision={Latest.Number} source={Latest.Source}");
                if (Latest.EmptyConfirmed)
                    ModEntry.Log($"EMPTY_DATA_CONFIRMED {latestFile} revision={Latest.Number}");
            }
        }

        internal void Publish(PlayerStore store, ChestSnapshot contents)
        {
            if (Quarantined)
                return;
            var counts = ChestGraph.Counts(contents);
            var revision = new Revision
            {
                Format = 1,
                Number = checked((Latest?.Number ?? 0) + 1),
                Parent = Latest?.Commit ?? "",
                Commit = Guid.NewGuid().ToString("N"),
                Source = SourceKey(store),
                Contents = contents,
                EmptyConfirmed = counts[0] == 0 && counts[1] == 0,
                Counts = counts
            };
            var file = latestFile == First ? Second : First;
            revision.Pending = true;
            Write(file, revision);
            revision.Pending = false;
            Write(file, revision);
            latestFile = file;
            Latest = revision;
            ModEntry.Log($"COMMIT_SUCCESS {file} revision={revision.Number} sheets={counts[0]}/{counts[1]}");
            if (revision.EmptyConfirmed)
                ModEntry.Log("EMPTY_DATA_CONFIRMED：已接入的两张实际 Sheet 均为空");
        }

        private static bool IsEmpty(Revision revision) => Array.TrueForAll(revision.Counts, count => count == 0);

        internal static string SourceKey(PlayerStore store) => $"{store.saveSlotId}:{store.runID}";

        internal static string Digest(string value)
        {
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }

        private static Revision Read(string file, out bool exists, out bool versionMismatch)
        {
            exists = false;
            versionMismatch = false;
            try
            {
                exists = ModHelper.ModDataFileExists(ModEntry.Id, file);
                if (!exists)
                {
                    ModEntry.Log($"DATA_NOT_FOUND {file}");
                    return null;
                }

                var envelope = JsonConvert.DeserializeObject<Envelope>(
                    ModHelper.ReadModDataFileText(ModEntry.Id, file));
                if (envelope?.Body == null || envelope.Digest != Digest(envelope.Body))
                    throw new InvalidOperationException("校验不符");

                var revision = JsonConvert.DeserializeObject<Revision>(envelope.Body);
                if (revision != null && revision.Format != 1)
                {
                    versionMismatch = true;
                    ModEntry.Warn($"SNAPSHOT_VERSION_MISMATCH {file} format={revision.Format} revision={revision.Number}");
                    return null;
                }
                var contents = revision?.Contents;
                if (revision == null || revision.Number < 1 ||
                    !Guid.TryParseExact(revision.Commit, "N", out _) ||
                    string.IsNullOrEmpty(revision.Source) || revision.Parent == null ||
                    string.IsNullOrEmpty(contents?.Nodes) || contents.Features == null ||
                    contents.SheetNodes?.Length != 2 ||
                    contents.SheetNodes[0] < 0 || contents.SheetNodes[1] < 0 ||
                    contents.SheetNodes[0] == contents.SheetNodes[1])
                    throw new InvalidOperationException("记录格式无效");
                Convert.FromBase64String(contents.Features);
                var counts = ChestGraph.Counts(contents);
                if (revision.EmptyConfirmed && (counts[0] != 0 || counts[1] != 0))
                    throw new InvalidOperationException("空记录标记与库存不一致");
                if (revision.Pending)
                {
                    ModEntry.Warn($"SNAPSHOT_PENDING {file} revision={revision.Number} digest=OK sheets={counts[0]}/{counts[1]}");
                    return null;
                }
                revision.Counts = counts;
                ModEntry.Log($"SNAPSHOT_VALID {file} revision={revision.Number} digest=OK " +
                    $"sheets={counts[0]}/{counts[1]} emptyConfirmed={revision.EmptyConfirmed}");
                return revision;
            }
            catch (Exception error)
            {
                exists = true;
                ModEntry.Warn($"SNAPSHOT_INVALID {file}", error);
                return null;
            }
        }

        private static void Write(string file, Revision revision)
        {
            var body = JsonConvert.SerializeObject(revision);
            var text = JsonConvert.SerializeObject(new Envelope { Body = body, Digest = Digest(body) });
            ModHelper.WriteModDataFileText(ModEntry.Id, file, text);
            if (ModHelper.ReadModDataFileText(ModEntry.Id, file) != text)
                throw new InvalidOperationException($"{file} 读回校验失败");
        }
    }
}
