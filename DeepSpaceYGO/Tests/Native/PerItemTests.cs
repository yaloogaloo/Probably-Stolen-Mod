using DeepSpaceYGO;
using System.Reflection;
using System.Text;

internal static class PerItemTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Run()
    {
        var entry = new Entry();
        var dir = new ModItemDirectory();
        typeof(Directory<GameItem>).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dir, null);
        int serial = 1;
        dir.Add(Entry.BinderId, () => entry.ConfigureBinder(new Model(Entry.BinderId) { uniqueId = ++serial }));
        GameItem Book() => DirectoryMaster.Item(Entry.BinderId, true);
        GameItem Reload(GameItem book)
        {
            var nodes = SaveManager.EncodeNodes(book);
            nodes[0].name = nodes[0].shortDescription = "";
            nodes[0].OnBeforeSerialize();
            nodes[0].OnAfterDeserialize();
            var restored = SaveManager.DecodeNodes(nodes);
            restored.onLoaded(restored);
            return restored;
        }

        const string standard = "ygo_001@5";
        const string holo = "ygo_001@5@H";
        const string rainbow = "ygo_001@6@R";
        const string star = "ygo_001@7@S";
        const string missing = "missing_dlc.ygo_999@5";
        var a = Book();
        var b = Book();
        var one = BinderStorage.Read(a);
        one.Cards.AddStored(standard, 3);
        one.Cards.AddStored(holo, 2);
        one.Cards.AddStored(missing, 9);
        one.Cards.ToggleLock(standard);
        one.Cards.ToggleLock("ygo_002@0");
        var two = BinderStorage.Read(b);
        two.Cards.AddStored(standard, 5);
        two.Cards.AddStored(rainbow, 1);
        two.Cards.AddStored(star, 1);
        Check(one.Commit() && two.Commit(), "write");
        a.uniqueId = 9001;
        a = Reload(a);
        b = Reload(b);
        one = BinderStorage.Read(a);
        two = BinderStorage.Read(b);
        Check(one.Cards.StoredCount(standard) == 3 && one.Cards.StoredCount(holo) == 2 &&
              two.Cards.StoredCount(standard) == 5 && two.Cards.StoredCount(rainbow) == 1 &&
              two.Cards.StoredCount(star) == 1 &&
              one.Cards.IsLocked(standard) && one.Cards.IsLocked("ygo_002@0") && !two.Cards.IsLocked(standard) &&
              one.Cards.StoredCount(missing) == 9 && one.Cards.Sequence(missing) == 2, "round trip");
        var clone = (GameItem)typeof(GameItem).GetMethod("CloneLinked").Invoke(a, null);
        var preview = BinderStorage.Read(clone);
        preview.Cards.TakeOneStored(standard);
        Check(preview.Commit() && one.Current && BinderStorage.Read(a).Cards.StoredCount(standard) == 3 &&
            !ReferenceEquals(a.state.dict[BinderStorage.Key], clone.state.dict[BinderStorage.Key]), "clone");
        Check(BinderStorage.Read(Book()).Cards.TotalStored == 0, "fresh");

        var old = new Dictionary<string, string>();
        string Get(string k) => old.TryGetValue(k, out var v) ? v : "";
        void Set(string k, string v) => old[k] = v;
        bool Load(params GameItem[] books) => Entry.MigrateBooks(books, Get, Set);
        void Legacy()
        {
            old.Clear();
            Set(Entry.StoredKey, standard + "=7\n" + holo + "=4\n" + missing + "=4");
            Set(Entry.AlbumKey, "ygo_001");
        }
        Legacy();
        Check(!Load() && Get(Entry.MigrationKey) == "Pending" && Get(Entry.StoredKey) != "", "pending");
        var first = Book();
        var second = Book();
        Check(Load(first, second) && Load(second, first) && Get(Entry.MigrationKey) == "Completed" &&
            Get(Entry.StoredKey) == "" && Get(Entry.AlbumKey) == "ygo_001" &&
            BinderStorage.Read(Reload(first)).Cards.StoredCount(missing) == 4 &&
            BinderStorage.Read(first).Cards.StoredCount(standard) == 7 &&
            BinderStorage.Read(first).Cards.StoredCount(holo) == 4 &&
            BinderStorage.Read(second).Cards.TotalStored == 0, "pending multi");
        Check(Load() && Load(second) && BinderStorage.Read(second).Cards.TotalStored == 0, "loss");
        Legacy();
        Check(Load(a) && BinderStorage.Read(a).Cards.StoredCount(standard) == 10 &&
            BinderStorage.Read(a).Cards.StoredCount(holo) == 6, "one nonempty");
        foreach (bool before in new[] { true, false })
        {
            Legacy();
            var target = Book();
            try
            {
                Entry.MigrateBooks(new[] { target }, Get, (k, v) =>
                {
                    if (!before && v == "Completed") throw new OperationCanceledException();
                    Set(k, v);
                    if (before && v.StartsWith("Applying:")) throw new OperationCanceledException();
                });
                throw new Exception("missing interruption");
            }
            catch (OperationCanceledException) { }
            Check(!Load(second), "cannot retarget applying");
            target = Reload(target);
            Check(Load(second, target) && Load(target) && BinderStorage.Read(target).Cards.StoredCount(standard) == 7 &&
                BinderStorage.Read(target).Cards.StoredCount(holo) == 4 &&
                BinderStorage.Read(second).Cards.TotalStored == 0, "interrupted migration");
        }
        Console.WriteLine("PASS pending, first book, multi, merge, lost, reload and both interruption points");
        Console.WriteLine("PASS two books, native save/load, uniqueId rewrite, shallow clone, print identity, empty book");

        T Bare<T>() => (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T));
        UISettings.current = Bare<UISettings>();
        UISettings.current.gridSize = 16;
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var store = Bare<EmporiumEntry>();
        GameGridInventory Grid(string name)
        {
            var grid = Bare<TestGrid>();
            typeof(GameGridInventory).GetField("items", flags).SetValue(grid, new List<GameItem>());
            typeof(GameGridInventory).GetProperty("inventoryShape").SetValue(grid, new GridShapeBuilder(16, 12).SetDataFill(0).SetDataOutside(1).Build());
            typeof(EmporiumEntry).GetProperty(name).SetValue(store, grid);
            return grid;
        }
        var bag = Grid("invElement");
        var desk = Grid("frontInvinvElement");
        var stash = Grid("stashHolderElement");
        var left = Book();
        var right = Book();
        var third = Book();
        Check(Entry.PlaceGift(left, bag, null) && Entry.PlaceGift(right, desk, null) && Entry.PlaceGift(third, stash, null), "inventory setup");
        var books = Entry.Books(store);
        Check(books.SequenceEqual(new[] { left, right, third }) && Entry.PreferredBook(books, right) == right &&
            Entry.PreferredBook(books, null) == left && Entry.PreferredBook(books, Book()) == left, "priority");
        GameInventory MakeInv(string name)
        {
            var property = typeof(EmporiumEntry).GetProperty(name);
            if (typeof(GameGridInventory).IsAssignableFrom(property.PropertyType)) return Grid(name);
            var slot = Bare<TestSlot>();
            property.SetValue(store, slot);
            return slot;
        }
        var trash = MakeInv("trashInvElement");
        var trashcan = MakeInv("trashcanInvElement");
        var dumped = Book();
        var canned = Book();
        bool Seat(GameItem book, GameInventory inv)
        {
            if (inv is GameGridInventory grid) return Entry.PlaceGift(book, grid, null);
            ModHelper.SetItemOwnerShip(book, true);
            book.AddParent(inv);
            typeof(GameSlotInventory).GetField("currentItem", flags).SetValue(inv, book);
            return book.parentInventory == inv;
        }
        Check(Seat(dumped, trash) && Seat(canned, trashcan) &&
            Entry.CanAccessBook(dumped) && Entry.CanAccessBook(canned) &&
            Entry.Books(store).Contains(dumped) && Entry.Books(store).Contains(canned), "trash binders stay owned");
        Check(entry.CanDeliverOpening(Array.Empty<Card>()), "opening delivery stays available without a binder");

        string Read(string path) => File.ReadAllText(Path.Combine("package/deep_space_ygo", path));
        var pool = new CardPool(Read("Data/cards.csv"), Read("Data/slots.csv"));
        PrintIssue.Load(Read("Data/print_variants.csv"));
        var market = new Market(Read("Data/market.csv"));
        var league = new League();
        typeof(Entry).GetField("pool", flags).SetValue(entry, pool);
        typeof(Entry).GetField("market", flags).SetValue(entry, market);
        typeof(Entry).GetField("league", flags).SetValue(entry, league);
        Entry.Active = entry;
        var blue = pool.Find("ygo_001").AsPrinted(5);
        var holoCard = blue.WithPrint(PrintKind.Holographic);
        var draw = new[] { blue, blue, holoCard, blue, holoCard };
        Check(!Entry.DepositPack(BinderStorage.Read(left), draw, () => false) &&
            BinderStorage.Read(left).Cards.TotalStored == 0, "rollback");
        Check(Entry.DepositPack(BinderStorage.Read(left), draw, () => true) &&
            Entry.DepositPack(BinderStorage.Read(right), draw.Take(3).ToArray(), () => true), "deposit");
        Check(BinderStorage.Read(left).Cards.StoredCount(blue) == 3 &&
            BinderStorage.Read(left).Cards.StoredCount(holoCard) == 2 &&
            BinderStorage.Read(right).Cards.StoredCount(blue) == 2 &&
            BinderStorage.Read(right).Cards.StoredCount(holoCard) == 1, "print isolation");
        var openedField = typeof(Entry).GetField("opened", flags);
        Check(openedField.GetValue(entry) == null, "auto collect starts with no album context");
        Check(Entry.DepositPack(BinderStorage.Read(dumped), draw, () => true) &&
            Entry.DepositPack(BinderStorage.Read(canned), draw.Take(2).ToArray(), () => true) &&
            BinderStorage.Read(dumped).Cards.StoredCount(blue) == 3 &&
            BinderStorage.Read(dumped).Cards.StoredCount(holoCard) == 2 &&
            BinderStorage.Read(canned).Cards.StoredCount(blue) == 2 &&
            BinderStorage.Read(left).Cards.StoredCount(blue) == 3 &&
            openedField.GetValue(entry) == null, "trash auto collect stays in each book and does not open UI");
        var dumpedClear = BinderStorage.Read(dumped);
        var cannedClear = BinderStorage.Read(canned);
        dumpedClear.Cards.TakeStored(Album.PrintKey(blue), 3);
        dumpedClear.Cards.TakeStored(Album.PrintKey(holoCard), 2);
        cannedClear.Cards.TakeStored(Album.PrintKey(blue), 2);
        Check(dumpedClear.Commit() && cannedClear.Commit() &&
            BinderStorage.Read(dumped).Cards.TotalStored == 0 &&
            BinderStorage.Read(canned).Cards.TotalStored == 0, "trash books reset after isolation check");
        bool settled = false;
        Check(Entry.BeginOpeningSettle(ref settled) && settled && !Entry.BeginOpeningSettle(ref settled), "settle once");
        Check(!Entry.HarvestOpening(false) && Entry.HarvestOpening(true), "close without harvest stays physical");
        Check(Entry.PointerLockActive(true, -1, 10) &&
            Entry.PointerLockActive(false, 11, 10) &&
            Entry.PointerLockActive(false, 11, 11) &&
            !Entry.PointerLockActive(false, 11, 12), "opening pointer lock covers close and the next frame");
        Check(Entry.AllowOpeningSelectPress(false, false) &&
            Entry.AllowOpeningSelectPress(false, true) &&
            Entry.AllowOpeningSelectPress(true, true) &&
            !Entry.AllowOpeningSelectPress(true, false), "opening lock keeps vanilla right-click unequip");
        Check(Entry.KeepOpeningLeftReleaseGuard(true, true, false) &&
            Entry.KeepOpeningLeftReleaseGuard(true, false, true) &&
            !Entry.KeepOpeningLeftReleaseGuard(true, false, false) &&
            !Entry.KeepOpeningLeftReleaseGuard(false, true, true), "close click stays consumed until Mouse0 ends");
        Check(Entry.KeepOpeningLeftReleaseGuard(true, false, false, true, false) &&
            Entry.KeepOpeningLeftReleaseGuard(true, false, false, false, true) &&
            !Entry.KeepOpeningLeftReleaseGuard(true, false, false, false, false) &&
            Entry.OpeningLeftGestureLive(false, false, false, true),
            "native Mouse0 press/release keeps the close gesture alive");
        var leftKeys = new System.Collections.Generic.HashSet<UnityEngine.KeyCode> { UnityEngine.KeyCode.Mouse0, UnityEngine.KeyCode.Mouse1 };
        Entry.BlockResultLeftClick(leftKeys, leftKeys);
        Check(!leftKeys.Contains(UnityEngine.KeyCode.Mouse0) && leftKeys.Contains(UnityEngine.KeyCode.Mouse1),
            "result gate strips Mouse0 and leaves Mouse1");
        for (int n = 0; n < 32; n++)
        {
            bool locked = true;
            Check(!Entry.AllowOpeningSelectPress(locked, false) && Entry.AllowOpeningSelectPress(locked, true),
                "repeat opening Mouse0/Mouse1 filter");
            bool armed = true;
            armed = Entry.KeepOpeningLeftReleaseGuard(armed, true, false);
            Check(armed, "repeat hold keeps close guard");
            armed = Entry.KeepOpeningLeftReleaseGuard(armed, false, true);
            Check(armed, "repeat release frame keeps close guard");
            armed = Entry.KeepOpeningLeftReleaseGuard(armed, false, false);
            Check(!armed, "repeat after release restores world click");
        }
        int firstOpen = entry.BeginOpeningSession();
        int secondOpen = entry.BeginOpeningSession();
        Check(entry.ClaimOpeningSession(firstOpen) && !entry.ClaimOpeningSession(firstOpen) &&
            entry.ClaimOpeningSession(secondOpen) && !entry.ClaimOpeningSession(secondOpen) &&
            openedField.GetValue(entry) == null, "each opening commits once and leaves album context closed");
        Check(left.mayActivateSlotItemFunc != null && left.onActivateSlotItemFunc != null &&
            dumped.mayActivateSlotItemFunc != null && dumped.onActivateSlotItemFunc != null &&
            openedField.GetValue(entry) == null, "binder activate callbacks stay wired and album context stays closed");
        Check(!Entry.CanRefreshOpenAlbum(false, left, left) &&
            !Entry.CanRefreshOpenAlbum(true, null, left) &&
            !Entry.CanRefreshOpenAlbum(true, left, right) &&
            Entry.CanRefreshOpenAlbum(true, left, left) &&
            Entry.CanRefreshOpenAlbum(true, left, null),
            "refresh may redraw only the binder already on screen");
        Check(BinderStorage.Read(left).Cards.StoredCount(blue) == 3 &&
            openedField.GetValue(entry) == null,
            "harvest deposit stays on the target book and leaves album context closed");
        Check(left.onItemTargetThisFunc != null && left.onActivateSlotItemFunc != null,
            "drag-in uses target callback and click uses activate callback");
        Check(left.shortDescription == "一本精美的卡册，千万不要遗失了。",
            "binder tooltip uses the flavor text only");
        Check(typeof(Entry).GetMethod("OpenPreferredBook", flags) != null,
            "debug album entry remains available");
        Check(Entry.DragBlocksOpen(true, 10, -1) &&
            Entry.DragBlocksOpen(false, 10, 10) &&
            !Entry.DragBlocksOpen(false, 11, 10),
            "drag-end frame cannot activate-open the binder");
        var showAlbum = typeof(Entry).GetMethod("ShowAlbum", flags);
        Check(showAlbum != null && openedField.GetValue(entry) == null,
            "ShowAlbum remains a refresh entry and album context stays closed");
        Check(typeof(Entry).GetNestedType("OpeningSelectGuard", flags) != null &&
            typeof(Entry).GetNestedType("OpeningActivateGuard", flags) != null &&
            typeof(Entry).GetNestedType("OpeningDoubleClickPressGuard", flags) != null &&
            typeof(Entry).GetNestedType("OpeningDoubleClickReleaseGuard", flags) != null &&
            typeof(Entry).GetNestedType("ResultPointerGate", flags) != null,
            "shared opening guards cover select, activate, double-click, and Mouse0 strip");
        var selectPrefix = typeof(Entry).GetNestedType("OpeningSelectGuard", flags)
            .GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
        Check(selectPrefix != null && selectPrefix.GetParameters().Length == 2 &&
            selectPrefix.GetParameters()[1].Name == "keysPressed",
            "select guard reads the vanilla keysPressed set");

        var bound = typeof(Entry).GetField("opened", flags);
        var bindClose = typeof(Entry).GetMethod("BeginAlbumWindow", flags).CreateDelegate<Func<Action, Action>>(entry);
        int releases = 0;
        Action begin() => bindClose(() => releases++);
        Action previous = null;
        foreach (var book in new[] { left, left, left, left, right, left })
        {
            var target = BinderStorage.Read(book);
            bound.SetValue(entry, target);
            var close = begin();
            previous?.Invoke();
            Check(bound.GetValue(entry) == target, "old close during reopen");
            previous = close;
            close();
            Check(bound.GetValue(entry) == null, "close reset");
        }
        bound.SetValue(entry, BinderStorage.Read(left));
        var hiddenClose = begin();
        var replacement = BinderStorage.Read(right);
        bound.SetValue(entry, replacement);
        var currentClose = begin();
        hiddenClose();
        Check(bound.GetValue(entry) == replacement, "hidden window replaced");
        currentClose();
        Check(releases == 8 && bound.GetValue(entry) == null, "one release per window");
        Console.WriteLine("PASS reopen x3, A/B/A, late and hidden window callbacks");

        long Estimate(GameItem item)
        {
            long amount = 0;
            Entry.BinderEstimate.Postfix(item, true, ref amount);
            return amount;
        }
        long leftValue = BinderStorage.Read(left).Cards.Total(pool, market, league);
        long rightValue = BinderStorage.Read(right).Cards.Total(pool, market, league);
        Check(Estimate(left) == Album.EmptyValue + leftValue && Estimate(right) == Album.EmptyValue + rightValue &&
            Estimate(third) == Album.EmptyValue, "per book estimate");
        var priced = Book();
        var pricedStore = BinderStorage.Read(priced);
        pricedStore.Cards.AddStored("ygo_001", 12);
        pricedStore.Cards.AddStored("ygo_050", 2);
        Check(pricedStore.Commit(), "legacy price write");
        long pricedValue = BinderStorage.Read(priced).Cards.Total(pool, market, league);
        Check(Estimate(priced) == Album.EmptyValue + pricedValue && priced.GetBaseValue() == 150 && pricedValue > 0, "loaded price");
        int standardPrice = market.Price(blue, 10000);
        int holoPrice = market.Price(holoCard, 10000);
        Check(holoPrice == (int)Math.Round(standardPrice * 1.25), "holo premium once");

        List<GameItem> Live() => Entry.InventoryItems(store);
        var sources = entry.DeductionSources(Live());
        Check(sources.Where(s => s.Key == Album.PrintKey(blue)).Sum(s => s.Available) == 5, "aggregate standard");
        Check(sources.Where(s => s.Key == Album.PrintKey(holoCard)).Sum(s => s.Available) == 3, "aggregate holo");
        var stale = entry.DeductionSources(Live());
        ModHelper.SetItemOwnerShip(left, false);
        Check(!Entry.ApplyDeduction(stale, Album.PrintKey(blue), 5, Live) &&
            BinderStorage.Read(right).Cards.StoredCount(blue) == 2, "transfer abort");
        ModHelper.SetItemOwnerShip(left, true);
        Check(Entry.ApplyDeduction(entry.DeductionSources(Live()), Album.PrintKey(blue), 5, Live) &&
            BinderStorage.Read(left).Cards.StoredCount(blue) == 0 &&
            BinderStorage.Read(right).Cards.StoredCount(blue) == 0 &&
            BinderStorage.Read(left).Cards.StoredCount(holoCard) == 2, "exact cross book");
        Console.WriteLine("PASS native bag/counter/stash priority, deposit, estimates, multi-book deduction, stale/transfer abort");

        var packed = Book();
        var full = BinderStorage.Read(packed);
        int variants = 0;
        foreach (var card in pool.Cards)
        {
            for (int rank = 0; rank < 8; rank++)
            {
                if (!card.AllowsRank(rank)) continue;
                var printed = card.AsPrinted(rank);
                full.Cards.AddStored(printed, 1);
                variants++;
                if (PrintIssue.Eligible(printed, out var special, out _))
                {
                    full.Cards.AddStored(printed.WithPrint(special), 1);
                    variants++;
                }
            }
        }
        Check(full.Commit(), "capacity write");
        string payload = packed.state.TryGetTag(BinderStorage.Key, out var tag) ? tag.GetString() : "";
        int bytes = Encoding.UTF8.GetByteCount(payload);
        var encoded = SaveManager.EncodeNodes(packed);
        var node = encoded[0];
        var encodedState = node.itemState;
        string encodedPayload = encodedState != null && encodedState.TryGetTag(BinderStorage.Key, out var encodedTag)
            ? encodedTag.GetString() : "";
        int stateBytes = Encoding.UTF8.GetByteCount(encodedPayload);
        Console.WriteLine($"CAPACITY variants={variants} payloadBytes={bytes} encodedTagBytes={stateBytes} maxStockBytes=3500000");
        Check(bytes > 0 && stateBytes == bytes && bytes < 3500000, "capacity under multiplayer stock limit");
        var restoredFull = BinderStorage.Read(Reload(packed));
        Check(restoredFull.Cards.TotalStored == full.Cards.TotalStored, "capacity reload");
        Console.WriteLine("PASS serialization capacity and reload");
    }
}
