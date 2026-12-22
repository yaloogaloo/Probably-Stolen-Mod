using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using TMPro;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        internal const string PrizeId="deep_space_tcg.prize_notice";
        internal const string PrizeWeek="deep_space_tcg.prize_week";

        internal GameItem ConfigurePrize(GameItem card)
        {
            card.SetType(TypeHelper.DOCUMENT);
            card.SetGameItemType(TypeHelper.DOCUMENT);
            card.SetValue(0);
            card.SetStack(1);
            // Match items_misc/card_wild, including restored notices from the old 2x3 layout.
            card.SetShape(new GridShapeBuilder(2,1).SetDataFill(1).Build());
            card.mayStackItemFunc=(_,__)=>false;
            card.name=L.Ui("PrizeNotice.name");
            card.shortDescription=L.Ui("PrizeNotice.help");
            card.mayActivateSlotItemFunc=(item,inv,slot)=>enabled && GeneralHelper.IsItemEffectivelyOwned(item);
            card.canActivateSlotItemFunc=card.mayActivateSlotItemFunc;
            card.onActivateSlotItemFunc=(item,inv,slot)=>ReadPrize(item);
            card.onLoaded=loaded=>ConfigurePrize(loaded);
            return card;
        }

        private void RetryNotice()
        {
            if(league?.notices==null || league.notices.Count==0 || Time.unscaledTime<retryAt) return;
            retryAt=Time.unscaledTime+1;
            var pending=league.notices.Find(n=>!n.delivered && !n.claimed);
            if(pending==null) return;
            var counter=EmporiumEntry.Instance?.backInvinvElement;
            if(counter==null || counter.IsInsertLocked() || !counter.HasFreeCell()) return;
            var card=ModHelper.SpawnItem(PrizeId);
            if(card==null) return;
            card.ModifyTag(PrizeWeek,t=>t.Enable().SetInt(pending.week),false);
            ModHelper.SetItemOwnerShip(card,true);
            ModHelper.MoveItemToBackCounter(card);
            if(card.parentInventory!=counter)
            {
                if(card.parentInventory==null) card.Destroy();
                return;
            }
            pending.delivered=true;
            SaveLeague();
        }

        private void ReadPrize(GameItem item)
        {
            if(!enabled || playing!=null || !PlayerStore.HasInstance || CustomUIManager.Instance==null ||
                item?.identifier!=PrizeId || !GeneralHelper.IsItemEffectivelyOwned(item) ||
                CustomUIManager.Instance.IsOpen(ResultWindowId)) return;
            int week=item.ReadTagInt(PrizeWeek);
            var notice=league.notices?.Find(n=>n.week==week);
            if(notice==null || notice.Reward==0) return;
            var ui=new CardUI(art,ResultWindowId,L.Ui("PrizeNotice.title"),510,166,null,true);
            var paper=CardUI.Box(ui.Body,0,0,510,166,CardUI.RGB(0xc5b997));
            var ink=CardUI.RGB(0x332d25);
            var body=ui.Text(paper.transform,L.F("PrizeNotice.body",notice.rank,notice.Reward),
                22,22,466,72,19,ink,TextAlignmentOptions.Center,true);
            var sign=ui.Text(paper.transform,L.Ui("PrizeNotice.signature"),220,109,264,34,16,ink,TextAlignmentOptions.MidlineRight);
            var font=FontLoader.Instance?.simplifiedChineseFont;
            if(font!=null) body.font=sign.font=font;
            ui.Window.Show();
            if(notice.Claim(PlayerStore.Instance.GetCash(),value=>ModHelper.AddCredit(value,playSound:true)))
            {
                SaveLeague();
                log.Log($"TCG prize week={week} rank={notice.rank} credit={notice.Reward}");
            }
            if(!notice.claimed) body.text=L.Ui("PrizeNotice.full");
        }

        // Also support a plain click. The native release handler resets currentItem.
        [HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventRelease")]
        private static class NoticeClick
        {
            private static void Prefix(ISet<KeyCode> __0,GameItemElement ___currentItem,bool ___isDragging,
                KeyCode ___lastMouseClickedKey,out GameItem __state)
            {
                __state=null;
                if(___isDragging || ___lastMouseClickedKey!=KeyCode.Mouse0 || !__0.Contains(KeyCode.Mouse0)
                   || ___currentItem?.identifier!=PrizeId) return;
                if(RenderHandler.RaycastElement<GameItemElement>(Input.mousePosition,null)==___currentItem)
                    __state=___currentItem;
            }
            private static void Postfix(GameItem __state)
            {
                if(__state!=null) Active?.ReadPrize(__state);
            }
        }
    }
}
