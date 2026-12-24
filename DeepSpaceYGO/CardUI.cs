using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceYGO
{
    // A fixed design surface inside the game's draggable, Escape-aware paper window.
    internal sealed class CardUI
    {
        public readonly CustomUIWindow Window;
        public readonly GameObject OverlayRoot;
        public readonly RectTransform Body;
        private readonly TMP_FontAsset font;
        private readonly StarArt art;
        private Action onOverlayClosed;
        private static TMP_FontAsset cachedFont;

        internal static TMP_FontAsset ResolveFont()
        {
            if (cachedFont != null) return cachedFont;
            cachedFont = FontLoader.Instance?.simplifiedChineseFont;
            if (cachedFont != null) return cachedFont;
            var mgr = CustomUIManager.Instance;
            if (mgr != null)
            {
                cachedFont = mgr.labelPrefab?.GetComponentInChildren<TextMeshProUGUI>(true)?.font
                    ?? mgr.buttonPrefab?.GetComponentInChildren<TextMeshProUGUI>(true)?.font;
            }
            if (cachedFont == null)
            {
                var any = UnityEngine.Object.FindObjectOfType<TextMeshProUGUI>();
                if (any != null) cachedFont = any.font;
            }
            if (cachedFont == null) cachedFont = TMP_Settings.defaultFontAsset;
            return cachedFont;
        }
        public static readonly Color Ink = RGB(0x091427), Slate = RGB(0x122641), Mint = RGB(0x71efcf),
            Muted = RGB(0x99b5d4), White = RGB(0xf5faff), Gold = RGB(0xffd06a);
        public static Color RGB(int color) => new Color32((byte)(color>>16),(byte)(color>>8),(byte)color,255);
        private static readonly int[] Colors = {0xaabed5,0x63e2ae,0x50c5ff,0x9986ff,0x38f2e6,0xe488ff,0xff85b5,0xffce52};
        public static Color Grade(Card card)
        {
            int r = card == null ? 0 : Math.Max(0, Math.Min(Colors.Length - 1, CardPool.Rank(card)));
            return RGB(Colors[r]);
        }

        public CardUI(StarArt art, string id, string title, int width, int height, Action closed = null,
            bool draggable=true, bool closeOnEscape=true)
        {
            this.art = art;
            var b = CustomUIManager.Window(id, title, CustomUIManager.LAYER_PAPER)
                .SetSize(width+40,height+68).Center().SetDraggable(draggable).SetCloseOnEscape(closeOnEscape)
                .AddLabel("星图", "font");
            if (closed != null) b.OnClose(closed);
            Window = b.GetWindow();
            var sample = Window.Get("font");
            font = sample.text.font ?? ResolveFont();
            if (font != null) cachedFont = font;
            sample.Rect.gameObject.SetActive(false);
            var slot = Node(b.CurrentContainer, 0,0,width,height);
            var layout = slot.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth=width;
            layout.preferredHeight=height;
            layout.minHeight=height;
            var panel=Box(slot,0,0,width,height,Ink);
            panel.raycastTarget=true;
            Body = panel.rectTransform;
            Body.anchorMin=Body.anchorMax=Body.pivot=new Vector2(.5f,.5f);
            Body.anchoredPosition=Vector2.zero;
        }

        private CardUI(StarArt art, GameObject overlayRoot, RectTransform body, TMP_FontAsset font, Action onClosed)
        {
            this.art = art;
            OverlayRoot = overlayRoot;
            Body = body;
            this.font = font;
            onOverlayClosed = onClosed;
        }

        internal static Canvas EffectiveCanvas(Transform t)
        {
            if (t == null) return null;
            var cur = t.GetComponentInParent<Canvas>();
            while (cur != null && !cur.isRootCanvas && !cur.overrideSorting)
            {
                var p = cur.transform.parent;
                cur = p != null ? p.GetComponentInParent<Canvas>() : null;
            }
            return cur;
        }

        public static CardUI CreateOverlay(StarArt art, string name, int width, int height, int sortingOrder,
            float dimAlpha, Action onClosed = null, Action onBackdropClick = null, Transform hostLayer = null)
        {
            var mgr = CustomUIManager.Instance;
            if (mgr == null) return null;
            var layer = hostLayer
                ?? mgr.GetLayerRoot(CustomUIManager.LAYER_PAPER)
                ?? mgr.GetLayerRoot(CustomUIManager.LAYER_OVERLAY);
            if (layer == null) return null;
            var root = new GameObject(name, typeof(RectTransform));
            root.transform.SetParent(layer, false);
            root.transform.SetAsLastSibling();
            var rootRt = (RectTransform)root.transform;
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
            rootRt.localScale = Vector3.one;
            rootRt.localPosition = new Vector3(rootRt.localPosition.x, rootRt.localPosition.y, 0f);

            var parentCanvas = EffectiveCanvas(layer);
            var canvas = root.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            if (parentCanvas != null)
            {
                canvas.sortingLayerID = parentCanvas.sortingLayerID;
                canvas.renderMode = parentCanvas.renderMode;
                canvas.worldCamera = parentCanvas.worldCamera;
                canvas.planeDistance = parentCanvas.planeDistance;
                canvas.sortingOrder = Math.Max(sortingOrder, parentCanvas.sortingOrder + 50);
            }
            else canvas.sortingOrder = sortingOrder;
            root.AddComponent<GraphicRaycaster>();

            var bg = root.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, dimAlpha);
            bg.raycastTarget = true;
            if (onBackdropClick != null) Click(bg, onBackdropClick);

            var bodyObj = new GameObject("TCG_OverlayBody", typeof(RectTransform));
            bodyObj.transform.SetParent(root.transform, false);
            var body = (RectTransform)bodyObj.transform;
            body.anchorMin = body.anchorMax = body.pivot = new Vector2(0.5f, 0.5f);
            body.sizeDelta = new Vector2(width, height);
            body.anchoredPosition = Vector2.zero;

            TMP_FontAsset font = ResolveFont();
            return new CardUI(art, root, body, font, onClosed);
        }

        public void CloseOverlay()
        {
            var cb = onOverlayClosed;
            onOverlayClosed = null;
            if (OverlayRoot != null) UnityEngine.Object.Destroy(OverlayRoot);
            cb?.Invoke();
        }

        public static RectTransform Node(Transform parent,float x,float y,float w,float h)
        {
            var rect = (RectTransform)new GameObject("TCG",typeof(RectTransform)).transform;
            rect.SetParent(parent,false);
            rect.anchorMin=rect.anchorMax=new Vector2(0,1);
            rect.anchoredPosition=new Vector2(x+w/2,-y-h/2);
            rect.sizeDelta=new Vector2(w,h);
            return rect;
        }

        public static Image Box(Transform parent,float x,float y,float w,float h,Color color)
        {
            var im=Node(parent,x,y,w,h).gameObject.AddComponent<Image>();
            im.color=color;
            im.raycastTarget=false;
            return im;
        }

        public TextMeshProUGUI Text(Transform parent,string value,float x,float y,float w,float h,float size,
            Color color,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft,bool bold=false)
        {
            var t=Node(parent,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            var f = font ?? ResolveFont();
            if (f != null) t.font = f;
            t.richText=false;
            t.fontSize=size;
            t.fontStyle=bold ? FontStyles.Bold : FontStyles.Normal;
            t.alignment=align;
            t.raycastTarget=false;
            t.color=color;
            t.text=value;
            return t;
        }

        public static void Click(Image target,Action action)
        {
            target.raycastTarget=true;
            var button=target.gameObject.AddComponent<Button>();
            button.targetGraphic=target;
            button.onClick.AddListener(() => action());
        }

        public TextMeshProUGUI Button(Transform parent,string label,float x,float y,float w,float h,Action action,bool active=false)
        {
            var item=Box(parent,x,y,w,h,active?Mint:RGB(0x203958));
            Click(item,action);
            return Text(item.transform,label,3,0,w-6,h,14,active?Ink:White,TextAlignmentOptions.Center,active);
        }

        // The overlay prefab may use a Latin-only TMP atlas. Bind the game's CJK
        // font before the first mesh rebuild, independently of the cached UI font.
        internal TextMeshProUGUI BinderButton(Transform tray,Action action)
        {
            const string caption="加入卡册";
            var button=Box(tray,846,18,146,42,RGB(0xe6b467));
            Box(button.transform,2,2,142,2,RGB(0xffdf98));
            Box(button.transform,2,38,142,3,RGB(0x976335));
            Click(button,action);
            var label=Text(button.transform,caption,4,0,138,42,18,Ink,TextAlignmentOptions.Center,true);
            label.name="TCG_BinderButtonLabel";
            ScriptFontSwap.Apply(label,caption);
            var loader=FontLoader.Instance;
            if(loader!=null && loader.simplifiedChineseFont!=null)
                label.font=loader.simplifiedChineseFont;
            label.fontStyle=FontStyles.Normal;
            label.fontSize=18;
            label.color=RGB(0x291c12);
            label.enableWordWrapping=false;
            label.overflowMode=TextOverflowModes.Overflow;
            label.raycastTarget=false;
            label.rectTransform.SetAsLastSibling();
            return label;
        }

        private static void Picture(Transform parent,Texture2D tex,float x,float y,float w,float h)
        {
            var fit=CardImages.Fit(tex.width,tex.height,w,h);
            var im=Node(parent,x+(w-fit.width)/2,y+(h-fit.height)/2,fit.width,fit.height)
                .gameObject.AddComponent<RawImage>();
            im.texture=tex;
            im.raycastTarget=false;
        }

        public void Thumbnail(Transform parent,Card card,float x,float y)
        {
            var tex=art.Picture(card);
            if(tex!=null) Picture(parent,tex,x,y,26,36);
            else Text(parent,"—",x,y,26,36,13,Muted);
        }

        public Image Face(Transform parent,Card card,float x,float y,float scale,bool back=false)
        {
            const float w=140,h=202;
            Color rim=back ? RGB(0x405a7b) : Grade(card);
            var face=Box(parent,x+(scale-1)*w/2,y+(scale-1)*h/2,w,h,rim);
            face.rectTransform.localScale=Vector3.one*scale;
            var p=face.transform;
            Box(p,2,2,136,198,Ink);
            var sprite=art.FaceSprite(card);
            var picture=sprite!=null?sprite.texture:null;
            if(picture!=null)
            {
                var fit=CardImages.Fit(picture.width,picture.height,134,196);
                var im=Node(p,3+(134-fit.width)/2,3+(196-fit.height)/2,fit.width,fit.height)
                    .gameObject.AddComponent<RawImage>();
                im.texture=picture;
                im.raycastTarget=false;
                if(back) im.color=new Color(.35f,.42f,.52f,.38f);
                return face;
            }
            Box(p,5,5,130,192,Color.Lerp(Ink,rim,.14f));
            Text(p,card==null?"缺图":"缺图："+card.Id,6,20,128,162,14,Muted,TextAlignmentOptions.Center);
            return face;
        }
    }
}
