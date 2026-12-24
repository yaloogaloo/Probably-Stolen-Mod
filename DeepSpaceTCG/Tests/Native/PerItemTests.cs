using DeepSpaceTCG;
using System.Reflection;

internal static class PerItemTests
{
    static void Check(bool ok,string message)
    {
        if(!ok) throw new Exception(message);
    }
    public static void Run()
    {
        var entry=new Entry();
        var dir=new ModItemDirectory();
        typeof(Directory<GameItem>).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(dir,null);
        int serial=1;
        dir.Add(Entry.BinderId,()=>entry.ConfigureBinder(new Model(Entry.BinderId){uniqueId=++serial}));
        GameItem Book()=>DirectoryMaster.Item(Entry.BinderId,true);
        GameItem Reload(GameItem book)
        {
            var nodes=SaveManager.EncodeNodes(book);
            nodes[0].name=nodes[0].shortDescription="";
            nodes[0].OnBeforeSerialize();
            nodes[0].OnAfterDeserialize();
            var restored=SaveManager.DecodeNodes(nodes);
            restored.onLoaded(restored);
            return restored;
        }
        const string key="dstcg_318", missing="missing_dlc.sv7_123";
        var a=Book();
        var b=Book();
        var one=BinderStorage.Read(a);
        one.Cards.AddStored(key,3);
        one.Cards.AddStored(missing,9);
        one.Cards.ToggleLock(key);
        one.Cards.ToggleLock("dstcg_002");
        var two=BinderStorage.Read(b);
        two.Cards.AddStored(key,5);
        Check(one.Commit() && two.Commit(),"write");
        a=Reload(a);b=Reload(b);
        one=BinderStorage.Read(a);two=BinderStorage.Read(b);
        Check(one.Cards.StoredCount(key)==3 && two.Cards.StoredCount(key)==5 &&
              one.Cards.IsLocked(key) && one.Cards.IsLocked("dstcg_002") && !two.Cards.IsLocked(key) &&
              one.Cards.StoredCount(missing)==9 && one.Cards.Sequence(missing)==1,"round trip");
        // Exercise the older game clone path still used by some mods.
        var clone=(GameItem)typeof(GameItem).GetMethod("CloneLinked").Invoke(a,null);
        var preview=BinderStorage.Read(clone);
        preview.Cards.TakeOneStored(key);
        Check(preview.Commit() && one.Current && BinderStorage.Read(a).Cards.StoredCount(key)==3 &&
            !ReferenceEquals(a.state.dict[BinderStorage.Key],clone.state.dict[BinderStorage.Key]),"clone");
        Check(BinderStorage.Read(Book()).Cards.TotalStored==0,"fresh");
        var old=new Dictionary<string,string>();
        string Get(string k)=>old.TryGetValue(k,out var v)?v:"";
        void Set(string k,string v)=>old[k]=v;
        bool Load(params GameItem[] books)=>Entry.MigrateBooks(books,Get,Set);
        void Legacy()
        {
            old.Clear();
            Set("album.stored.v1",key+"=7\n"+missing+"=4");
            Set("album.locked.v1",key);
            Set("album.unlocked.v1","dstcg_123");
        }
        Legacy();
        Check(!Load() && Get(Entry.MigrationKey)=="Pending" && Get("album.stored.v1")!="","pending");
        var first=Book();var second=Book();
        Check(Load(first,second) && Load(second,first) && Get(Entry.MigrationKey)=="Completed" &&
            Get("album.stored.v1")=="" && Get("album.locked.v1")=="" && Get("album.unlocked.v1")=="dstcg_123" &&
            BinderStorage.Read(Reload(first)).Cards.StoredCount(missing)==4 &&
            BinderStorage.Read(first).Cards.StoredCount(key)==7 && BinderStorage.Read(first).Cards.IsLocked(key) &&
            BinderStorage.Read(second).Cards.TotalStored==0,"pending multi");
        Check(Load() && Load(second) && BinderStorage.Read(second).Cards.TotalStored==0,"loss");
        Legacy();
        Check(Load(a) && BinderStorage.Read(a).Cards.StoredCount(key)==10,"one nonempty");
        foreach(bool before in new[]{true,false})
        {
            Legacy();
            var target=Book();
            try
            {
                Entry.MigrateBooks(new[]{target},Get,(k,v)=>{
                    if(!before && v=="Completed") throw new OperationCanceledException();
                    Set(k,v);
                    if(before && v.StartsWith("Applying:")) throw new OperationCanceledException();
                });
                throw new Exception("missing interruption");
            }
            catch(OperationCanceledException) {}
            Check(!Load(second),"cannot retarget applying");
            target=Reload(target);
            Check(Load(second,target) && Load(target) && BinderStorage.Read(target).Cards.StoredCount(key)==7 &&
                BinderStorage.Read(second).Cards.TotalStored==0,"interrupted migration");
        }
        Console.WriteLine("PASS pending, first book, multi, merge, lost, reload and both interruption points");
        Console.WriteLine("PASS two books, native save/load, shallow clone, order, missing DLC, empty book");
        T Bare<T>()=>(T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T));
        UISettings.current=Bare<UISettings>();
        UISettings.current.gridSize=16;
        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        var store=Bare<EmporiumEntry>();
        GameGridInventory Grid(string name)
        {
            var grid=Bare<TestGrid>();
            typeof(GameGridInventory).GetField("items",flags).SetValue(grid,new List<GameItem>());
            typeof(GameGridInventory).GetProperty("inventoryShape").SetValue(grid,new GridShapeBuilder(16,12).SetDataFill(0).SetDataOutside(1).Build());
            typeof(EmporiumEntry).GetProperty(name).SetValue(store,grid);
            return grid;
        }
        var bag=Grid("invElement");var desk=Grid("frontInvinvElement");var stash=Grid("stashHolderElement");
        var left=Book();var right=Book();var third=Book();
        Check(Entry.PlaceGift(left,bag,null) && Entry.PlaceGift(right,desk,null) && Entry.PlaceGift(third,stash,null),"inventory setup");
        var books=Entry.Books(store);
        Check(books.SequenceEqual(new[]{left,right,third}) && Entry.PreferredBook(books,right)==right &&
            Entry.PreferredBook(books,null)==left && Entry.PreferredBook(books,Book())==left,"priority");
        string Read(string path)=>File.ReadAllText(Path.Combine("package/deep_space_tcg",path));
        var cards=Entry.LoadBasePool(Read,false,Console.WriteLine,out _);
        typeof(Entry).GetField("pool",flags).SetValue(entry,cards);
        Entry.Active=entry;
        var card=cards.Find("dstcg_001");
        var draw=Enumerable.Repeat(card,5).ToArray();
        Check(!Entry.DepositPack(BinderStorage.Read(left),draw,()=>false) &&
            BinderStorage.Read(left).Cards.TotalStored==0,"rollback");
        Check(Entry.DepositPack(BinderStorage.Read(left),draw,()=>true) &&
            Entry.DepositPack(BinderStorage.Read(right),draw.Take(3).ToArray(),()=>true),"deposit");
        var bound=typeof(Entry).GetField("opened",flags);
        Check(bound.GetValue(entry)==null, "harvest deposit leaves album context closed");
        Check(!Entry.CanRefreshOpenAlbum(false, left, left) &&
            !Entry.CanRefreshOpenAlbum(true, null, left) &&
            !Entry.CanRefreshOpenAlbum(true, left, right) &&
            Entry.CanRefreshOpenAlbum(true, left, left) &&
            Entry.CanRefreshOpenAlbum(true, left, null),
            "refresh may redraw only the binder already on screen");
        Check(left.onItemTargetThisFunc != null && left.onActivateSlotItemFunc != null,
            "drag-in uses target callback and click uses activate callback");
        Check(Entry.DragBlocksOpen(true, 10, -1) &&
            Entry.DragBlocksOpen(false, 10, 10) &&
            !Entry.DragBlocksOpen(false, 11, 10),
            "drag-end frame cannot activate-open the binder");
        Check(Entry.KeepOpeningLeftReleaseGuard(true, true, false, false, false) &&
            Entry.KeepOpeningLeftReleaseGuard(true, false, true, false, false) &&
            !Entry.KeepOpeningLeftReleaseGuard(true, false, false, false, false) &&
            !Entry.KeepOpeningLeftReleaseGuard(false, true, true, true, true),
            "result close click stays consumed until Mouse0 ends");
        var showAlbum=typeof(Entry).GetMethod("ShowAlbum", flags);
        Check(showAlbum != null && bound.GetValue(entry)==null,
            "ShowAlbum remains a refresh entry and album context stays closed");
        var bindClose=typeof(Entry).GetMethod("BeginAlbumWindow",flags).CreateDelegate<Func<Action,Action>>(entry);
        int releases=0;
        Action begin()=>bindClose(()=>releases++);
        Action previous=null;
        foreach (var book in new[]{left,left,left,left,right,left})
        {
            var target=BinderStorage.Read(book);
            bound.SetValue(entry,target);
            var close=begin();
            previous?.Invoke();
            Check(bound.GetValue(entry)==target && target.Cards.StoredCount(card.Id)==(book==left?5:3),"old close during reopen");
            previous=close;
            close();
            Check(bound.GetValue(entry)==null,"close reset");
        }
        bound.SetValue(entry,BinderStorage.Read(left));
        var hiddenClose=begin();
        var replacement=BinderStorage.Read(right);
        bound.SetValue(entry,replacement);
        var currentClose=begin();
        hiddenClose();
        Check(bound.GetValue(entry)==replacement,"hidden window replaced");
        currentClose();
        Check(releases==8 && bound.GetValue(entry)==null,"one release per window");
        Console.WriteLine("PASS reopen x3, A/B/A, late and hidden window callbacks");
        var locked=BinderStorage.Read(left);
        locked.Cards.ToggleLock(card.Id);
        locked.Commit();
        long Estimate(GameItem item)
        {
            long amount=0;
            Entry.BinderEstimate.Postfix(item,true,ref amount);
            return amount;
        }
        Check(Estimate(left)==150+5*card.BasePrice && Estimate(right)==150+3*card.BasePrice &&
            Estimate(third)==150,"per book estimate");
        long offer=150;
        BuyerPremium.Postfix(right,default,ref offer);
        Check(offer==Estimate(right),"per book quote");
        var rule=new CommissionRule{mode="single_card",rarities=new[]{"C"}};
        List<GameItem> Live()=>Entry.InventoryItems(store);
        List<Entry.CommissionSource> Plan()=>entry.CommissionSources(rule,card.Id,Live().Concat(Live()));
        Check(Plan().Sum(s=>s.Available)==6 && !Entry.ApplyCommission(Plan(),7,Live),"capacity");
        var stale=Plan();
        ModHelper.SetItemOwnerShip(left,false);
        Check(!Entry.ApplyCommission(stale,5,Live) && Plan().Sum(s=>s.Available)==3 &&
            BinderStorage.Read(right).Cards.TotalStored==3,"transfer abort");
        ModHelper.SetItemOwnerShip(left,true);
        stale=Plan();
        var changed=BinderStorage.Read(left);
        changed.Cards.ToggleLock("dstcg_002");
        changed.Commit();
        Check(!Entry.ApplyCommission(stale,5,Live) && BinderStorage.Read(right).Cards.TotalStored==3,"stale snapshot");
        Check(Entry.ApplyCommission(Plan(),6,Live) && BinderStorage.Read(left).Cards.TotalStored==2 &&
            !BinderStorage.Read(left).Cards.CanQuickMove(card.Id) && BinderStorage.Read(right).Cards.TotalStored==0 &&
            !Entry.ApplyCommission(Plan(),1,Live),"exact cross book");
        var looseCount=0;
        Check(!Delivery.TryPack<int>(draw,(_,items)=>{items.Add(++looseCount);return items.Count<4;},
            ()=>throw new Exception("must not consume"),_=>looseCount--) && looseCount==0,"full bag rollback");
        Console.WriteLine("PASS native bag/counter/stash priority, deposit, estimates, multi-book commission, stale/transfer abort, no room");

        // v0.6.73 regressions: trashcan binder access, multi-binder single-target deposit, and swallow-proof physical delivery
        var trash=Grid("trashcanInvElement");
        var trashA=Book();var trashB=Book();var trashC=Book();
        Check(Entry.PlaceGift(trashA,trash,null) && Entry.PlaceGift(trashB,trash,null) && Entry.PlaceGift(trashC,trash,null),"trashcan setup");
        Check(Entry.CanUseItem(trashA) && Entry.Books(store).SequenceEqual(new[]{left,right,third,trashA,trashB,trashC}),"trashcan binder enumeration and priority");
        var trashOnlyStore=Bare<EmporiumEntry>();
        typeof(EmporiumEntry).GetProperty("trashcanInvElement").SetValue(trashOnlyStore,trash);
        var trashBooks=Entry.Books(trashOnlyStore);
        Check(trashBooks.SequenceEqual(new[]{trashA,trashB,trashC}),"trash-only enumeration");
        var trashTarget=BinderStorage.Read(Entry.PreferredBook(trashBooks,null));
        int trashConsumed=0;
        Check(Entry.DeliverPack(draw,ref trashTarget,()=>true,(_,__)=>throw new Exception("should deposit"),()=>{trashConsumed++;return true;},_=>{}) &&
            trashConsumed==1 && trashTarget!=null &&
            BinderStorage.Read(trashA).Cards.TotalStored==5 &&
            BinderStorage.Read(trashB).Cards.TotalStored==0 &&
            BinderStorage.Read(trashC).Cards.TotalStored==0,"multi-binder single-target deposit in trashcan");

        // Physical delivery fallback when no binder exists (split across small bag + counter)
        var physStore=Bare<EmporiumEntry>();
        GameGridInventory SmallGrid(string name,int w,int h)
        {
            var g=Bare<TestGrid>();
            typeof(GameGridInventory).GetField("items",flags).SetValue(g,new List<GameItem>());
            typeof(GameGridInventory).GetProperty("inventoryShape").SetValue(g,new GridShapeBuilder(w,h).SetDataFill(0).SetDataOutside(1).Build());
            typeof(EmporiumEntry).GetProperty(name).SetValue(physStore,g);
            return g;
        }
        var smallBag=SmallGrid("invElement",4,3); // holds 2 cards (2x3 each)
        var physDesk=SmallGrid("frontInvinvElement",12,6);
        dir.Add(Market.Prefix+card.Id,()=>
        {
            var it=new Model(Market.Prefix+card.Id){uniqueId=++serial};
            it.SetStack(1);
            it.mayStackItemFunc=(_,__)=>false;
            it.SetShape(new GridShapeBuilder(2,3).SetDataFill(1).Build());
            return it;
        });
        GameItem SpawnCard(string k)=>DirectoryMaster.Item(k,true);
        BinderStorage noBook=null;
        int physConsumed=0;
        var delivered=Entry.DeliverPack(draw,ref noBook,()=>true,
            (c,st)=>Entry.PlacePhysicalCard(c,st,physStore,SpawnCard,false,null),
            ()=>{physConsumed++;return true;},it=>it.Destroy());
        Check(delivered && physConsumed==1 && noBook==null &&
            smallBag.childItems.Count==2 && physDesk.childItems.Count==3,
            $"no-binder physical split bag+counter: ok={delivered} consumed={physConsumed} bag={smallBag.childItems.Count} desk={physDesk.childItems.Count}");

        // Stale/unowned target binder at settlement instant falls back to physical cards without swallowing
        var dyingBook=Book();
        Check(Entry.PlaceGift(dyingBook,trash,null),"dyingBook setup");
        var dyingSnap=BinderStorage.Read(dyingBook);
        ModHelper.SetItemOwnerShip(dyingBook,false);
        int fallbackConsumed=0;
        Check(Entry.DeliverPack(draw,ref dyingSnap,()=>true,
            (c,st)=>Entry.PlacePhysicalCard(c,st,physStore,SpawnCard,false,null),
            ()=>{fallbackConsumed++;return true;},it=>it.Destroy()) &&
            fallbackConsumed==1 && dyingSnap==null &&
            physDesk.childItems.Count==8 && BinderStorage.Read(dyingBook).Cards.TotalStored==0,"stale-binder fallback to physical");

        // Full inventories -> native overflow callback accepts all 5 cards
        var fullStore=Bare<EmporiumEntry>();
        var overflowed=new List<GameItem>();
        BinderStorage overBook=null;
        int overConsumed=0;
        Check(Entry.DeliverPack(draw,ref overBook,()=>true,
            (c,st)=>Entry.PlacePhysicalCard(c,st,fullStore,SpawnCard,false,it=>{overflowed.Add(it);return true;}),
            ()=>{overConsumed++;return true;},it=>it.Destroy()) &&
            overConsumed==1 && overflowed.Count==5,"native overflow delivery");

        // Full inventories + native overflow rejected -> pack NOT consumed, 0 leaked items
        int leaked=0;
        BinderStorage fullBook=null;
        Check(!Entry.DeliverPack(draw,ref fullBook,()=>true,
            (c,st)=>Entry.PlacePhysicalCard(c,st,fullStore,k=>{leaked++;return SpawnCard(k);},false,_=>false),
            ()=>throw new Exception("must not consume when full"),
            it=>{it.Destroy();}) &&
            leaked==1,"full all containers preserves pack without swallowing");
        Console.WriteLine("PASS v0.6.73 trashcan binder, single-target deposit, no-binder/stale-binder physical delivery, overflow & full rollback");
    }
}
