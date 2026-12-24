using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        internal const int BattlerCreditPrize=500;
        internal const string BattlerBackId="deep_space_tcg.battler_back";
        private const int BattlerRevealBatch=2;
        private GameItem battlerBox;
        private string[] battlerDeck=Array.Empty<string>();
        private int battlerRevealIndex;
        private bool battlerRevealActive;

        internal static string BattlerRewardText(Visit visit)
        {
            if(visit==null) return L.Npc("battler_reward_credits");
            return visit.battlerReward switch
            {
                1 => L.Npc("battler_reward_packs").Replace("{0}",Math.Max(3,visit.battlerPacks).ToString()),
                2 => L.Npc("battler_reward_r"),
                3 => L.Npc("battler_reward_rr"),
                _ => L.Npc("battler_reward_credits")
            };
        }

        internal static string FormatBattlerOpen2(Visit visit) =>
            L.Npc("battler_open_2").Replace("{reward}",BattlerRewardText(visit));

        private static StoreClient CreateBattlerClient()
        {
            var client=new StoreClient();
            client.displayName=Visit.Title(Role.Battler);
            client.spriteName=SpriteDict.GetRandomScavSpriteName();
            client.clientFaction="FACTION_LOWER_LEVEL";
            client.clientIntent=StoreClient.ClientIntent.DIALOGUE;
            client.dismissable=true;
            client.AddBasicDialog();
            client.CompleteClientCreation();
            return client;
        }

        private void ConfigureBattler(StoreClient client,Visit visit)
        {
            client.clientIntent=StoreClient.ClientIntent.DIALOGUE;
            client.clientBuyingTagList.Clear();
            client.clientBuyingIdList.Clear();
            client.isRegularSellDisable=true;
            client.useClientBudget=false;
            client.SetClientBudget(0);
            battlerDeck=Visit.BuildBattlerDeck(pool,random,league);
            visit.battlerDeck=battlerDeck;
            if(visit.battlerReward<0)
            {
                visit.battlerReward=Visit.RollBattlerReward(random);
                if(visit.battlerReward==1) visit.battlerPacks=random.Next(3,6);
            }
            PrebuildBattlerBox(visit);
            client.OnArrival+=()=>PlaceBattlerBox(visit);
            client.OnDismiss=ReclaimBattlerBox;
            client.mainDialogue=MakeBattlerDialogue(client,visit);
        }

        private Dialogue MakeBattlerDialogue(StoreClient client,Visit visit)
        {
            var first=new Dialogue().SetText(client.displayName,L.Npc("battler_open_1"));
            var second=first.NextDialogue().SetText(client.displayName,FormatBattlerOpen2(visit));
            AttachBattlerChoices(second,client,visit);
            return first;
        }

        private void AttachBattlerChoices(Dialogue node,StoreClient client,Visit visit)
        {
            if(node==null || node.choices.Count>0) return;
            var fight=new Dialogue().SetText("PLAYER",L.Npc("battler_fight"));
            var resolve=fight.NextDialogue().SetText(client.displayName,FormatBattlerOpen2(visit));
            resolve.SetStartAction(()=>ResolveBattlerFight(resolve,client,visit));
            var refuse=new Dialogue().SetText("PLAYER",L.Npc("battler_refuse"));
            refuse.NextDialogue().SetText(client.displayName,"")
                .SetStartAction(()=>LeaveBattler(client));
            node.AddChoice(DirectoryMaster.Item("$"),"","",fight,()=>{});
            node.AddChoice(DirectoryMaster.Item("$"),"","",refuse,()=>{});
        }

        private void ResolveBattlerFight(Dialogue node,StoreClient client,Visit visit)
        {
            if(!enabled || node==null || PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint()!=client) return;
            PlaceBattlerBox(visit);
            var box=FindTradeDeckBox(out bool present);
            if(!present)
            {
                node.SetText(client.displayName,L.Npc("battler_need_box"));
                node.SetNextDialogue(null);
                node.SetEndAction(null);
                AttachBattlerChoices(node,client,visit);
                return;
            }
            if(box==null)
            {
                node.SetText(client.displayName,L.Npc("battler_not_ready"));
                node.SetNextDialogue(null);
                node.SetEndAction(null);
                AttachBattlerChoices(node,client,visit);
                return;
            }
            bool won=false;
            try
            {
                var result=BattleSimulator.Simulate(Contents(box),visit.battlerDeck ?? battlerDeck,pool,random);
                won=result!=null && result.WinnerIndex==0;
            }
            catch(Exception ex)
            {
                log.Error("对战党模拟对战异常: "+ex);
                node.SetText(client.displayName,L.Npc("battler_not_ready"));
                node.SetNextDialogue(null);
                node.SetEndAction(null);
                AttachBattlerChoices(node,client,visit);
                return;
            }
            if(won)
            {
                ReclaimBattlerBox();
                GrantBattlerReward(visit);
                node.SetText(client.displayName,L.Npc("battler_win"));
            }
            else node.SetText(client.displayName,L.Npc("battler_lose"));
            node.choices.Clear();
            node.SetNextDialogue(null);
            node.SetEndAction(()=>LeaveBattler(client));
        }

        private void LeaveBattler(StoreClient client)
        {
            ReclaimBattlerBox();
            if(PlayerStore.HasInstance && PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()==client)
                PlayerStore.Instance.DismissCurrentClient(false,true,true);
        }

        private void PrebuildBattlerBox(Visit visit)
        {
            var deck=visit?.battlerDeck ?? battlerDeck;
            if(deck==null || deck.Length!=DeckLimit) deck=battlerDeck=Visit.BuildBattlerDeck(pool,random,league);
            if(battlerBox==null) battlerBox=CreateBattlerBox(deck);
        }

        private void PlaceBattlerBox(Visit visit)
        {
            if(battlerBox!=null && battlerBox.parentInventory!=null) return;
            if(!PlayerStore.HasInstance || EmporiumEntry.Instance?.frontInvinvElement==null) return;
            PrebuildBattlerBox(visit);
            if(battlerBox==null) return;
            var front=EmporiumEntry.Instance.frontInvinvElement;
            var slot=front.TryFindOneValidInventorySlot(battlerBox,true);
            if(slot?.itemGridShape==null || slot.numTransfer<=0) return;
            if(!PlayerStore.Instance.TryAddDirectSellingItemToTable(battlerBox,false))
            {
                if(battlerBox.parentInventory==null) battlerBox=null;
                return;
            }
            GeneralHelper.SetItemOwned(battlerBox,false);
            battlerBox.EnableTag(NpcPreviewTag);
            ArmBattlerBox(battlerBox);
        }

        private GameItem CreateBattlerBox(string[] deck)
        {
            var box=CreateBox();
            box.name=L.Ui("TournamentEntry.box");
            GeneralHelper.SetItemOwned(box,false);
            box.EnableTag(NpcPreviewTag);
            var grid=GridOf(box);
            if(grid==null) return box;
            grid.mayInventoryAddItemFunc=(_,__)=>true;
            for(int i=0;i<DeckLimit;i++)
            {
                var back=CreateBattlerBack();
                if(back==null) continue;
                var slot=RestoreSlot(grid,back,i);
                if(slot==null || slot.TryAcceptOnce(1)!=1 || back.parentInventory!=grid)
                    try { back.Destroy(); } catch {}
            }
            grid.mayInventoryAddItemFunc=(_,__)=>false;
            grid.mayInventoryRemoveItemFunc=(_,__)=>false;
            ArmBattlerBox(box);
            battlerRevealIndex=0;
            battlerRevealActive=false;
            return box;
        }

        private GameItem ConfigureBattlerBack(GameItem item)
        {
            if(item==null) return null;
            item.name=L.Ui("Battler.cardBack");
            item.shortDescription="";
            item.SetStack(1);
            item.mayStackItemFunc=(_,__)=>false;
            CardPackShape(item);
            item.SetSprite(id,"card_back");
            GeneralHelper.SetItemOwned(item,false);
            item.EnableTag(NpcPreviewTag);
            item.mayActivateSlotItemFunc=(_,__,___)=>false;
            item.canActivateSlotItemFunc=(_,__,___)=>false;
            item.onLoaded=restored=>
            {
                restored.name=L.Ui("Battler.cardBack");
                restored.SetSprite(id,"card_back");
                CardPackShape(restored);
                GeneralHelper.SetItemOwned(restored,false);
                restored.EnableTag(NpcPreviewTag);
            };
            return item;
        }

        private GameItem CreateBattlerBack()
        {
            EnsureCardBackSprite();
            var item=ModHelper.SpawnItem(BattlerBackId) ?? ConfigureBattlerBack(ItemDirectory.CreateEmptyItem(BattlerBackId)
                .SetSpriteAndShapeFromMod(id,"card_back"));
            if(item==null) return null;
            item.name=L.Ui("Battler.cardBack");
            item.SetSprite(id,"card_back");
            GeneralHelper.SetItemOwned(item,false);
            item.EnableTag(NpcPreviewTag);
            return item;
        }

        private void EnsureCardBackSprite()
        {
            var mod=ModLoader.Mods?.Find(m=>m.Manifest.ID==id);
            if(mod==null || (mod.Sprites.TryGetValue("card_back",out var existing) && existing!=null)) return;
            RefreshCovers(mod);
        }

        private GameItem CreateBattlerFace(string cardId)
        {
            var card=ModHelper.SpawnItem(Market.Prefix+cardId);
            if(card==null) return null;
            GeneralHelper.SetItemOwned(card,false);
            card.EnableTag(NpcPreviewTag);
            return card;
        }

        internal void TickBattlerReveal()
        {
            if(battlerBox?.contentWindow==null) return;
            if(!battlerBox.contentWindow.IsVisible()) return;
            if(battlerRevealIndex<DeckLimit) battlerRevealActive=true;
            if(!battlerRevealActive) return;
            RevealBattlerBatch();
        }

        private void RevealBattlerBatch()
        {
            var deck=battlerDeck;
            var grid=GridOf(battlerBox);
            if(deck==null || grid==null)
            {
                battlerRevealActive=false;
                return;
            }
            grid.mayInventoryAddItemFunc=(_,__)=>true;
            int revealed=0;
            while(battlerRevealIndex<DeckLimit && battlerRevealIndex<deck.Length && revealed<BattlerRevealBatch)
            {
                int index=battlerRevealIndex++;
                revealed++;
                var held=grid.childItems?.FirstOrDefault(item=>item!=null && item.identifier==BattlerBackId &&
                    RestoreSlotIndex(grid,item)==index);
                if(held==null)
                    held=grid.childItems?.ElementAtOrDefault(index);
                if(held!=null && held.identifier==BattlerBackId)
                    try { held.Destroy(); } catch {}
                var face=CreateBattlerFace(deck[index]);
                if(face==null) continue;
                var slot=RestoreSlot(grid,face,index);
                if(slot==null || slot.TryAcceptOnce(1)!=1 || face.parentInventory!=grid)
                    try { face.Destroy(); } catch {}
            }
            grid.mayInventoryAddItemFunc=(_,__)=>false;
            grid.mayInventoryRemoveItemFunc=(_,__)=>false;
            try { grid.Validate(); } catch {}
            try { battlerBox.contentWindow?.Validate(); } catch {}
            try { battlerBox.Validate(); } catch {}
            if(battlerRevealIndex>=DeckLimit || battlerRevealIndex>=deck.Length)
                battlerRevealActive=false;
        }

        private static int RestoreSlotIndex(GameGridInventory grid,GameItem item)
        {
            var slot=grid?.GetIncompleteItemInventorySlot(item);
            if(slot?.itemGridShape==null) return -1;
            int x=slot.itemGridShape.minX, y=slot.itemGridShape.minY;
            if(x<0 || y<0 || x%2!=0 || y%3!=0) return -1;
            return y/3*5+x/2;
        }

        private void ArmBattlerBox(GameItem box)
        {
            if(box==null) return;
            box.mayActivateSlotItemFunc=(_,__,___)=>true;
            box.canActivateSlotItemFunc=(_,__,___)=>true;
            box.onActivateSlotItemFunc=(item,_,__)=>OpenBattlerBox(item);
        }

        private void OpenBattlerBox(GameItem item)
        {
            if(item?.contentWindow==null) return;
            // Native ClickAction opens contentWindow first, then ActivateSlotItem.
            // Closing here would undo that open and make the box look unclickable.
            if(!item.contentWindow.IsVisible())
            {
                item.contentWindow.SetTitle(item.name);
                item.contentWindow.Show();
                item.contentWindow.Validate();
            }
            item.contentWindow.ToFront(true);
            if(battlerRevealIndex<DeckLimit) battlerRevealActive=true;
        }

        private void ReclaimBattlerBox()
        {
            if(battlerBox==null) return;
            try { battlerBox.CloseContentWindow(true); } catch {}
            var grid=GridOf(battlerBox);
            if(grid?.childItems!=null)
            {
                foreach(var card in grid.childItems.ToArray())
                    if(card!=null) try { card.Destroy(); } catch {}
            }
            try { battlerBox.contentWindow?.Destroy(); } catch {}
            try { battlerBox.Destroy(); } catch {}
            battlerBox=null;
            battlerRevealIndex=0;
            battlerRevealActive=false;
        }

        private GameItem FindTradeDeckBox(out bool present)
        {
            present=false;
            GameItem ready=null;
            var emp=EmporiumEntry.Instance;
            if(emp==null) return null;
            foreach(var inv in new[]{emp.backInvinvElement,emp.backInvinvElementCounter,emp.frontInvinvElement})
            {
                if(inv?.childItems==null) continue;
                foreach(var item in inv.childItems)
                {
                    if(item==null || item.identifier!=BoxId || item.IsTag(NpcPreviewTag)) continue;
                    if(!GeneralHelper.IsItemEffectivelyOwned(item)) continue;
                    present=true;
                    if(ready==null && new DeckCheck(Contents(item),pool,league).Legal) ready=item;
                }
            }
            return ready;
        }

        private void GrantBattlerReward(Visit visit)
        {
            int kind=visit?.battlerReward ?? 0;
            if(kind<=0)
            {
                if(PlayerStore.HasInstance && (long)PlayerStore.Instance.GetCash()+BattlerCreditPrize<=int.MaxValue)
                    ModHelper.AddCredit(BattlerCreditPrize,true);
                return;
            }
            if(kind==1)
            {
                int packs=visit.battlerPacks>=3 && visit.battlerPacks<=5 ? visit.battlerPacks : 3;
                GrantBattlerBatch(Enumerable.Repeat(Market.Pack,packs).ToArray());
                return;
            }
            if(kind==2)
            {
                GrantBattlerBatch(new[]{
                    Market.Prefix+pool.DrawGrade(2,random).Id,
                    Market.Prefix+pool.DrawGrade(2,random).Id
                });
                return;
            }
            GrantBattlerBatch(new[]{Market.Prefix+pool.DrawGrade(3,random).Id});
        }

        private void GrantBattlerBatch(string[] keys)
        {
            if(keys==null || keys.Length==0) return;
            var spawned=SpawnBattlerRewards(keys);
            if(spawned.Count==0) return;
            var targets=PhysicalCardTargets(EmporiumEntry.Instance,MapUIManager.Instance!=null && MapUIManager.Instance.isOutside);
            foreach(var target in targets)
            {
                if(TryPlaceBattlerAll(target,spawned)) return;
                RecallBattlerRewards(spawned);
            }
            foreach(var item in spawned)
            {
                if(item==null) continue;
                if(PlayerStore.HasInstance && PlayerStore.Instance.TryAddDirectSellingItemToTable(item,true,false,true,0)) continue;
                if(item.parentInventory==null) item.Destroy();
            }
        }

        private List<GameItem> SpawnBattlerRewards(string[] keys)
        {
            var spawned=new List<GameItem>();
            foreach(var key in keys)
            {
                var item=ModHelper.SpawnItem(key);
                if(item==null || item.identifier!=key)
                {
                    item?.Destroy();
                    continue;
                }
                ModHelper.SetItemOwnerShip(item,true);
                spawned.Add(item);
            }
            return spawned;
        }

        private static bool TryPlaceBattlerAll(GameInventory target,List<GameItem> items)
        {
            if(target==null || items==null || items.Count==0) return false;
            foreach(var item in items)
                if(!PlaceOwnedIn(target,item)) return false;
            return items.All(item=>item!=null && item.parentInventory==target);
        }

        private static void RecallBattlerRewards(List<GameItem> items)
        {
            foreach(var item in items)
            {
                if(item?.parentInventory==null) continue;
                try { item.parentInventory.Expel(item); } catch {}
            }
        }
    }
}
