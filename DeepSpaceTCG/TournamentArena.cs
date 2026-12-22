using System;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        private const string ArenaId="deep_space_tcg.duel";
        internal const string NpcPreviewTag="DSTCG_NPC_PREVIEW_TAG";
        private GameObject arenaHostPanel;
        private bool arenaOpen;
        private PixelWindow tableWindow,infoWindow,actionWindow,oppBannerWindow,oppDeckWindow;
        private GameGridInventory entryGrid,oppSlotGrid;
        private MachineryText deckStatusText;
        private GameItem oppBox;
        private int shownOppIndex=-1;
        private int shownOppSeed;
        private GameItem parkedEntryBox;
        private bool returnBoxBlockedWarning;
        private float nextDeckCheck;
        private GameItem lastObservedBox;
        private string[] lastObservedIds=Array.Empty<string>();
        private bool lastObservedLegal;
        private bool lastPlayerBoxOpen;
        private string matchCueText;
        private bool matchCueWon;
        private float matchCueUntil;

        private GameItem EntryBox =>
            entryGrid?.childItems?.FirstOrDefault(x=>x!=null && x.identifier==BoxId);

        internal static bool OpenDay(int day,bool closed,bool unlocked,Week week)=>
            unlocked && closed && day%7==0 && week!=null && !week.playerEntered;
        private bool Available()=>PlayerStore.HasInstance &&
            OpenDay(Today,IsWeekendShopClosed(),IsTournamentUnlocked(),league.current);

        private void RegisterArena()
        {
            if(arenaHostPanel==null)
            {
                arenaHostPanel=new GameObject("DeepSpaceTCG_ArenaPanel");
                arenaHostPanel.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(arenaHostPanel);
            }
            ModHelper.AddAfterhourLocation(new DelegateAfterhourLocation
            {
                id=ArenaId,source=id,
                title=()=>L.Ui("Duel.title"),panelTitle=()=>L.Ui("Duel.title"),
                imageKey=id+":duel_arena",backgroundKey=id+":duel_arena",
                stageObject=null,panelObject=arenaHostPanel,usesAfterhourBag=true,
                leaveWarning=()=>L.Ui("Duel.leaveGround"),
                isAvailable=Available,onArrive=EnterArena,onLeave=LeaveArena,onTick=TickTournament
            });
        }

        private void EnterArena()
        {
            arenaOpen=true;
            returnBoxBlockedWarning=false;
            nextDeckCheck=0f;
            lastObservedBox=null;
            lastObservedIds=Array.Empty<string>();
            lastObservedLegal=false;
            CustomUIManager.Instance?.CloseWindow("afterhour_location");
            if(league.current==null && pool!=null) league.Sync(Today,false,pool);
            if(pool!=null && (Available() || (league.current!=null && league.current.playerEntered)))
            {
                league.EnsureArenaSession(pool);
                SaveLeague();
            }
            RefreshArenaUI();
        }

        private void LeaveArena()
        {
            TryReturnEntryBoxSafely(allowStoreFallback:true);
            arenaOpen=false;
            returnBoxBlockedWarning=false;
            DestroyArenaWindows();
        }

        private void ResetTournamentUI()
        {
            if(arenaOpen) TryReturnEntryBoxSafely(allowStoreFallback:true);
            arenaOpen=false;
            returnBoxBlockedWarning=false;
            parkedEntryBox=null;
            DestroyArenaWindows();
        }

        private static bool TryMoveToInventory(GameItem item,GameInventory target)
        {
            if(item==null || target==null || target.IsInsertLocked()) return false;
            if(item.parentInventory==target) return true;
            var slot=BinderTransfer.QuickSlot(target,item) ?? target.TryFindOneValidInventorySlot(item);
            if(slot==null) return false;
            try { slot.TryAcceptOnce(1); } catch {}
            return item.parentInventory==target && target.childItems!=null && target.childItems.Contains(item);
        }

        private static bool HasRoomFor(GameInventory inv,GameItem item)
        {
            if(inv==null || item==null || inv.IsInsertLocked()) return false;
            return (BinderTransfer.QuickSlot(inv,item) ?? inv.TryFindOneValidInventorySlot(item))!=null;
        }

        internal bool CanSafelyReturnEntryBox()
        {
            var box=EntryBox;
            if(box==null) return true;
            var emp=EmporiumEntry.Instance;
            if(emp==null) return false;
            var bag=GridOf(emp.afterhourPocketSlotInvBackpack?.childItem);
            return HasRoomFor(bag,box)
                || HasRoomFor(emp.afterhourPocketSlotInvLeft,box)
                || HasRoomFor(emp.afterhourPocketSlotInvRight,box)
                || HasRoomFor(emp.backInvinvElement,box)
                || HasRoomFor(emp.invElement,box)
                || HasRoomFor(emp.showcaseElement,box);
        }

        internal bool TryReturnEntryBoxSafely(bool allowStoreFallback)
        {
            var box=EntryBox;
            if(box==null) return true;
            try { box.CloseContentWindow(true); } catch {}
            var emp=EmporiumEntry.Instance;
            if(emp!=null)
            {
                var bag=GridOf(emp.afterhourPocketSlotInvBackpack?.childItem);
                if(!TryMoveToInventory(box,bag))
                    if(!TryMoveToInventory(box,emp.afterhourPocketSlotInvLeft))
                        TryMoveToInventory(box,emp.afterhourPocketSlotInvRight);
                if(EntryBox!=null && allowStoreFallback)
                {
                    try { emp.TryAddToPlayerInv(box); } catch {}
                    if(EntryBox!=null && !TryMoveToInventory(box,emp.backInvinvElement))
                        if(!TryMoveToInventory(box,emp.invElement))
                            TryMoveToInventory(box,emp.showcaseElement);
                }
            }
            if(EntryBox==null) { returnBoxBlockedWarning=false; return true; }
            return false;
        }

        [HarmonyPatch(typeof(GameItem),nameof(GameItem.MayRemove))]
        private static class ProtectNpcPreview
        {
            private static bool Prefix(GameItem __instance,ref bool __result)
            {
                if(__instance!=null && __instance.IsTag(NpcPreviewTag))
                {
                    __result=false;
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(GeneralHelper),nameof(GeneralHelper.MayInteractNonOwnedActivate))]
        private static class AllowNonOwnedCardAndPreviewZoom
        {
            private static void Postfix(GameItem item,ref bool __result)
            {
                if(__result || item==null || string.IsNullOrEmpty(item.identifier)) return;
                if(item.identifier==BoxId && item.IsTag(NpcPreviewTag))
                {
                    __result=true;
                    return;
                }
                if(Active!=null && Active.TryGetCard(item.identifier,out _))
                    __result=true;
            }
        }

        [HarmonyPatch(typeof(MapUIManager),nameof(MapUIManager.Return))]
        private static class GuardArenaReturn
        {
            private static bool Prefix()
            {
                var e=Active;
                if(e==null || !e.arenaOpen) return true;
                if(e.EntryBox==null) return true;
                if(e.TryReturnEntryBoxSafely(allowStoreFallback:false)) return true;
                if(!e.CanSafelyReturnEntryBox())
                {
                    e.returnBoxBlockedWarning=true;
                    PlayUiCue(false);
                    e.RefreshArenaUI();
                    return false;
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(EmporiumEntry),nameof(EmporiumEntry.TransferAfterhourToInv))]
        private static class GuardAfterhourTransfer
        {
            private static void Prefix()
            {
                var e=Active;
                if(e!=null && e.EntryBox!=null) e.TryReturnEntryBoxSafely(allowStoreFallback:true);
            }
        }

        [HarmonyPatch(typeof(SaveManager),nameof(SaveManager.Save))]
        private static class GuardArenaSave
        {
            private static void Prefix()
            {
                var e=Active;
                if(e==null || e.EntryBox==null) return;
                var box=e.EntryBox;
                e.parkedEntryBox=box;
                try { box.CloseContentWindow(true); } catch {}
                e.TryReturnEntryBoxSafely(allowStoreFallback:true);
            }
            private static void Postfix()
            {
                var e=Active;
                if(e==null || e.parkedEntryBox==null) return;
                var box=e.parkedEntryBox;
                e.parkedEntryBox=null;
                if(e.arenaOpen && e.entryGrid!=null && box.parentInventory!=e.entryGrid)
                {
                    try { GraphUtils.TryAccept(e.entryGrid,box); } catch {}
                    e.RefreshArenaUI();
                }
            }
        }

        private static void DisposeWin(ref PixelWindow w)
        {
            if(w==null) return;
            try { w.Hide(); } catch {}
            try { w.Destroy(); } catch {}
            w=null;
        }

        private void ClearOpponentPreview()
        {
            if(oppBox!=null)
            {
                try { oppBox.CloseContentWindow(true); } catch {}
                var g=GridOf(oppBox);
                if(g?.childItems!=null)
                {
                    foreach(var c in g.childItems.ToArray())
                        if(c!=null) try { c.Destroy(); } catch {}
                }
                try { oppBox.contentWindow?.Destroy(); } catch {}
                try { oppBox.Destroy(); } catch {}
                oppBox=null;
            }
            DisposeWin(ref oppDeckWindow);
            oppSlotGrid=null;
            shownOppIndex=-1;
            shownOppSeed=0;
        }

        private void DestroyArenaWindows()
        {
            ClearOpponentPreview();
            DisposeWin(ref oppBannerWindow);
            DisposeWin(ref tableWindow);
            DisposeWin(ref infoWindow);
            DisposeWin(ref actionWindow);
            entryGrid=null;
            deckStatusText=null;
        }

        private void EnsureOpponentPreview(ArenaSession s,float W,float infoX)
        {
            var opp=s!=null && s.active && !s.settled ? s.CurrentOpponent : null;
            if(opp==null)
            {
                ClearOpponentPreview();
                return;
            }
            if(oppDeckWindow!=null && oppBox!=null && shownOppIndex==s.currentIndex && shownOppSeed==s.seed)
            {
                float curW=Mathf.Max(108f,oppDeckWindow.widthPixels);
                PositionWindow(oppDeckWindow,Mathf.Min(W*0.5f+78f,infoX-curW-10f),-64f);
                return;
            }

            ClearOpponentPreview();
            shownOppIndex=s.currentIndex;
            shownOppSeed=s.seed;

            oppBox=CreateBox();
            oppBox.name=L.F("Duel.opponentDeck",LocalizationManager.PlayerName(opp.name));
            GeneralHelper.SetItemOwned(oppBox,false);
            oppBox.EnableTag(NpcPreviewTag);
            var oppGrid=GridOf(oppBox);
            if(oppGrid!=null)
            {
                oppGrid.mayInventoryAddItemFunc=(_,__)=>true;
                var deck=opp.deck ?? Array.Empty<string>();
                for(int i=0;i<deck.Length && i<DeckLimit;i++)
                {
                    var card=ModHelper.SpawnItem(Market.Prefix+deck[i]);
                    if(card==null) continue;
                    GeneralHelper.SetItemOwned(card,false);
                    card.EnableTag(NpcPreviewTag);
                    Refresh(card,pool.Find(deck[i]));
                    var slot=RestoreSlot(oppGrid,card,i);
                    if(slot==null || slot.TryAcceptOnce(1)!=1 || card.parentInventory!=oppGrid)
                        try { card.Destroy(); } catch {}
                }
                oppGrid.mayInventoryAddItemFunc=(_,__)=>false;
                oppGrid.mayInventoryRemoveItemFunc=(_,__)=>false;
            }
            oppBox.mayActivateSlotItemFunc=(_,__,___)=>true;
            oppBox.canActivateSlotItemFunc=(_,__,___)=>true;
            float rightBound=infoX;
            oppBox.onActivateSlotItemFunc=(item,_,__)=>
            {
                if(item?.contentWindow==null) return;
                if(item.contentWindow.IsVisible())
                    try { item.CloseContentWindow(true); } catch {}
                else
                {
                    item.contentWindow.SetTitle(item.name);
                    item.contentWindow.Show();
                    item.contentWindow.Validate();
                    float ow=Mathf.Max(220f,item.contentWindow.widthPixels);
                    PositionWindow(item.contentWindow,Mathf.Max(8f,rightBound-ow-12f),-16f);
                    item.contentWindow.ToFront(true);
                }
            };

            oppSlotGrid=new GameGridInventory(3,2).SetMachineryStyle();
            oppSlotGrid.mayInventoryAddItemFunc=(it,_)=>it==oppBox;
            try { GraphUtils.TryAccept(oppSlotGrid,oppBox); } catch {}
            oppSlotGrid.mayInventoryAddItemFunc=(_,__)=>false;
            oppSlotGrid.mayInventoryRemoveItemFunc=(_,__)=>false;

            oppDeckWindow=new PixelWindow(0,0,false,L.F("Duel.opponentDeck",LocalizationManager.PlayerName(opp.name)),WindowStyle.Machinery);
            oppDeckWindow.Attach(MachineHelper.WrapInIntake(oppSlotGrid,false));
            oppDeckWindow.Show();
            oppDeckWindow.Validate();
            float oW=Mathf.Max(108f,oppDeckWindow.widthPixels);
            PositionWindow(oppDeckWindow,Mathf.Min(W*0.5f+78f,infoX-oW-10f),-64f);
        }

        private void RenderOpponentBanner(ArenaSession s,float W)
        {
            DisposeWin(ref oppBannerWindow);
            if(s==null) return;
            string text;
            RenderHandler.ColorPalette col;
            if(s.settled)
            {
                text=L.Ui("Duel.doneBanner");
                col=RenderHandler.ColorPalette.Yellow;
            }
            else if(s.CurrentOpponent!=null)
            {
                text=L.F("Duel.oppPlate",LocalizationManager.PlayerName(s.CurrentOpponent.name),s.currentIndex+1);
                col=RenderHandler.ColorPalette.White;
            }
            else return;

            var st=new MachineryStack(true,0).Add(NativeLine(text,col,14,HorizontalAlignmentOptions.Center));
            oppBannerWindow=new PixelWindow(0,0,false,0,0,null,WindowStyle.Classic);
            oppBannerWindow.Attach(new MachineryPanel((string)null,st,null));
            oppBannerWindow.HideBorder();
            oppBannerWindow.Show();
            oppBannerWindow.Validate();
            float bW=Mathf.Max(160f,oppBannerWindow.widthPixels);
            PositionWindow(oppBannerWindow,(W-bW)*0.5f,-12f);
        }

        private static void PlayUiCue(bool positive,bool finish=false,bool podium=false)
        {
            var audio=EmporiumAudioPlayer.Instance;
            if(audio==null) return;
            try
            {
                if(finish) { if(podium) audio.PlayBeatVictory(); else audio.PlayRegister(); }
                else { if(positive) audio.PlayMatched(); else audio.PlayUnMatched(); }
            }
            catch {}
        }

        private void OnFight()
        {
            var s=league.session;
            var box=EntryBox;
            if(!arenaOpen || s==null || !s.active || s.settled || s.awaitingNext || box==null) return;
            var ids=Contents(box);
            var logEntry=league.PlayNextMatch(ids,pool,box.GetDisplayName());
            if(logEntry==null) { RefreshArenaUI(); return; }
            SaveLeague();
            matchCueWon=logEntry.won;
            matchCueText=L.F(logEntry.won?"Duel.cueWin":"Duel.cueLoss",logEntry.index+1);
            matchCueUntil=Time.unscaledTime+2.4f;
            if(s.settled)
                PlayUiCue(true,finish:true,podium:s.finalRank<=3);
            else
                PlayUiCue(logEntry.won);
            RefreshArenaUI();
        }

        private void OnQuickFight()
        {
            var s=league.session;
            var box=EntryBox;
            if(!arenaOpen || s==null || !s.active || s.settled || s.awaitingNext || box==null) return;
            var ids=Contents(box);
            if(!league.QuickFinishRemaining(ids,pool,box.GetDisplayName())) { RefreshArenaUI(); return; }
            matchCueText=null;
            matchCueUntil=0f;
            SaveLeague();
            PlayUiCue(true,finish:true,podium:s.finalRank<=3);
            RefreshArenaUI();
        }

        private void OnNextOpponent()
        {
            if(!arenaOpen) return;
            if(league.AdvanceNextOpponent())
            {
                matchCueText=null;
                matchCueUntil=0f;
                SaveLeague();
                PlayUiCue(true);
            }
            RefreshArenaUI();
        }

        private void ClaimSessionAward()
        {
            var award=league.GetSessionAward();
            if(award==null || !PlayerStore.HasInstance) return;
            int beforeItems=award.delivered;
            bool beforeCash=award.credited;
            award.Deliver(PlayerStore.Instance.GetCash(),v=>ModHelper.AddCredit(v,true),GiveToGround,SaveLeague);
            if(award.credited!=beforeCash || award.delivered!=beforeItems) PlayUiCue(true,finish:true,podium:false);
            RefreshArenaUI();
        }

        private void OnEntryGridChanged(GameItem _=null,GameInventory __=null,SlotMarker ___=null)
        {
            if(!arenaOpen) return;
            var curBox=EntryBox;
            if(curBox==null) returnBoxBlockedWarning=false;
            RefreshArenaUI();
            LogTableWindowPos(curBox!=null?"DROP":"REMOVE");
        }

        private void LogTableWindowPos(string state)
        {
            if(tableWindow==null) return;
            var tp=tableWindow.rectTransform.anchoredPosition;
            var bagWin=EmporiumEntry.Instance?.afterhourWindow;
            var bp=bagWin!=null?bagWin.rectTransform.anchoredPosition:Vector2.zero;
            int bw=bagWin!=null?bagWin.widthPixels:0;
            int bh=bagWin!=null?bagWin.heightPixels:0;
            UnityEngine.Debug.Log($"[DSTCG-TABLEPOS] state={state} tablePos=({tp.x:F1},{tp.y:F1}) tableSize=({tableWindow.widthPixels},{tableWindow.heightPixels}) bagPos=({bp.x:F1},{bp.y:F1}) bagSize=({bw},{bh})");
        }

        private void TickTournament()
        {
            if(Time.unscaledTime>=nextDelivery)
            {
                nextDelivery=Time.unscaledTime+1.5f;
                RetryDelivery();
            }
            if(!arenaOpen) return;
            if(matchCueText!=null && Time.unscaledTime>=matchCueUntil)
            {
                matchCueText=null;
                matchCueUntil=0f;
                RefreshArenaUI();
            }
            var curOpenBox=EntryBox;
            bool isPlayerBoxOpen=curOpenBox?.contentWindow!=null && curOpenBox.contentWindow.IsVisible();
            if(isPlayerBoxOpen && !lastPlayerBoxOpen)
                PositionWindow(curOpenBox.contentWindow,16f,-16f);
            lastPlayerBoxOpen=isPlayerBoxOpen;
            if(Time.unscaledTime<nextDeckCheck) return;
            nextDeckCheck=Time.unscaledTime+0.2f;
            var box=EntryBox;
            var ids=box!=null ? Contents(box) : Array.Empty<string>();
            bool legal=box!=null && new DeckCheck(ids,pool,league).Legal;
            if(box!=lastObservedBox || legal!=lastObservedLegal || !ids.SequenceEqual(lastObservedIds))
            {
                lastObservedBox=box;
                lastObservedIds=ids;
                lastObservedLegal=legal;
                if(box==null) returnBoxBlockedWarning=false;
                RefreshArenaUI();
            }
        }

        private static Vector2 CanvasSize()
        {
            var obj=RenderHandler.current?.windowUICanvasObject;
            var rt=obj!=null?obj.GetComponent<RectTransform>():null;
            if(rt!=null && rt.sizeDelta.x>100f && rt.sizeDelta.y>100f) return rt.sizeDelta;
            return new Vector2(960f,540f);
        }

        private static void PositionWindow(PixelWindow win,float x,float y)
        {
            if(win==null) return;
            win.rectTransform.anchoredPosition=new Vector2(x,y);
            win.FixBounds();
        }

        private static Color PaletteColor(RenderHandler.ColorPalette p)=>RenderHandler.GetColorFromPalette(p);

        private static MachineryText NativeLine(string text,RenderHandler.ColorPalette color,int size=14,
            HorizontalAlignmentOptions align=HorizontalAlignmentOptions.Left)
        {
            var t=new MachineryText(text,size,align,false);
            t.SetColor(PaletteColor(color));
            t.SetFillWidth(true);
            return t;
        }

        private static void SetButtonState(MachineryButton btn,bool enabled)
        {
            if(btn==null) return;
            if(enabled) { btn.Enable(); return; }
            btn.Disable();
            var tr=btn.handler!=null?btn.handler.transform:null;
            if(tr==null) return;
            foreach(var txt in tr.GetComponentsInChildren<TMP_Text>(true))
                txt.color=new Color(0.86f,0.86f,0.86f,1f);
        }

        private static Color RankColor(int rank) => rank switch
        {
            1 => new Color(0.95f,0.78f,0.25f,1f),
            2 => new Color(0.80f,0.84f,0.90f,1f),
            3 => new Color(0.82f,0.56f,0.34f,1f),
            _ => PaletteColor(RenderHandler.ColorPalette.White)
        };

        private void EnsureTableWindow(float W,float H)
        {
            if(tableWindow!=null && entryGrid!=null) return;
            var emp=EmporiumEntry.Instance;
            if(emp!=null) emp.Validate(true);
            var bagWin=emp?.afterhourWindow;
            bagWin?.Validate();
            float bagH=bagWin!=null && bagWin.heightPixels>100?bagWin.heightPixels:176f;
            float bagW=bagWin!=null && bagWin.widthPixels>200?bagWin.widthPixels:460f;
            float bagX=bagWin!=null?bagWin.rectTransform.anchoredPosition.x:(W/2.1f-bagW*0.5f);
            float bagY=bagWin!=null?bagWin.rectTransform.anchoredPosition.y:-(H-bagH);

            entryGrid=new GameGridInventory(3,2).SetMachineryStyle();
            entryGrid.mayInventoryAddItemFunc=(item,_)=>
                item!=null && item.identifier==BoxId && GeneralHelper.IsItemEffectivelyOwned(item) && !item.IsTag(NpcPreviewTag);
            entryGrid.onSlotAddItemEndFunc+=OnEntryGridChanged;
            entryGrid.onSlotRemoveItemEndFunc+=OnEntryGridChanged;

            deckStatusText=NativeLine(L.Ui("Duel.notReady"),RenderHandler.ColorPalette.Gray,11,HorizontalAlignmentOptions.Center);
            var tableStack=new MachineryStack(true,6).Add(entryGrid).Add(deckStatusText);
            tableStack.SetAlign(MachineryStack.Align.Center);

            tableWindow=new PixelWindow(120,(int)bagH,false,L.Ui("Duel.deckZone"),WindowStyle.Machinery);
            tableWindow.Attach(MachineHelper.WrapInIntake(tableStack,false));
            tableWindow.Show();
            tableWindow.Validate();

            float tW=Mathf.Max(120f,tableWindow.widthPixels);
            PositionWindow(tableWindow,Mathf.Max(8f,bagX-tW-2f),bagY);
            LogTableWindowPos("ENTER");
        }

        private void UpdateDeckStatusUI(GameItem box,string[] ids,DeckCheck check)
        {
            if(deckStatusText==null) return;
            string text;
            RenderHandler.ColorPalette col;
            if(box==null)
            {
                text=L.Ui("Duel.notReady");
                col=RenderHandler.ColorPalette.Gray;
            }
            else if(check.Legal)
            {
                text=L.F("Duel.sumReady",ids.Length);
                col=RenderHandler.ColorPalette.LightGreen;
            }
            else
            {
                text=L.F("Duel.sumNotReady",ids.Length);
                col=RenderHandler.ColorPalette.LightRed;
            }
            deckStatusText.SetText(text);
            deckStatusText.SetColor(PaletteColor(col));
        }

        private void RefreshArenaUI()
        {
            if(!arenaOpen) return;
            var size=CanvasSize();
            float W=size.x, H=size.y;
            EnsureTableWindow(W,H);

            var box=EntryBox;
            var ids=box!=null ? Contents(box) : Array.Empty<string>();
            var check=new DeckCheck(ids,pool,league);
            lastObservedBox=box;
            lastObservedIds=ids;
            lastObservedLegal=box!=null && check.Legal;
            UpdateDeckStatusUI(box,ids,check);

            var s=league.session;
            float infoX=RenderRightZones(W,H,s,box,check);
            RenderOpponentBanner(s,W);
            EnsureOpponentPreview(s,W,infoX);
        }

        private float RenderRightZones(float W,float H,ArenaSession s,GameItem box,DeckCheck check)
        {
            DisposeWin(ref infoWindow);
            DisposeWin(ref actionWindow);

            var info=new MachineryStack(true,4);
            var act=new MachineryStack(true,6);
            bool ready=box!=null && check.Legal;

            if(s==null)
            {
                info.Add(NativeLine(L.F("Duel.field",league.current?.number ?? 1),RenderHandler.ColorPalette.White,12));
                string reason=league.current!=null && league.current.playerEntered ? L.Ui("Duel.played") : L.Ui("Duel.sunday");
                info.Add(NativeLine(reason,RenderHandler.ColorPalette.LightRed,12));
                if(returnBoxBlockedWarning)
                    info.Add(NativeLine(L.Ui("Duel.returnBoxBlocked"),RenderHandler.ColorPalette.LightRed,11));
                act.Add(new MachineryButton(L.Ui("Duel.return"),()=>MapUIManager.Instance?.Return(),196,22));
            }
            else if(!s.settled)
            {
                info.Add(NativeLine(L.F("Duel.field",s.weekNumber),RenderHandler.ColorPalette.White,12));
                for(int i=0;i<8;i++)
                {
                    string oppName=s.opponents!=null && i<s.opponents.Length ? LocalizationManager.PlayerName(s.opponents[i].name) : "—";
                    var m=s.playerMatches?.FirstOrDefault(x=>x.index==i);
                    if(m!=null)
                    {
                        string line=L.F(m.won?"Duel.matchWin":"Duel.matchLoss",oppName);
                        info.Add(NativeLine(L.F("Duel.matchRow",i+1,line),
                            m.won?RenderHandler.ColorPalette.LightGreen:RenderHandler.ColorPalette.LightRed,11));
                    }
                    else if(i==s.currentIndex)
                    {
                        info.Add(NativeLine(L.F("Duel.matchCurrent",i+1,oppName),RenderHandler.ColorPalette.Yellow,11));
                    }
                    else
                    {
                        info.Add(NativeLine(L.F("Duel.matchPending",i+1,oppName),RenderHandler.ColorPalette.Gray,11));
                    }
                }
                info.Add(NativeLine(L.F("Duel.record",s.playerWins,s.playerLosses),RenderHandler.ColorPalette.White,12));
                if(!string.IsNullOrEmpty(matchCueText))
                    info.Add(NativeLine(matchCueText,matchCueWon?RenderHandler.ColorPalette.LightGreen:RenderHandler.ColorPalette.LightRed,12,HorizontalAlignmentOptions.Center));
                if(returnBoxBlockedWarning)
                    info.Add(NativeLine(L.Ui("Duel.returnBoxBlocked"),RenderHandler.ColorPalette.LightRed,11));

                var primaryBtn=s.awaitingNext
                    ? new MachineryButton(L.Ui("Duel.nextOpponent"),OnNextOpponent,212,24)
                    : new MachineryButton(L.Ui("Duel.fight"),OnFight,212,24);
                SetButtonState(primaryBtn,s.awaitingNext || ready);
                act.Add(primaryBtn);
                var quickBtn=new MachineryButton(L.Ui("Duel.quickFight"),OnQuickFight,212,22);
                SetButtonState(quickBtn,!s.awaitingNext && ready);
                act.Add(quickBtn);
            }
            else
            {
                info.Add(NativeLine(L.F("Duel.field",s.weekNumber),RenderHandler.ColorPalette.White,12));
                var rankLine=new MachineryText(L.F("Duel.rankBanner",s.finalRank),18,HorizontalAlignmentOptions.Center,false);
                rankLine.SetColor(RankColor(s.finalRank));
                rankLine.SetFillWidth(true);
                info.Add(rankLine);
                info.Add(NativeLine(L.F("Duel.record",s.playerWins,s.playerLosses),RenderHandler.ColorPalette.White,12,HorizontalAlignmentOptions.Center));
                if(!string.IsNullOrEmpty(matchCueText))
                    info.Add(NativeLine(matchCueText,matchCueWon?RenderHandler.ColorPalette.LightGreen:RenderHandler.ColorPalette.LightRed,12,HorizontalAlignmentOptions.Center));
                for(int i=0;i<8;i++)
                {
                    string oppName=s.opponents!=null && i<s.opponents.Length ? LocalizationManager.PlayerName(s.opponents[i].name) : "—";
                    var m=s.playerMatches?.FirstOrDefault(x=>x.index==i);
                    bool won=m!=null && m.won;
                    string line=L.F(won?"Duel.matchWin":"Duel.matchLoss",oppName);
                    info.Add(NativeLine(L.F("Duel.matchRow",i+1,line),
                        won?RenderHandler.ColorPalette.LightGreen:RenderHandler.ColorPalette.LightRed,11));
                }
                var award=league.GetSessionAward();
                bool needClaim=award!=null && !award.Complete;
                if(award!=null)
                {
                    string itemName=award.Item==Market.FoilToken ? L.Ui("Duel.coin") : L.Ui("Duel.pack");
                    info.Add(NativeLine(L.F("Duel.prizeLine",award.Cash,itemName,award.Count),RenderHandler.ColorPalette.Yellow,12,HorizontalAlignmentOptions.Center));
                    if(needClaim)
                    {
                        bool partial=award.credited || award.delivered>0;
                        if(partial)
                        {
                            int left=Mathf.Max(0,award.Count-award.delivered);
                            info.Add(NativeLine(L.F("Duel.groundFull",left),RenderHandler.ColorPalette.LightRed,11));
                        }
                        act.Add(new MachineryButton(L.Ui(partial?"Duel.claimMore":"Duel.claim"),ClaimSessionAward,212,24));
                    }
                    else
                    {
                        info.Add(NativeLine(L.Ui("Duel.groundDone"),RenderHandler.ColorPalette.LightGreen,11));
                        var doneBtn=new MachineryButton(L.Ui("Duel.claimed"),()=>{},212,24);
                        SetButtonState(doneBtn,false);
                        act.Add(doneBtn);
                    }
                }
                if(returnBoxBlockedWarning)
                    info.Add(NativeLine(L.Ui("Duel.returnBoxBlocked"),RenderHandler.ColorPalette.LightRed,11));
            }

            infoWindow=new PixelWindow(240,0,false,L.Ui("Duel.title"),WindowStyle.Machinery);
            infoWindow.Attach(info);
            infoWindow.Show();
            infoWindow.Validate();
            float iW=Mathf.Max(240f,infoWindow.widthPixels);
            float infoX=W-iW-12f;
            PositionWindow(infoWindow,infoX,-12f);

            var navWrap=new MachineryStack(true,12);
            if(s!=null && !(!s.active && !s.settled))
                navWrap.Add(act).Add(new MachineryButton(L.Ui("Duel.return"),()=>MapUIManager.Instance?.Return(),212,22));
            else
                navWrap.Add(act);
            actionWindow=new PixelWindow(0,0,false,0,0,null,WindowStyle.Classic);
            actionWindow.Attach(new MachineryPanel((string)null,navWrap,null));
            actionWindow.HideBorder();
            actionWindow.Show();
            actionWindow.Validate();
            float aW=Mathf.Max(228f,actionWindow.widthPixels), aH=Mathf.Max(48f,actionWindow.heightPixels);
            PositionWindow(actionWindow,W-aW-12f,-(H-aH-12f));
            return infoX;
        }
    }
}
