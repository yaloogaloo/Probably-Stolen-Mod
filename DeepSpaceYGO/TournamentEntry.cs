using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        /// <summary>
        /// 决斗大赛报名 / 卡组登记恩惠总开关。默认关闭：不注册 Favor、不显示卡组盒入口。
        /// 底层 League / Tournament 代码保留，翻回 true 即可恢复。
        /// </summary>
        public static readonly bool EnableTournamentEntry = false;

        internal const string TournamentFavorId = "deep_space_ygo.enter_tournament";
        private const string TournamentDeckKey = "tournament.deck.v1";
        private const string ResultWindowId = "deep_space_ygo.tournament_result";

        private bool favorRegistered;
        private readonly List<string> tournamentDeck = new List<string>(20);
        private const string DeckSprite="deck_case";
        private GameItem wallCase;
        private PixelWindow wallWindow;
        private bool deckLoaded;
        internal const string FavorDescription="解锁决斗大赛报名资格，每周交一笔报名费，就可以带着自己的卡组参加比赛";
        private Button tournamentAction;
        private TextMeshProUGUI actionText;
        private float retryAt;
        private PixelWindow deckWindow;
        private GameGridInventory deckGrid;
        private TextMeshProUGUI deckCount, deckWarning;
        private bool deckLoadFailed;
        internal const int DeckWidth=10, DeckHeight=12, DeckLimit=20;
        private bool DeckVisible => deckWindow?.handler!=null && deckWindow.IsVisible() &&
            deckWindow.rectTransform.gameObject.activeInHierarchy;
        internal bool IsDeckGrid(GameInventory grid) => grid!=null && grid==deckGrid && DeckVisible;

        private void RefreshDeck()
        {
            bool duplicate=Week.DuplicateNames(tournamentDeck,pool);
            validDeck=tournamentDeck.Count==DeckLimit && !duplicate;
            deckCount.text=$"{tournamentDeck.Count}/{DeckLimit}";
            deckWarning.gameObject.SetActive(duplicate);
        }

        private void RegisterWildeFavor()
        {
            if (!EnableTournamentEntry) return;
            if (!PlayerStore.HasInstance) return;
            try
            {
                Func<string> title = () => "报名决斗大赛";
                Func<string> desc = () => FavorDescription;
                Func<string> bought = () => "已解锁：墙面右上角「卡组盒」槽位已开启。";

                var def = new NetworkUpgrade(TournamentFavorId)
                {
                    tab = NetworkUpgrade.DEFAULT_TAB,
                    subtitle = "Favor",
                    cost = 250,
                    state = 1,
                    isRepeatable = false,
                    recommended = true,
                    iconKey = NetworkUpgrade.ENDORSEMENT1,
                    source = id,
                    titleProvider = title,
                    descriptionProvider = desc,
                    alreadyBoughtProvider = bought
                };
                if (!favorRegistered)
                {
                    NetworkUpgrade.RegisterModUpgrade(def, OnTournamentFavorUnlocked);
                    favorRegistered = true;
                }

                // Auto-heal runtime entry persisted by v0.6.4 (which lacked state=1 and used custom subtitle).
                var dict = PlayerStore.Instance.networkUpgrade;
                if (dict != null)
                {
                    if (!dict.TryGetValue(TournamentFavorId, out var rt) || rt == null)
                    {
                        dict[TournamentFavorId] = def.CopyForRuntime();
                    }
                    else
                    {
                        if (rt.state == 0) rt.state = 1;
                        rt.tab = NetworkUpgrade.DEFAULT_TAB;
                        rt.subtitle = "Favor";
                        rt.subtitleProvider = null;
                        rt.cost = 250;
                        rt.recommended = true;
                        rt.iconKey = NetworkUpgrade.ENDORSEMENT1;
                        rt.source = id;
                        rt.titleProvider = title;
                        rt.descriptionProvider = desc;
                        rt.alreadyBoughtProvider = bought;
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error("RegisterWildeFavor failed: " + ex.Message);
            }
        }

        private void OnTournamentFavorUnlocked()
        {
            Report("已解锁「报名决斗大赛」！墙面右上角已开启 20 张卡组盒槽位。");
            UpdateWallSlot();
        }

        private void LoadTournamentDeck()
        {
            if (!EnableTournamentEntry) return;
            if(deckGrid!=null) return;
            tournamentDeck.Clear();
            deckLoadFailed=false;
            deckLoaded=true;
            string raw=ModHelper.GetModData(id,TournamentDeckKey,"");
            if(!string.IsNullOrEmpty(raw))
            {
                try
                {
                    var ids=JsonConvert.DeserializeObject<List<string>>(raw);
                    if(ids==null || ids.Count>DeckLimit || ids.Any(k=>k==null || pool.Find(k)==null))
                        throw new InvalidOperationException("invalid deck");
                    tournamentDeck.AddRange(ids);
                }
                catch(Exception ex)
                {
                    deckLoadFailed=true;
                    log.Error("YGO deck preserved, cannot load: "+ex.Message);
                }
            }
            UpdateWallSlot();
        }

        // The native inventory owns all live entities. Keep the old ID list as the save format.
        internal bool AcceptDeckCard(GameItem item,GameInventory target) =>
            item!=null && item.unitCount==1 && TryGetCard(item.identifier,out _) &&
            (item.parentInventory==target || target.childItems.Count<DeckLimit) &&
            GeneralHelper.IsItemEffectivelyOwned(item);

        private void DeckChanged(GameItem item,GameInventory source,SlotMarker slot)
        {
            if(source!=deckGrid || deckLoadFailed) return;
            tournamentDeck.Clear();
            foreach(var held in deckGrid.childItems)
                if(TryGetCard(held.identifier,out var card)) tournamentDeck.Add(card.Id);
            ModHelper.SetModData(id,TournamentDeckKey,JsonConvert.SerializeObject(tournamentDeck));
            RefreshDeck();
        }

        private void DestroyDeckWindow()
        {
            var window=deckWindow;
            var grid=deckGrid;
            deckGrid=null;
            deckWindow=null;
            if(grid!=null)
            {
                grid.onSlotAddItemLateFunc-=DeckChanged;
                grid.onSlotRemoveItemLateFunc-=DeckChanged;
                if(window?.handler!=null)
                    foreach(var held in grid.childItems.ToArray()) held.Destroy();
            }
            // GameItemElement.Destroy owns its content window. Never destroy it twice.
            var holder=wallCase;
            var mount=wallWindow;
            wallCase=null;
            wallWindow=null;
            if(holder!=null && mount?.handler!=null)
            {
                bool ownsWindow=holder.contentWindow==window;
                holder.Destroy();
                if(ownsWindow) window=null;
            }
            if(mount?.handler!=null) mount.Destroy();
            if(window?.handler!=null) window.Destroy();
            tournamentAction=null;
            actionText=deckCount=deckWarning=null;
        }

        private void ResetTournamentUI()
        {
            deckLoaded=false;
            DestroyDeckWindow();
            retryAt=0;
            if(CustomUIManager.Instance!=null) CustomUIManager.Instance.CloseWindow(ResultWindowId);
        }

        private bool IsTournamentUnlocked() =>
            EnableTournamentEntry && NetworkUpgrade.IsUnlocked(TournamentFavorId);

        private bool IsWeekendShopClosed()
        {
            if (!PlayerStore.HasInstance) return false;
            int weekday = (Today - 1) % 7; // 0=Mon .. 5=Sat, 6=Sun
            return weekday == 6 && PlayerStore.Instance.storeState == PlayerStore.StoreState.CLOSED;
        }

        internal static (string text,RenderHandler.ColorPalette color) DeckStatus(
            IReadOnlyList<string> cards,CardPool pool,League league,bool closed)
        {
            var week=league.current;
            var duplicate=Week.DuplicateNames(cards,pool);
            var state=week.Settled ? "本周已结算" : !week.feePaid ? "未缴费" :
                week.CanEnter(closed,cards,pool) ? "已就绪" : "已报名";
            if(duplicate) state+=" · 同名违规";
            return ($"卡牌：{cards.Count}/{DeckLimit} · {state}",
                duplicate?RenderHandler.ColorPalette.LightRed:RenderHandler.ColorPalette.VeryLightGray);
        }

        internal static void ConfigureWallCase(GameItem item,PixelWindow contents)
        {
            item.name="卡组盒";
            item.shortDescription="带着卡组，在周末晚上参加决斗大赛吧，冠军在朝你招手！";
            item.SetValue(0);
            item.SetStack(1);
            item.SetContentWindow(contents);
            ContainerHelper.InitContainerItemTagOnly(item);
            AudioHelper.InitDossier(item);
            item.mayInventoryRemoveItemFunc=(_,__)=>false;
            ModHelper.SetItemOwnerShip(item,true);
        }

        // EmporiumEntry.Start + AddAlwayItems: fixed furniture sits in a transparent
        // slot. Only its content window floats, just like the native dossier.
        private void MountDeckCase()
        {
            if(!EnsureDeckGrid()) { deckLoadFailed=true; return; }
            try
            {
                wallWindow=new PixelWindow(false,null).SetTransparency(1f);
                var slot=new GameSlotInventory().SetTransparency(1f);
                if(!wallWindow.Attach(slot)) throw new InvalidOperationException("deck wall slot");
                wallWindow.Validate();
                wallCase=ItemDirectory.CreateEmptyItem("deep_space_ygo.deck_case")
                    .SetSpriteAndShapeFromMod(id,DeckSprite);
                ConfigureWallCase(wallCase,deckWindow);
                GraphUtils.TryAcceptAll(slot,wallCase,-1);
                if(wallCase.parentInventory!=slot) throw new InvalidOperationException("deck wall item");
                wallWindow.Validate();
                // Show resets anchoredPosition. Keep the native windowRoot parent.
                wallWindow.Show();
                var rt=wallWindow.rectTransform;
                rt.anchorMin=rt.anchorMax=new Vector2(0f,1f);
                rt.pivot=new Vector2(.5f,.5f);
            }
            catch(Exception ex)
            {
                deckLoadFailed=true;
                DestroyDeckWindow();
                log.Error("YGO deck wall mount: "+ex);
            }
        }

        private void UpdateWallSlot()
        {
            if (!EnableTournamentEntry)
            {
                if (wallWindow?.handler != null && wallWindow.rectTransform.gameObject.activeSelf)
                    wallWindow.rectTransform.gameObject.SetActive(false);
                return;
            }
            if(!enabled || !deckLoaded || deckLoadFailed || !PlayerStore.HasInstance) return;
            var reference=EmporiumEntry.Instance?.docInvWindow;
            if(reference?.handler==null || RenderHandler.current==null) return;
            bool visible=reference.rectTransform.gameObject.activeInHierarchy && IsTournamentUnlocked();
            if(visible && wallWindow==null) MountDeckCase();
            if(wallWindow?.handler==null) return;
            // Match EmporiumEntry.Validate: use the shop canvas, not Screen or
            // the small windowRoot node. Only position the fixed desk fixture.
            var rt=wallWindow.rectTransform;
            var canvas=(RectTransform)RenderHandler.current.windowUICanvasObject.transform;
            var size=canvas.rect.size;
            var center=new Vector2(Mathf.Round(size.x*1620f/1920f),-Mathf.Round(size.y*594f/1080f));
            if(rt.anchoredPosition!=center) rt.anchoredPosition=center;
            var mount=rt.gameObject;
            if(mount.activeSelf!=visible)
            {
                if(!visible && DeckVisible) WindowsHandler.CloseWindow(deckWindow);
                mount.SetActive(visible);
            }
            if(!DeckVisible || tournamentAction==null || league?.current==null) return;
            var week=league.current;
            actionText.text=week.feePaid?"开始决斗":"支付报名费（500）";
            bool can=week.feePaid ? (IsWeekendShopClosed() && validDeck && !week.Settled)
                : !week.Settled && PlayerStore.Instance.GetCash()>=Week.EntryFee;
            tournamentAction.interactable=can;
            actionText.color=can?CardUI.RGB(0xeee8d3):CardUI.RGB(0xaaa699);
            tournamentAction.image.color=can?CardUI.RGB(0x514941):CardUI.RGB(0x353434);
        }

        bool validDeck;
        private void TournamentAction()
        {
            var week=league?.current;
            if(week==null || week.Settled || !IsTournamentUnlocked() || !DeckVisible) return;
            if(!week.feePaid)
            {
                if(week.TryPay(PlayerStore.Instance.GetCash(),fee=>ModHelper.AddCredit(-fee,playSound:true))) SaveLeague();
                UpdateWallSlot();
                return;
            }
            RunPlayerTournament();
        }

        private bool EnsureDeckGrid()
        {
            if(deckLoadFailed) { Report("卡组盒读取失败，原存档已保留。"); return false; }
            if(deckGrid!=null) return true;
            try
            {
                deckGrid=new GameGridInventory(DeckWidth,DeckHeight).SetMachineryStyle();
                deckGrid.mayInventoryAddItemFunc=AcceptDeckCard;
                // Match DirectoryUtils.CreateGridWindow. Reserve space inside the intake,
                // never by enlarging the chrome or positioning text over the title.
                deckWindow=new PixelWindow(true,"卡组盒",WindowStyle.Machinery);
                var status=new MachineryText("").SetMinHeight(StatusHeight);
                var footer=new MachineryText("").SetMinHeight(FooterHeight);
                var content=MachineryStack.Vertical(status,deckGrid,footer);
                if(!deckWindow.Attach(content) || deckWindow.child!=deckGrid)
                    throw new InvalidOperationException("deck attachment");
                // Restore before installing callbacks so a failed partial load never overwrites the list.
                for(int i=0;i<tournamentDeck.Count;i++)
                {
                    var held=ModHelper.SpawnItem(Market.Prefix+tournamentDeck[i]);
                    if(held==null) throw new InvalidOperationException(tournamentDeck[i]);
                    try
                    {
                        ModHelper.SetItemOwnerShip(held,true);
                        Refresh(held,pool.Find(tournamentDeck[i]));
                        var slot=RestoreSlot(deckGrid,held,i);
                        if(!BinderTransfer.Valid(slot,held) || slot.TryAcceptOnce(1)!=1 || held.parentInventory!=deckGrid)
                            throw new InvalidOperationException("slot "+i);
                    }
                    finally { if(held.parentInventory==null) held.Destroy(); }
                }
                BuildDeckControls(status.rectTransform,footer.rectTransform);
                deckGrid.onSlotAddItemLateFunc+=DeckChanged;
                deckGrid.onSlotRemoveItemLateFunc+=DeckChanged;
                RefreshDeck();
                return true;
            }
            catch(Exception ex)
            {
                log.Error("YGO deck restore: "+ex);
                DestroyDeckWindow();
                Report("卡组盒暂时无法打开，原有卡牌已保留。");
                return false;
            }
        }

        internal static SlotMarker RestoreSlot(GameGridInventory grid,GameItem held,int index) =>
            grid.TryInventorySlot(held,new GridShapeBuilder(held.modifiedShape)
                .SetPosition(index%5*2,index/5*3).Build(),null);

        internal const int StatusHeight=14, FooterHeight=18;
        private void BuildDeckControls(RectTransform status,RectTransform footer)
        {
            var root=deckWindow.rectTransform;
            float w=deckGrid.widthPixels;
            var font=FontLoader.Instance?.simplifiedChineseFont ?? CardUI.ResolveFont();
            TextMeshProUGUI Label(Transform parent,string text,float x,float y,float width,float height,TextAlignmentOptions align)
            {
                var label=CardUI.Node(parent,x,y,width,height).gameObject.AddComponent<TextMeshProUGUI>();
                if(font!=null) label.font=font;
                label.fontSize=9;
                label.enableAutoSizing=true;
                label.fontSizeMin=7;
                label.fontSizeMax=9;
                label.enableWordWrapping=false;
                label.alignment=align;
                label.raycastTarget=false;
                label.text=text;
                return label;
            }
            var strip=CardUI.Box(status,0,0,w,StatusHeight,CardUI.RGB(0x424242)).transform;
            CardUI.Box(strip,0,StatusHeight-1,w,1,CardUI.RGB(0x181a19));
            deckCount=Label(strip,"",3,0,36,StatusHeight-1,TextAlignmentOptions.MidlineLeft);
            deckCount.color=CardUI.RGB(0xc4c4b0);
            deckWarning=Label(strip,"存在超过2张同名卡",42,0,w-45,StatusHeight-1,TextAlignmentOptions.MidlineRight);
            deckWarning.color=CardUI.RGB(0xff7974);
            float width=Math.Min(124,w-4);
            var frame=CardUI.Box(footer,(w-width)/2,0,width,FooterHeight,CardUI.RGB(0x181a19)).transform;
            var action=CardUI.Box(frame,1,1,width-2,FooterHeight-2,CardUI.RGB(0x353434));
            CardUI.Box(action.transform,0,0,width-2,1,CardUI.RGB(0x69645d));
            CardUI.Box(action.transform,0,FooterHeight-3,width-2,1,CardUI.RGB(0x292726));
            CardUI.Click(action,TournamentAction);
            tournamentAction=action.GetComponent<Button>();
            tournamentAction.navigation=new Navigation{mode=Navigation.Mode.None};
            tournamentAction.transition=Selectable.Transition.None;
            actionText=Label(action.transform,"",1,1,width-4,FooterHeight-4,TextAlignmentOptions.Center);
            deckWindow.closeCallback=()=>{
                var events=EventSystem.current;
                var selected=events?.currentSelectedGameObject;
                if(selected!=null && selected.transform.IsChildOf(root) && !events.alreadySelecting)
                    events.SetSelectedGameObject(null);
            };
        }

        internal SlotMarker WallDrop(GameItem staged,Vector2 position)
        {
            if(wallCase==null || RenderHandler.RaycastElement<GameItem>(position,null)!=wallCase) return null;
            return wallCase.TryFindOneValidInventorySlot(staged);
        }

        private void RunPlayerTournament()
        {
            if(league==null || !league.SettleWithPlayer(pool,tournamentDeck.ToArray(),IsWeekendShopClosed(),out var rank)) return;
            PayAndSave();
            if(DeckVisible) WindowsHandler.CloseWindow(deckWindow);
            retryAt=0;
            RetryNotice();
            if(league.notices.Any(n=>n.week==league.current.number && !n.delivered))
                Report("比赛已结束。请在交易柜台腾出 2×1 空位，通知卡会自动送达。");
            RefreshMarket();
            UpdateWallSlot();
        }

    }
}
