using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static DeepSpaceYGO.CardUI;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        internal const string AlbumKey = "album.unlocked.v1", StoredKey = "album.stored.v1",
            AlbumId = "deep_space_ygo.album", ZoomId = "deep_space_ygo.zoom";
        private readonly StarArt art = new StarArt();
        private Album.Filter filter = new Album.Filter();

        private CardUI zoomOverlay;
        private CardUI activeAlbumUI;
        private Vector2? savedAlbumPos;
        private static readonly string[] Grades = { "全部", "平卡", "银字", "面闪", "金闪", "浮雕", "银碎", "红碎", "金碎" };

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
            {
                var card = ResolveCard(item);
                if (card != null && GeneralHelper.IsItemEffectivelyOwned(item))
                    for (int i = 0; i < item.unitCount; i++) yield return card;
            }
        }

        private long BinderTotal=>album?.Total(pool,market,league) ?? 0;
        private TextMeshProUGUI totalLabel;

        internal void SaveAlbumState()
        {
            if (opened != null) opened.Commit();
            ModHelper.SetModData(id, AlbumKey, discovery.Save());
            if(totalLabel!=null) totalLabel.text=Album.ValueLabel(BinderTotal);
        }

        private HashSet<string> Remember(IEnumerable<Card> cards)
        {
            var added = discovery.Discover(cards);
            if (added.Count > 0) ModHelper.SetModData(id, AlbumKey, discovery.Save());
            return added;
        }

        internal bool StoreCardsIntoBinder(IEnumerable<Card> cards)
        {
            var destination = OpeningBook();
            if (destination == null || cards == null) return false;
            var draw = cards.Where(c => c != null).ToArray();
            if (draw.Length == 0) return true;
            if (!DepositPack(destination, draw, () => true)) return false;
            Remember(draw);
            RefreshOpenAlbum(destination.Book);
            return true;
        }

        internal bool CanDeliverOpening(IEnumerable<Card> cards) => cards != null;

        internal static bool BeginOpeningSettle(ref bool settled)
        {
            if (settled) return false;
            settled = true;
            return true;
        }

        internal static bool HarvestOpening(bool harvested) => harvested;

        // Deliver before the pack leaves inventory. Closing to the bag only moves
        // already delivered cards and never generates a second reward.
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
                destination = null;
                if (canConsume != null && !canConsume()) return false;
            }
            return Delivery.TryPack(draw, placePhysical, consume, destroy);
        }

        private bool DeliverOpening(GameItem pack, Card[] draw, ref BinderStorage destination) =>
            DeliverPack(draw, ref destination, () => Eligible(pack),
                PlacePhysicalCard, () => Consume(pack), item => item.Destroy());

        private void OpeningDelivered(IEnumerable<Card> cards)
        {
            Remember(cards);
            if (opened != null && !opened.Current) opened = BinderStorage.Read(opened.Book);
            RefreshOpenAlbum();
        }

        private void MoveOpeningToBag(BinderStorage receipt, IEnumerable<Card> cards)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (receipt == null || !receipt.Current || !CanAccessBook(receipt.Book) || cards == null)
            {
                watch.Stop();
                LogOpeningTiming("MoveOpeningToBag", watch.ElapsedMilliseconds, "skipped=no-receipt");
                return;
            }
            var staged = new List<GameItem>();
            bool committed = false;
            try
            {
                foreach (var card in cards)
                {
                    if (card != null && receipt.Cards.StoredCount(card) > 0 && PlacePhysicalCard(card, staged))
                        receipt.Cards.TakeOneStored(card);
                }
                committed = CanAccessBook(receipt.Book) && receipt.Commit();
            }
            finally
            {
                if (!committed) foreach (var item in staged) item.Destroy();
            }
            RefreshOpenAlbum(receipt.Book);
            watch.Stop();
            LogOpeningTiming("MoveOpeningToBag", watch.ElapsedMilliseconds,
                $"placed={staged.Count} committed={committed}");
        }

        internal void DeliverSettledCards(IEnumerable<Card> cards) => SettleOpening(cards, false);

        internal void CommitOpening(int session, IEnumerable<Card> cards, bool harvest)
        {
            if (!ClaimOpeningSession(session)) return;
            SettleOpening(cards, harvest);
        }

        internal void SettleOpening(IEnumerable<Card> cards, bool harvest)
        {
            var draw = cards?.Where(c => c != null).ToArray() ?? Array.Empty<Card>();
            if (draw.Length == 0) return;
            if (harvest && StoreCardsIntoBinder(draw))
            {
                RefreshOpenAlbum();
                return;
            }
            var staged = new List<GameItem>();
            foreach (var card in draw)
            {
                if (PlacePhysicalCard(card, staged)) continue;
                if (StoreCardsIntoBinder(new[] { card })) continue;
            }
            Remember(draw);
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
            if (!ValidOpenBook() || !BinderTransfer.Commit(source.Cards,card,slot)) return;
            if (!CanAccessBook(source.Book) || !source.Commit())
            {
                item.Destroy();
                if (opened == source) opened = BinderStorage.Read(source.Book);
                return;
            }
            log.Log($"已从卡册取出 1 张实体卡：{card.Name}（{card.DisplayRarity}，剩余 ×{source.Cards.StoredCount(card)}）");
            RefreshOpenAlbum(source.Book);
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BuyItem))]
        private static class Purchase
        {
            private static void Postfix(GameItem __0)
            {
                var entry = Active;
                if (entry != null && __0?.identifier == Market.Pack && entry.tempTestMode)
                    entry.Refresh(__0, null);
                var card = entry?.ResolveCard(__0);
                if (entry != null && card != null && GeneralHelper.IsItemEffectivelyOwned(__0))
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
            var card = ResolveCard(dragged);
            if (!enabled || dragged == null || card == null) return;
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

        private void OnAlbumClosed()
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

        private const int BookmarksPerPage = 8;
        int spreadPages;
        TextMeshProUGUI filteredLabel,pageLabel;
        int filterMode;
        TMP_InputField albumSearchInput;
        RectTransform bookmarkRailRect;
        int bookmarkPage;

        private void PlayBookmarkSound()
        {
            try { ModHelper.PlaySound(id, "paper"); }
            catch { }
        }

        private void ReleaseSpread()
        {
            if(spread!=null) UnityEngine.Object.Destroy(spread.gameObject);
            pendingFaces.Clear();
            albumEpoch++;
            spread=null;
            bookmarkRailRect=null;
            bookmarkPage=0;
            totalLabel=filteredLabel=pageLabel=null;
            albumSearchInput=null;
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
            filter.Archetype = 0;
            filter.Search = "";
            filter.Page = 0;
            filterMode = 0;
            bookmarkPage = 0;
            if (albumSearchInput != null) albumSearchInput.SetTextWithoutNotify("");
            // ESC goes through StoreUIManager.CloseTopmostEscapeTarget + PaperPanelFocusStamp,
            // not CustomUIManager.closeOnEscape (avoids closing album and trade UI together).
            activeAlbumUI=new CardUI(art,AlbumId,"游戏王卡册",920,630,BeginAlbumWindow(OnAlbumClosed),true,false);
            var background=activeAlbumUI.Body.GetComponent<Image>();
            background.color=RGB(0x15171d);
            background.raycastTarget=true;
            var frame=activeAlbumUI.Window.Rect.GetComponent<Image>();
            if(frame!=null) frame.raycastTarget=true;
        }

        private void ShowAlbum()
        {
            if (!enabled || CustomUIManager.Instance == null || EmporiumEntry.Instance == null) return;
            // OpenBook creates the window first. CustomUIBuilder.GetWindow() hides it,
            // so this refresh must not require IsOpen/IsVisible.
            if (opened == null || activeAlbumUI?.Body == null) return;
            if (!opened.Current) opened = BinderStorage.Read(opened.Book);
            if (!ValidOpenBook()) { CustomUIManager.Instance.CloseWindow(AlbumId); return; }
            if(filter.Sort<0 || filter.Sort>2) filter.Sort=0;
            filter.Archetypes = archetypes;
            if (filter.Archetype < 0 || filter.Archetype > archetypes.Count) filter.Archetype = 0;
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
            spread.SetAsLastSibling();
            var spreadPos = spread.localPosition;
            if (spreadPos.z != 0f) spread.localPosition = new Vector3(spreadPos.x, spreadPos.y, 0f);
            spread.gameObject.SetActive(true);

            if (opened == null || album == null || activeAlbumUI == null) return;
            foreach(var update in updateControls) update();
            if (filter.Archetype > 0)
            {
                var progress = archetypes.Progress(discovery, filter.Archetype);
                bool hasSubFilter = filter.Grade != 0 || filter.Type != 0 || !string.IsNullOrWhiteSpace(filter.Search);
                filteredLabel.text = hasSubFilter
                    ? $"{progress.Name} · 筛选 {rows.Length} 种"
                    : $"{progress.Name}：已收录 {progress.Owned} / {progress.Total} 种";
            }
            else filteredLabel.text=$"筛选 {rows.Length} 种";
            pageLabel.text=$"已收录 {album.Stored.Count} 种 · 第 {filter.Page+1}/{spreadPages} 页";
            totalLabel.text=Album.ValueLabel(BinderTotal);
            pendingFaces.Clear();
            albumEpoch++;
            int epoch=albumEpoch;
            for(int i=0;i<bindPocket.Length;i++)
            {
                int index=filter.Page*bindPocket.Length+i;
                var row=index<rows.Length?rows[index]:null;
                bindPocket[i](row);
                if(row==null || row.Unresolved) continue;
                if(art.FaceFailed(row.Card)) art.RetryFace(row.Card);
                if(!art.FaceLoaded(row.Card)) pendingFaces.Enqueue((epoch,i,row));
            }
            if(activeAlbumUI.Window.IsVisible) return;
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

        internal void RaiseZoomAboveAlbum()
        {
            var zoomRoot = zoomOverlay?.OverlayRoot;
            var zoomCanvas = zoomRoot != null ? zoomRoot.GetComponent<Canvas>() : null;
            if (zoomCanvas == null) return;
            // 16:10 letterbox draws the album on LetterboxDockCamera (depth 200).
            // A paper-layer zoom stays on LetterboxUICamera (depth 100) and falls behind the album.
            var albumRect = activeAlbumUI?.Window?.Rect;
            var albumCanvas = albumRect != null ? CardUI.EffectiveCanvas(albumRect) : null;
            var albumRoot = albumCanvas != null ? albumCanvas.rootCanvas : null;
            if (albumRoot != null && zoomRoot.transform.parent != albumRoot.transform)
            {
                zoomRoot.transform.SetParent(albumRoot.transform, false);
                var rt = (RectTransform)zoomRoot.transform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                rt.localScale = Vector3.one;
            }
            var zoomRt = (RectTransform)zoomRoot.transform;
            zoomRt.localPosition = new Vector3(zoomRt.localPosition.x, zoomRt.localPosition.y, 0f);
            int top = albumRoot != null ? albumRoot.sortingOrder : 880;
            if (albumCanvas != null) top = Math.Max(top, albumCanvas.sortingOrder);
            if (albumRect != null)
            {
                foreach (var canvas in albumRect.GetComponentsInParent<Canvas>(true))
                    if (canvas != null && canvas != zoomCanvas) top = Math.Max(top, canvas.sortingOrder);
                foreach (var canvas in albumRect.GetComponentsInChildren<Canvas>(true))
                    if (canvas != null && canvas != zoomCanvas) top = Math.Max(top, canvas.sortingOrder);
            }
            zoomCanvas.overrideSorting = true;
            if (albumRoot != null)
            {
                zoomCanvas.sortingLayerID = albumRoot.sortingLayerID;
                zoomCanvas.renderMode = albumRoot.renderMode;
                zoomCanvas.worldCamera = albumRoot.worldCamera;
                zoomCanvas.planeDistance = albumRoot.planeDistance;
            }
            if (zoomCanvas.sortingOrder <= top) zoomCanvas.sortingOrder = top + 20;
            zoomRoot.transform.SetAsLastSibling();
        }

        private void BuildSpread(CardUI ui)
        {
            var p=spread;
            var leather=Node(p,0,0,920,630).gameObject.AddComponent<RawImage>();
            leather.texture=art.Spread();
            leather.color=leather.texture!=null?White:Color.clear;
            leather.raycastTarget=false;
            void Refresh() { filter.Page=0; ShowAlbum(); }
            void Chip(Transform parent,string text,float x,float w,float fontSize,Func<bool> selected,Action action)
            {
                var b=Box(parent,x,13,w,25,Color.clear);
                Click(b,action);
                var label=ui.Text(b.transform,text,0,0,w,25,fontSize,White,TextAlignmentOptions.Center,true);
                label.enableWordWrapping=false;
                label.overflowMode=TextOverflowModes.Overflow;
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
            string[] sorts={"默认","稀有度","价值"};
            int k=0;
            foreach(int sort in new[]{1,2,0})
                Chip(p,sorts[sort],55+64*k++,60,14,()=>filter.Sort==sort,()=>{filter.Sort=sort;Refresh();});

            // Left-page live card-name search box (x=251..445, strictly left of spine x=460).
            var searchFrame=Box(p,251,13,194,25,new Color(.36f,.40f,.48f,.78f));
            var searchBg=Box(searchFrame.transform,1,1,192,23,new Color(.08f,.09f,.12f,.94f));
            var viewport=Node(searchBg.transform,6,0,164,23);
            viewport.gameObject.AddComponent<RectMask2D>();
            var inputText=ui.Text(viewport,"",0,0,164,23,13,White,TextAlignmentOptions.MidlineLeft);
            inputText.enableWordWrapping=false;
            var placeholderText=ui.Text(viewport,"搜索卡名...",0,0,164,23,13,new Color(.65f,.68f,.74f,.65f),TextAlignmentOptions.MidlineLeft);
            placeholderText.enableWordWrapping=false;
            var input=searchBg.gameObject.AddComponent<TMP_InputField>();
            input.textViewport=viewport;
            input.textComponent=inputText;
            input.placeholder=placeholderText;
            input.pointSize=13;
            input.richText=true;
            input.caretColor=Gold;
            input.selectionColor=new Color(.84f,.73f,.53f,.32f);
            input.characterLimit=32;
            input.SetTextWithoutNotify(filter.Search??"");
            input.onValueChanged.AddListener(v=>{ filter.Search=v??""; Refresh(); });
            albumSearchInput=input;
            var clearBtn=Box(searchBg.transform,172,2,18,19,Color.clear);
            var clearLabel=ui.Text(clearBtn.transform,"×",0,0,18,19,14,new Color(.75f,.78f,.84f,.85f),TextAlignmentOptions.Center,true);
            clearLabel.raycastTarget=false;
            Click(clearBtn,()=>{ input.text=""; });
            updateControls.Add(()=>{ clearBtn.gameObject.SetActive(!string.IsNullOrEmpty(filter.Search)); });

            // Right-page mode toggle button (x=474..502, strictly right of spine x=460).
            var modeBtn=Box(p,474,13,28,25,new Color(.86f,.72f,.5f,.13f));
            var modeIcon=new Image[6];
            Image Seg(float sx,float sy,float sw,float sh,float rot=0f)
            {
                var im=Box(modeBtn.transform,sx,sy,sw,sh,Gold);
                im.raycastTarget=false;
                if(rot!=0f) im.rectTransform.localEulerAngles=new Vector3(0,0,rot);
                return im;
            }
            modeIcon[0]=Seg(6,8,15,2);
            modeIcon[1]=Seg(16,5.5f,6,2,-45f);
            modeIcon[2]=Seg(16,10.5f,6,2,45f);
            modeIcon[3]=Seg(7,15,15,2);
            modeIcon[4]=Seg(6,12.5f,6,2,45f);
            modeIcon[5]=Seg(6,17.5f,6,2,-45f);
            var modeTt=modeBtn.gameObject.AddComponent<CustomUITooltipTrigger>();
            modeTt.tooltipText="当前：稀有度（点击切换到卡牌类型）";
            Click(modeBtn,()=>{ filterMode=(filterMode+1)%2; ShowAlbum(); });

            // Rarity filter bar: 9 chips * 41px + 8 * 3px = 393px -> x=506..899 (within right page 474..902).
            var rarityGroup=Node(p,0,0,920,44).gameObject;
            k=0;
            foreach(int g in new[]{0,8,7,6,5,4,3,2,1})
                Chip(rarityGroup.transform,Grades[g],506+44*k++,41,12,()=>filter.Grade==g,()=>{filter.Grade=g;Refresh();});

            // Card-type filter bar: 11 chips * 34px + 10 * 2px = 394px -> x=506..900 (within right page 474..902).
            var typeGroup=Node(p,0,0,920,44).gameObject;
            for(int t=0;t<Album.Filter.Types.Length;t++)
            {
                int typeIdx=t;
                Chip(typeGroup.transform,Album.Filter.Types[typeIdx],506+36*typeIdx,34,11,()=>filter.Type==typeIdx,()=>{filter.Type=typeIdx;Refresh();});
            }

            updateControls.Add(()=>{
                modeTt.tooltipText=filterMode==0?"当前：稀有度（点击切换到卡牌类型）":
                    "当前：卡牌类型（点击切换到稀有度）";
                modeBtn.color=filterMode==1?new Color(.42f,.64f,.88f,.24f):new Color(.86f,.72f,.5f,.13f);
                var ic=filterMode==1?RGB(0x9ed4ff):Gold;
                foreach(var seg in modeIcon) seg.color=ic;
                rarityGroup.SetActive(filterMode==0);
                typeGroup.SetActive(filterMode==1);
            });
            BuildBookmarkRail(ui,Refresh);
            Arrow(16,284,false,-1,()=>{filter.Page--;ShowAlbum();});
            Arrow(874,284,false,1,()=>{filter.Page++;ShowAlbum();});
            filteredLabel=ui.Text(p,"",22,595,214,26,14,White);
            filteredLabel.enableAutoSizing=true;
            filteredLabel.fontSizeMin=10;
            filteredLabel.fontSizeMax=14;
            filteredLabel.enableWordWrapping=false;
            totalLabel=ui.Text(p,"",240,595,440,26,15,Gold,TextAlignmentOptions.Center,true);
            totalLabel.enableAutoSizing=true;
            totalLabel.fontSizeMin=10;
            totalLabel.fontSizeMax=15;
            totalLabel.enableWordWrapping=false;
            pageLabel=ui.Text(p,"",688,595,209,26,14,White,TextAlignmentOptions.MidlineRight);
            for(int i=0;i<bindPocket.Length;i++) bindPocket[i]=BuildPocket(ui,i);
        }

        private void BuildBookmarkRail(CardUI ui, Action refresh)
        {
            // Mount outside the left binder frame (window left edge at x=-20; tabs embed 4px to x=-16).
            bookmarkRailRect = Node(spread, -148, 26, 132, 578);
            bookmarkRailRect.SetAsFirstSibling();

            AlbumBookmarkTab CreateTab(float localY, float height, Action onClick, bool withArt)
            {
                var rt = Node(bookmarkRailRect, 14, localY, 118, height);
                var bg = rt.gameObject.AddComponent<Image>();
                bg.sprite = BookmarkSprites.Fill;
                bg.type = Image.Type.Sliced;
                Click(bg, onClick);
                rt.gameObject.AddComponent<RectMask2D>();

                Image artImage = null;
                if (withArt)
                {
                    var artRt = (RectTransform)new GameObject("Art", typeof(RectTransform)).transform;
                    artRt.SetParent(rt, false);
                    // 108x108 art is 2x of a 54px bookmark; 52x52 keeps the square inside the 54px tab.
                    artRt.anchorMin = artRt.anchorMax = new Vector2(1f, 0.5f);
                    artRt.pivot = new Vector2(1f, 0.5f);
                    artRt.sizeDelta = new Vector2(52f, 52f);
                    artRt.anchoredPosition = new Vector2(-1f, 0f);
                    artImage = artRt.gameObject.AddComponent<Image>();
                    artImage.type = Image.Type.Simple;
                    artImage.raycastTarget = false;
                    artImage.preserveAspect = true;
                    artImage.enabled = false;
                }

                var borderRt = (RectTransform)new GameObject("Border", typeof(RectTransform)).transform;
                borderRt.SetParent(rt, false);
                borderRt.anchorMin = Vector2.zero;
                borderRt.anchorMax = Vector2.one;
                borderRt.offsetMin = Vector2.zero;
                borderRt.offsetMax = Vector2.zero;
                var border = borderRt.gameObject.AddComponent<Image>();
                border.sprite = BookmarkSprites.Border;
                border.type = Image.Type.Sliced;
                border.raycastTarget = false;

                bool compact = height <= 50f;
                var title = ui.Text(rt, "", 10, compact ? 4 : 5, 98, compact ? 20 : 22, 13, White, TextAlignmentOptions.MidlineLeft, true);
                title.enableAutoSizing = true;
                title.fontSizeMin = 9;
                title.fontSizeMax = 13;
                title.enableWordWrapping = false;
                title.overflowMode = TextOverflowModes.Ellipsis;

                var count = ui.Text(rt, "", 10, compact ? 24 : 27, 98, 18, 11, Muted, TextAlignmentOptions.MidlineLeft, false);
                count.enableWordWrapping = false;

                var barBg = Box(rt, 10, height - 5f, 98, 2, Color.clear);
                var barFillRt = (RectTransform)new GameObject("BarFill", typeof(RectTransform)).transform;
                barFillRt.SetParent(barBg.transform, false);
                barFillRt.anchorMin = Vector2.zero;
                barFillRt.anchorMax = new Vector2(0f, 1f);
                barFillRt.offsetMin = Vector2.zero;
                barFillRt.offsetMax = Vector2.zero;
                var barFill = barFillRt.gameObject.AddComponent<Image>();
                barFill.raycastTarget = false;

                var tab = rt.gameObject.AddComponent<AlbumBookmarkTab>();
                tab.Target = rt;
                tab.Bg = bg;
                tab.Art = artImage;
                tab.Border = border;
                tab.TitleText = title;
                tab.CountText = count;
                tab.BarBg = barBg;
                tab.BarFill = barFill;
                tab.SetBaseX(rt.anchoredPosition.x);
                return tab;
            }

            var allTab = CreateTab(4, 50, () => { filter.Archetype = 0; PlayBookmarkSound(); refresh(); }, false);
            var slotTabs = new AlbumBookmarkTab[BookmarksPerPage];
            var slotArch = new int[BookmarksPerPage];
            for (int i = 0; i < BookmarksPerPage; i++)
            {
                int slotIdx = i;
                slotTabs[i] = CreateTab(60 + i * 59, 54, () =>
                {
                    int target = slotArch[slotIdx];
                    if (target <= 0) return;
                    filter.Archetype = target;
                    PlayBookmarkSound();
                    refresh();
                }, true);
            }

            // Bottom pager controls at spread y=562..592 (local y=536..566), aligned with tab body x=14..132.
            var pagerRoot = Node(bookmarkRailRect, 14, 536, 118, 30);
            Image PagerBtn(float x, int dir, Action onClick)
            {
                var rt = Node(pagerRoot, x, 1, 32, 28);
                var bg = rt.gameObject.AddComponent<Image>();
                bg.sprite = BookmarkSprites.Pill;
                bg.type = Image.Type.Sliced;
                bg.color = new Color32(0x25, 0x29, 0x32, 235);
                Click(bg, onClick);
                foreach (int sign in new[] { -1, 1 })
                {
                    float cx = 16f + sign * 3.2f;
                    float cy = 14f;
                    Box(rt, cx - 4.5f, cy - 1f, 9f, 2f, Gold).rectTransform.localEulerAngles =
                        new Vector3(0f, 0f, 45f * dir * sign);
                }
                return bg;
            }
            var prevBtn = PagerBtn(0, -1, () =>
            {
                int pages = Math.Max(1, (archetypes.Count + BookmarksPerPage - 1) / BookmarksPerPage);
                bookmarkPage = (bookmarkPage - 1 + pages) % pages;
                PlayBookmarkSound();
                ShowAlbum();
            });
            var pagerLabel = ui.Text(pagerRoot, "1/1", 36, 1, 46, 28, 12, RGB(0xEDE6D6), TextAlignmentOptions.Center, true);
            pagerLabel.enableWordWrapping = false;
            var nextBtn = PagerBtn(86, 1, () =>
            {
                int pages = Math.Max(1, (archetypes.Count + BookmarksPerPage - 1) / BookmarksPerPage);
                bookmarkPage = (bookmarkPage + 1) % pages;
                PlayBookmarkSound();
                ShowAlbum();
            });

            updateControls.Add(() =>
            {
                int count = archetypes.Count;
                bookmarkRailRect.gameObject.SetActive(count > 0);
                if (count <= 0) return;
                int totalPages = Math.Max(1, (count + BookmarksPerPage - 1) / BookmarksPerPage);
                bookmarkPage = Math.Max(0, Math.Min(bookmarkPage, totalPages - 1));
                allTab.ApplyState("全部", discovery.Known.Count, pool.Count, filter.Archetype == 0);
                int start = bookmarkPage * BookmarksPerPage;
                for (int i = 0; i < BookmarksPerPage; i++)
                {
                    int archNum = start + i + 1;
                    bool visible = archNum <= count;
                    slotTabs[i].gameObject.SetActive(visible);
                    if (!visible)
                    {
                        slotArch[i] = 0;
                        continue;
                    }
                    slotArch[i] = archNum;
                    var prog = archetypes.Progress(discovery, archNum);
                    string archId = archetypes.IdAt(archNum);
                    slotTabs[i].SetArt(art.BookmarkSprite(archId, false), art.BookmarkSprite(archId, true));
                    slotTabs[i].ApplyState(prog.Name, prog.Owned, prog.Total, filter.Archetype == archNum);
                }
                bool showPager = totalPages > 1;
                pagerRoot.gameObject.SetActive(showPager);
                if (showPager)
                {
                    pagerLabel.text = $"{bookmarkPage + 1}/{totalPages}";
                    prevBtn.gameObject.SetActive(true);
                    nextBtn.gameObject.SetActive(true);
                }
            });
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
            var face=rect.gameObject.AddComponent<RawImage>();
            var missing=ui.Text(rect,"",6,16,w-12,h-32,13,Muted,TextAlignmentOptions.Center);
            // Pocket art, tooltip, and click identity are rebound together. Tilt uses the shared card host.
            aura.color=Color.clear;
            aura.gameObject.SetActive(false);
            Box(rect,2,1,w-4,1,new Color(1,1,1,.17f));
            Box(rect,1,1,1,h-2,new Color(1,1,1,.09f));
            var badgeRoot=Node(rect,0,0,w,h);
            var countBg=Box(badgeRoot,w-44,h-22,42,20,new Color(.04f,.07f,.12f,.78f));
            countBg.raycastTarget=false;
            var count=ui.Text(badgeRoot,"",w-44,h-22,40,20,12,White,TextAlignmentOptions.MidlineRight,true);
            count.raycastTarget=false;
            var tt=rect.gameObject.AddComponent<CustomUITooltipTrigger>();
            var drag=rect.gameObject.AddComponent<BinderCardDragHandler>();
                drag.OnExtractOne=ExtractOneFromBinder;
            drag.OnClickZoom=ShowCardZoom;
            string boundKey=null;
            return row=>{
                root.gameObject.SetActive(row!=null);
                if(row==null)
                {
                    YgoFoilFx.ReleaseCard(rect);
                    face.texture=null;
                    face.material=null;
                    missing.text="";
                    count.text="";
                    tt.tooltipText="";
                    drag.Card=null;
                    drag.Count=0;
                    drag.Picture=null;
                    boundKey=null;
                    rect.localEulerAngles=Vector3.zero;
                    return;
                }
                drag.BinderRect=activeAlbumUI.Window.Rect;
                string key=row.StorageKey ?? Album.PrintKey(row.Card);
                Texture2D picture=null;
                if(!row.Unresolved && art.FaceLoaded(row.Card)) picture=art.Picture(row.Card);
                var back=picture==null ? art.CardBack() : null;
                var shown=picture??back;
                var host=rect.GetComponent<YgoFoilHost>();
                bool showing=picture!=null && (face.texture==picture || (host!=null && host.OwnsSource(picture)));
                if(boundKey==key && showing)
                {
                    count.text="×"+row.Count;
                    tt.tooltipText=row.TooltipText();
                    drag.Card=row.Unresolved?null:row.Card;
                    drag.Count=row.Count;
                    drag.Picture=picture;
                    return;
                }
                YgoFoilFx.ReleaseCard(rect);
                rect.localEulerAngles=Vector3.zero;
                var cardPos=rect.localPosition;
                if(cardPos.z!=0f) rect.localPosition=new Vector3(cardPos.x,cardPos.y,0f);
                face.material=null;
                face.texture=shown;
                face.color=shown!=null?White:Ink;
                if(row.Unresolved) missing.text=row.FailureReason ?? "无法解析";
                else if(picture==null) missing.text=art.FaceFailed(row.Card) ? "卡图加载失败" : "";
                else missing.text="";
                int rank=CardPool.Rank(row.Card);
                if (!row.Unresolved && picture!=null && rank >= 2) YgoFoilFx.ApplyFoil(rect, rank, w, h, enableTilt: true, finishType: (int)row.Card.Print);
                else if(!row.Unresolved && picture!=null)
                {
                    YgoFoilFx.AttachStatic(rect,rank,w,h);
                    YgoFoilFx.AttachTilt(rect,w,h);
                }
                badgeRoot.SetAsLastSibling();
                count.text="×"+row.Count;
                tt.tooltipText=row.TooltipText();
                drag.Card=row.Unresolved?null:row.Card;
                drag.Count=row.Count;
                drag.Picture=picture;
                boundKey=key;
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
            var rootRt = (RectTransform)zoomOverlay.OverlayRoot.transform;
            // The click that opens zoom also brings the album forward. Keep the zoom canvas above it.
            RaiseZoomAboveAlbum();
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
                aura = Node(p, -targetW * 0.18f, -targetH * 0.14f, targetW * 1.36f, targetH * 1.28f).gameObject.AddComponent<RawImage>();
                aura.texture = art.Glow();
                aura.raycastTarget = false;
                aura.color = Color.clear;
            }

            // Pure borderless card art ONLY (no solid rarity rectangle frame, no title bar, no close bar)
            var cardRect = Node(p, 0, 0, targetW, targetH);
            if (rank == 0)
            {
                cardRect.pivot = new Vector2(0.5f, 0.5f);
                cardRect.anchoredPosition = new Vector2(targetW * 0.5f, -targetH * 0.5f);
            }
            if (picture != null)
            {
                var raw = cardRect.gameObject.AddComponent<RawImage>();
                raw.texture = picture;
                raw.raycastTarget = true;
            }
            else
            {
                var fallback = cardRect.gameObject.AddComponent<Image>();
                fallback.color = Ink;
                fallback.raycastTarget = true;
                zoomOverlay.Text(cardRect, card.Name, 16, 20, targetW - 32, targetH - 40, 22, White, TextAlignmentOptions.Center, true);
            }

            // No time-driven diagonal glint band — foil craft is YgoFoilFx / shader + tilt only.
            var fx = cardRect.gameObject.AddComponent<CardZoomFx>();
            fx.Aura = aura;
            fx.Glint = null;
            fx.CardWidth = targetW;
            fx.CardHeight = targetH;
            fx.Rank = rank;
            fx.OnEscape = ClosePreview;
            if(rank>=2) fx.Illuminate(art.Glow());
            // Same rigid tilt for every rarity. Foil craft stays on Rank 1 and above.
            YgoFoilFx.ApplyFoil(cardRect, rank, targetW, targetH, enableTilt: true, finishType: (int)card.Print);
        }
    }

    internal sealed class CardZoomFx : MonoBehaviour
    {
        public RawImage Aura;
        public Image Glint;
        public float CardWidth, CardHeight;
        public int Rank;
        public Action OnEscape;
        private float age;
        private static readonly Color[] Lights = {
            RGB(0xdcecff), RGB(0xdcecff), RGB(0x63dfff), RGB(0xf0c85a),
            RGB(0xd4a056), RGB(0xd7e4f4), White, RGB(0xffd324)
        };
        RawImage[] sparks,halo;
        RawImage wash;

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
            int count=new[]{0,0,9,14,19,32,36,68}[Rank];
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
            halo=new RawImage[Rank==7?36:18];
            for(int i=0;i<halo.Length;i++)
            {
                float a=i*2*Mathf.PI/halo.Length;
                var glowPoint=halo[i]=Soft(transform.parent,CardWidth*.53f,CardHeight*.35f);
                glowPoint.transform.SetSiblingIndex(transform.GetSiblingIndex());
                glowPoint.rectTransform.anchoredPosition=new Vector2(CardWidth*(.5f+.55f*Mathf.Cos(a)),
                    CardHeight*(-.5f+.55f*Mathf.Sin(a)));
            }
            if(Rank==7)
            {
                wash=Soft(transform,CardWidth,CardHeight);
                wash.rectTransform.anchoredPosition=new Vector2(CardWidth*.5f,-CardHeight*.5f);
            }
        }

        void AnimateDust(Color hue)
        {
            float breath=.5f+.5f*Mathf.Sin(age*(Rank==3?3.5f:1.82f));
            for(int i=0;i<halo.Length;i++)
            {
                float phase=i/(float)halo.Length;
                var c=Rank==6?Color.Lerp(RGB(0xb91c1c), RGB(0xdbe4ee), 0.22f+0.18f*Mathf.Sin(phase*6.28f+age)):hue;
                c.a=(Rank==2?.10f:Rank==7?.27f:.20f)*(.4f+.6f*breath);
                halo[i].color=c;
            }
            if(wash!=null) wash.color=new Color(1,.92f,.48f,.065f*breath);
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
                    cross.color=new Color(1f,.86f,.38f,alpha);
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
                    c=Color.Lerp(RGB(0xd31f28), RGB(0xe8eef5), (i%3==0)?0.72f:0.18f);
                    angle=45+Mathf.Floor(i%3)*60; w*=.66f; h*=2.6f;
                    alpha*=flick;
                }
                if(Rank==7)
                {
                    c=Color.Lerp(hue,White,flick*.77f);
                    angle=seed*50+age*(45+i%11);
                    if(i%3==0) {w*=.3f+flick;h*=1.85f;}
                    else w=h=scale*(3+i%6);
                    if(i%4==0) { x=t; y=(i%8==0?.01f:.99f)+.07f*Mathf.Sin(seed+age); }
                }
                c.a=alpha;
                var pt=sparks[i];
                pt.color=c;
                pt.rectTransform.anchoredPosition=new Vector2(x*CardWidth,-y*CardHeight);
                pt.rectTransform.localEulerAngles=new Vector3(0,0,angle);
                pt.rectTransform.sizeDelta=new Vector2(w,h);
            }
        }

        private void LateUpdate()
        {
            Entry.Active?.RaiseZoomAboveAlbum();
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
            Color c = Rank == 6
                ? Color.Lerp(RGB(0xc41e24), RGB(0xe8eef6), 0.28f + 0.22f * Mathf.Sin(age * 1.4f))
                : Lights[idx];
            if(sparks!=null) AnimateDust(c);
            if (Aura != null)
            {
                var a = c;
                a.a = 0.22f + 0.12f * Mathf.Sin(4f * age);
                Aura.color = a;
            }
            // Former L→R auto-sweep lived here (Glint.anchoredPosition += age * span).
            // Glint is no longer created; foil highlights come from TextureDriven shader + tilt.
            if (Glint != null)
            {
                Glint.color = Color.clear;
                Glint.enabled = false;
            }
        }
    }
}
