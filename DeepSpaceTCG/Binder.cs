using System;
using System.Linq;
using System.Collections.Generic;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        internal const string BinderId="deep_space_tcg.album_book";
        private const string GiftKey="intro.album.v1";
        private bool pendingBinder;
        private float retryBinderAt;

        internal GameItem ConfigureBinder(GameItem book)
        {
            book.SetStack(1);
            book.mayStackItemFunc=(_,__)=>false;
            book.mayActivateSlotItemFunc=(item,inv,slot)=>
                enabled && GeneralHelper.IsItemEffectivelyOwned(item) && !OpeningPointerLocked && !BinderDragBlocksOpen();
            book.canActivateSlotItemFunc=book.mayActivateSlotItemFunc;
            book.onActivateSlotItemFunc=(item,inv,slot)=>
            {
                if (!enabled || !GeneralHelper.IsItemEffectivelyOwned(item)) return;
                if (OpeningPointerLocked || BinderDragBlocksOpen()) return;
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
            if (item?.identifier == null || !catalog.TryGetValue(item.identifier, out var card) || card == null) return false;
            if (!legacy)
            {
                if (book?.identifier != BinderId || !CanUseItem(book) || !GeneralHelper.IsItemEffectivelyOwned(item) ||
                    (item.parentInventory != null && !item.MayRemove())) return false;
                var books = Books(EmporiumEntry.Instance);
                if (!books.Contains(book)) books.Insert(0, book);
                CheckMigration(books);
            }
            var target = BinderStorage.Read(book);
            int count = Math.Max(1, item.unitCount);
            if (target == null || target.Cards.StoredCount(card.Id)>int.MaxValue-count) return false;
            target.Cards.AddStored(card.Id, count);
            if (!target.Commit()) return false;
            item.Destroy();
            if (!legacy)
            {
                Remember(new[]{card});
                RefreshOpenAlbum(book);
                RefreshCommissionUI();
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
            book.name=L.Ui("Binder.title");
            book.shortDescription=L.Ui("Binder.help");
            book.RemoveAllGameItemType();
            book.DisableTag(TypeHelper.TOOL, false);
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

        internal const string MentorId="deep_space_tcg.mentor_binder";
        internal static string NoteTitle=>L.Ui("Binder.noteTitle");
        internal static string NoteBody=>
            L.Ui("Binder.note1")+
            L.Ui("Binder.note2")+
            L.Ui("Binder.note3")+
            L.Ui("Binder.note4");

        private bool BinderGiven => ModHelper.GetModDataBool(id,"binder_gifted",false);
        private bool NoteGiven => ModHelper.GetModDataBool(id,"mentor_note_gifted",false);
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
            if(store!=null && (!BinderGiven || (MentorStarted && !NoteGiven)))
            {
                var items=GiftItems(store);
                if(!BinderGiven && Intro.AlreadyReceived(legacy,BinderGiven,OwnsBinder(items))) MarkBinder();
                if(MentorStarted && !NoteGiven && items.Any(i=>i?.identifier=="tutorial_page" &&
                    LocalizationManager.IsNote(i.ReadTagString("TUTORIAL_PAGE_TITLE")) && GeneralHelper.IsItemEffectivelyOwned(i)))
                    ModHelper.SetModDataBool(id,"mentor_note_gifted",true);
            }
            UpdateGiftStatus();
        }

        private void UpdateGiftStatus()
        {
            bool started=MentorStarted;
            if(Intro.Complete(started,BinderGiven,NoteGiven))
                ModHelper.SetModDataBool(id,"mentor_binder_event_done",true);
            pendingBinder=started && !MentorDone;
        }

        internal static Dialogue MentorLines(DialogueBook book,Action<Dialogue,string> setText,Action finish)
        {
            var first=new Dialogue();
            setText(first,book.mentor_tcg_1);
            var second=first.NextDialogue();
            setText(second,book.mentor_tcg_2);
            var third=second.NextDialogue();
            setText(third,book.mentor_tcg_3);
            third.SetEndAction(finish);
            return first;
        }

        private StoreClient MakeMentor()
        {
            var visitor=StoreClientListStory.CreateMentorClient();
            visitor.identifier=MentorId;
            ModHelper.SetClientSource(visitor,id);
            int christmasKey=ChristmasDue()?ChristmasEvent.TodayKey():0;
            Action<Dialogue,string> setLine=(node,line)=>node.SetText(visitor.displayName,line);
            Action finish=()=>
            {
                var player=PlayerStore.Instance;
                if(player.currentClientInstance?.GetClientBlueprint()!=visitor) return;
                try
                {
                    if(!enabled) return;
                    if(christmasKey!=0) TryGiveChristmasGift();
                    if(MentorDone) return;
                    ResumeBinder();
                    if(MentorDone) return;
                    ModHelper.SetModDataBool(id,"mentor_binder_event_started",true);
                    pendingBinder=true;
                    TryGiveBinder();
                    if(pendingBinder) Report(L.Ui("Binder.pending"));
                }
                finally { player.DismissCurrentClient(false,true,true); }
            };
            visitor.mainDialogue=christmasKey!=0
                ? ChristmasLines(christmasKey,setLine,finish)
                : MentorLines(dialogues,setLine,finish);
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
                Intro.NeedsVisit(day,MentorStarted,MentorDone,BinderGiven) || ChristmasDue(),
                RentClosed(queue) || player.storeState==PlayerStore.StoreState.CLOSED,
                player.currentClientInstance?.GetClientBlueprint()?.identifier==MentorId,
                ()=>manager.AddClient(MakeMentor()));
        }

        internal static void OrderOpeningQueue(List<StoreClient> queue,bool skipIntro)
        {
            var mentor=queue.Find(c=>c?.identifier=="mentor");
            var gift=queue.Find(c=>c?.identifier==MentorId);
            var merchant=queue.Find(c=>c?.identifier=="deep_space_tcg.visit."+Role.Merchant);
            Intro.Order(queue,skipIntro,mentor,gift,merchant);
        }

        private void ResetBinder()
        {
            if(!PlayerStore.HasInstance || EmporiumEntry.Instance==null) return;
            ResumeBinder();
            if(MentorDone) { Report(L.Ui("Binder.delivered")); return; }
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
                    ()=>ModHelper.SetModDataBool(id,"mentor_note_gifted",true));
                UpdateGiftStatus();
                if(!pendingBinder) log.Log("TCG mentor gifts delivered: binder + tutorial_page");
            }
            catch(Exception ex)
            {
                log.Error("TCG mentor delivery interrupted: "+ex.Message);
                ResumeBinder();
                retryBinderAt=UnityEngine.Time.unscaledTime+10;
            }
        }
    }
}
