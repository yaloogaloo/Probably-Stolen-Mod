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
        private const string AlbumKey = "album.unlocked.v1", StoredKey = "album.stored.v1",
            AlbumId = "deep_space_ygo.album", ZoomId = "deep_space_ygo.zoom";
        private readonly Album album = new Album();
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
                if (item?.identifier != null && catalog.TryGetValue(item.identifier, out var card) && card != null &&
                    item.parentInventory != EmporiumEntry.Instance.trashInvElement && GeneralHelper.IsItemEffectivelyOwned(item))
                    for (int i = 0; i < item.unitCount; i++) yield return card;
        }

        private long BinderTotal=>album.Total(pool,market,league);
        private TextMeshProUGUI totalLabel;

        internal void SaveAlbumState()
        {
            ModHelper.SetModData(id, AlbumKey, album.Save());
            ModHelper.SetModData(id, StoredKey, album.SaveStored());
            if(totalLabel!=null) totalLabel.text=Album.ValueLabel(BinderTotal);
        }

        private HashSet<string> Remember(IEnumerable<Card> cards)
        {
            var added = album.Discover(cards);
            if (added.Count > 0) ModHelper.SetModData(id, AlbumKey, album.Save());
            return added;
        }

        internal HashSet<string> StoreCardsIntoBinder(IEnumerable<Card> cards)
        {
            var fresh = new HashSet<string>();
            foreach (var card in cards)
            {
                if (card == null) continue;
                if (!album.Known.Contains(card.Id)) fresh.Add(card.Id);
                album.AddStored(card.Id, 1);
            }
            SaveAlbumState();
            if(activeAlbumUI?.Body!=null && CustomUIManager.Instance?.IsOpen(AlbumId)==true) ShowAlbum();
            return fresh;
        }

        private void LoadAlbum()
        {
            album.Restore(ModHelper.GetModData(id, AlbumKey, ""));
            album.RestoreStored(ModHelper.GetModData(id, StoredKey, ""));
            Remember(Holdings());
        }

        private void ExtractOneFromBinder(Card card, SlotMarker slot)
        {
            if(!BinderTransfer.Commit(album,card,slot)) return;
            SaveAlbumState();
            log.Log($"已从卡册取出 1 张实体卡：{card.Name}（剩余 ×{album.StoredCount(card.Id)}）");
            if (CustomUIManager.Instance != null && CustomUIManager.Instance.IsOpen(AlbumId))
                ShowAlbum();
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BuyItem))]
        private static class Purchase
        {
            private static void Postfix(GameItem __0)
            {
                var entry = Active;
                if (entry != null && __0?.identifier == Market.Pack && entry.tempTestMode)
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
            int count = Math.Max(1, dragged.unitCount);
            album.AddStored(card.Id, count);
            SaveAlbumState();
            dragged.Destroy();
            log.Log($"已直接拖入卡册页面：{card.Name} ×{count}（册内共 ×{album.StoredCount(card.Id)}）");
            ShowAlbum();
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
        readonly Queue<(int slot,Album.Row row)> pendingFaces=new Queue<(int,Album.Row)>(Album.Filter.PageSize);
        private void LoadNextPocket()
        {
            if(pendingFaces.Count==0 || activeAlbumUI?.Body==null || spread==null) return;
            var next=pendingFaces.Dequeue();
            bindPocket[next.slot](next.row);
        }

        int spreadPages;
        TextMeshProUGUI filteredLabel,pageLabel;

        private void ReleaseSpread()
        {
            if(spread!=null) UnityEngine.Object.Destroy(spread.gameObject);
            pendingFaces.Clear();
            spread=null;
            totalLabel=filteredLabel=pageLabel=null;
            updateControls.Clear();
            Array.Clear(bindPocket,0,bindPocket.Length);
        }

        private void ShowAlbum()
        {
            if (!enabled || CustomUIManager.Instance == null || EmporiumEntry.Instance == null) return;
            if(filter.Sort<0 || filter.Sort>2) filter.Sort=0;
            bool opening=activeAlbumUI?.Body==null || !CustomUIManager.Instance.IsOpen(AlbumId);
            if (opening)
            {
                if (album.Stored.Count == 0 && PlayerStore.HasInstance) LoadAlbum();
                filter.Grade = 0;
                filter.Page = 0;
            }
            var rows=album.View(pool,market,league,filter);
            spreadPages=Math.Max(1,(rows.Length+Album.Filter.PageSize-1)/Album.Filter.PageSize);
            filter.Page=Math.Min(filter.Page,spreadPages-1);
            if(opening)
            {
                // ESC goes through StoreUIManager.CloseTopmostEscapeTarget + PaperPanelFocusStamp,
                // not CustomUIManager.closeOnEscape (avoids closing album and trade UI together).
                activeAlbumUI=new CardUI(art,AlbumId,"游戏王卡册",920,630,OnAlbumClosed,true,false);
                var background=activeAlbumUI.Body.GetComponent<Image>();
                background.color=RGB(0x15171d);
                background.raycastTarget=true;
                var frame=activeAlbumUI.Window.Rect.GetComponent<Image>();
                if(frame!=null) frame.raycastTarget=true;
            }
            if(spread==null)
            {
                updateControls.Clear();
                spread=Node(activeAlbumUI.Body,0,0,920,630);
                BuildSpread(activeAlbumUI);
            }
            else if(opening) spread.SetParent(activeAlbumUI.Body,false);

            foreach(var update in updateControls) update();
            filteredLabel.text=$"筛选 {rows.Length} 种";
            pageLabel.text=$"已收录 {album.Stored.Count} 种 · 第 {filter.Page+1}/{spreadPages} 页";
            totalLabel.text=Album.ValueLabel(BinderTotal);
            pendingFaces.Clear();
            for(int i=0;i<bindPocket.Length;i++)
            {
                int index=filter.Page*bindPocket.Length+i;
                var row=index<rows.Length?rows[index]:null;
                if(row!=null && !art.HasFace(row.Card))
                {
                    pendingFaces.Enqueue((i,row));
                    row=null;
                }
                bindPocket[i](row);
            }
            if(!opening) return;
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
            void Chip(string text,float x,float w,Func<bool> selected,Action action)
            {
                var b=Box(p,x,13,w,25,Color.clear);
                Click(b,action);
                var label=ui.Text(b.transform,text,0,0,w,25,14,White,TextAlignmentOptions.Center,true);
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
                Chip(sorts[sort],55+64*k++,60,()=>filter.Sort==sort,()=>{filter.Sort=sort;Refresh();});
            k=0;
            // Two-character Chinese labels need wider chips than the old letter codes.
            foreach(int g in new[]{0,8,7,6,5,4,3,2,1})
                Chip(Grades[g],392+56*k++,52,()=>filter.Grade==g,()=>{filter.Grade=g;Refresh();});
            Arrow(16,284,false,-1,()=>{filter.Page--;ShowAlbum();});
            Arrow(874,284,false,1,()=>{filter.Page++;ShowAlbum();});
            filteredLabel=ui.Text(p,"",22,595,166,26,14,White);
            totalLabel=ui.Text(p,"",240,595,440,26,15,Gold,TextAlignmentOptions.Center,true);
            totalLabel.enableAutoSizing=true;
            totalLabel.fontSizeMin=10;
            totalLabel.fontSizeMax=15;
            totalLabel.enableWordWrapping=false;
            pageLabel=ui.Text(p,"",688,595,209,26,14,White,TextAlignmentOptions.MidlineRight);
            for(int i=0;i<bindPocket.Length;i++) bindPocket[i]=BuildPocket(ui,i);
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
            // List sleeves: static foil only — never CardZoomFx / tilt / sheen Update.
            aura.color=Color.clear;
            aura.gameObject.SetActive(false);
            Box(rect,2,1,w-4,1,new Color(1,1,1,.17f));
            Box(rect,1,1,1,h-2,new Color(1,1,1,.09f));
            Box(rect,w-44,h-22,42,20,new Color(.04f,.07f,.12f,.78f));
            var count=ui.Text(rect,"",w-44,h-22,40,20,12,White,TextAlignmentOptions.MidlineRight,true);
            var tt=rect.gameObject.AddComponent<CustomUITooltipTrigger>();
            var drag=rect.gameObject.AddComponent<BinderCardDragHandler>();
            drag.OnExtractOne=ExtractOneFromBinder;
            drag.OnClickZoom=ShowCardZoom;
            Album.Row last=null;
            return row=>{
                root.gameObject.SetActive(row!=null);
                if(row==null) return;
                drag.BinderRect=activeAlbumUI.Window.Rect;
                if(last==row) return;
                face.sprite=art.FaceSprite(row.Card);
                face.color=face.sprite!=null?White:Ink;
                missing.text=face.sprite!=null?"":row.Card.Name;
                int rank=CardPool.Rank(row.Card);
                YgoFoilFx.AttachStatic(rect,rank,w,h);
                count.text="×"+row.Count;
                tt.tooltipText=row.TooltipText();
                drag.Card=row.Card;
                drag.Count=row.Count;
                drag.Picture=face.sprite!=null?face.sprite.texture:null;
                last=row;
            };
        }

        internal void ShowCardZoom(Card card)
        {
            if (card == null || CustomUIManager.Instance == null) return;
            ClosePreview();
            zoomOverlay = CardUI.CreateOverlay(art, "TCG_ZoomOverlay", 520, 740, 880, 0.72f, () => zoomOverlay = null, ClosePreview);
            if (zoomOverlay == null) return;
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
                aura = Node(p, -targetW * 0.18f, -targetH * 0.14f, targetW * 1.36f, targetH * 1.28f).gameObject.AddComponent<RawImage>();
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
            }
            else
            {
                var fallback = cardRect.gameObject.AddComponent<Image>();
                fallback.color = Ink;
                fallback.raycastTarget = true;
                zoomOverlay.Text(cardRect, card.Name, 16, 20, targetW - 32, targetH - 40, 22, White, TextAlignmentOptions.Center, true);
            }

            var mask = Node(cardRect, 0, 0, targetW, targetH);
            mask.gameObject.AddComponent<RectMask2D>();
            var glint = Box(mask, -targetW * 0.6f, -targetH * 0.15f, targetW * 0.14f, targetH * 1.3f, Color.clear);
            glint.rectTransform.localEulerAngles = new Vector3(0, 0, -17);

            var fx = cardRect.gameObject.AddComponent<CardZoomFx>();
            fx.Aura = aura;
            fx.Glint = glint;
            fx.CardWidth = targetW;
            fx.CardHeight = targetH;
            fx.Rank = rank;
            fx.OnEscape = ClosePreview;
            if(rank>=2) fx.Illuminate(art.Glow());
            // Full craft foil + hover tilt only on zoom preview.
            YgoFoilFx.AttachDynamic(cardRect, rank, targetW, targetH, enableTilt: true, (int)card.ActiveFinish);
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
            RGB(0xdcecff), RGB(0xdcecff), RGB(0x63dfff), RGB(0xad62ff),
            RGB(0x38f2e6), RGB(0xff972b), White, RGB(0xffd324)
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
                var c=Rank==6?Color.HSVToRGB(Mathf.Repeat(phase+age*.17f,1),.85f,1):hue;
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

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                OnEscape?.Invoke();
                return;
            }
            if (Rank < 2 || Glint == null) return;
            age += Time.unscaledDeltaTime;
            int idx = Math.Max(0, Math.Min(Lights.Length - 1, Rank));
            Color c = idx == 6 ? Color.HSVToRGB((age * 0.35f) % 1f, 0.72f, 1f) : Lights[idx];
            if(sparks!=null) AnimateDust(c);
            if (Aura != null)
            {
                var a = c;
                a.a = 0.22f + 0.12f * Mathf.Sin(4f * age);
                Aura.color = a;
            }
            c.a = (idx==5 || idx==6 ? .15f : idx==7 ? .10f : .04f)*(sparks==null?.50f:1);
            Glint.color = c;
            float span = CardWidth * 2.2f;
            Glint.rectTransform.anchoredPosition = new Vector2(-CardWidth * 0.55f + span * ((age * (idx==7?.22f:.38f)) % 1f), -CardHeight * 0.5f);
        }
    }
}
