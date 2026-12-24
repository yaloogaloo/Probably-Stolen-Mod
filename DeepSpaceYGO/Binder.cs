using System;
using System.Linq;
using System.Collections.Generic;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        internal const string BinderId="deep_space_ygo.album_book";
        private const string GiftKey="intro.album.v1";
        private bool pendingBinder;
        private float retryBinderAt;

        internal GameItem ConfigureBinder(GameItem book)
        {
            book.SetStack(1);
            book.mayStackItemFunc=(_,__)=>false;
            book.mayActivateSlotItemFunc=(item,inv,slot)=>
                enabled && GeneralHelper.IsItemEffectivelyOwned(item) && !OpeningPointerLocked;
            book.canActivateSlotItemFunc=book.mayActivateSlotItemFunc;
            book.onActivateSlotItemFunc=(item,inv,slot)=>
            {
                if (!enabled || !GeneralHelper.IsItemEffectivelyOwned(item)) return;
                if (OpeningPointerLocked || BinderDragBlocksOpen())
                {
                    LogOpeningInput(OpeningPointerLocked ? "block-open-book" : "block-open-drag", "Mouse0");
                    return;
                }
                LogOpeningInput("activate-slot-item", "Mouse0");
                OpenBook(item);
            };
            WireBinderDrop(book);
            book.onLoaded=restored =>
            {
                StripLegacyContentWindow(restored);
                RestoreBinder(restored);
                WireBinderDrop(restored);
            };
            StripLegacyContentWindow(book);
            RestoreBinder(book);
            return book;
        }

        private void StripLegacyContentWindow(GameItem book)
        {
            if (book == null) return;
            if (book.child?.child is GameInventory oldInv)
            {
                foreach (var residual in oldInv.childItems.ToArray())
                    if (!AbsorbCardIntoAlbum(residual, book, true)) return;
            }
            if (book.child != null) book.SetContentWindow(null);
        }

        private bool AbsorbCardIntoAlbum(GameItem item, GameItem book, bool legacy=false)
        {
            var card = ResolveCard(item);
            if (item == null || card == null) return false;
            if (!legacy)
            {
                var books = Books(EmporiumEntry.Instance);
                CheckMigration(books);
                if (!CanAccessBook(book) || !GeneralHelper.IsItemEffectivelyOwned(item) ||
                    (item.parentInventory != null && !item.MayRemove())) return false;
            }
            var target = BinderStorage.Read(book);
            int count = Math.Max(1, item.unitCount);
            if (target == null || target.Cards.StoredCount(card)>int.MaxValue-count) return false;
            target.Cards.AddStored(card, count);
            if (!target.Commit()) return false;
            item.Destroy();
            if (!legacy)
            {
                Remember(new[]{card});
                log.Log($"已将 {card.Name}（{card.DisplayRarity}） ×{count} 收入游戏王卡册");
                RefreshOpenAlbum(book);
            }
            return true;
        }

        private void WireBinderDrop(GameItem book)
        {
            bool AcceptsCard(GameItem dragged, GameItem target) =>
                enabled && dragged != null && dragged.identifier != null &&
                catalog.TryGetValue(dragged.identifier, out var card) && card != null &&
                GeneralHelper.IsItemEffectivelyOwned(dragged) && GeneralHelper.IsItemEffectivelyOwned(target);

            book.mayItemTargetThisFunc = AcceptsCard;
            book.canItemTargetThisFunc = AcceptsCard;
            book.onItemTargetThisFunc = (dragged, target) =>
            {
                if (!AcceptsCard(dragged, target)) return;
                AbsorbCardIntoAlbum(dragged, target);
            };
        }

        private static void RestoreBinder(GameItem book)
        {
            book.SetShape(new GridShapeBuilder(4,3).SetDataFill(1).Build());
            book.name="游戏王卡册";
            book.shortDescription="一本精美的卡册，千万不要遗失了。";
            book.RemoveAllGameItemType();
            book.SetType(TypeHelper.TOOL);
            book.SetGameItemType(TypeHelper.TOOL);
            book.DisableTag(ContainerHelper.CONTAINER_TAG, false);
            book.SetValue(Album.EmptyValue);
        }

        // The game's native base-value path also calls GetItemMiscValue(withChild:true).
        // Limit the virtual contents to the long-valued estimate, not that shared int helper.
        [HarmonyLib.HarmonyPatch(typeof(GameItem),nameof(GameItem.GetCurrentValue))]
        internal static class BinderEstimate
        {
            internal static void Postfix(GameItem __instance,bool __1,ref long __result)
            {
                if(!__1 || __instance?.identifier!=BinderId || Active?.pool==null) return;
                __result=Album.EmptyValue+(BinderStorage.Read(__instance)?.Cards.Total(Active.pool,Active.market,Active.league) ?? 0);
            }
        }

        internal const string MentorId="deep_space_ygo.mentor_binder";
        internal const string NoteTitle="导师笔记：游戏王卡牌";
        internal const string NoteBody=
            "每周末都会举行决斗者大赛，大赛的结果将会在周一早上公布，你可以从报纸上看到。大赛的奖金虽然你拿不到，但是大赛的结果会影响卡牌的价格，热门系列会涨价，冷门系列会跌价。\n\n"+
            "决斗者委员会每周都会公布禁卡表，禁卡不允许使用，因此没有决斗者会买，但是收藏家却偏好，往往愿意出大价钱。\n\n"+
            "有一些情怀党愿意花大价钱买他们喜欢的系列。\n\n"+
            "卡牌商人每周一会上门出货，其余日子还可能再来一到两次，记得克制，不要全拿来买卡牌了，买之前记得喷香水。";

        private bool BinderGiven => ModHelper.GetModDataBool(id,"binder_gifted",false);
        private bool NoteGiven => ModHelper.GetModDataBool(id,"mentor_note_gifted",false);
        private bool LuckyGiven => ModHelper.GetModDataBool(id,"mentor_lucky_gifted",false);
        private bool MentorStarted => ModHelper.GetModDataBool(id,"mentor_binder_event_started",false);
        private bool MentorDone => ModHelper.GetModDataBool(id,"mentor_binder_event_done",false);

        private void MarkBinder()
        {
            ModHelper.SetModDataBool(id,"binder_gifted",true);
            ModHelper.SetModDataInt(id,GiftKey,3);
        }

        internal static List<GameItem> GiftItems(EmporiumEntry store)
        {
            // GetAllItems walks ordinary inventories and their nested item windows.
            var items=store.GetAllItems();
            void Add(GraphNodeStorage root)
            {
                if(root!=null) GraphUtils.CollectAllChildrenType<GameItem>(root,items);
            }
            Add(store.stashHolderElement);
            Add(store.backInvinvElementCounter);
            Add(store.swapBufferElement);
            Add(store.selectedBackpack);
            Add(store.bazarLeftinvElement);
            Add(store.afterhourInventory);
            Add(store.afterhourPocketSlotInvLeft);
            Add(store.afterhourPocketSlotInvRight);
            Add(store.afterhourPocketSlotInvBackpack);
            Add(store.hirelingInv);
            return items;
        }

        internal static bool OwnsBinder(IEnumerable<GameItem> items) =>
            items.Any(i=>i?.identifier==BinderId && GeneralHelper.IsItemEffectivelyOwned(i));

        private void ResumeBinder()
        {
            pendingBinder=false;
            retryBinderAt=0;
            if(MentorDone) return;
            int legacy=ModHelper.GetModDataInt(id,GiftKey,0);
            if(!BinderGiven && legacy==3) MarkBinder();
            var store=EmporiumEntry.Instance;
            if(store!=null && (!BinderGiven || (MentorStarted && (!NoteGiven || !LuckyGiven))))
            {
                var items=GiftItems(store);
                if(!BinderGiven && Intro.AlreadyReceived(legacy,BinderGiven,OwnsBinder(items))) MarkBinder();
                if(MentorStarted && !NoteGiven && items.Any(i=>i?.identifier=="tutorial_page" &&
                    i.ReadTagString("TUTORIAL_PAGE_TITLE")==NoteTitle && GeneralHelper.IsItemEffectivelyOwned(i)))
                    ModHelper.SetModDataBool(id,"mentor_note_gifted",true);
                if(MentorStarted && !LuckyGiven && items.Any(i=>i?.identifier==Market.LuckyCard &&
                    GeneralHelper.IsItemEffectivelyOwned(i)))
                    ModHelper.SetModDataBool(id,"mentor_lucky_gifted",true);
            }
            UpdateGiftStatus();
        }

        private void UpdateGiftStatus()
        {
            bool started=MentorStarted;
            if(Intro.Complete(started,BinderGiven,NoteGiven,LuckyGiven))
                ModHelper.SetModDataBool(id,"mentor_binder_event_done",true);
            pendingBinder=started && !MentorDone;
        }

        internal static Dialogue MentorLines(DialogueBook book,Action<Dialogue,string> setText,Action finish)
        {
            var first=new Dialogue();
            setText(first,book.mentor_ygo_1);
            var second=first.NextDialogue();
            setText(second,book.mentor_ygo_2);
            var third=second.NextDialogue();
            setText(third,book.mentor_ygo_3);
            third.SetEndAction(finish);
            return first;
        }

        private StoreClient MakeMentor()
        {
            var visitor=StoreClientListStory.CreateMentorClient();
            visitor.identifier=MentorId;
            ModHelper.SetClientSource(visitor,id);
            visitor.mainDialogue=MentorLines(dialogues,(node,line)=>node.SetText(visitor.displayName,line),()=>
            {
                var player=PlayerStore.Instance;
                if(player.currentClientInstance?.GetClientBlueprint()!=visitor) return;
                try
                {
                    if(!enabled || MentorDone) return;
                    ResumeBinder();
                    if(MentorDone) return;
                    ModHelper.SetModDataBool(id,"mentor_binder_event_started",true);
                    pendingBinder=true;
                    TryGiveBinder();
                    if(pendingBinder) Report("导师已留下赠品。请在谈判柜台或背包腾出空位，未放下的物品会自动补发。");
                }
                finally { player.DismissCurrentClient(false,true,true); }
            });
            return visitor;
        }

        internal static void ReconcileMentorQueue(List<StoreClient> queue,int day,bool skipIntro,
            bool eligible,bool closed,bool active,Action enqueue)
        {
            if(!eligible || closed || active)
            {
                queue.RemoveAll(c=>c?.identifier==MentorId);
                return;
            }
            if(!queue.Exists(c=>c?.identifier==MentorId)) enqueue();
            var gift=queue.Find(c=>c?.identifier==MentorId);
            if(gift==null) return;
            queue.RemoveAll(c=>c?.identifier==MentorId);
            queue.Insert(0,gift);
            if(day==1) OrderOpeningQueue(queue,skipIntro);
        }

        private void ArrangeIntro(StoreClientManager manager)
        {
            if(EmporiumEntry.Instance==null) return;
            ResumeBinder();
            var queue=manager.GetClientStack();
            var player=PlayerStore.Instance;
            int day=StoreStation.GetDayCounter();
            ReconcileMentorQueue(queue,day,player.skipIntro,
                Intro.NeedsVisit(day,MentorStarted,MentorDone,BinderGiven),
                RentClosed(queue) || player.storeState==PlayerStore.StoreState.CLOSED,
                player.currentClientInstance?.GetClientBlueprint()?.identifier==MentorId,
                ()=>manager.AddClient(MakeMentor()));
        }

        internal static void OrderOpeningQueue(List<StoreClient> queue,bool skipIntro)
        {
            var mentor=queue.Find(c=>c?.identifier=="mentor");
            var gift=queue.Find(c=>c?.identifier==MentorId);
            var merchant=queue.Find(c=>c?.identifier=="deep_space_ygo.visit."+Role.Merchant);
            Intro.Order(queue,skipIntro,mentor,gift,merchant);
        }

        private void ResetBinder()
        {
            if(!PlayerStore.HasInstance || EmporiumEntry.Instance==null) return;
            ResumeBinder();
            if(MentorDone) { Report("已领取或已持有卡册，不重复赠送。"); return; }
            if(pendingBinder) { TryGiveBinder(); return; }
            var manager=PlayerStore.Instance.storeClientManager;
            if(manager!=null) ArrangeIntro(manager);
        }

        internal static GameItem WriteMentorNote(GameItem page,string signature)
        {
            IntelHelper.InitTutorialPage(page,NoteTitle,NoteBody,signature);
            page.name=NoteTitle;
            return page;
        }

        private static GameItem MakeNote()
        {
            // Keep the native save ID, paper reader, tutorial tag and localized signature.
            var page=IntelHelper.CreateMentorNoteBasicTrading();
            return WriteMentorNote(page,page.ReadTagString("TUTORIAL_PAGE_SIGNATURE"));
        }

        internal static bool PlaceGift(GameItem gift,GameInventory bag,GameInventory counter)
        {
            if(gift==null) return false;
            try
            {
                ModHelper.SetItemOwnerShip(gift,true);
                // Native mentor gifts go to frontInvinvElement. Check space without destroying a rejected gift.
                foreach(var target in new[]{counter,bag})
                {
                    if(target==null || target.IsInsertLocked()) continue;
                    var slot=target.TryFindOneValidInventorySlot(gift);
                    if(slot?.inventory!=target || slot.targetItem!=null || !slot.IsValid()) continue;
                    slot.TryAcceptOnce(1);
                    if(gift.parentInventory!=null) return true;
                }
                return false;
            }
            finally { if(gift.parentInventory==null) gift.Destroy(); }
        }

        private void TryGiveBinder()
        {
            var store=EmporiumEntry.Instance;
            if(!pendingBinder || store==null || UnityEngine.Time.unscaledTime<retryBinderAt) return;
            retryBinderAt=UnityEngine.Time.unscaledTime+2;
            try
            {
                Intro.Deliver(MentorStarted,MentorDone,BinderGiven,NoteGiven,
                    ()=>PlaceGift(ModHelper.SpawnItem(BinderId),store.invElement,store.frontInvinvElement),
                    MarkBinder,()=>PlaceGift(MakeNote(),store.invElement,store.frontInvinvElement),
                    ()=>ModHelper.SetModDataBool(id,"mentor_note_gifted",true),
                    ()=>PlaceGift(ModHelper.SpawnItem(Market.LuckyCard),store.invElement,store.frontInvinvElement),
                    ()=>ModHelper.SetModDataBool(id,"mentor_lucky_gifted",true),LuckyGiven);
                UpdateGiftStatus();
                if(!pendingBinder) log.Log("YGO mentor gifts delivered: binder + tutorial_page + lucky_card");
            }
            catch(Exception ex)
            {
                log.Error("YGO mentor delivery interrupted: "+ex.Message);
                ResumeBinder();
                retryBinderAt=UnityEngine.Time.unscaledTime+10;
            }
        }
    }
}
