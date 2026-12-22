using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepSpaceTCG
{
    internal enum BinderMove { None, Trade, Showcase, Trash }

    internal static class BinderTransfer
    {
        public static BinderMove ReadKeys(Func<string,bool> held) =>
            held("quick_move_storage") ? BinderMove.Trade :
            held("quick_move_showcase") ? BinderMove.Showcase :
            held("trash_item") ? BinderMove.Trash : BinderMove.None;

        internal static GameInventory Target(BinderMove move, EmporiumEntry store) => move switch
        {
            BinderMove.Trade => store.backInvinvElement,
            BinderMove.Showcase => store.showcaseElement,
            BinderMove.Trash => store.trashcan?.contentWindow?.child as GameInventory,
            _ => null
        };

        internal static SlotMarker QuickSlot(GameInventory target, GameItem item)
        {
            if(target==null || target.IsInsertLocked() || (target is GameGridInventory grid && grid.inventoryShape==null)) return null;
            var slot=target.TryFindOneValidInventorySlot(item);
            return slot?.inventory==target && Valid(slot,item) ? slot : null;
        }

        internal static bool Valid(SlotMarker slot,GameItem item) =>
            item!=null && item.parentInventory==null && slot!=null && slot.inventory!=null &&
            slot.item==item && slot.targetItem==null && slot.numTransfer>0 && slot.IsValid();

        internal static bool Commit(Album album,Card card,SlotMarker slot)
        {
            var item=slot?.item;
            if(card==null || album.StoredCount(card.Id)<=0 || !Valid(slot,item) ||
               item.identifier!=Market.Prefix+card.Id || slot.inventory.IsInsertLocked()) return false;
            if(slot.TryAcceptOnce(1)!=1 || item.parentInventory!=slot.inventory) return false;
            album.TakeOneStored(card.Id);
            return true;
        }
    }

    internal sealed class BinderCardDragHandler : MonoBehaviour, IPointerDownHandler, IBeginDragHandler,
        IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        public Album SourceAlbum;
        public Card Card;
        public int Count;
        public Texture2D Picture;
        public RectTransform BinderRect;
        public Action<Card,SlotMarker> OnExtractOne;
        public Action<Card> OnClickZoom;
        readonly HighlightManager highlights = new HighlightManager();
        GameItem staged;
        internal static BinderCardDragHandler DragSource { get; private set; }
        RectTransform ghost;
        Camera binderCamera;
        GameGridInventory hovered;
        Func<Vector2,GridShape,GridShape> positionShape;
        int lastFrame=-1;
        BinderMove pressed;
        bool cancelled;

        public void OnPointerDown(PointerEventData e)
        {
            if(e.button!=PointerEventData.InputButton.Left) return;
            cancelled=false;
            pressed=BinderTransfer.ReadKeys(KeyBindHelper.GetKey);
        }

        GameItem Spawn()
        {
            var item=ModHelper.SpawnItem(Market.Prefix+Card.Id);
            if(item!=null) ModHelper.SetItemOwnerShip(item,true);
            return item;
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if(Card==null || Count<=0 || e.button!=PointerEventData.InputButton.Left || cancelled) return;
            e.eligibleForClick=false;
            if(pressed!=BinderMove.None || staged!=null) return;
            staged=Spawn();
            if(staged==null) return;
            DragSource=this;
            binderCamera=e.pressEventCamera;
            // Only the floating artwork is a UI image. All grid nodes belong to the game.
            var root=BinderRect.GetComponentInParent<Canvas>().rootCanvas;
            ghost=CardUI.Node(root.transform,0,0,78,110);
            ghost.pivot=new Vector2(.5f,.5f);
            ghost.SetAsLastSibling();
            var raw=ghost.gameObject.AddComponent<RawImage>();
            raw.texture=Picture;
            raw.raycastTarget=false;
            raw.color=new Color(1,1,1,.55f);
            Refresh(e.position);
        }

        public void OnDrag(PointerEventData e)
        {
            if(staged!=null) Refresh(e.position);
        }

        void LateUpdate()
        {
            if(staged==null && pressed==BinderMove.None) return;
            if(Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1) || !Input.GetMouseButton(0))
                Cancel();
            else if(staged!=null && lastFrame!=Time.frameCount) Refresh(Input.mousePosition);
        }

        SlotMarker Refresh(Vector2 point)
        {
            lastFrame=Time.frameCount;
            highlights.Clear();
            if(ghost==null || BinderRect==null) return null;
            if(RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)ghost.parent,point,binderCamera,out var p))
                ghost.position=p;
            var store=EmporiumEntry.Instance;
            if(store==null || RectTransformUtility.RectangleContainsScreenPoint(BinderRect,point,binderCamera)) return null;
            var box=RenderHandler.RaycastFindParentElement<GameItemElement>(point,null)
                ?? RenderHandler.RaycastElement<GameItemElement>(point,null);
            if(box!=null && box.identifier==Entry.BoxId)
            {
                var destination=box.TryFindOneValidInventorySlot(staged);
                bool boxOk=BinderTransfer.Valid(destination,staged)
                    && GeneralHelper.MayPlayerInsertInto(destination.inventory)
                    && !destination.inventory.IsInsertLocked();
                return boxOk ? destination : null;
            }
            var inv=RenderHandler.RaycastFindParentElement<GameInventory>(point,null) as GameGridInventory;
            if(inv==null) return null;
            if(inv.handler==null || inv.inventoryShape==null) return null;
            if(inv!=store.stashHolderElement && inv!=store.invElement && inv!=store.frontInvinvElement &&
               inv!=store.backInvinvElement && inv!=store.backInvinvElementCounter &&
               inv!=store.showcaseElement && inv.GetParentItem()==null) return null;
            var rt=inv.rectTransform;
            var canvas=rt.GetComponentInParent<Canvas>().rootCanvas;
            var cam=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            if(!RectTransformUtility.ScreenPointToWorldPointInRectangle(rt,point,cam,out var world)) return null;
            // Native GetGridPosition expects the centre in world coordinates, not a local cell offset.
            // Locked grids reject before the position overload calculates the shape. Position first
            // so the native red marker follows the pointer even on that early return.
            if(hovered!=inv)
            {
                positionShape=ModReflect.Method<Func<Vector2,GridShape,GridShape>>(inv,"GetGridPosition");
                hovered=inv;
            }
            var shape=positionShape((Vector2)world,staged.modifiedShape);
            var slot=inv.TryInventorySlot(staged,1,shape,staged.modifiedState);
            bool ok=BinderTransfer.Valid(slot,staged) && GeneralHelper.MayPlayerInsertInto(inv) && !inv.IsInsertLocked();
            if(slot!=null) highlights.Try(slot,ok?RenderHandler.BackgroundColor.Green:RenderHandler.BackgroundColor.Red);
            return ok?slot:null;
        }

        public void OnEndDrag(PointerEventData e)
        {
            if(staged==null) return;
            try
            {
                if(Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButton(1)) return;
                var slot=Refresh(e.position);
                highlights.Clear();
                if(slot!=null) OnExtractOne?.Invoke(Card,slot);
            }
            finally { Cancel(); }
        }

        void Cancel()
        {
            if(DragSource==this) DragSource=null;
            hovered=null;
            positionShape=null;
            cancelled=true;
            pressed=BinderMove.None;
            highlights.Clear();
            if(ghost!=null){ghost.gameObject.SetActive(false);Destroy(ghost.gameObject);}
            ghost=null;
            var item=staged;
            staged=null;
            if(item!=null && item.parentInventory==null) item.Destroy();
        }
        void OnDisable()=>Cancel();
        void OnApplicationFocus(bool focus){if(!focus) Cancel();}
        public void OnPointerClick(PointerEventData e)
        {
            if(cancelled || staged!=null || e.button!=PointerEventData.InputButton.Left || Card==null) return;
            var move=pressed;
            pressed=BinderMove.None;
            if(move==BinderMove.None) { OnClickZoom?.Invoke(Card); return; }
            if(SourceAlbum?.CanQuickMove(Card.Id)!=true) return;
            var store=EmporiumEntry.Instance;
            if(Count<=0 || store==null || Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButton(1)) return;
            if(move==BinderMove.Trash && MapUIManager.Instance!=null && MapUIManager.Instance.isOutside) return;
            var target=BinderTransfer.Target(move,store);
            if(target==null) return;
            var item=Spawn();
            if(item==null) return;
            try
            {
                var slot=BinderTransfer.QuickSlot(target,item);
                if(slot!=null) OnExtractOne?.Invoke(Card,slot);
            }
            finally { if(item.parentInventory==null) item.Destroy(); }
        }
    }
}
