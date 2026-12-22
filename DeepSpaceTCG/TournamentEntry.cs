using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        internal const string TournamentFavorId = "deep_space_tcg.enter_tournament";
        private const string ResultWindowId = "deep_space_tcg.tournament_result";

        private bool favorRegistered;
        private const string DeckSprite="deck_case";
        internal static string FavorDescription=>L.Ui("TournamentEntry.favor");
        private float retryAt;
        internal const int DeckWidth=10, DeckHeight=12, DeckLimit=20;

        internal const string BoxId="deep_space_tcg.deck_box";
        internal const int BoxPrice=150;
        private float nextDelivery;
        private bool delivering;

        private void RegisterWildeFavor()
        {
            if (!PlayerStore.HasInstance) return;
            try
            {
                Func<string> title = () => L.Ui("TournamentEntry.title");
                Func<string> desc = () => FavorDescription;
                Func<string> bought = () => L.Ui("TournamentEntry.bought");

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
                    // AddMissingAfterLoad keeps retired runtime entries in older saves.
                    dict.Remove("deep_space_tcg.order_box");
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
            var box = ModHelper.SpawnItem(BoxId);
            if (box == null) return;
            ModHelper.SetItemOwnerShip(box, true);
            GraphUtils.EmporiumTryAdd(box);
        }

        internal static string[] ParseLegacy(string raw,CardPool pool)
        {
            if(string.IsNullOrEmpty(raw)) return Array.Empty<string>();
            var array=Newtonsoft.Json.Linq.JArray.Parse(raw);
            if(array.Count>DeckLimit || array.Any(v=>v.Type!=Newtonsoft.Json.Linq.JTokenType.String || pool.Find((string)v)==null))
                throw new FormatException("invalid tournament.deck.v1");
            return array.ToObject<string[]>();
        }

        private GameItem CreateBox()
        {
            var box=ItemDirectory.CreateEmptyItem(BoxId).SetSpriteAndShapeFromMod(id,DeckSprite);
            var grid=new GameGridInventory(DeckWidth,DeckHeight).SetMachineryStyle();
            var window=new PixelWindow(true,L.Ui("TournamentEntry.box"),WindowStyle.Machinery);
            if(!window.Attach(grid)) throw new InvalidOperationException(BoxId);
            return ConfigureBox(box,window,grid);
        }

        internal GameItem ConfigureBox(GameItem box,PixelWindow window,GameGridInventory grid)
        {
            box.name=L.Ui("TournamentEntry.box");
            box.shortDescription=L.Ui("TournamentEntry.help");
            box.SetType(TypeHelper.STORAGE);
            box.SetGameItemType(TypeHelper.STORAGE);
            box.SetValue(BoxPrice);
            box.SetStack(1);
            box.SetShape(new GridShapeBuilder(3,2).SetDataFill(1).Build());
            box.mayStackItemFunc=(_,__)=>false;
            box.SetContentWindow(window);
            ContainerHelper.InitContainerItem(grid,box);
            box.EnableTag("NESTABLE_DEVICE_TAG");
            AudioHelper.InitDossier(box);
            grid.mayInventoryAddItemFunc=AcceptDeckCard;
            box.onLoaded=item=>item.name=L.Ui("TournamentEntry.box");
            return box;
        }

        internal bool AcceptDeckCard(GameItem item,GameInventory target) =>
            (target.GetParentItem()==null || (GeneralHelper.IsItemEffectivelyOwned(target.GetParentItem()) && !target.GetParentItem().IsTag(NpcPreviewTag))) &&
            item!=null && !item.IsTag(NpcPreviewTag) && item.unitCount==1 && TryGetCard(item.identifier,out _) &&
            (item.parentInventory==target || target.childItems.Count<DeckLimit) &&
            GeneralHelper.IsItemEffectivelyOwned(item);
        private bool IsTournamentUnlocked() => NetworkUpgrade.IsUnlocked(TournamentFavorId);

        private bool IsWeekendShopClosed()
        {
            if (!PlayerStore.HasInstance) return false;
            int weekday = (Today - 1) % 7; // 0=Mon .. 5=Sat, 6=Sun
            return weekday == 6 && PlayerStore.Instance.storeState == PlayerStore.StoreState.CLOSED;
        }

        internal static SlotMarker RestoreSlot(GameGridInventory grid,GameItem held,int index) =>
            grid.TryInventorySlot(held,new GridShapeBuilder(held.modifiedShape)
                .SetPosition(index%5*2,index/5*3).Build(),null);

        private static GameGridInventory GridOf(GameItem box)=>box?.contentWindow?.child as GameGridInventory;
        private string[] Contents(GameItem box)=>GridOf(box)?.childItems.Select(item=>
            item.unitCount==1 && TryGetCard(item.identifier,out var c)?c.Id:"").ToArray() ?? Array.Empty<string>();

        private IEnumerable<(string text,bool bad)> DeckLines(string[] ids)
        {
            var check=new DeckCheck(ids,pool,league);
            yield return (L.F("Duel.count",ids.Length),ids.Length!=20);
            if(check.Duplicates.Length==0) yield return (L.Ui("Duel.names"),false);
            foreach(var g in check.Duplicates.GroupBy(c=>c.Name))
                yield return (L.F("Duel.duplicate",g.First().DisplayName,g.Count()),true);
            if(check.Bans.Length==0) yield return (L.Ui("Duel.clear"),false);
            foreach(var c in check.Bans) yield return (L.F("Duel.ban",c.DisplayName),true);
            yield return (L.Ui(check.Legal?"Duel.valid":"Duel.invalid"),!check.Legal);
        }

        internal static bool PlaceOwned(GameItem gift,params GameInventory[] targets)
        {
            foreach(var target in targets)
            {
                if(target==null || target.IsInsertLocked()) continue;
                var slot=BinderTransfer.QuickSlot(target,gift);
                if(slot==null) continue;
                slot.TryAcceptOnce(1);
                if(gift.parentInventory==target && target.childItems.Contains(gift)) return true;
                if(gift.parentInventory!=null) break;
            }
            return false;
        }

        private bool Give(string key,string[] cards=null)
        {
            var emp=EmporiumEntry.Instance;
            if(emp==null) return false;
            var gift=ModHelper.SpawnItem(key);
            if(gift==null) return false;
            try
            {
                ModHelper.SetItemOwnerShip(gift,true);
                if(cards!=null)
                {
                    var grid=GridOf(gift);
                    for(int i=0;i<cards.Length;i++)
                    {
                        var card=ModHelper.SpawnItem(Market.Prefix+cards[i]);
                        if(card==null) return false;
                        try
                        {
                            ModHelper.SetItemOwnerShip(card,true);
                            Refresh(card,pool.Find(cards[i]));
                            var slot=RestoreSlot(grid,card,i);
                            if(!BinderTransfer.Valid(slot,card) || slot.TryAcceptOnce(1)!=1 || card.parentInventory!=grid) return false;
                        }
                        finally { if(card.parentInventory==null) card.Destroy(); }
                    }
                    if(!Contents(gift).OrderBy(x=>x).SequenceEqual(cards.OrderBy(x=>x))) return false;
                }
                var bag=ModHelper.IsOutsideStore()?GridOf(emp.afterhourPocketSlotInvBackpack.childItem):emp.invElement;
                return PlaceOwned(gift,bag,emp.backInvinvElement);
            }
            finally { if(gift.parentInventory==null) gift.Destroy(); }
        }

        internal bool GiveToGround(string key)
        {
            var emp=EmporiumEntry.Instance;
            if(emp==null || emp.afterhourInventory==null) return false;
            var gift=ModHelper.SpawnItem(key);
            if(gift==null) return false;
            try
            {
                ModHelper.SetItemOwnerShip(gift,true);
                return PlaceOwned(gift,emp.afterhourInventory);
            }
            finally { if(gift.parentInventory==null) gift.Destroy(); }
        }

        private void RetryDelivery()
        {
            if(delivering || !PlayerStore.HasInstance || league.current==null) return;
            delivering=true;
            try
            {
                if(!ModHelper.IsOutsideStore())
                {
                    // Honor only outstanding purchases from legacy saves.
                    while(league.boxesDue>0 && Give(BoxId)) { league.boxesDue--; SaveLeague(); }
                    if(league.refundDue>0 && PlayerStore.Instance.GetCash()<=int.MaxValue-league.refundDue)
                    {
                        ModHelper.AddCredit(league.refundDue,false);
                        league.refundDue=0;
                        SaveLeague();
                    }
                    foreach(var award in league.PendingAwards())
                        award.Deliver(PlayerStore.Instance.GetCash(),v=>ModHelper.AddCredit(v,true),k=>Give(k),SaveLeague);
                    if(league.testPayouts!=null && league.testPayouts.RemoveAll(a=>a.Complete)>0) SaveLeague();
                }
            }
            finally { delivering=false; }
        }
    }
}
