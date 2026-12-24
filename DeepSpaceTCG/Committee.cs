using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        internal const int CommitteeMaxPicks=2;
        internal const string CommitteeTag="DSTCG_COMMITTEE_TAG";
        private const float CommitteeFlipHalf=0.08f;
        private const float CommitteeFlipStagger=0.04f;
        private const float CommitteeShuffleSlow=0.28f;
        private const float CommitteeShuffleFast=0.14f;
        private const float CommitteeShuffleLast=0.26f;
        private const float CommitteeSettleBounce=0.06f;
        private const float CommitteeFinaleHold=1.9f;
        private const float CommitteeCollectDelay=0.22f;
        private const float CommitteeCollectDuration=0.58f;
        private const float CommitteeHoverLift=5f;
        private const float CommitteeHoverScale=1.04f;
        private const int CommitteeTooltipMinWidth=220;
        private const int CommitteeShuffleRounds=7;
        private enum CommitteePhase { Idle, Preview, FlippingBack, Shuffling, Settling, Picking, RevealingPick, Finale, Leaving }
        private readonly List<GameItem> committeeItems=new List<GameItem>();
        private readonly HashSet<GameItem> committeeBought=new HashSet<GameItem>();
        private readonly HashSet<GameItem> committeeFaceDown=new HashSet<GameItem>();
        private readonly Dictionary<GameItem,string> committeeIds=new Dictionary<GameItem,string>();
        private readonly List<CommitteeFlip> committeeFlips=new List<CommitteeFlip>();
        private readonly List<CommitteeArc> committeeArcs=new List<CommitteeArc>();
        private readonly List<CommitteePulse> committeePulses=new List<CommitteePulse>();
        private readonly List<CommitteeCollect> committeeCollects=new List<CommitteeCollect>();
        private readonly Dictionary<int,GameItemElement> committeeElements=new Dictionary<int,GameItemElement>();
        private StoreClient committeeClient;
        private CommitteePhase committeePhase;
        private int committeePicks;
        private int committeeShuffleRounds;
        private int committeeShuffleRound;
        private float committeeAnimUntil;
        private float committeeFinaleUntil;
        private float committeeHoverT;
        private GameItem committeeHoverItem;
        private Vector2 committeeHoverRest;
        private bool committeeAllowDismiss;
        private bool committeeFinaleHoldArmed;
        private string committeeFinaleLine;

        private sealed class CommitteeFlip
        {
            public GameItem item;
            public float start;
            public bool toBack;
            public bool swapped;
            public bool bounce;
            public Action done;
        }

        private sealed class CommitteeArc
        {
            public GameItem a,b;
            public Vector2 fromA,fromB;
            public float start;
            public float duration;
            public float sign;
        }

        private sealed class CommitteePulse
        {
            public GameItem item;
            public float start;
            public float duration;
            public float peak;
            public float lift;
            public Vector2 restPos;
            public bool hasRestPos;
            public Color rest;
            public bool flash;
            public bool hasRest;
        }

        private sealed class CommitteeCollect
        {
            public GameItem item;
            public Vector2 from;
            public float start;
        }

        internal bool IsCommitteeFaceDown(GameItem item) =>
            item!=null && committeeFaceDown.Contains(item);

        internal bool CommitteeBlindActive() =>
            committeePhase==CommitteePhase.FlippingBack || committeePhase==CommitteePhase.Shuffling ||
            committeePhase==CommitteePhase.Settling || committeePhase==CommitteePhase.Picking ||
            committeePhase==CommitteePhase.RevealingPick || committeePhase==CommitteePhase.Finale;

        private static StoreClient CreateCommitteeClient()
        {
            var client=new StoreClient();
            client.displayName=Visit.Title(Role.Committee);
            client.spriteName=SpriteDict.GetRandomScavSpriteName();
            client.clientFaction="FACTION_LOWER_LEVEL";
            client.clientIntent=StoreClient.ClientIntent.DIALOGUE;
            client.dismissable=true;
            client.AddBasicDialog();
            client.CompleteClientCreation();
            return client;
        }

        private void ConfigureCommittee(StoreClient client,Visit visit)
        {
            client.clientIntent=StoreClient.ClientIntent.DIALOGUE;
            client.clientBuyingTagList.Clear();
            client.clientBuyingIdList.Clear();
            client.isRegularSellDisable=true;
            client.useClientBudget=false;
            client.SetClientBudget(0);
            committeeClient=client;
            committeePhase=CommitteePhase.Preview;
            committeePicks=0;
            committeeAllowDismiss=false;
            committeeBought.Clear();
            committeeFaceDown.Clear();
            committeeIds.Clear();
            committeeItems.Clear();
            committeeFlips.Clear();
            committeeArcs.Clear();
            committeePulses.Clear();
            committeeCollects.Clear();
            committeeElements.Clear();
            committeeHoverItem=null;
            committeeHoverT=0f;
            committeeFinaleHoldArmed=false;
            visit.committeeCards=Visit.BuildCommitteeCards(pool,random,HealthData.GetLuck(),league);
            client.OnArrival+=()=>PlaceCommitteeCards(visit);
            client.OnDismiss=OnCommitteeDismissed;
            client.mainDialogue=MakeCommitteeDialogue(client);
        }

        private Dialogue MakeCommitteeDialogue(StoreClient client)
        {
            var first=new Dialogue().SetText(client.displayName,L.Npc("committee_open_1"));
            var second=first.NextDialogue().SetText(client.displayName,L.Npc("committee_open_2"));
            AttachCommitteeChoices(second,client);
            return first;
        }

        private void AttachCommitteeChoices(Dialogue node,StoreClient client)
        {
            if(node==null || node.choices.Count>0) return;
            var play=new Dialogue().SetText("PLAYER",L.Npc("committee_play"));
            play.NextDialogue().SetText(client.displayName,"")
                .SetStartAction(()=>BeginCommitteeGame(client));
            var refuse=new Dialogue().SetText("PLAYER",L.Npc("committee_refuse"));
            refuse.NextDialogue().SetText(client.displayName,"")
                .SetStartAction(()=>LeaveCommittee(client));
            node.AddChoice(DirectoryMaster.Item("$"),"","",play,()=>{});
            node.AddChoice(DirectoryMaster.Item("$"),"","",refuse,()=>{});
        }

        private void BeginCommitteeGame(StoreClient client)
        {
            if(!enabled || PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint()!=client) return;
            PlaceCommitteeCards(profiles.TryGetValue(client,out var visit)?visit:null);
            committeePhase=CommitteePhase.FlippingBack;
            StartCommitteeWave(toBack:true, CommitteeOrderedItems());
        }

        private void PlaceCommitteeCards(Visit visit)
        {
            if(committeeItems.Count>0 && committeeItems.All(item=>item!=null && item.parentInventory!=null)) return;
            if(!PlayerStore.HasInstance || EmporiumEntry.Instance?.frontInvinvElement==null) return;
            var ids=Visit.BuildCommitteeCards(pool,random,HealthData.GetLuck(),league);
            if(visit!=null) visit.committeeCards=ids;
            ClearCommitteeItems(keepBought:true);
            foreach(var cardId in ids)
            {
                var item=SpawnCommitteeFace(cardId);
                if(item==null) continue;
                if(!PlayerStore.Instance.TryAddDirectSellingItemToTable(item,false))
                {
                    try { item.Destroy(); } catch {}
                    continue;
                }
                ArmCommitteePreview(item,cardId);
                committeeItems.Add(item);
                committeeIds[item]=cardId;
            }
            committeePhase=CommitteePhase.Preview;
        }

        private GameItem SpawnCommitteeFace(string cardId)
        {
            var card=pool.Find(cardId);
            var item=ModHelper.SpawnItem(Market.Prefix+cardId);
            if(item==null || card==null) return null;
            GeneralHelper.SetItemOwned(item,false);
            item.EnableTag(NpcPreviewTag);
            item.EnableTag(CommitteeTag);
            item.SetSprite(id,EnsureCardItemSprite(card));
            item.name=card.DisplayName;
            return item;
        }

        private void ArmCommitteePreview(GameItem item,string cardId)
        {
            if(item==null) return;
            GeneralHelper.SetItemOwned(item,false);
            item.EnableTag(NpcPreviewTag);
            item.EnableTag(CommitteeTag);
            item.mayActivateSlotItemFunc=(_,__,___)=>enabled && committeePhase==CommitteePhase.Preview;
            item.canActivateSlotItemFunc=item.mayActivateSlotItemFunc;
            item.onActivateSlotItemFunc=(held,_,__)=>
            {
                if(pool.Find(cardId) is Card card) ShowCardZoom(card);
            };
        }

        private List<GameItem> CommitteeOrderedItems()
        {
            return committeeItems.Where(item=>item!=null && !committeeBought.Contains(item))
                .OrderBy(CommitteeSlotX).ThenBy(CommitteeSlotY).ToList();
        }

        private static int CommitteeSlotX(GameItem item)
        {
            var slot=(item?.parentInventory as GameGridInventory)?.GetIncompleteItemInventorySlot(item);
            return slot?.itemGridShape?.minX ?? 0;
        }

        private static int CommitteeSlotY(GameItem item)
        {
            var slot=(item?.parentInventory as GameGridInventory)?.GetIncompleteItemInventorySlot(item);
            return slot?.itemGridShape?.minY ?? 0;
        }

        private void StartCommitteeWave(bool toBack, List<GameItem> items, bool finalePulse=false)
        {
            committeeFlips.Clear();
            float now=Time.unscaledTime;
            for(int i=0;i<items.Count;i++)
            {
                var item=items[i];
                committeeFlips.Add(new CommitteeFlip{
                    item=item, start=now+i*CommitteeFlipStagger, toBack=toBack,
                    done=finalePulse ? (Action)(()=>PulseCommitteeRare(item)) : null
                });
            }
            committeeAnimUntil=now+Math.Max(0,items.Count-1)*CommitteeFlipStagger+CommitteeFlipHalf*2f;
            LockCommitteeClicks();
        }

        internal void TickCommittee()
        {
            TickCommitteeFlips();
            TickCommitteeArcs();
            TickCommitteePulses();
            TickCommitteeHover();
            TickCommitteeCollect();
            if(committeePhase==CommitteePhase.FlippingBack && Time.unscaledTime>=committeeAnimUntil && committeeFlips.Count==0)
            {
                committeePhase=CommitteePhase.Shuffling;
                committeeShuffleRounds=CommitteeShuffleRounds;
                committeeShuffleRound=0;
                BeginCommitteeShuffleRound();
                return;
            }
            if(committeePhase==CommitteePhase.Shuffling && committeeArcs.Count==0 && Time.unscaledTime>=committeeAnimUntil)
            {
                committeeShuffleRound++;
                if(committeeShuffleRound>=committeeShuffleRounds)
                    BeginCommitteeSettle();
                else BeginCommitteeShuffleRound();
                return;
            }
            if(committeePhase==CommitteePhase.Settling && Time.unscaledTime>=committeeAnimUntil)
            {
                foreach(var item in CommitteeOrderedItems())
                    ResetCommitteeTransform(item);
                ArmCommitteePicks();
                committeePhase=CommitteePhase.Picking;
                return;
            }
            if(committeePhase==CommitteePhase.RevealingPick && committeeFlips.Count==0)
            {
                if(committeePicks>=CommitteeMaxPicks) BeginCommitteeFinale(L.Npc("committee_done"));
                else
                {
                    ArmCommitteePicks();
                    committeePhase=CommitteePhase.Picking;
                }
                return;
            }
            if(committeePhase==CommitteePhase.Finale && committeeFlips.Count==0)
            {
                if(!committeeFinaleHoldArmed)
                {
                    committeeFinaleHoldArmed=true;
                    committeeFinaleUntil=Time.unscaledTime+CommitteeFinaleHold;
                }
                else if(Time.unscaledTime>=committeeFinaleUntil)
                    LeaveCommittee(committeeClient);
            }
            if(committeePhase==CommitteePhase.Leaving && committeeCollects.Count==0)
                CleanupCommitteeLeave();
        }

        private void TickCommitteeFlips()
        {
            if(committeeFlips.Count==0) return;
            float now=Time.unscaledTime;
            for(int i=committeeFlips.Count-1;i>=0;i--)
            {
                var flip=committeeFlips[i];
                if(flip.item==null) { committeeFlips.RemoveAt(i); continue; }
                float t=now-flip.start;
                if(t<0f) continue;
                float half=CommitteeFlipHalf;
                if(t<half)
                {
                    float u=t/half;
                    SetCommitteeScale(flip.item,1f-u,1f);
                }
                else if(t<half*2f)
                {
                    if(!flip.swapped)
                    {
                        ApplyCommitteeFlipFace(flip.item,flip.toBack);
                        flip.swapped=true;
                    }
                    float u=(t-half)/half;
                    SetCommitteeScale(flip.item,u,1f);
                }
                else if(flip.bounce && t<half*2f+0.12f)
                {
                    float u=(t-half*2f)/0.12f;
                    float scale=u<0.5f ? 1f+0.12f*(u/0.5f) : 1.12f-0.12f*((u-0.5f)/0.5f);
                    SetCommitteeScale(flip.item,scale,scale);
                }
                else
                {
                    SetCommitteeScale(flip.item,1f,1f);
                    committeeFlips.RemoveAt(i);
                    flip.done?.Invoke();
                }
            }
        }

        private void TickCommitteeArcs()
        {
            if(committeeArcs.Count==0) return;
            float now=Time.unscaledTime;
            bool any=false;
            foreach(var arc in committeeArcs)
            {
                float duration=arc.duration>0f ? arc.duration : CommitteeShuffleSlow;
                float u=Mathf.Clamp01((now-arc.start)/duration);
                if(u<1f) any=true;
                float e=u*u*(3f-2f*u);
                float wave=Mathf.Sin(u*Mathf.PI);
                bool aUp=arc.sign>=0f;
                MoveCommitteeArc(arc.a, Vector2.Lerp(arc.fromA,arc.fromB,e), arc.sign*18f*wave,
                    aUp ? 1f+0.06f*wave : 1f-0.02f*wave, aUp);
                MoveCommitteeArc(arc.b, Vector2.Lerp(arc.fromB,arc.fromA,e), -arc.sign*18f*wave,
                    aUp ? 1f-0.02f*wave : 1f+0.06f*wave, !aUp);
            }
            if(any) return;
            foreach(var arc in committeeArcs)
            {
                ResetCommitteeTransform(arc.a);
                ResetCommitteeTransform(arc.b);
                SwapCommitteeItems(arc.a,arc.b);
            }
            committeeArcs.Clear();
            committeeAnimUntil=Time.unscaledTime;
        }

        private void TickCommitteePulses()
        {
            if(committeePulses.Count==0) return;
            float now=Time.unscaledTime;
            for(int i=committeePulses.Count-1;i>=0;i--)
            {
                var pulse=committeePulses[i];
                if(pulse.item==null) { committeePulses.RemoveAt(i); continue; }
                float t=now-pulse.start;
                if(t<0f) continue;
                float duration=pulse.duration>0f ? pulse.duration : 0.28f;
                if(t>=duration)
                {
                    SetCommitteeScale(pulse.item,1f,1f);
                    RestoreCommitteePulsePos(pulse);
                    RestoreCommitteeBorder(pulse);
                    committeePulses.RemoveAt(i);
                    continue;
                }
                float u=t/duration;
                float peak=pulse.peak>1f ? pulse.peak : 1.10f;
                float bounce=u<0.5f ? 1f+(peak-1f)*(u/0.5f) : peak-(peak-1f)*((u-0.5f)/0.5f);
                SetCommitteeScale(pulse.item,bounce,bounce);
                SetCommitteeLift(pulse, pulse.lift*Mathf.Sin(u*Mathf.PI));
                if(pulse.flash) FlashCommitteeBorder(pulse, Mathf.Sin(u*Mathf.PI));
            }
        }

        private void TickCommitteeHover()
        {
            bool picking=committeePhase==CommitteePhase.Picking;
            GameItem hover=null;
            if(picking)
            {
                var element=RenderHandler.RaycastElement<GameItemElement>(Input.mousePosition,null);
                if(element!=null)
                    hover=committeeItems.Find(item=>item!=null && item.uniqueId==element.uniqueId &&
                        committeeFaceDown.Contains(item) && !committeeBought.Contains(item));
            }
            if(hover!=committeeHoverItem)
            {
                if(committeeHoverItem!=null) RestoreCommitteeHover(committeeHoverItem);
                committeeHoverItem=hover;
                committeeHoverT=0f;
                var rt=FindCommitteeElement(hover)?.rectTransform;
                committeeHoverRest=rt!=null ? rt.anchoredPosition : Vector2.zero;
            }
            float target=hover!=null ? 1f : 0f;
            committeeHoverT=Mathf.MoveTowards(committeeHoverT, target, Time.unscaledDeltaTime/0.08f);
            if(committeeHoverItem==null)
            {
                if(committeeHoverT<=0f) committeeHoverItem=null;
                return;
            }
            float lift=CommitteeHoverLift*committeeHoverT;
            float scale=1f+(CommitteeHoverScale-1f)*committeeHoverT;
            var hoverRt=FindCommitteeElement(committeeHoverItem)?.rectTransform;
            if(hoverRt==null) return;
            hoverRt.anchoredPosition=committeeHoverRest+new Vector2(0f,lift);
            hoverRt.localScale=new Vector3(scale,scale,1f);
            if(committeeHoverT<=0f && hover==null)
            {
                RestoreCommitteeHover(committeeHoverItem);
                committeeHoverItem=null;
            }
        }

        private void TickCommitteeCollect()
        {
            if(committeeCollects.Count==0) return;
            float now=Time.unscaledTime;
            for(int i=committeeCollects.Count-1;i>=0;i--)
            {
                var collect=committeeCollects[i];
                if(collect.item==null) { committeeCollects.RemoveAt(i); continue; }
                float u=Mathf.Clamp01((now-collect.start)/CommitteeCollectDuration);
                float e=u*u*u;
                var rt=FindCommitteeElement(collect.item)?.rectTransform;
                if(rt!=null)
                {
                    rt.anchoredPosition=collect.from+new Vector2(72f*e, 0f);
                    rt.localScale=Vector3.one;
                    rt.localRotation=Quaternion.identity;
                }
                SetCommitteeAlpha(collect.item,1f-e);
                if(u<1f) continue;
                DestroyCommitteeCard(collect.item);
                committeeCollects.RemoveAt(i);
            }
        }

        private float CommitteeShuffleDurationFor(int round,int total)
        {
            if(round<=1) return CommitteeShuffleSlow;
            if(round>=total-1) return CommitteeShuffleLast;
            return CommitteeShuffleFast;
        }

        private void BeginCommitteeShuffleRound()
        {
            var live=CommitteeOrderedItems().Where(item=>item.parentInventory!=null).ToList();
            committeeArcs.Clear();
            if(live.Count<2)
            {
                committeeAnimUntil=Time.unscaledTime;
                return;
            }
            int pairs=Math.Min(live.Count/2, random.Next(2,4));
            var used=new HashSet<GameItem>();
            float now=Time.unscaledTime;
            float duration=CommitteeShuffleDurationFor(committeeShuffleRound, committeeShuffleRounds);
            for(int n=0;n<pairs;n++)
            {
                var remain=live.Where(item=>!used.Contains(item)).ToList();
                if(remain.Count<2) break;
                var a=remain[random.Next(remain.Count)];
                remain.Remove(a);
                var b=remain[random.Next(remain.Count)];
                used.Add(a); used.Add(b);
                var ea=FindCommitteeElement(a);
                var eb=FindCommitteeElement(b);
                committeeArcs.Add(new CommitteeArc{
                    a=a,b=b,
                    fromA=ea?.rectTransform?.anchoredPosition ?? Vector2.zero,
                    fromB=eb?.rectTransform?.anchoredPosition ?? Vector2.zero,
                    start=now,
                    duration=duration,
                    sign=n%2==0?1f:-1f
                });
            }
            PlayCommitteeSound("paper");
            committeeAnimUntil=now+duration;
            LockCommitteeClicks();
        }

        private void BeginCommitteeSettle()
        {
            committeePhase=CommitteePhase.Settling;
            float now=Time.unscaledTime;
            committeeAnimUntil=now+CommitteeSettleBounce;
            foreach(var item in CommitteeOrderedItems())
            {
                var pulse=new CommitteePulse{
                    item=item, start=now, duration=CommitteeSettleBounce, peak=1.03f, lift=2f
                };
                CaptureCommitteePulsePos(pulse);
                committeePulses.Add(pulse);
            }
        }

        private void ApplyCommitteeFlipFace(GameItem item,bool toBack)
        {
            if(item==null) return;
            if(toBack) MaskCommitteeBack(item);
            else RevealCommitteeFace(item, bought:committeeBought.Contains(item));
            try { item.Validate(); } catch {}
            var element=FindCommitteeElement(item);
            try { element?.Validate(); } catch {}
            PlayCommitteeSound("flip");
        }

        private void MaskCommitteeBack(GameItem item)
        {
            EnsureCardBackSprite();
            committeeFaceDown.Add(item);
            item.SetSprite(id,"card_back");
            item.name=L.Ui("Committee.unknown");
            item.shortDescription=CommitteeFlipHint();
            item.flavorText="";
            item.tooltipRichTextFunc=null;
            CommonTooltipHelper.AddUniqueTypeTooltip(item, L.Ui("Battler.cardBack"));
            item.mayActivateSlotItemFunc=(_,__,___)=>false;
            item.canActivateSlotItemFunc=(_,__,___)=>false;
            item.onActivateSlotItemFunc=null;
        }

        private void RevealCommitteeFace(GameItem item,bool bought)
        {
            if(item==null) return;
            committeeFaceDown.Remove(item);
            string cardId=committeeIds.TryGetValue(item,out var value)?value:null;
            var card=pool.Find(cardId);
            item.tooltipRichTextFunc=null;
            if(card!=null)
            {
                Configure(item,card);
                item.SetSprite(id,EnsureCardItemSprite(card));
                item.name=card.DisplayName;
            }
            if(bought)
            {
                item.DisableTag(NpcPreviewTag);
                item.DisableTag(CommitteeTag);
                GeneralHelper.SetItemOwned(item,true);
                ModHelper.SetItemOwnerShip(item,true);
                item.mayActivateSlotItemFunc=(c,inv,slot)=>enabled && playing==null;
                item.canActivateSlotItemFunc=item.mayActivateSlotItemFunc;
                item.onActivateSlotItemFunc=(c,inv,slot)=>{ if(card!=null) ShowCardZoom(card); };
            }
            else
            {
                GeneralHelper.SetItemOwned(item,false);
                item.EnableTag(NpcPreviewTag);
                item.EnableTag(CommitteeTag);
                item.mayActivateSlotItemFunc=(_,__,___)=>false;
                item.canActivateSlotItemFunc=(_,__,___)=>false;
                item.onActivateSlotItemFunc=null;
            }
        }

        private string CommitteeFlipHint() =>
            L.Ui(committeePicks<=0 ? "Committee.flip500" : "Committee.flip1500");

        private void ArmCommitteePicks()
        {
            foreach(var item in committeeItems)
            {
                if(item==null || committeeBought.Contains(item) || !committeeFaceDown.Contains(item)) continue;
                item.shortDescription=CommitteeFlipHint();
                item.mayActivateSlotItemFunc=(_,__,___)=>enabled && committeePhase==CommitteePhase.Picking;
                item.canActivateSlotItemFunc=item.mayActivateSlotItemFunc;
                item.onActivateSlotItemFunc=(held,_,__)=>PickCommitteeCard(held);
            }
        }

        private void LockCommitteeClicks()
        {
            foreach(var item in committeeItems)
            {
                if(item==null || committeeBought.Contains(item)) continue;
                item.mayActivateSlotItemFunc=(_,__,___)=>false;
                item.canActivateSlotItemFunc=(_,__,___)=>false;
            }
        }

        private void PickCommitteeCard(GameItem item)
        {
            if(!enabled || committeePhase!=CommitteePhase.Picking || item==null) return;
            if(!committeeItems.Contains(item) || committeeBought.Contains(item) || !committeeFaceDown.Contains(item)) return;
            if(!PlayerStore.HasInstance) return;
            RestoreCommitteeHover(item);
            committeeHoverItem=null;
            committeeHoverT=0f;
            int cost=Visit.CommitteePickCost(committeePicks);
            if(!Visit.CommitteeCanAfford(PlayerStore.Instance.GetCash(), committeePicks))
            {
                BeginCommitteeFinale(L.Npc("committee_no_money"));
                return;
            }
            ModHelper.AddCredit(-cost,true);
            committeeBought.Add(item);
            committeePicks++;
            committeePhase=CommitteePhase.RevealingPick;
            LockCommitteeClicks();
            committeeFlips.Clear();
            committeeFlips.Add(new CommitteeFlip{
                item=item, start=Time.unscaledTime, toBack=false, bounce=true,
                done=()=>PlayCommitteeRevealSound(item)
            });
            committeeAnimUntil=Time.unscaledTime+CommitteeFlipHalf*2f+0.12f;
        }

        private void PlayCommitteeRevealSound(GameItem item)
        {
            string cardId=committeeIds.TryGetValue(item,out var value)?value:null;
            var card=pool.Find(cardId);
            int rank=CardPool.Rank(card);
            if(rank>=4)
            {
                PlayCommitteeSound(rank>=6 ? "bloom" : "rise_sr");
                PlayCommitteeSound("chime");
            }
            else
            {
                PlayCommitteeSound("flip");
            }
        }

        private void PulseCommitteeRare(GameItem item)
        {
            if(item==null || committeeBought.Contains(item)) return;
            string cardId=committeeIds.TryGetValue(item,out var value)?value:null;
            int rank=CardPool.Rank(pool.Find(cardId));
            if(rank<3) return;
            var pulse=new CommitteePulse{
                item=item, start=Time.unscaledTime, duration=0.28f, peak=1.10f, lift=6f, flash=true
            };
            CaptureCommitteePulsePos(pulse);
            var image=FindCommitteeElement(item)?.background?.image;
            if(image!=null)
            {
                pulse.rest=image.color;
                pulse.hasRest=true;
            }
            committeePulses.Add(pulse);
        }

        private void BeginCommitteeFinale(string line)
        {
            if(committeePhase==CommitteePhase.Finale || committeePhase==CommitteePhase.Leaving) return;
            committeePhase=CommitteePhase.Finale;
            committeeFinaleLine=line;
            committeeFinaleHoldArmed=false;
            committeeFinaleUntil=0f;
            RestoreCommitteeHover(committeeHoverItem);
            committeeHoverItem=null;
            LockCommitteeClicks();
            var backs=CommitteeOrderedItems().Where(item=>committeeFaceDown.Contains(item)).ToList();
            if(backs.Count>0) StartCommitteeWave(toBack:false, backs, finalePulse:true);
            else committeeFlips.Clear();
            if(!string.IsNullOrEmpty(line)) SpeakCommittee(line);
        }

        private void SpeakCommittee(string text)
        {
            var client=committeeClient;
            var node=new Dialogue().SetText(client?.displayName ?? Visit.Title(Role.Committee),text);
            if(DialogUIManager.Instance!=null)
                DialogUIManager.Instance.StartDialogue(node,true);
        }

        private void LeaveCommittee(StoreClient client)
        {
            if(committeePhase==CommitteePhase.Leaving) return;
            committeePhase=CommitteePhase.Leaving;
            committeeAllowDismiss=true;
            if(client!=null && PlayerStore.HasInstance &&
               PlayerStore.Instance.currentClientInstance?.GetClientBlueprint()==client)
                PlayerStore.Instance.DismissCurrentClient(false,true,true);
            committeeAllowDismiss=false;
            BeginCommitteeCollect();
        }

        private void OnCommitteeDismissed()
        {
            if(committeePhase==CommitteePhase.Finale || committeePhase==CommitteePhase.Leaving) return;
            if(CommitteeBlindActive())
            {
                BeginCommitteeFinale(committeeFinaleLine);
                return;
            }
            committeePhase=CommitteePhase.Leaving;
            BeginCommitteeCollect();
        }

        private void BeginCommitteeCollect()
        {
            RestoreCommitteeHover(committeeHoverItem);
            committeeHoverItem=null;
            committeeCollects.Clear();
            committeePulses.Clear();
            float now=Time.unscaledTime;
            foreach(var item in committeeItems)
            {
                if(item==null || committeeBought.Contains(item)) continue;
                var rt=FindCommitteeElement(item)?.rectTransform;
                committeeCollects.Add(new CommitteeCollect{
                    item=item,
                    from=rt!=null ? rt.anchoredPosition : Vector2.zero,
                    start=now+CommitteeCollectDelay
                });
            }
        }

        private void CleanupCommitteeLeave()
        {
            foreach(var item in committeeItems.ToArray())
            {
                if(item==null || committeeBought.Contains(item)) continue;
                DestroyCommitteeCard(item);
            }
            foreach(var item in committeeBought)
            {
                if(item==null) continue;
                ResetCommitteeTransform(item);
            }
            committeeItems.Clear();
            committeeBought.Clear();
            committeeFaceDown.Clear();
            committeeIds.Clear();
            committeeFlips.Clear();
            committeeArcs.Clear();
            committeePulses.Clear();
            committeeCollects.Clear();
            committeeElements.Clear();
            committeeClient=null;
            committeePhase=CommitteePhase.Idle;
            committeePicks=0;
            committeeFinaleLine=null;
            committeeFinaleHoldArmed=false;
            committeeHoverItem=null;
            committeeHoverT=0f;
        }

        private void DestroyCommitteeCard(GameItem item)
        {
            if(item==null) return;
            committeeFaceDown.Remove(item);
            item.DisableTag(NpcPreviewTag);
            try { item.parentInventory?.Expel(item); } catch {}
            try { item.Destroy(); } catch {}
        }

        private void ClearCommitteeItems(bool keepBought)
        {
            foreach(var item in committeeItems.ToArray())
            {
                if(item==null) continue;
                if(keepBought && committeeBought.Contains(item)) continue;
                DestroyCommitteeCard(item);
            }
            committeeItems.Clear();
        }

        private void SwapCommitteeItems(GameItem a,GameItem b)
        {
            if(a==null || b==null || a==b) return;
            var grid=a.parentInventory as GameGridInventory;
            if(grid==null || b.parentInventory!=grid) return;
            var slotA=grid.GetIncompleteItemInventorySlot(a);
            var slotB=grid.GetIncompleteItemInventorySlot(b);
            if(slotA?.itemGridShape==null || slotB?.itemGridShape==null) return;
            var shapeA=slotA.itemGridShape;
            var shapeB=slotB.itemGridShape;
            a.DisableTag(NpcPreviewTag);
            b.DisableTag(NpcPreviewTag);
            try
            {
                grid.Expel(a);
                grid.Expel(b);
                var destA=grid.TryInventorySlot(a,shapeB,null);
                var destB=grid.TryInventorySlot(b,shapeA,null);
                if(destA==null || destA.TryAcceptOnce(1)!=1) TryPlaceCommitteeItem(a);
                if(destB==null || destB.TryAcceptOnce(1)!=1) TryPlaceCommitteeItem(b);
            }
            finally
            {
                if(a.parentInventory==null) TryPlaceCommitteeItem(a);
                if(b.parentInventory==null) TryPlaceCommitteeItem(b);
                if(!committeeBought.Contains(a)) a.EnableTag(NpcPreviewTag);
                if(!committeeBought.Contains(b)) b.EnableTag(NpcPreviewTag);
                try { grid.Validate(); } catch {}
                ResetCommitteeTransform(a);
                ResetCommitteeTransform(b);
            }
        }

        private void TryPlaceCommitteeItem(GameItem item)
        {
            if(item==null || item.parentInventory!=null || !PlayerStore.HasInstance) return;
            PlayerStore.Instance.TryAddDirectSellingItemToTable(item,false);
        }

        private GameItemElement FindCommitteeElement(GameItem item)
        {
            if(item==null) return null;
            if(item is GameItemElement self) return self;
            return committeeElements.TryGetValue(item.uniqueId,out var element) ? element : null;
        }

        private void RememberCommitteeElement(GameItemElement element)
        {
            if(element==null) return;
            if(committeeItems.Exists(item=>item!=null && item.uniqueId==element.uniqueId) ||
               committeeBought.Contains(element))
                committeeElements[element.uniqueId]=element;
        }

        private void SetCommitteeScale(GameItem item,float x,float y)
        {
            var rt=FindCommitteeElement(item)?.rectTransform;
            if(rt==null) return;
            rt.localScale=new Vector3(x,y,1f);
        }

        private void CaptureCommitteePulsePos(CommitteePulse pulse)
        {
            var rt=FindCommitteeElement(pulse.item)?.rectTransform;
            if(rt==null) return;
            pulse.restPos=rt.anchoredPosition;
            pulse.hasRestPos=true;
        }

        private void SetCommitteeLift(CommitteePulse pulse,float y)
        {
            var rt=FindCommitteeElement(pulse.item)?.rectTransform;
            if(rt==null || !pulse.hasRestPos) return;
            rt.anchoredPosition=pulse.restPos+new Vector2(0f,y);
        }

        private void RestoreCommitteePulsePos(CommitteePulse pulse)
        {
            var rt=FindCommitteeElement(pulse.item)?.rectTransform;
            if(rt==null || !pulse.hasRestPos) return;
            rt.anchoredPosition=pulse.restPos;
        }

        private void MoveCommitteeArc(GameItem item,Vector2 pos,float arcY,float scale,bool raise)
        {
            var element=FindCommitteeElement(item);
            var rt=element?.rectTransform;
            if(rt==null) return;
            rt.anchoredPosition=pos+new Vector2(0f,arcY);
            rt.localScale=new Vector3(scale,scale,1f);
            if(raise) rt.SetAsLastSibling();
        }

        private void ResetCommitteeTransform(GameItem item)
        {
            var element=FindCommitteeElement(item);
            var rt=element?.rectTransform;
            if(rt==null) return;
            rt.localScale=Vector3.one;
            rt.localRotation=Quaternion.identity;
            SetCommitteeAlpha(item,1f);
        }

        private void RestoreCommitteeHover(GameItem item)
        {
            if(item==null) return;
            var rt=FindCommitteeElement(item)?.rectTransform;
            if(rt==null) return;
            rt.anchoredPosition=committeeHoverRest;
            rt.localScale=Vector3.one;
            rt.localRotation=Quaternion.identity;
        }

        private void SetCommitteeAlpha(GameItem item,float alpha)
        {
            var element=FindCommitteeElement(item);
            TintCommitteeImage(element?.inner?.image, alpha);
            TintCommitteeImage(element?.background?.image, alpha);
        }

        private static void TintCommitteeImage(Image image,float alpha)
        {
            if(image==null) return;
            var color=image.color;
            color.a=alpha;
            image.color=color;
        }

        private void FlashCommitteeBorder(CommitteePulse pulse,float amount)
        {
            var image=FindCommitteeElement(pulse.item)?.background?.image;
            if(image==null) return;
            if(!pulse.hasRest)
            {
                pulse.rest=image.color;
                pulse.hasRest=true;
            }
            image.color=Color.Lerp(pulse.rest, new Color(1f,0.92f,0.45f,pulse.rest.a), amount);
        }

        private void RestoreCommitteeBorder(CommitteePulse pulse)
        {
            if(!pulse.hasRest) return;
            var image=FindCommitteeElement(pulse.item)?.background?.image;
            if(image!=null) image.color=pulse.rest;
        }

        private void PlayCommitteeSound(string cue)
        {
            try { ModHelper.PlaySound(id,cue); } catch {}
        }

        internal static void WidenCommitteeBackTooltip(RichText text)
        {
            if(text==null) return;
            if(text.recommendedWidth<CommitteeTooltipMinWidth)
                AccessTools.Field(typeof(RichText),"<recommendedWidth>k__BackingField")
                    ?.SetValue(text, CommitteeTooltipMinWidth);
        }

        [HarmonyPatch(typeof(GameItemElement), "Validate")]
        private static class CacheCommitteeElement
        {
            private static void Postfix(GameItemElement __instance)
            {
                Active?.RememberCommitteeElement(__instance);
            }
        }

        [HarmonyPatch(typeof(GameItemElement), nameof(GameItemElement.HandleModSprite))]
        private static class CacheCommitteeElementSprite
        {
            private static void Postfix(GameItemElement __instance)
            {
                Active?.RememberCommitteeElement(__instance);
            }
        }

        [HarmonyPatch(typeof(GameItem), nameof(GameItem.GetDisplayName))]
        private static class HideCommitteeBackName
        {
            private static void Postfix(GameItem __instance, ref string __result)
            {
                if(Active?.IsCommitteeFaceDown(__instance)==true)
                    __result=L.Ui("Committee.unknown");
            }
        }

        [HarmonyPatch(typeof(GameItemElement), nameof(GameItemElement.GetTooltip))]
        private static class WidenCommitteeBackTooltipBasic
        {
            private static void Postfix(GameItemElement __instance, ref RichText __result)
            {
                if(Active?.IsCommitteeFaceDown(__instance)==true)
                    WidenCommitteeBackTooltip(__result);
            }
        }

        [HarmonyPatch(typeof(GameItemElement), nameof(GameItemElement.GetTooltipAdvanced))]
        private static class WidenCommitteeBackTooltipAdvanced
        {
            private static void Postfix(GameItemElement __instance, ref RichText __result)
            {
                if(Active?.IsCommitteeFaceDown(__instance)==true)
                    WidenCommitteeBackTooltip(__result);
            }
        }

        [HarmonyPatch(typeof(OverlayHandler), "ShowTooltip", new Type[]{typeof(Vector2),typeof(Vector2),typeof(RichText),typeof(int)})]
        private static class WidenCommitteeBackShowTooltip
        {
            private static void Prefix(RichText __2)
            {
                if(__2?.nakedText!=null && __2.nakedText.Contains(L.Ui("Committee.unknown")))
                    WidenCommitteeBackTooltip(__2);
            }

            private static void Postfix(OverlayHandler __instance)
            {
                var window=__instance?.GetTooltipWindow();
                if(window==null || window.widthPixels>=CommitteeTooltipMinWidth) return;
                var text=AccessTools.Field(typeof(OverlayHandler),"previousRichTextCache")?.GetValue(__instance) as RichText;
                if(text?.nakedText==null || !text.nakedText.Contains(L.Ui("Committee.unknown"))) return;
                var element=AccessTools.Field(typeof(OverlayHandler),"tooltipElement")?.GetValue(__instance) as RichTextElement;
                if(element!=null && element.widthPixels<CommitteeTooltipMinWidth)
                    element.ResizePixels(CommitteeTooltipMinWidth, element.heightPixels);
                try { window.Validate(); } catch {}
            }
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.TryPlayerDismissCurrentClient))]
        private static class HoldCommitteeBell
        {
            private static bool Prefix(PlayerStore __instance)
            {
                var entry=Active;
                if(entry==null || entry.committeeAllowDismiss || !entry.CommitteeBlindActive()) return true;
                if(__instance?.currentClientInstance?.GetClientBlueprint()!=entry.committeeClient) return true;
                entry.BeginCommitteeFinale(null);
                return false;
            }
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.DismissCurrentClient))]
        private static class HoldCommitteeDismiss
        {
            private static bool Prefix(PlayerStore __instance)
            {
                var entry=Active;
                if(entry==null || entry.committeeAllowDismiss || !entry.CommitteeBlindActive()) return true;
                if(__instance?.currentClientInstance?.GetClientBlueprint()!=entry.committeeClient) return true;
                entry.BeginCommitteeFinale(entry.committeeFinaleLine);
                return false;
            }
        }
    }
}
