using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static DeepSpaceTCG.CardUI;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        private const string AlbumKey = "album.unlocked.v1", StoredKey = "album.stored.v1",
            AlbumId = "deep_space_tcg.album", ZoomId = "deep_space_tcg.zoom";

        private readonly StarArt art = new StarArt();
        private Album.Filter filter = new Album.Filter();

        private CardUI zoomOverlay;
        private CardUI activeAlbumUI;
        private Vector2? savedAlbumPos;
        

        internal bool TryGetCard(string key, out Card card)
        {
            card = null;
            return !string.IsNullOrEmpty(key) && catalog.TryGetValue(key, out card) && card != null;
        }

        internal StarArt Art => art;

        private IEnumerable<Card> Holdings()
        {
            if (EmporiumEntry.Instance == null) yield break;
            foreach (var item in EmporiumEntry.Instance.GetAllItems().Distinct())
                if (item?.identifier != null && catalog.TryGetValue(item.identifier, out var card) && card != null &&
                    GeneralHelper.IsItemEffectivelyOwned(item))
                    for (int i = 0; i < item.unitCount; i++) yield return card;
        }

        private long BinderTotal=>album.Total(pool,market,league);
        private TextMeshProUGUI totalLabel;

        private const string LockedKey = "album.locked.v1";

        private HashSet<string> Remember(IEnumerable<Card> cards)
        {
            var added = discovery.Discover(cards);
            if (added.Count > 0) ModHelper.SetModData(id, AlbumKey, discovery.Save());
            return added;
        }

        // Give each draw a physical destination before the pack leaves the inventory.
        // Closing to the bag moves already delivered cards, never generates a second reward.
        private BinderStorage OpeningBook()
        {
            var books = Books(EmporiumEntry.Instance);
            CheckMigration(books);
            return BinderStorage.Read(PreferredBook(books, opened?.Book));
        }

        internal static bool DepositPack(BinderStorage destination, Card[] draw, Func<bool> consume)
        {
            if (destination == null || !destination.Current || !CanUseItem(destination.Book)) return false;
            foreach (var group in draw.GroupBy(c=>c.Id))
                if (destination.Cards.StoredCount(group.Key) > int.MaxValue-group.Count()) return false;
            foreach (var card in draw) destination.Cards.AddStored(card.Id);
            if (!destination.Commit()) return false;
            bool consumed=false;
            try { return consumed=consume(); }
            finally
            {
                if (!consumed)
                {
                    foreach (var card in draw) destination.Cards.TakeOneStored(card.Id);
                    destination.Commit();
                }
            }
        }

        internal static bool DeliverPack(
            Card[] draw,
            ref BinderStorage destination,
            Func<bool> canConsume,
            Func<Card, List<GameItem>, bool> placePhysical,
            Func<bool> consume,
            Action<GameItem> destroy)
        {
            if (draw == null || draw.Length == 0 || (canConsume != null && !canConsume())) return false;
            if (destination != null)
            {
                if (DepositPack(destination, draw, consume)) return true;
                // Target binder disappeared, became stale, or hit capacity at settlement:
                // never swallow cards — fall through to physical card placement if pack is still eligible.
                destination = null;
                if (canConsume != null && !canConsume()) return false;
            }
            return Delivery.TryPack<GameItem>(draw, placePhysical, consume, destroy);
        }

        private bool DeliverOpening(GameItem pack, Card[] draw, ref BinderStorage destination) =>
            DeliverPack(draw, ref destination, () => Eligible(pack),
                PlacePhysicalCard, () => Consume(pack), item => item.Destroy());

        private void OpeningDelivered(IEnumerable<Card> cards)
        {
            Remember(cards);
            if (opened != null && !opened.Current) opened = BinderStorage.Read(opened.Book);
            RefreshOpenAlbum();
            RefreshCommissionUI();
        }

        private void MoveOpeningToBag(BinderStorage receipt, IEnumerable<Card> cards)
        {
            if (receipt == null || !receipt.Current || !CanUseItem(receipt.Book)) return;
            var staged = new List<GameItem>();
            bool committed = false;
            try
            {
                foreach (var card in cards)
                {
                    if (receipt.Cards.StoredCount(card.Id) > 0 && PlacePhysicalCard(card, staged))
                        receipt.Cards.TakeOneStored(card.Id);
                }
                committed = CanUseItem(receipt.Book) && receipt.Commit();
            }
            finally
            {
                if (!committed) foreach (var item in staged) item.Destroy();
            }
            RefreshOpenAlbum(receipt.Book);
            RefreshCommissionUI();
        }

        private void LoadAlbum()
        {
            discovery.Restore(ModHelper.GetModData(id, AlbumKey, ""));
            var books = Books(EmporiumEntry.Instance);
            awaitingBook = true;
            CheckMigration(books);
            if (awaitingBook) DiscoverBooks(books);
            Remember(Holdings());
        }

        private void ExtractOneFromBinder(Card card, SlotMarker slot)
        {
            var source = opened;
            var item = slot?.item;
            if (card == null || card.Unresolved || !ValidOpenBook() || !BinderTransfer.Commit(source.Cards,card,slot)) return;
            if (!CanUseItem(source.Book) || !source.Commit())
            {
                item.Destroy();
                if (opened == source) opened = BinderStorage.Read(source.Book);
                return;
            }
            RefreshCommissionUI();
            log.Log($"已从卡册取出 1 张实体卡：{card.Name}（剩余 ×{source.Cards.StoredCount(card.Id)}）");
            RefreshOpenAlbum(source.Book);
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BuyItem))]
        private static class Purchase
        {
            private static void Postfix(GameItem __0)
            {
                var entry = Active;
                if (entry != null && __0?.identifier != null && (__0.identifier == Market.Pack || __0.identifier == Market.Pack151 || __0.identifier == Market.SrPack || entry.expansions.ContainsKey(__0.identifier)) && entry.tempTestMode)
                    entry.Refresh(__0, null);
                if (entry != null && __0?.identifier != null && entry.catalog.TryGetValue(__0.identifier, out var card)
                    && card != null && GeneralHelper.IsItemEffectivelyOwned(__0))
                {
                    entry.Refresh(__0, card);
                    entry.Remember(new[] { card });
                }
            }
        }

        [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
        private static class DropIntoOpenBinder
        {
            private static void Prefix(ref bool __0, GameItemElement ___currentItem, GameItem ___lastItem, out GameItem __state)
            {
                __state = null;
                if (__0 || Active == null) return;
                GameItem dragged = (GameItem)___currentItem ?? ___lastItem;
                if (Active.ShouldDropCardIntoOpenAlbum(dragged))
                {
                    __state = dragged;
                    __0 = true; // Let native EndDrag cleanly cancel drag & clear highlights
                }
            }

            private static void Postfix(GameItem __state)
            {
                if (__state != null && Active != null)
                    Active.CompleteDropCardIntoOpenAlbum(__state);
            }
        }

        private bool ShouldDropCardIntoOpenAlbum(GameItem dragged)
        {
            if (!enabled || dragged == null || activeAlbumUI?.Window?.Rect == null) return false;
            if (CustomUIManager.Instance == null || !CustomUIManager.Instance.IsOpen(AlbumId)) return false;
            if (!TryGetCard(dragged.identifier, out var _)) return false;
            if (!GeneralHelper.IsItemEffectivelyOwned(dragged)) return false;
            var rect = activeAlbumUI.Window.Rect;
            var canvas = rect.GetComponentInParent<Canvas>(true)?.rootCanvas;
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(rect, Input.mousePosition, cam);
        }

        private void CompleteDropCardIntoOpenAlbum(GameItem dragged)
        {
            if (!enabled || dragged == null || !TryGetCard(dragged.identifier, out var card)) return;
            if (!GeneralHelper.IsItemEffectivelyOwned(dragged)) return;
            if (ValidOpenBook()) AbsorbCardIntoAlbum(dragged, opened.Book);
        }

        // CreateWindow closes any previous window with the same ID, even when hidden.
        // Retire its callback before construction, without losing the newly selected book.
        private Action albumClose;
        private Action BeginAlbumWindow(Action release)
        {
            if (albumClose != null)
            {
                albumClose = null;
                release();
            }
            Action close = null;
            close = () =>
            {
                if (!ReferenceEquals(albumClose, close)) return;
                albumClose = null;
                opened = null;
                release();
            };
            return albumClose = close;
        }

        private void ReleaseAlbumWindow()
        {
            if (activeAlbumUI?.Window?.Rect != null)
                savedAlbumPos = activeAlbumUI.Window.Rect.anchoredPosition;
            // The native close callback runs before the window hierarchy is destroyed.
            if(spread!=null)
            {
                spread.gameObject.SetActive(false);
                spread.SetParent(null,false);
            }
            pendingFaces.Clear();
            albumEpoch++;
            activeAlbumUI = null;
            ClosePreview();
        }

        private void ClosePreview()
        {
            if (zoomOverlay != null)
            {
                var z = zoomOverlay;
                zoomOverlay = null;
                z.CloseOverlay();
            }
            if (CustomUIManager.Instance != null)
                CustomUIManager.Instance.CloseWindow(ZoomId);
        }

        RectTransform spread;
        readonly List<Action> updateControls=new List<Action>();
        readonly Action<Album.Row>[] bindPocket=new Action<Album.Row>[Album.Filter.PageSize];
        // Drop jobs on navigation, close and save changes. Never show the previous card while decoding.
        readonly Queue<(int epoch,int slot,Album.Row row)> pendingFaces=new Queue<(int,int,Album.Row)>(Album.Filter.PageSize);
        int albumEpoch;
        private void LoadNextPocket()
        {
            if(pendingFaces.Count==0 || activeAlbumUI?.Body==null || spread==null || !spread.gameObject.activeInHierarchy) return;
            while(pendingFaces.Count>0)
            {
                var next=pendingFaces.Dequeue();
                if(next.epoch!=albumEpoch || next.row==null) continue;
                if(next.slot<0 || next.slot>=bindPocket.Length || bindPocket[next.slot]==null) return;
                if(!next.row.Unresolved) art.Picture(next.row.Card);
                bindPocket[next.slot](next.row);
                return;
            }
        }

        int spreadPages;
        bool filterByAttribute;
        TMP_InputField albumSearchInput;
        TextMeshProUGUI filteredLabel,pageLabel;

        private void ReleaseSpread()
        {
            if(spread!=null) UnityEngine.Object.Destroy(spread.gameObject);
            pendingFaces.Clear();
            albumEpoch++;
            spread=null;
            albumSearchInput=null;
            totalLabel=filteredLabel=pageLabel=null;
            updateControls.Clear();
            Array.Clear(bindPocket,0,bindPocket.Length);
        }

        internal bool AlbumWindowVisible() =>
            CustomUIManager.Instance != null && CustomUIManager.Instance.IsOpen(AlbumId) &&
            activeAlbumUI?.Body != null;

        internal static bool CanRefreshOpenAlbum(bool windowVisible, GameItem openedBook, GameItem changedBook) =>
            windowVisible && openedBook != null && (changedBook == null || openedBook == changedBook);

        // Inventory, harvest, drag and market refresh may only redraw the book already on screen.
        internal void RefreshOpenAlbum(GameItem book = null)
        {
            if (!CanRefreshOpenAlbum(AlbumWindowVisible(), opened?.Book, book)) return;
            ShowAlbum();
        }

        private void EnsureAlbumWindow()
        {
            filter.Grade = 0;
            filter.Type = 0;
            filter.Search = "";
            filter.Page = 0;
            filterByAttribute = false;
            if (albumSearchInput != null) albumSearchInput.SetTextWithoutNotify("");
            // ESC goes through StoreUIManager.CloseTopmostEscapeTarget + PaperPanelFocusStamp,
            // not CustomUIManager.closeOnEscape (avoids closing album and trade UI together).
            activeAlbumUI=new CardUI(art,AlbumId,L.Ui("AlbumWindow.title"),920,630,BeginAlbumWindow(ReleaseAlbumWindow),true,false);
            var background=activeAlbumUI.Body.GetComponent<Image>();
            background.color=RGB(0x15171d);
            background.raycastTarget=true;
            var frame=activeAlbumUI.Window.Rect.GetComponent<Image>();
            if(frame!=null) frame.raycastTarget=true;
        }

        private void ShowAlbum()
        {
            if (!enabled || CustomUIManager.Instance == null || EmporiumEntry.Instance == null) return;
            if (opened == null || activeAlbumUI?.Body == null) return;
            if (!opened.Current) opened = BinderStorage.Read(opened.Book);
            if (!ValidOpenBook()) { CustomUIManager.Instance.CloseWindow(AlbumId); return; }
            if(filter.Sort<0 || filter.Sort>2) filter.Sort=0;
            var rows=album.View(pool,market,league,filter);
            spreadPages=Math.Max(1,(rows.Length+Album.Filter.PageSize-1)/Album.Filter.PageSize);
            filter.Page=Math.Min(filter.Page,spreadPages-1);
            if(spread==null)
            {
                updateControls.Clear();
                spread=Node(activeAlbumUI.Body,0,0,920,630);
                BuildSpread(activeAlbumUI);
            }
            else if(spread.parent != activeAlbumUI.Body)
                spread.SetParent(activeAlbumUI.Body,false);

            if (opened == null || activeAlbumUI == null) return;
            foreach(var update in updateControls) update();
            filteredLabel.text=L.F("AlbumWindow.count",rows.Length);
            pageLabel.text=L.F("AlbumWindow.pages",album.Stored.Count,filter.Page+1,spreadPages);
            totalLabel.text=Album.ValueLabel(BinderTotal);
            pendingFaces.Clear();
            albumEpoch++;
            int epoch=albumEpoch;
            for(int i=0;i<bindPocket.Length;i++)
            {
                int index=filter.Page*bindPocket.Length+i;
                var row=index<rows.Length?rows[index]:null;
                if(row!=null && !row.Unresolved && art.FaceFailed(row.Card)) art.RetryFace(row.Card);
                bindPocket[i](row);
                if(row==null || row.Unresolved) continue;
                if(!art.FaceLoaded(row.Card)) pendingFaces.Enqueue((epoch,i,row));
            }
            if(activeAlbumUI.Window.IsVisible) return;
            spread.gameObject.SetActive(true);
            activeAlbumUI.Window.Show();
            if(savedAlbumPos.HasValue) activeAlbumUI.Window.Rect.anchoredPosition=savedAlbumPos.Value;
            TouchAlbumFocus();
        }

        internal static GameObject AlbumEscapePanel()
        {
            var window=Active?.activeAlbumUI?.Window;
            if(window==null || !window.IsAlive || !window.IsVisible) return null;
            return window.root!=null ? window.root : window.Rect!=null ? window.Rect.gameObject : null;
        }

        internal void TouchAlbumFocus()
        {
            var panel=AlbumEscapePanel();
            if(panel!=null) PaperPanelFocusStamp.BumpPanel(panel);
        }

        private void BuildSpread(CardUI ui)
        {
            var p=spread;
            var leather=Node(p,0,0,920,630).gameObject.AddComponent<RawImage>();
            leather.texture=art.Spread();
            leather.color=leather.texture!=null?White:Color.clear;
            leather.raycastTarget=false;
            void Refresh() { filter.Page=0; ShowAlbum(); }
            void Chip(Transform parent,string text,float x,float w,Func<bool> selected,Action action,int fontSize=14)
            {
                var b=Box(parent,x,13,w,25,Color.clear);
                Click(b,action);
                var label=ui.Text(b.transform,text,0,0,w,25,fontSize,White,TextAlignmentOptions.Center,true);
                updateControls.Add(()=>{
                    bool on=selected();
                    b.color=on?RGB(0xd7ba86):new Color(.28f,.31f,.35f,.48f);
                    label.color=on?Ink:White;
                });
            }
            // Draw arrows with geometry so the default font needs no symbol glyphs.
            void Arrow(float x,float y,bool vertical,int dir,Action action)
            {
                var b=Box(p,x,y,30,vertical?25:64,new Color(.86f,.72f,.5f,.13f));
                Click(b,action);
                updateControls.Add(()=>{
                    if(vertical) b.rectTransform.localEulerAngles=new Vector3(0,0,filter.Descending?0:180);
                    else b.gameObject.SetActive(dir<0?filter.Page>0:filter.Page+1<spreadPages);
                });
                if(vertical) Box(b.transform,14,5,2,15,Gold);
                foreach(int sign in new[]{-1,1})
                {
                    float cx=vertical?15+sign*3:15;
                    float cy=vertical?12.5f+dir*4:32+sign*5;
                    float length=vertical?9:16;
                    Box(b.transform,cx-length/2,cy-1,length,2,Gold).rectTransform.localEulerAngles=
                        new Vector3(0,0,45*dir*sign);
                }
            }
            Arrow(20,13,true,1,()=>{filter.Descending=!filter.Descending;Refresh();});
            string[] sorts={L.Ui("AlbumWindow.default"),L.Ui("AlbumWindow.rarity"),L.Ui("AlbumWindow.price")};
            int k=0;
            foreach(int sort in new[]{1,2,0})
                Chip(p,sorts[sort],55+64*k++,60,()=>filter.Sort==sort,()=>{filter.Sort=sort;Refresh();});

            // Left-page search box: x=251..445 (w=194), never overlaps sort buttons (end at 243) or center spine (460).
            var searchFrame=Box(p,251,13,194,25,new Color(.36f,.40f,.48f,.78f));
            var searchBg=Box(searchFrame.transform,1,1,192,23,new Color(.08f,.09f,.12f,.94f));
            var viewport=Node(searchBg.transform,6,0,164,23);
            viewport.gameObject.AddComponent<RectMask2D>();
            var inputText=ui.Text(viewport,"",0,0,164,23,13,White,TextAlignmentOptions.MidlineLeft,false);
            inputText.enableWordWrapping=false;
            inputText.richText=true;
            var placeholderText=ui.Text(viewport,L.Ui("AlbumWindow.search"),0,0,164,23,13,new Color(.65f,.68f,.74f,.65f),TextAlignmentOptions.MidlineLeft,false);
            placeholderText.enableWordWrapping=false;
            var input=searchBg.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic=searchBg;
            input.textViewport=viewport;
            input.textComponent=inputText;
            input.placeholder=placeholderText;
            input.fontAsset=inputText.font;
            input.pointSize=13;
            input.richText=true;
            input.caretColor=Gold;
            input.selectionColor=new Color(.84f,.73f,.53f,.32f);
            input.characterLimit=96;
            input.SetTextWithoutNotify(filter.Search ?? "");
            input.onValueChanged.AddListener(v=>{
                filter.Search=v ?? "";
                Refresh();
            });
            albumSearchInput=input;
            var clearBtn=Box(searchBg.transform,172,2,18,19,Color.clear);
            Click(clearBtn,()=>{ if(albumSearchInput!=null) albumSearchInput.text=""; });
            ui.Text(clearBtn.transform,"×",0,0,18,19,14,new Color(.75f,.78f,.84f,.85f),TextAlignmentOptions.Center,true);
            updateControls.Add(()=>{ clearBtn.gameObject.SetActive(!string.IsNullOrEmpty(filter.Search)); });

            // Right-page geometric swap icon + rarity/attribute chips strictly within x=474..894 (page right bound 902).
            var modeBtn=Box(p,474,13,28,25,new Color(.86f,.72f,.5f,.13f));
            var modeParts=new List<Image>(6);
            Image Seg(float sx,float sy,float sw,float sh,float rot=0f)
            {
                var seg=Box(modeBtn.transform,sx,sy,sw,sh,Gold);
                seg.raycastTarget=false;
                if(rot!=0f) seg.rectTransform.localEulerAngles=new Vector3(0,0,rot);
                modeParts.Add(seg);
                return seg;
            }
            // Top right-pointing arrow
            Seg(6,8,15,2);
            Seg(16,5.5f,6,2,-45f);
            Seg(16,10.5f,6,2,45f);
            // Bottom left-pointing arrow
            Seg(7,15,15,2);
            Seg(6,12.5f,6,2,45f);
            Seg(6,17.5f,6,2,-45f);
            var modeTip=modeBtn.gameObject.AddComponent<CustomUITooltipTrigger>();
            Click(modeBtn,()=>{ filterByAttribute=!filterByAttribute; ShowAlbum(); });
            var rarityGroup=Node(p,0,0,920,40).gameObject;
            var attrGroup=Node(p,0,0,920,40).gameObject;
            float rx=506;
            foreach(int g in new[]{0,8,7,6,5,4,3,2,1})
            {
                float cw=g==0?44:40;
                Chip(rarityGroup.transform,g==0?L.Ui("AlbumWindow.all"):L.Grade(CardPool.Grades[g-1]),rx,cw,
                    ()=>filter.Grade==g,()=>{filter.Grade=g;Refresh();},13);
                rx+=cw+3;
            }
            float ax=506;
            for(int t=0;t<Album.Filter.Types.Length;t++)
            {
                int typeIdx=t;
                float cw=typeIdx==0?36:30;
                string lbl=typeIdx==0?L.Ui("AlbumWindow.all"):LocalizationManager.Get("ui","type."+Album.Filter.Types[typeIdx],Album.Filter.Types[typeIdx]);
                Chip(attrGroup.transform,lbl,ax,cw,()=>filter.Type==typeIdx,()=>{filter.Type=typeIdx;Refresh();},13);
                ax+=cw+2;
            }
            updateControls.Add(()=>{
                modeBtn.color=filterByAttribute?new Color(.42f,.64f,.88f,.24f):new Color(.86f,.72f,.5f,.13f);
                var iconColor=filterByAttribute?RGB(0x9ed4ff):Gold;
                foreach(var seg in modeParts) seg.color=iconColor;
                modeTip.tooltipText=filterByAttribute?L.Ui("AlbumWindow.tipAttr"):L.Ui("AlbumWindow.tipRarity");
                rarityGroup.SetActive(!filterByAttribute);
                attrGroup.SetActive(filterByAttribute);
            });
            Arrow(16,284,false,-1,()=>{filter.Page--;ShowAlbum();});
            Arrow(874,284,false,1,()=>{filter.Page++;ShowAlbum();});
            filteredLabel=ui.Text(p,"",22,595,112,26,14,White);
            filteredLabel.enableWordWrapping=false;
            var bannerClip=Node(p,136,596,232,24);
            bannerClip.gameObject.AddComponent<RectMask2D>();
            var bannerLabel=ui.Text(bannerClip,"",0,0,232,24,11.5f,new Color(.70f,.72f,.76f,.78f),TextAlignmentOptions.MidlineLeft,false);
            bannerLabel.enableAutoSizing=true;
            bannerLabel.fontSizeMin=9.5f;
            bannerLabel.fontSizeMax=11.5f;
            bannerLabel.enableWordWrapping=false;
            bannerLabel.overflowMode=TextOverflowModes.Ellipsis;
            bannerLabel.raycastTarget=false;
            var banner=bannerClip.gameObject.AddComponent<AlbumTipBanner>();
            banner.Init(bannerLabel,AlbumTipKeys);
            totalLabel=ui.Text(p,"",370,595,180,26,15,Gold,TextAlignmentOptions.Center,true);
            totalLabel.enableAutoSizing=true;
            totalLabel.fontSizeMin=10;
            totalLabel.fontSizeMax=15;
            totalLabel.enableWordWrapping=false;
            pageLabel=ui.Text(p,"",688,595,209,26,14,White,TextAlignmentOptions.MidlineRight);
            for(int i=0;i<bindPocket.Length;i++) bindPocket[i]=BuildPocket(ui,i);
        }

        private static readonly string[] AlbumTipKeys=
        {
            "AlbumWindow.bannerTip1",
            "AlbumWindow.bannerTip2",
            "AlbumWindow.bannerTip3",
            "AlbumWindow.bannerTip4",
        };

        private sealed class AlbumTipBanner : MonoBehaviour
        {
            private const float HoldSeconds=4.0f;
            private const float FadeHalf=0.16f;
            private const float SlidePx=5.0f;
            private TextMeshProUGUI label;
            private string[] keys;
            private Color baseColor;
            private Vector2 basePos;
            private int index;
            private float elapsed;
            private bool switched;

            internal void Init(TextMeshProUGUI target,string[] tipKeys)
            {
                label=target;
                keys=tipKeys;
                baseColor=target.color;
                basePos=target.rectTransform.anchoredPosition;
                index=0;
                elapsed=0f;
                switched=false;
                ApplyCurrentText();
            }

            private void OnEnable()
            {
                if(label==null || keys==null || keys.Length==0) return;
                elapsed=0f;
                switched=false;
                ApplyCurrentText();
                label.color=baseColor;
                label.rectTransform.anchoredPosition=basePos;
            }

            private void ApplyCurrentText()
            {
                if(label==null || keys==null || keys.Length==0) return;
                label.text=L.Ui(keys[index%keys.Length]);
            }

            private void Update()
            {
                if(label==null || keys==null || keys.Length<=1) return;
                float dt=Time.unscaledDeltaTime;
                if(dt<=0f) return;
                elapsed+=dt;
                float cycle=HoldSeconds+FadeHalf*2f;
                if(elapsed>=cycle)
                {
                    elapsed%=cycle;
                    switched=false;
                    label.color=baseColor;
                    label.rectTransform.anchoredPosition=basePos;
                    return;
                }
                if(elapsed<HoldSeconds)
                {
                    if(label.color.a<baseColor.a-.001f)
                    {
                        label.color=baseColor;
                        label.rectTransform.anchoredPosition=basePos;
                    }
                    return;
                }
                float trans=elapsed-HoldSeconds;
                if(trans<FadeHalf)
                {
                    float t=trans/FadeHalf;
                    float smooth=t*t*(3f-2f*t);
                    var c=baseColor;
                    c.a=baseColor.a*(1f-smooth);
                    label.color=c;
                    label.rectTransform.anchoredPosition=basePos+new Vector2(0f,SlidePx*smooth);
                }
                else
                {
                    if(!switched)
                    {
                        switched=true;
                        index=(index+1)%keys.Length;
                        ApplyCurrentText();
                    }
                    float t=Mathf.Clamp01((trans-FadeHalf)/FadeHalf);
                    float smooth=t*t*(3f-2f*t);
                    var c=baseColor;
                    c.a=baseColor.a*smooth;
                    label.color=c;
                    label.rectTransform.anchoredPosition=basePos+new Vector2(0f,-SlidePx*(1f-smooth));
                }
            }
        }

        private Action<Album.Row> BuildPocket(CardUI ui,int index)
        {
            var (left,top)=BinderLayout.Pocket(index);
            const float w=118,h=165;
            var root=Node(spread,left,top,w,h);
            var aura=Node(root,-14,-14,w+30,h+30).gameObject.AddComponent<RawImage>();
            aura.texture=art.Glow();
            aura.raycastTarget=false;
            var rect=Node(root,0,0,w,h);
            var face=rect.gameObject.AddComponent<Image>();
            face.preserveAspect=true;
            var missing=ui.Text(rect,"",6,16,w-12,h-32,13,Muted,TextAlignmentOptions.Center);
            var fx=rect.gameObject.AddComponent<CardZoomFx>();
            fx.Aura=aura;
            fx.CardWidth=w;
            fx.CardHeight=h;
            Box(rect,2,1,w-4,1,new Color(1,1,1,.17f));
            Box(rect,1,1,1,h-2,new Color(1,1,1,.09f));
            Box(rect,w-44,h-22,42,20,new Color(.04f,.07f,.12f,.78f));
            var count=ui.Text(rect,"",w-44,h-22,40,20,12,White,TextAlignmentOptions.MidlineRight,true);
            var lockBtn=Box(rect,4,4,18,18,new Color(.04f,.07f,.12f,.42f));
            var lockCg=lockBtn.gameObject.AddComponent<CanvasGroup>();
            lockCg.alpha=0f;
            var lockShackleTop=Box(lockBtn.transform,5,2,8,2,White);
            var lockShackleL=Box(lockBtn.transform,5,4,2,4,White);
            var lockShackleR=Box(lockBtn.transform,11,4,2,4,White);
            var lockBody=Box(lockBtn.transform,3,8,12,8,White);
            lockShackleTop.raycastTarget=lockShackleL.raycastTarget=lockShackleR.raycastTarget=lockBody.raycastTarget=false;
            var lockTip=lockBtn.gameObject.AddComponent<CustomUITooltipTrigger>();
            var lockHover=rect.gameObject.AddComponent<PocketLockHover>();
            lockHover.Group=lockCg;
            string currentCardId=null;
            void RefreshLockVisual()
            {
                bool locked=album.IsLocked(currentCardId);
                lockBtn.color=locked ? new Color(.06f,.08f,.12f,.62f) : new Color(.06f,.08f,.12f,.42f);
                var col=locked ? new Color(1f,.84f,.42f,1f) : new Color(1f,1f,1f,1f);
                lockShackleTop.color=lockShackleL.color=lockShackleR.color=lockBody.color=col;
                lockShackleR.rectTransform.sizeDelta=new Vector2(2, locked ? 4 : 2);
                lockHover.TargetHoverAlpha=locked ? 0.96f : 0.62f;
                lockTip.tooltipText=L.Ui("AlbumWindow.lockTip");
            }
            Click(lockBtn,()=>{
                if(string.IsNullOrEmpty(currentCardId)) return;
                if (!ValidOpenBook()) return;
                album.ToggleLock(currentCardId);
                opened.Commit();
                RefreshLockVisual();
                RefreshCommissionUI();
            });
            var tt=rect.gameObject.AddComponent<CustomUITooltipTrigger>();
            var drag=rect.gameObject.AddComponent<BinderCardDragHandler>();
            drag.OnExtractOne=ExtractOneFromBinder;
            drag.OnClickZoom=ShowCardZoom;
            int language=-1;
            Album.Row last=null;
            bool lastLocked=false;
            bool lastFaceReady=false;
            return row=>{
                root.gameObject.SetActive(row!=null);
                if(row==null) return;
                drag.SourceAlbum=album;
                drag.BinderRect=activeAlbumUI.Window.Rect;
                string key=row.StorageKey ?? row.Card.Id;
                bool isLocked=album.IsLocked(key);
                bool faceReady=!row.Unresolved && art.FaceLoaded(row.Card);
                if(last==row && language==LocalizationManager.Revision && lastLocked==isLocked && lastFaceReady==faceReady)
                {
                    count.text="×"+row.Count;
                    tt.tooltipText=row.TooltipText();
                    return;
                }
                language=LocalizationManager.Revision;
                lastLocked=isLocked;
                lastFaceReady=faceReady;
                currentCardId=key;
                RefreshLockVisual();
                Sprite picture=faceReady ? art.FaceSprite(row.Card) : null;
                Sprite shown=picture ?? art.BackSprite();
                face.sprite=shown;
                face.color=shown!=null?White:Ink;
                if(row.Unresolved) missing.text=row.FailureReason ?? L.Ui("Album.unknown");
                else if(picture==null) missing.text=art.FaceFailed(row.Card) ? L.Ui("AlbumWindow.faceFailed") : "";
                else missing.text="";
                fx.Rank=row.Unresolved ? -1 : CardPool.Rank(row.Card);
                aura.color=Color.clear;
                PtcgFoil.Bind(face,picture!=null?fx.Rank:-1,cardId:row.Unresolved?null:row.Card?.Id);
                fx.enabled=picture!=null && fx.Rank>=2;
                aura.gameObject.SetActive(fx.enabled);
                count.text="×"+row.Count;
                tt.tooltipText=row.TooltipText();
                drag.Card=row.Unresolved?null:row.Card;
                drag.Count=row.Count;
                drag.Picture=picture!=null?picture.texture:null;
                last=row;
            };
        }

        internal void ShowCardZoom(Card card)
        {
            if (card == null || card.Unresolved || CustomUIManager.Instance == null) return;
            ClosePreview();
            var albumRect = activeAlbumUI?.Window?.Rect;
            var albumCanvas = albumRect != null ? CardUI.EffectiveCanvas(albumRect) : null;
            var albumRoot = albumCanvas != null ? albumCanvas.rootCanvas : null;
            Transform hostLayer = albumRoot != null ? albumRoot.transform : null;
            int zoomOrder = albumCanvas != null ? Mathf.Max(880, albumCanvas.sortingOrder + 80) : 880;
            zoomOverlay = CardUI.CreateOverlay(art, "TCG_ZoomOverlay", 520, 740, zoomOrder, 0.72f, () => zoomOverlay = null, ClosePreview, hostLayer);
            if (zoomOverlay == null) return;
            zoomOverlay.OverlayRoot.transform.SetAsLastSibling();
            var zoomCanvas = zoomOverlay.OverlayRoot.GetComponent<Canvas>();
            if (zoomCanvas != null && albumCanvas != null)
            {
                zoomCanvas.sortingLayerID = albumCanvas.sortingLayerID;
                zoomCanvas.sortingOrder = Mathf.Max(zoomCanvas.sortingOrder, albumCanvas.sortingOrder + 80);
            }
            if (zoomCanvas != null)
            {
                var zr = zoomCanvas.rootCanvas;
                var zCam = zr != null ? zr.worldCamera : null;
                Debug.Log($"[DeepSpaceTCG/Zoom] card={card.Id} screen={Screen.width}x{Screen.height} " +
                    $"zoomRoot={(zr != null ? zr.name : "null")} mode={(zr != null ? zr.renderMode.ToString() : "null")} " +
                    $"cam={(zCam != null ? zCam.name + "(d=" + zCam.depth + ")" : "null")} " +
                    $"layer={zoomCanvas.sortingLayerID} order={zoomCanvas.sortingOrder} " +
                    $"albumCanvas={(albumCanvas != null ? albumCanvas.name + "(L=" + albumCanvas.sortingLayerID + ",O=" + albumCanvas.sortingOrder + ")" : "null")}");
            }
            var rootRt = (RectTransform)zoomOverlay.OverlayRoot.transform;
            Canvas.ForceUpdateCanvases();
            float screenH = rootRt.rect.height > 100f ? rootRt.rect.height : Screen.height;
            float targetH = Mathf.Clamp(screenH * 0.78f, 520f, 940f);
            var picture = art.Picture(card);
            float aspect = picture != null && picture.height > 0 ? (float)picture.width / picture.height : 140f / 202f;
            float targetW = targetH * aspect;
            zoomOverlay.Body.sizeDelta = new Vector2(targetW, targetH);
            var p = zoomOverlay.Body;

            int rank = CardPool.Rank(card);
            RawImage aura = null;
            if (rank >= 2)
            {
                float padX = rank == 7 ? 0.06f : 0.18f;
                float padY = rank == 7 ? 0.05f : 0.14f;
                aura = Node(p, -targetW * padX, -targetH * padY, targetW * (1f + 2f * padX), targetH * (1f + 2f * padY)).gameObject.AddComponent<RawImage>();
                aura.texture = art.Glow();
                aura.raycastTarget = false;
                aura.color = Color.clear;
            }

            // Pure borderless card art ONLY (no solid rarity rectangle frame, no title bar, no close bar)
            var cardRect = Node(p, 0, 0, targetW, targetH);
            if (picture != null)
            {
                var raw = cardRect.gameObject.AddComponent<RawImage>();
                raw.texture = picture;
                raw.raycastTarget = true;
                PtcgFoil.Bind(raw,rank,preview:true,cardId:card.Id);
            }
            else
            {
                var fallback = cardRect.gameObject.AddComponent<Image>();
                fallback.color = Ink;
                fallback.raycastTarget = true;
                zoomOverlay.Text(cardRect, card.DisplayName, 16, 20, targetW - 32, targetH - 40, 22, White, TextAlignmentOptions.Center, true);
            }

            var fx = cardRect.gameObject.AddComponent<CardZoomFx>();
            fx.Aura = aura;
            fx.CardWidth = targetW;
            fx.CardHeight = targetH;
            fx.Rank = rank;
            fx.OnEscape = ClosePreview;
            if(rank>=2) fx.Illuminate(art.Glow());
        }
    }

    internal sealed class PocketLockHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public CanvasGroup Group;
        public float TargetHoverAlpha = 0.62f;
        private bool hovered;

        public void OnPointerEnter(PointerEventData eventData) => hovered = true;
        public void OnPointerExit(PointerEventData eventData) => hovered = false;

        private void OnDisable()
        {
            hovered = false;
            if (Group != null) Group.alpha = 0f;
        }

        private void Update()
        {
            if (Group == null) return;
            float target = hovered ? TargetHoverAlpha : 0f;
            if (Mathf.Abs(Group.alpha - target) > 0.004f)
                Group.alpha = Mathf.MoveTowards(Group.alpha, target, Time.unscaledDeltaTime * 7f);
            else
                Group.alpha = target;
        }
    }

    internal sealed class CardZoomFx : MonoBehaviour
    {
        public RawImage Aura;
        public float CardWidth, CardHeight;
        public int Rank;
        public Action OnEscape;
        private float age;
        private static readonly Color[] Lights = {
            RGB(0xdcecff), RGB(0xdcecff), RGB(0x63dfff), RGB(0xad62ff),
            RGB(0x38f2e6), RGB(0xff972b), White, RGB(0xffd324)
        };
        RawImage[] sparks,halo;

        public void Illuminate(Texture2D glow)
        {
            // Allocate once per open zoom, never in the album's small sleeves.
            RawImage Soft(Transform parent,float w,float h)
            {
                var light=Node(parent,0,0,w,h).gameObject.AddComponent<RawImage>();
                light.texture=glow;
                light.raycastTarget=false;
                light.color=Color.clear;
                return light;
            }
            int count=new[]{0,0,9,14,19,32,36,24}[Rank];
            sparks=new RawImage[count];
            for(int i=0;i<count;i++)
            {
                var pt=sparks[i]=Soft(transform,1,1);
                if(Rank==3)
                {
                    var cross=Soft(pt.transform,1,1);
                    cross.rectTransform.anchorMin=cross.rectTransform.anchorMax=new Vector2(.5f,.5f);
                    cross.rectTransform.anchoredPosition=Vector2.zero;
                }
            }
            // Overlapping radial light lobes behind the card leave the text untouched.
            // UR uses a tight, restrained etched-gold rim instead of a heavy outer fog.
            halo=new RawImage[18];
            float lobeW = Rank == 7 ? CardWidth * .20f : CardWidth * .53f;
            float lobeH = Rank == 7 ? CardHeight * .14f : CardHeight * .35f;
            float lobeR = Rank == 7 ? .50f : .55f;
            for(int i=0;i<halo.Length;i++)
            {
                float a=i*2*Mathf.PI/halo.Length;
                var glowPoint=halo[i]=Soft(transform.parent,lobeW,lobeH);
                glowPoint.transform.SetSiblingIndex(transform.GetSiblingIndex());
                glowPoint.rectTransform.anchoredPosition=new Vector2(CardWidth*(.5f+lobeR*Mathf.Cos(a)),
                    CardHeight*(-.5f+lobeR*Mathf.Sin(a)));
            }
        }

        void AnimateDust(Color hue)
        {
            float breath=.5f+.5f*Mathf.Sin(age*(Rank==3?3.5f:1.82f));
            for(int i=0;i<halo.Length;i++)
            {
                float phase=i/(float)halo.Length;
                var c=Rank==6?Color.HSVToRGB(Mathf.Repeat(phase+age*.17f,1),.85f,1):hue;
                c.a=(Rank==2?.10f:Rank==7?.085f:.20f)*(.4f+.6f*breath);
                halo[i].color=c;
            }
            float scale=CardHeight/760;
            for(int i=0;i<sparks.Length;i++)
            {
                float seed=i*2.399963f;
                float speed=Rank==2?.077f:Rank==5?.29f:Rank==4?.099f:.14f;
                float t=Mathf.Repeat(i*.618f+age*speed*(.78f+.15f*(i%4)),1);
                float pulse=Mathf.Sin(t*Mathf.PI);
                float flick=.5f+.5f*Mathf.Sin(age*(2.8f+i%4)+seed);
                float side=i%2==0?-1:1;
                float x=.5f+side*(.50f+.082f*Mathf.Sin(seed+age*.84f));
                float y=1.10f-1.20f*t;
                var c=hue;
                float w=scale*(5+i%6), h=w;
                float angle=0,alpha=.9f*pulse;
                if(Rank==3)
                {
                    w=scale*(12+23*flick);h=w*.16f;
                    alpha*=Mathf.Pow(flick,6);
                    var cross=sparks[i].transform.GetChild(0).GetComponent<RawImage>();
                    cross.rectTransform.sizeDelta=new Vector2(h,w);
                    cross.color=new Color(.96f,.84f,1,alpha);
                }
                if(Rank==4)
                {
                    w=h=scale*(15+18*flick);
                    y+=.066f*Mathf.Cos(age*1.2f+seed);
                    x+=.044f*Mathf.Sin(age+seed);
                    alpha*=.68f;
                }
                if(Rank==5) { h*=1.8f; w*=.67f; angle=17*Mathf.Cos(seed+age); }
                if(Rank==6)
                {
                    c=Color.HSVToRGB(Mathf.Repeat(i*.23f+age*.32f,1),.68f,1);
                    angle=45+Mathf.Floor(i%3)*60; w*=.66f; h*=2.6f;
                    alpha*=flick;
                }
                if(Rank==7)
                {
                    c=Color.Lerp(hue,White,flick*.55f);
                    angle=seed*50+age*(45+i%11);
                    if(i%3==0) {w*=.3f+flick;h*=1.65f;}
                    else w=h=scale*(3+i%5);
                    if(i%4==0) { x=t; y=(i%8==0?.01f:.99f)+.05f*Mathf.Sin(seed+age); }
                    alpha*=.55f;
                }
                c.a=alpha;
                var pt=sparks[i];
                pt.color=c;
                pt.rectTransform.anchoredPosition=new Vector2(x*CardWidth,-y*CardHeight);
                pt.rectTransform.localEulerAngles=new Vector3(0,0,angle);
                pt.rectTransform.sizeDelta=new Vector2(w,h);
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                OnEscape?.Invoke();
                return;
            }
            if (Rank < 2) return;
            age += Time.unscaledDeltaTime;
            int idx = Math.Max(0, Math.Min(Lights.Length - 1, Rank));
            Color c = idx == 6 ? Color.HSVToRGB((age * 0.35f) % 1f, 0.72f, 1f) : Lights[idx];
            if(sparks!=null) AnimateDust(c);
            if (Aura != null)
            {
                var a = c;
                a.a = Rank == 7
                    ? 0.07f + 0.04f * Mathf.Sin(4f * age)
                    : 0.22f + 0.12f * Mathf.Sin(4f * age);
                Aura.color = a;
            }

        }
    }
}
