using System;
using System.Collections.Generic;

namespace DeepSpaceTCG
{
    internal enum AlbumFaceState
    {
        Missing = 0,
        Loaded = 1,
        Failed = 2
    }

    internal sealed class AlbumDisplayStats
    {
        public int Stored;
        public int View;
        public int Slot;
        public int Pending;
        public int Loaded;
        public int Failed;
        public int Unknown;

        public override string ToString() =>
            $"Stored={Stored} View={View} Slot={Slot} Pending={Pending} Loaded={Loaded} Failed={Failed} Unknown={Unknown}";
    }

    // Unity-free album page contract: slots follow inventory rows, faces load afterwards.
    internal static class AlbumDisplay
    {
        public static AlbumDisplayStats Measure(
            Album album,
            Album.Row[] view,
            int page,
            Func<Album.Row, AlbumFaceState> faceOf)
        {
            var stats = new AlbumDisplayStats();
            if (album != null) stats.Stored = album.Stored.Count;
            view ??= Array.Empty<Album.Row>();
            stats.View = view.Length;
            int pageSize = Album.Filter.PageSize;
            int start = Math.Max(0, page) * pageSize;
            for (int i = 0; i < view.Length; i++)
                if (view[i] != null && view[i].Unresolved) stats.Unknown++;
            for (int i = 0; i < pageSize; i++)
            {
                int index = start + i;
                var row = index < view.Length ? view[index] : null;
                if (row == null) continue;
                stats.Slot++;
                if (row.Unresolved)
                {
                    stats.Failed++;
                    continue;
                }
                var face = faceOf != null ? faceOf(row) : AlbumFaceState.Missing;
                if (face == AlbumFaceState.Loaded) stats.Loaded++;
                else if (face == AlbumFaceState.Failed) stats.Failed++;
                else stats.Pending++;
            }
            return stats;
        }

        public static bool ShouldCreateSlot(Album.Row row) => row != null;

        public static bool FaceLoadBlockedByOpening(bool openingActive)
        {
            _ = openingActive;
            return false;
        }
    }

    internal sealed class AlbumFacePump
    {
        public bool OpeningActive { get; set; }
        public int Epoch;
        readonly Queue<(int epoch, int slot, string key)> pending = new Queue<(int, int, string)>();
        public int PendingCount => pending.Count;

        public void BeginPage(int epoch, IEnumerable<(int slot, string key, AlbumFaceState face, bool unresolved)> slots)
        {
            Epoch = epoch;
            pending.Clear();
            if (slots == null) return;
            foreach (var slot in slots)
            {
                if (slot.unresolved || slot.face == AlbumFaceState.Loaded) continue;
                pending.Enqueue((epoch, slot.slot, slot.key));
            }
        }

        public bool Tick(Func<string, AlbumFaceState> load, out int slot, out string key)
        {
            slot = -1;
            key = null;
            if (AlbumDisplay.FaceLoadBlockedByOpening(OpeningActive)) return false;
            while (pending.Count > 0)
            {
                var next = pending.Dequeue();
                if (next.epoch != Epoch) continue;
                slot = next.slot;
                key = next.key;
                load?.Invoke(next.key);
                return true;
            }
            return false;
        }

        public void Close()
        {
            Epoch++;
            pending.Clear();
        }
    }
}
