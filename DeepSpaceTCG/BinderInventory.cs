using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        internal const string MigrationKey = "album.storage_migration.v2";
        private readonly Album discovery = new Album();
        private BinderStorage opened;
        private Album album => opened?.Cards;
        private bool awaitingBook;
        private float nextBookCheck;

        // Collect all usable owned items across vanilla player-accessible inventories
        // in priority order: bag/backpack first, then counters/storage/other accessible roots (including trashcan).
        internal static List<GameItem> PlayerItems(EmporiumEntry store)
        {
            var items = new List<GameItem>();
            if (store is null) return items;
            foreach (var root in new GraphNodeStorage[] {
                store.invElement, store.selectedBackpack, store.frontInvinvElement,
                store.backInvinvElement, store.backInvinvElementCounter, store.showcaseElement,
                store.stashHolderElement, store.bazarLeftinvElement, store.afterhourInventory,
                store.afterhourPocketSlotInvLeft, store.afterhourPocketSlotInvRight,
                store.afterhourPocketSlotInvBackpack, store.afterhourWindow, store.hirelingInv,
                store.docInvElement, store.trashInvElement, store.trashcanInvElement,
                store.vendingFountainElement, store.vendingMachineElement
            })
                if (root != null) GraphUtils.CollectAllChildrenType<GameItem>(root, items);
            return items.Distinct().Where(CanUseItem).ToList();
        }

        internal static List<GameItem> InventoryItems(EmporiumEntry store) =>
            PlayerItems(store).Where(i => i?.identifier == BinderId ||
                i?.identifier?.StartsWith(Market.Prefix, StringComparison.Ordinal) == true).ToList();

        internal static bool CanUseItem(GameItem item) =>
            item?.parentInventory != null && GeneralHelper.IsItemEffectivelyOwned(item) && item.MayRemove();

        internal static List<GameItem> Books(EmporiumEntry store) =>
            InventoryItems(store).Where(item => item.identifier == BinderId).ToList();

        internal static GameItem PreferredBook(List<GameItem> books, GameItem current) =>
            current != null && books.Contains(current) ? current : books.FirstOrDefault();

        // Reserve the target in its own snapshot before publishing Applying. Never
        // replay a half-finished migration onto another book if this one disappears.
        internal static bool MigrateBooks(IReadOnlyList<GameItem> books, Func<string,string> get,
            Action<string,string> set)
        {
            string state = get(MigrationKey) ?? "";
            void Complete()
            {
                set(MigrationKey, "Completed");
                if (get(MigrationKey) != "Completed") return;
                if (!string.IsNullOrEmpty(get(StoredKey))) set(StoredKey, "");
                if (!string.IsNullOrEmpty(get(LockedKey))) set(LockedKey, "");
            }
            if (state == "Completed")
            {
                if (!string.IsNullOrEmpty(get(StoredKey)) || !string.IsNullOrEmpty(get(LockedKey))) Complete();
                return true;
            }
            string stored = get(StoredKey) ?? "", locked = get(LockedKey) ?? "";
            if (stored.Length == 0 && locked.Length == 0) { Complete(); return true; }
            if (state.Length == 0) { state = "Pending"; set(MigrationKey, state); }
            if (books.Count == 0) return false;
            BinderStorage target;
            string token;
            if (state == "Pending")
            {
                target = BinderStorage.Read(books[0]);
                if (target == null) return false;
                token = Guid.NewGuid().ToString("N");
                target.Migration = "P" + token;
                if (!target.Commit()) return false;
                set(MigrationKey, "Applying:" + token);
                if (get(MigrationKey) != "Applying:" + token) return false;
            }
            else if (state.StartsWith("Applying:", StringComparison.Ordinal))
            {
                token = state.Substring("Applying:".Length);
                target = books.Select(BinderStorage.Read).FirstOrDefault(b =>
                    b != null && (b.Migration == "D"+token || b.Migration == "P"+token));
                if (target == null) return false;
                if (target.Migration == "D"+token) { Complete(); return true; }
            }
            else return false;

            var legacy = new Album();
            legacy.RestoreStored(stored);
            legacy.RestoreLocked(locked);
            // Never silently drop malformed or duplicate rows accepted by the old permissive reader.
            if (legacy.SaveStored() != stored.Replace("\r","").TrimEnd('\n') ||
                legacy.Locked.Any(k => k.IndexOfAny(new[]{',','=','\r'}) >= 0)) return false;
            foreach (var pair in legacy.Stored)
            {
                if (target.Cards.StoredCount(pair.Key) > int.MaxValue - pair.Value) return false;
                target.Cards.AddStored(pair.Key, pair.Value);
            }
            target.Cards.Locked.UnionWith(legacy.Locked);
            target.Migration = "D"+token;
            if (!target.Commit()) return false;
            var check = BinderStorage.Read(target.Book);
            if (check == null || check.Migration != target.Migration ||
                check.Cards.SaveStored() != target.Cards.SaveStored() ||
                !check.Cards.Locked.SetEquals(target.Cards.Locked)) return false;
            Complete();
            return true;
        }

        private void CheckMigration(List<GameItem> books)
        {
            if (!awaitingBook) return;
            awaitingBook = !MigrateBooks(books, k => ModHelper.GetModData(id,k,""),
                (k,v) => ModHelper.SetModData(id,k,v));
            if (!awaitingBook) DiscoverBooks(books);
        }

        private void DiscoverBooks(IEnumerable<GameItem> books)
        {
            int count = discovery.Known.Count;
            foreach (var book in books)
            {
                var snapshot = BinderStorage.Read(book);
                if (snapshot != null) discovery.Known.UnionWith(snapshot.Cards.Stored.Keys);
            }
            if (discovery.Known.Count != count) ModHelper.SetModData(id, AlbumKey, discovery.Save());
        }

        private void OpenBook(GameItem book)
        {
            if (book?.identifier != BinderId || !CanUseItem(book)) return;
            var books = Books(EmporiumEntry.Instance);
            if (!books.Contains(book)) books.Insert(0, book);
            CheckMigration(books);
            var next = BinderStorage.Read(book);
            if (next == null) return;
            if (opened != null && opened.Book != book) CustomUIManager.Instance?.CloseWindow(AlbumId);
            opened = next;
            DiscoverBooks(new[]{book});
            if (!AlbumWindowVisible()) EnsureAlbumWindow();
            ShowAlbum();
        }

        private bool ValidOpenBook() => opened != null && opened.Current && CanUseItem(opened.Book);

        private void TickBooks()
        {
            if (awaitingBook && UnityEngine.Time.unscaledTime >= nextBookCheck)
            {
                nextBookCheck = UnityEngine.Time.unscaledTime + 1;
                CheckMigration(Books(EmporiumEntry.Instance));
            }
            if (opened == null) return;
            if (!CanUseItem(opened.Book))
            {
                opened = null;
                CustomUIManager.Instance?.CloseWindow(AlbumId);
            }
            else if (!opened.Current)
            {
                opened = BinderStorage.Read(opened.Book);
                RefreshOpenAlbum();
            }
        }

        private long AllBooksValue()
        {
            long sum = 0;
            foreach (var book in Books(EmporiumEntry.Instance))
            {
                long value = BinderStorage.Read(book)?.Cards.Total(pool,market,league) ?? 0;
                sum += Math.Min(value, long.MaxValue-sum);
            }
            return sum;
        }
    }
}
