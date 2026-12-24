using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        internal const string MigrationKey = "album.storage_migration.v2";
        private readonly Album discovery = new Album();
        private BinderStorage opened;
        private Album album => opened?.Cards;
        private bool awaitingBook;
        private float nextBookCheck;

        // Player-held inventories, including trash. Trade previews stay out because
        // those items fail vanilla ownership, not because of a container blacklist.
        internal static List<GameItem> InventoryItems(EmporiumEntry store)
        {
            var items = new List<GameItem>();
            if (store is null) return items;
            foreach (var root in new GraphNodeStorage[] {
                store.invElement, store.selectedBackpack, store.frontInvinvElement,
                store.backInvinvElement, store.backInvinvElementCounter, store.showcaseElement,
                store.stashHolderElement, store.bazarLeftinvElement, store.afterhourInventory,
                store.afterhourPocketSlotInvLeft, store.afterhourPocketSlotInvRight,
                store.afterhourPocketSlotInvBackpack, store.hirelingInv,
                store.trashInvElement, store.trashcanInvElement
            })
                if (root != null) GraphUtils.CollectAllChildrenType<GameItem>(root, items);
            return items.Distinct().Where(i =>
                CanAccessBook(i) ||
                (i?.identifier?.StartsWith(Market.Prefix, StringComparison.Ordinal) == true && CanUseItem(i))
            ).ToList();
        }

        internal static bool CanUseItem(GameItem item) =>
            item?.parentInventory != null && GeneralHelper.IsItemEffectivelyOwned(item) && item.MayRemove();

        // Opening, packing and valuing a binder follow vanilla ownership. MayRemove
        // is for taking the item out of a container, which trash can lock independently.
        internal static bool CanAccessBook(GameItem item) =>
            item?.identifier == BinderId && item.parentInventory != null && item.state != null &&
            GeneralHelper.IsItemEffectivelyOwned(item);

        internal static List<GameItem> Books(EmporiumEntry store)
        {
            var items = new List<GameItem>();
            if (store is null) return items;
            foreach (var root in new GraphNodeStorage[] {
                store.invElement, store.selectedBackpack, store.frontInvinvElement,
                store.backInvinvElement, store.backInvinvElementCounter, store.showcaseElement,
                store.stashHolderElement, store.bazarLeftinvElement, store.afterhourInventory,
                store.afterhourPocketSlotInvLeft, store.afterhourPocketSlotInvRight,
                store.afterhourPocketSlotInvBackpack, store.hirelingInv,
                store.trashInvElement, store.trashcanInvElement
            })
                if (root != null) GraphUtils.CollectAllChildrenType<GameItem>(root, items);
            return items.Distinct().Where(CanAccessBook).ToList();
        }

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
            }
            if (state == "Completed")
            {
                if (!string.IsNullOrEmpty(get(StoredKey))) Complete();
                return true;
            }
            string stored = get(StoredKey) ?? "";
            if (stored.Length == 0) { Complete(); return true; }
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
            // Never silently drop malformed or duplicate rows accepted by the old permissive reader.
            if (legacy.SaveStored() != stored.Replace("\r","").TrimEnd('\n')) return false;
            foreach (var pair in legacy.Stored)
            {
                if (target.Cards.StoredCount(pair.Key) > int.MaxValue - pair.Value) return false;
                target.Cards.AddStored(pair.Key, pair.Value);
            }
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
                if (snapshot == null) continue;
                foreach (var key in snapshot.Cards.Stored.Keys)
                    discovery.Known.Add(Album.BaseId(key));
            }
            if (discovery.Known.Count != count) ModHelper.SetModData(id, AlbumKey, discovery.Save());
        }

        private void OpenBook(GameItem book)
        {
            var books = Books(EmporiumEntry.Instance);
            CheckMigration(books);
            if (!CanAccessBook(book)) return;
            var next = BinderStorage.Read(book);
            if (next == null) return;
            if (opened != null && opened.Book != book) CustomUIManager.Instance?.CloseWindow(AlbumId);
            opened = next;
            DiscoverBooks(new[]{book});
            LogOpeningInput("album-opened", "none");
            if (!AlbumWindowVisible()) EnsureAlbumWindow();
            ShowAlbum();
        }

        // Debug menu only. Normal play opens a binder solely through item activation.
        private void OpenPreferredBook()
        {
            var books = Books(EmporiumEntry.Instance);
            CheckMigration(books);
            OpenBook(PreferredBook(books, opened?.Book));
        }

        private bool ValidOpenBook() => opened != null && opened.Current && CanAccessBook(opened.Book);

        private void TickBooks()
        {
            if (awaitingBook && UnityEngine.Time.unscaledTime >= nextBookCheck)
            {
                nextBookCheck = UnityEngine.Time.unscaledTime + 1;
                CheckMigration(Books(EmporiumEntry.Instance));
            }
            if (opened == null) return;
            if (!CanAccessBook(opened.Book))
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

        private BinderStorage OpeningBook()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var books = Books(EmporiumEntry.Instance);
            long scanMs = watch.ElapsedMilliseconds;
            CheckMigration(books);
            var book = BinderStorage.Read(PreferredBook(books, opened?.Book));
            watch.Stop();
            LogOpeningTiming("OpeningBook", watch.ElapsedMilliseconds,
                $"scanMs={scanMs} books={books.Count} found={(book != null)}");
            return book;
        }

        internal static bool DepositPack(BinderStorage destination, Card[] draw, Func<bool> consume)
        {
            if (destination == null || !destination.Current || !CanAccessBook(destination.Book) || draw == null) return false;
            foreach (var group in draw.Where(c => c != null).GroupBy(Album.PrintKey))
                if (destination.Cards.StoredCount(group.Key) > int.MaxValue-group.Count()) return false;
            foreach (var card in draw) if (card != null) destination.Cards.AddStored(card);
            if (!destination.Commit()) return false;
            bool consumed=false;
            try { return consumed=consume(); }
            finally
            {
                if (!consumed)
                {
                    foreach (var card in draw) if (card != null) destination.Cards.TakeOneStored(card);
                    destination.Commit();
                }
            }
        }

        internal sealed class DeductionSource
        {
            public BinderStorage Storage;
            public GameItem Book;
            public string Key;
            public Card Card;
            public int Available;
            public bool Locked;
        }

        internal List<DeductionSource> DeductionSources(IEnumerable<GameItem> books)
        {
            var sources = new List<DeductionSource>();
            if (pool == null || books == null) return sources;
            foreach (var book in books.Distinct())
            {
                if (!CanAccessBook(book)) continue;
                var storage = BinderStorage.Read(book);
                if (storage == null) continue;
                foreach (var pair in storage.Cards.Stored)
                {
                    var card = Album.ResolveKey(pool, pair.Key);
                    sources.Add(new DeductionSource {
                        Storage=storage, Book=book, Key=pair.Key, Card=card,
                        Available=pair.Value, Locked=storage.Cards.IsLocked(pair.Key)
                    });
                }
            }
            return sources;
        }

        internal static bool ApplyDeduction(List<DeductionSource> sources, string key, int required, Func<List<GameItem>> inventory)
        {
            if (required <= 0 || string.IsNullOrEmpty(key) || sources == null) return false;
            var books = new HashSet<BinderStorage>();
            int remaining = required;
            foreach (var source in sources.Where(s => s.Key == key).OrderBy(s => s.Locked).ThenByDescending(s => s.Available))
            {
                int count = Math.Min(remaining, source.Available);
                if (source.Storage.Cards.TakeStored(source.Key, count) != count) return false;
                books.Add(source.Storage);
                remaining -= count;
                if (remaining == 0) break;
            }
            if (remaining != 0) return false;
            var live = new HashSet<GameItem>(inventory());
            if (books.Any(b => !live.Contains(b.Book) || !CanAccessBook(b.Book) || !b.Current)) return false;
            foreach (var book in books) if (!book.Commit()) return false;
            return true;
        }
    }
}
