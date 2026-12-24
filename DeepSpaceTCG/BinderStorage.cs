using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DeepSpaceTCG
{
    // A detached snapshot. Only the native item tag is authoritative.
    internal sealed class BinderStorage
    {
        internal const string Key = "deep_space_tcg.album.contents.v2";
        internal readonly GameItem Book;
        internal readonly Album Cards = new Album();
        internal string Migration = "";
        private string original;

        private BinderStorage(GameItem book) { Book = book; }

        private static string Raw(GameItem book) =>
            book.state.TryGetTag(Key, out var tag) ? tag.GetString() : "";

        internal bool Current => Raw(Book) == original;

        internal static BinderStorage Read(GameItem book)
        {
            if (book?.identifier != Entry.BinderId || book.state == null) return null;
            var result = new BinderStorage(book) { original = Raw(book) };
            if (string.IsNullOrEmpty(result.original)) return result;
            var rows = result.original.Split('\n');
            if (!rows[0].StartsWith("2|", StringComparison.Ordinal)) return null;
            result.Migration = rows[0].Substring(2);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 1; i < rows.Length; i++)
            {
                var parts = rows[i].Split('=', ',');
                if (parts.Length != 3 || string.IsNullOrWhiteSpace(parts[0]) || !seen.Add(parts[0]) ||
                    !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int count) ||
                    (parts[2] != "1" && parts[2] != "0")) return null;
                if (count > 0) result.Cards.AddStored(parts[0], count);
                if (parts[2] == "1") result.Cards.Locked.Add(parts[0]);
            }
            return result;
        }

        internal bool Commit()
        {
            if (!Current) return false;
            var rows = new List<string> { "2|" + Migration };
            foreach (string id in Cards.StoredIds)
                rows.Add(id + "=" + Cards.StoredCount(id).ToString(CultureInfo.InvariantCulture) +
                    (Cards.IsLocked(id) ? ",1" : ",0"));
            foreach (string key in Cards.Locked.Where(k => !Cards.Stored.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal))
                rows.Add(key + "=0,1");
            var value = string.Join("\n", rows);
            // TagSystem.Clone copies the dictionary but shares TagState references.
            // Replace the entry, never modify a previously published TagState.
            var tag = new TagState(Key).Enable().SetString(value);
            Book.state.dict[Key] = tag;
            if (Book.modifiedState != null && Book.modifiedState != Book.state)
                Book.modifiedState.dict[Key] = tag.Clone();
            original = value;
            return Current;
        }
    }
}
