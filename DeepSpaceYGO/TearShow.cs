using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static DeepSpaceYGO.CardUI;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        private sealed class TearShow
        {
            const int N = 32;
            const float W = 220, H = 380, Cut = 42;
            readonly Entry owner;
            readonly GameItem pack;
            readonly CardUI ui;
            readonly Seal seal = new Seal();
            RectTransform grip, pouch, lid, guide, tray, closeBtn, foil, arrow;
            RawImage glow;
            Image streak;
            TextMeshProUGUI skipHint;
            readonly RectTransform[] slots = new RectTransform[5], backs = new RectTransform[5];
            readonly TextMeshProUGUI[] captions = new TextMeshProUGUI[5];
            readonly RawImage[] shadows = new RawImage[5];
            readonly Image[,] edges = new Image[5,32];
            readonly float[] hover = new float[5];
            readonly Color amber = RGB(0xffc670);
            bool pressing, dragged, skip, ready;
            Vector2 down;
            float packHover;
            CanvasGroup pouchAlpha, trayAlpha;
            readonly RawImage[] tabs = new RawImage[N], beams = new RawImage[N];
            readonly Image[] motes = new Image[N], rims = new Image[5], glints = new Image[5];
            readonly Image[] dashes = new Image[12];
            readonly Canvas canvas;
            readonly Camera camera;
            // 8 tiers: C, U, R, RR, AR, SR, SAR(iridescent), UR(dark gold)
            // Main slot colors (overflow also samples multi-stop grades below).
            readonly Color[] lights = {
                RGB(0xdcecff), RGB(0xdcecff), RGB(0x38BDF8), RGB(0xA855F7),
                RGB(0x4ADE80), RGB(0xE11D1D), White, RGB(0xC98216)
            };
            // Overflow grades: outer → main → (mid) → highlight core. Motion untouched.
            // Mid tiers: slightly deeper outer / hotter core for one-glance rarity ID.
            static readonly Color[] overflowR = { RGB(0x154A86), RGB(0x38BDF8), RGB(0xF5FCFF) };
            static readonly Color[] overflowRR = { RGB(0x5B21B6), RGB(0xA855F7), RGB(0xFBFAFF) };
            static readonly Color[] overflowAR = { RGB(0x16A34A), RGB(0x4ADE80), RGB(0xF7FFFB) };
            static readonly Color[] overflowSR = { RGB(0x780000), RGB(0xE11D1D), RGB(0xFEF08A) };
            static readonly Color[] overflowSAR = {
                RGB(0x93C5FD), RGB(0xC4B5FD), RGB(0xF9A8D4),
                RGB(0xFDE68A), RGB(0xA7F3D0), RGB(0xFFFFFF)
            };
            static readonly Color[] overflowUR = {
                RGB(0x6B3A08), RGB(0xC98216), RGB(0xF5C754), RGB(0xFFFBEB)
            };
            static readonly Color[] moteSAR = { RGB(0xFFFFFF), RGB(0xE0F2FE), RGB(0xFCE7F3) };

            static Color SampleStops(Color[] stops, float t)
            {
                t = Mathf.Clamp01(t);
                if (stops == null || stops.Length == 0) return White;
                if (stops.Length == 1) return stops[0];
                float x = t * (stops.Length - 1);
                int i = Mathf.Min((int)x, stops.Length - 2);
                return Color.Lerp(stops[i], stops[i + 1], x - i);
            }

            Color OverflowTint(int tier, float along, float phase)
            {
                // Bias mid-tier samples toward the bright core so R/RR/AR read clearly.
                float a = tier >= 2 && tier <= 4 ? Mathf.Pow(Mathf.Clamp01(along), .78f) : along;
                switch (tier)
                {
                    case 2: return SampleStops(overflowR, a);
                    case 3: return SampleStops(overflowRR, a);
                    case 4: return SampleStops(overflowAR, a);
                    case 5: return SampleStops(overflowSR, along);
                    case 6:
                        // Keep pastel iridescent; slight silver-white unify so beams cohere.
                        return Color.Lerp(SampleStops(overflowSAR, phase), White, .12f + .18f * along);
                    case 7: return SampleStops(overflowUR, along);
                    default: return lights[Mathf.Clamp(tier, 0, lights.Length - 1)];
                }
            }

            // Particle tints only (SR+). Trajectory/density unchanged.
            static Color OverflowMote(int tier, int i)
            {
                switch (tier)
                {
                    case 5: return overflowSR[overflowSR.Length - 1];
                    case 6: return moteSAR[i % moteSAR.Length];
                    case 7: return Color.Lerp(RGB(0xFFE082), RGB(0xFFF8DC), (i * .618f) % 1f);
                    default: return White;
                }
            }

            // Visibility lift for mid tiers on dark shutter BG (color hue unchanged).
            static float OverflowAlphaScale(int tier) =>
                tier == 2 ? 1.35f : tier == 3 ? 1.40f : tier == 4 ? 1.40f : 1f;

            // SR / SAR / UR mote density only (trajectory formulas stay identical).
            static float MoteDensity(int tier) =>
                tier == 5 ? 1.25f : tier == 6 ? 1.40f : tier == 7 ? 1.50f : 1f;
            Batch batch;
            int peak;
            int[] ranks;
            bool announcedPeak, alternateCue, hasBack;
            string pendingAccent;
            float zipEnd;
            bool consumed, settled, disposed;
            float age, finish;
            Image flash;
            Image seamCore; // thin seal filament only; geometry fixed after create
            TextMeshProUGUI tearHint;
            TextMeshProUGUI binderLabel,totalLabel;
            public bool Closed => disposed || ui == null || ui.OverlayRoot == null;

            public TearShow(Entry owner, GameItem pack, string skin, Batch demo)
            {
                this.owner = owner;
                this.pack = pack;
                ui = CardUI.CreateOverlay(owner.art, "TCG_TearOverlay", 1100, 560, 850, 0.78f, OnCloseCleanup);
                if (ui == null) { disposed = true; return; }
                var p = ui.Body;

                canvas = ui.OverlayRoot.GetComponent<Canvas>();
                camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                grip=Node(p,440,90,W,H);
                pouch=Node(grip,0,0,W,H);
                pouchAlpha=pouch.gameObject.AddComponent<CanvasGroup>();
                grip.localScale=Vector3.one*.28f;
                var preview=Node(grip,0,0,W,H).gameObject.AddComponent<RawImage>();
                preview.texture=owner.art.CachedPack(skin);
                preview.enabled=preview.texture!=null;
                preview.raycastTarget=false;
                popupFrame=Time.frameCount;
                assembly=BuildSeal(preview,skin,demo);
            }

            int popupFrame;
            IEnumerator<int> assembly;
            IEnumerator<int> BuildSeal(RawImage preview,string skin,Batch demo)
            {
                var p=ui.Body;
                var texture=preview.texture;
                if(texture==null)
                {
                    texture=owner.art.PackSkin(skin);
                    if(texture==null) { CloseShow(); owner.Report("缺少本地卡包贴图，未消耗卡包。"); yield break; }
                    preview.texture=texture;
                    preview.enabled=true;
                    yield return 0;
                }
                glow=Node(p,230,-16,640,580).gameObject.AddComponent<RawImage>();
                glow.texture=owner.art.Glow();
                glow.color=Color.clear;
                glow.raycastTarget=false;
                glow.transform.SetAsFirstSibling();
                pouch.gameObject.SetActive(false);
                RawImage Piece(Transform parent, float x, float y, float w, float h)
                {
                    var im = Node(parent, x, y, w, h).gameObject.AddComponent<RawImage>();
                    im.texture = texture;
                    im.uvRect = new Rect(x / W, 1f - (y + h) / H, w / W, h / H);
                    im.raycastTarget = false;
                    return im;
                }
                Piece(pouch, 0, Cut, W, H - Cut);
                lid = Node(pouch, 0, 0, W, Cut);
                for(int i=0;i<N;i++)
                {
                    tabs[i]=Piece(lid,i*W/N,0,W/N,Cut);
                    if(i%12==11) yield return i;
                }
                for (int i = 0; i < N; i++)
                {
                    if(i%6==0) yield return i;
                    var b = beams[i] = Node(pouch, 0, 0, 28, 82).gameObject.AddComponent<RawImage>();
                    b.texture = owner.art.Glow(); b.raycastTarget = false; b.color = Color.clear;
                    motes[i] = Box(pouch, 0, 0, 2 + i % 3, 2 + i % 3, Color.clear);
                }
                // Seal filament: exact pack width W, fixed geometry; color only later.
                seamCore = Box(pouch, 0, Cut - 1, W, 2, Color.clear);
                seamCore.raycastTarget = false;
                // Raise motes above beams (+ seam) so dust/stars are not swallowed by glow columns.
                for (int i = 0; i < N; i++) motes[i].transform.SetAsLastSibling();
                yield return 0;
                var sleeve = Node(pouch,0,0,W,H);
                sleeve.gameObject.AddComponent<RectMask2D>();
                foil=Box(sleeve,-130,-80,25,H+160,new Color(1,.94f,.8f,.17f)).rectTransform;
                foil.localEulerAngles=new Vector3(0,0,-21);
                Box(foil,32,0,5,H+160,new Color(1,1,1,.11f));
                guide = Node(pouch, 0, Cut-10, W, 20);
                Box(guide,0,5,W,10,new Color(.08f,.05f,.02f,.66f));
                for(int i=0;i<12;i++) dashes[i]=Box(guide,5+i*18,9,10,2,amber);
                yield return 0;
                arrow=Node(guide,-18,-3,26,26);
                Box(arrow,0,0,26,26,RGB(0x412a19));
                for(int j=0;j<2;j++)
                    for(int k=-4;k<=4;k++) Box(arrow,5+7*j+4-Math.Abs(k),12+k*2,3,2,amber);
                tearHint=Label(guide,"向右滑动撕开  /  点击封口", -40,-83,300,32,17,amber);
                skipHint=Label(p,"点击空白处或按空格跳过",350,500,400,32,16,RGB(0xd7bc91));
                skipHint.gameObject.SetActive(false);
                streak=Box(pouch,0,Cut-2,W,4,Color.clear);
                var closeBg=Box(p,704,81,38,38,RGB(0x422f22));
                Click(closeBg,CloseShow);
                Label(closeBg.transform,"×",0,0,38,38,26,amber);
                closeBtn=closeBg.rectTransform;
                preview.enabled=false;
                pouch.gameObject.SetActive(true);
                preparation=PrepareTray(demo);
            }

            void DrawCards(Batch demo)
            {
                if (demo != null)
                {
                    batch = demo;
                }
                else
                {
                    var drawn = owner.DrawOpening().ToList();
                    var fresh = new HashSet<string>(drawn.Where(c => !owner.album.Known.Contains(c.Id)).Select(c => c.Id));
                    batch = new Batch(drawn, fresh, "", false);
                }
                ranks=batch.Cards.Select(c=>CardPool.Rank(c)).ToArray();
                peak = Math.Max(0, Math.Min(lights.Length - 1, Seal.Peak(batch.Cards)));

            }

            void CreateTray()
            {
                tray=Box(ui.Body,20,66,1060,428,RGB(0x211c19)).rectTransform;
                tray.SetAsFirstSibling();
                glow.transform.SetAsFirstSibling();
                trayAlpha = tray.gameObject.AddComponent<CanvasGroup>();
                trayAlpha.alpha = 0;
                tray.gameObject.SetActive(false);

            }

            TextMeshProUGUI Label(Transform parent,string value,float x,float y,float w,float h,float size,Color color)
            {
                var t=ui.Text(parent,value,x,y,w,h,size,color,TextAlignmentOptions.Center,true);
                var cn=FontLoader.Instance?.simplifiedChineseFont;
                if(cn!=null) t.font=cn;
                t.enableWordWrapping=false;
                t.enableAutoSizing=true;
                t.fontSizeMin=12;
                t.fontSizeMax=size;
                return t;
            }

            public void Show()
            {
                if(Closed) return;
                OverlayHandler.current?.HideTooltip();
                TooltipManager._instance?.HideTooltip();
                CustomUIManager.Instance?.HideTooltip(null);
            }

            void CloseShow()
            {
                if (ui != null) ui.CloseOverlay();
                else OnCloseCleanup();
            }

            void OnCloseCleanup()
            {
                Dispose();
            }

            public void Dispose(bool settle=true)
            {
                if (disposed) return;
                disposed = true;
                if (settle && consumed && !settled && !batch.Demo)
                {
                    settled = true;
                    owner.StoreCardsIntoBinder(batch.Cards);
                }
                if (flash != null) UnityEngine.Object.Destroy(flash.gameObject);
                if (ui != null && ui.OverlayRoot != null) UnityEngine.Object.Destroy(ui.OverlayRoot);
                if (owner.playing == this) owner.playing = null;
            }

            void SettleToBinder()
            {
                if (settled) { CloseShow(); return; }
                settled = true;
                if (!batch.Demo)
                {
                    owner.StoreCardsIntoBinder(batch.Cards);
                    owner.log.Log("已将 5 张新开卡牌存入游戏王卡册");
                }
                CloseShow();
            }

            void SettleToBag()
            {
                if (settled) { CloseShow(); return; }
                settled = true;
                if (!batch.Demo)
                {
                    int placed = 0;
                    var overflow = new List<Card>();
                    foreach (var c in batch.Cards)
                    {
                        if (owner.PlaceCardToBagOrCounter(c)) placed++;
                        else overflow.Add(c);
                    }
                    owner.Remember(batch.Cards);
                    if (overflow.Count > 0)
                    {
                        owner.StoreCardsIntoBinder(overflow);
                        owner.log.Log($"已放入背包/柜台 {placed} 张，空间不足的 {overflow.Count} 张已自动转存卡册。");
                    }
                }
                CloseShow();
            }

            readonly PackAudio audio=new PackAudio();
            bool Local(RectTransform r,out Vector2 pt) =>
                RectTransformUtility.ScreenPointToLocalPointInRectangle(r,Input.mousePosition,camera,out pt);

            void Zip()
            {
                ModHelper.PlaySound2(owner.id,"zip");
                zipEnd=age+.085f;
            }

            void Pointer(float dt)
            {
                seal.Advance(dt);
                if(seal.AutoPull || seal.Finished) return;
                if(!Local(grip,out var pt))
                {
                    pressing=false;
                    seal.Release(cancelled:true);
                    return;
                }
                float x=pt.x/W+.5f;
                if(Input.GetMouseButtonDown(0))
                {
                    pressing=x>=-.1f && x<=1.1f && Mathf.Abs(pt.y-H/2+Cut)<=28;
                    if(!pressing) return;
                    down=Input.mousePosition;
                    dragged=false;
                    seal.Grab(x,pt.y-H/2+Cut);
                }
                if(!pressing) return;
                if(Vector2.Distance(down,Input.mousePosition)>6) dragged=true;
                if(dragged && seal.Dragging)
                {
                    float before=seal.Progress;
                    seal.Move(x);
                    if(audio.Pull(seal.Progress-before,age)) Zip();
                }
                if(!Input.GetMouseButton(0))
                {
                    pressing=false;
                    bool released=Input.GetMouseButtonUp(0);
                    if(!dragged && released)
                    {
                        seal.Click();
                        Zip();
                    }
                    else seal.Release(cancelled:!released);
                }
            }

            void Light(float progress, float fade)
            {
                // Hide tear hint as soon as pull starts so beams never paint over the label.
                if (tearHint != null && tearHint.gameObject.activeSelf &&
                    (progress > 0.001f || motion.Burst > 0f || seal.Finished))
                    tearHint.gameObject.SetActive(false);

                float boost=Mathf.Max(motion.Charge,motion.Burst);
                float power = progress * fade * (1f+.36f*boost);
                float height = (peak <= 1 ? 35 : peak == 2 ? 64 : peak == 3 ? 98 : peak == 4 ? 132 : peak == 5 ? 174 : peak == 6 ? 196 : 244) * power;
                for (int i = 0; i < N; i++)
                {
                    float u = (i + .5f) / N;
                    float open = Mathf.Clamp01((progress - u) * N + .5f);
                    float curl = Mathf.Max(0, progress - u);
                    float x = u * W;
                    tabs[i].rectTransform.anchoredPosition = new Vector2(x, -Cut / 2 + curl * (17 + curl * 42));
                    float wave = .67f + .33f * Mathf.Sin(i * 13 + age * 5);
                    float tall = i % 4 == 0 ? 1.45f : 1f;
                    float along = Mathf.Clamp01((wave * tall - .67f) / (1.45f - .67f));
                    float phase = (u + age * .42f) % 1f;
                    Color c = OverflowTint(peak, along, phase);
                    float h = height * wave * tall;
                    var b = beams[i];
                    b.rectTransform.sizeDelta = new Vector2(peak >= 5 ? 20 : 40, 12 + h);
                    b.rectTransform.anchoredPosition = new Vector2(x, -Cut + h * .32f);
                    float baseA = peak <= 1 ? .14f : peak < 5 ? .34f : .78f;
                    float aScale = OverflowAlphaScale(peak);
                    // UR: quieter outer halo on red shutter; hotter core / seal source.
                    if (peak == 7) aScale *= Mathf.Lerp(.72f, 1.15f, along);
                    // Mid-tier: lift core columns a touch for rarity readability (alpha only).
                    if (peak >= 2 && peak <= 4) aScale *= Mathf.Lerp(1f, 1.18f, along);
                    c.a = Mathf.Clamp01(open * power * baseA * aScale);
                    b.color = c;
                    if (peak >= 5)
                    {
                        float dens = MoteDensity(peak);
                        float t = (age * (.45f + .18f * (i % 4)) + i * .618f) % 1;
                        // Ease-out along the same path: fast start, damped coast (emit origin unchanged).
                        float eased = 1f - (1f - t) * (1f - t);
                        Color mote = OverflowMote(peak, i);
                        bool star = i % 5 == 0; // ~20% brighter stars, ~80% fine dust
                        float pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)), 1f / dens);
                        float lifeFade = t > .55f ? Mathf.Clamp01(1f - (t - .55f) / .45f) : 1f;
                        float moteBoost = (peak == 7 ? 1.12f : 1f) * (star ? 1.15f : .9f);
                        mote.a = Mathf.Clamp01(power * open * pulse * moteBoost * lifeFade);
                        motes[i].color = mote;
                        float sz = star ? (5.5f + i % 3) * dens : (1.15f + .35f * (i % 3)) * dens;
                        motes[i].rectTransform.sizeDelta = new Vector2(sz, sz);
                        motes[i].rectTransform.anchoredPosition = new Vector2(x + 12 * eased * Mathf.Sin(i), -Cut + eased * height * .8f);
                        motes[i].rectTransform.localEulerAngles = new Vector3(0, 0, age * 80 + i * 21);
                    }
                    else motes[i].color = Color.clear;
                }

                // Thin overexposed seal core — color/alpha only; geometry stays W×2 at Cut.
                if (seamCore != null)
                {
                    float seam = Mathf.Clamp01(progress * fade) * (1f + .4f * boost);
                    var core = new Color(1f, 1f, .98f, 0f);
                    core.a = Mathf.Clamp01(seam * (peak <= 1 ? .2f : peak < 5 ? .55f : .85f));
                    seamCore.color = core;
                }
            }

            void Frame()
            {
                Box(tray,2,2,1056,424,RGB(0x92714c));
                Box(tray,5,5,1050,418,RGB(0x342b23));
                Box(tray,10,10,1040,58,RGB(0x241e19));
                Box(tray,10,69,1040,2,RGB(0xc58c49));
                Box(tray,10,74,1040,344,RGB(0x171615));
                for(int side=0;side<2;side++)
                    for(int row=0;row<2;row++)
                    {
                        int x=side*1032+11,y=row*400+11;
                        Box(tray,x,y,6,6,RGB(0x725432));
                        Box(tray,x,y,6,2,RGB(0xc9a779));
                    }
                for(int i=0;i<3;i++) Box(tray,40+i*6,26,3,26,amber);
                var heading=Label(tray,"总价值",70,13,96,52,21,RGB(0xe5cfaa));
                heading.overflowMode=TextOverflowModes.Overflow;
                binderLabel=ui.BinderButton(tray,SettleToBinder);
                var close=Box(tray,1001,18,40,42,RGB(0x594332));
                Click(close,SettleToBag);
                Label(close.transform,"×",0,0,40,42,25,amber);
                Label(tray,"关闭后放入背包",650,20,180,38,15,RGB(0xcbb89c));
            }

            IEnumerator<int> preparation;

            void Results()
            {
                if (!batch.Demo && !consumed)
                {
                    if (!Consume(pack)) { CloseShow(); owner.Report("卡包状态变化，未消耗。"); return; }
                    consumed = true;
                }
                closeBtn.gameObject.SetActive(false);
                guide.gameObject.SetActive(false);
                tray.gameObject.SetActive(true);
                trayAlpha.blocksRaycasts=false;
            }

            // Build the hidden tray in small steps. No consumption until Results().
            IEnumerator<int> PrepareTray(Batch demo)
            {
                DrawCards(demo);
                yield return 0;
                CreateTray();
                Frame();
                yield return 0;
                var cardBack=owner.art.CardBack();
                hasBack=cardBack!=null;
                if(!hasBack) owner.log.Warning("Missing Textures/card_back.png; using scaled reveal");
                yield return 0;
                long totalValue=0;
                for(int i=0;i<5;i++)
                {
                    var c=batch.Cards[i];
                    float x=30+i*205;
                    int price=owner.market.Price(c,owner.market.Premium(owner.league.StatusOf(c,owner.pool)));
                    totalValue+=price;
                    shadows[i]=Node(tray,x-12,326,204,52).gameObject.AddComponent<RawImage>();
                    shadows[i].texture=owner.art.Glow();
                    shadows[i].raycastTarget=false;
                    captions[i]=Label(tray,$"{c.DisplayRarity}  ·  {price:N0}¢",x-8,365,196,38,19,amber);
                    var slot=slots[i]=Node(tray,x+20,122,140,202);
                    var face=rims[i]=ui.Face(slot,c,0,0,1);
                    Click(face,()=>owner.ShowCardZoom(c));
                    // Dynamic foil on tear results; slot already owns hover tilt.
                    YgoFoilFx.ApplyFoil(face.transform, CardPool.Rank(c), 140, 202, enableTilt: false, finishType: (int)c.ActiveFinish);
                    if(CardPool.Rank(c)==6)
                    {
                        for(int k=0;k<8;k++)
                        {
                            if(k==4) yield return 0;
                            edges[i,k]=Box(face.transform,k*17.5f,0,18,2,Color.clear);
                            edges[i,8+k]=Box(face.transform,138,k*25.25f,2,26,Color.clear);
                            edges[i,16+k]=Box(face.transform,(7-k)*17.5f,200,18,2,Color.clear);
                            edges[i,24+k]=Box(face.transform,0,(7-k)*25.25f,2,26,Color.clear);
                        }
                    }
                    var mask=Node(face.transform,2,2,136,198);
                    mask.gameObject.AddComponent<RectMask2D>();
                    glints[i]=Box(mask,-60,-35,17,270,Color.clear);
                    glints[i].rectTransform.localEulerAngles=new Vector3(0,0,-17);
                    var back=backs[i]=Node(slot,0,0,140,202);
                    if(cardBack!=null)
                    {
                        var image=back.gameObject.AddComponent<RawImage>();
                        image.texture=cardBack;
                        image.raycastTarget=false;
                    }
                    if(i<4) yield return i+1;
                }
                totalLabel=Label(tray,$"{totalValue:N0}¢",178,11,440,54,33,RGB(0xffd37e));
                totalLabel.alignment=TextAlignmentOptions.MidlineLeft;
                if (peak == 7 && ui.OverlayRoot != null)
                {
                    flash = Box(ui.OverlayRoot.transform, -4000, -4000, 8000, 8000, Color.clear);
                    flash.rectTransform.anchorMin = flash.rectTransform.anchorMax = new Vector2(.5f, .5f);
                }
            }

            void PlayReveal(float before)
            {
                if(pendingAccent!=null && age>=zipEnd)
                {
                    ModHelper.PlaySound2(owner.id,pendingAccent);
                    pendingAccent=null;
                }
                if(before>=RevealTiming.End) return;
                var cues=PackAudio.Crossed(before,finish,ranks);
                // The native channels interrupt themselves. Keep flips separate from
                // the zipper (2) and impact (3), then alternate rare-card accents.
                if(cues.flip) ModHelper.PlaySound(owner.id,"flip");
                if(cues.reveal<0) return;
                int rank=ranks[cues.reveal];
                bool firstPeak=rank==peak && !announcedPeak;
                if(rank>=5 || (firstPeak && rank>=2))
                {
                    string cue=PackAudio.Cue(rank);
                    if(alternateCue) ModHelper.PlaySound3(owner.id,cue);
                    else if(age<zipEnd) pendingAccent=cue;
                    else ModHelper.PlaySound2(owner.id,cue);
                    alternateCue=!alternateCue;
                }
                if(firstPeak)
                {
                    announcedPeak=true;
                    owner.RevealSound?.Invoke(batch.Cards[cues.reveal].Rarity);
                }
            }

            readonly SealMotion motion=new SealMotion();
            float phaseX,phaseY;
            Vector2 shake;

            void UpdateMotion(float dt)
            {
                motion.Advance(peak,seal,age,dt);
                // Integrate frequency; multiplying absolute time by a changing
                // frequency causes discontinuities as the player reverses direction.
                float step=2*Mathf.PI*motion.Hz*dt;
                phaseX=(phaseX+step)%(2*Mathf.PI);
                phaseY=(phaseY+.73f*step)%(2*Mathf.PI);
                shake=new Vector2(Mathf.Sin(phaseX),.65f*Mathf.Cos(phaseY))*motion.Amplitude;
                pouch.anchoredPosition=new Vector2(W/2,-H/2)+shake;
                pouch.localEulerAngles=new Vector3(0,0,.16f*motion.Amplitude*Mathf.Sin(phaseY));
                float energy=Mathf.Max(motion.Charge,motion.Burst);
                Color tint=OverflowTint(peak, Mathf.Clamp01(.35f + .65f * energy), age * .52f % 1f);
                var aura=Color.Lerp(new Color(1,.55f,.18f),tint,energy);
                aura.a=.27f+.09f*Mathf.Sin(age*2.6f)+.39f*energy;
                glow.color=aura;
            }

            float Tilt(RectTransform r,bool enabled,float current,float dt)
            {
                Local(r,out var pt);
                bool over=enabled && r.rect.Contains(pt);
                float t=Mathf.MoveTowards(current,over?1:0,dt*7);
                float x=Mathf.Clamp(pt.x/r.rect.width,-.5f,.5f);
                float y=Mathf.Clamp(pt.y/r.rect.height,-.5f,.5f);
                r.localRotation=Quaternion.Euler(-y*t*9,x*t*10,-x*t*3);
                return t;
            }

            void AnimateCard(int i,float dt)
            {
                var slot=slots[i];
                float fly=Mathf.SmoothStep(0,1,RevealTiming.Flight(i,finish));
                float turn=RevealTiming.Flip(i,finish);
                bool front=!hasBack || turn>=.5f;
                if(backs[i].gameObject.activeSelf==front) backs[i].gameObject.SetActive(!front);
                if(rims[i].gameObject.activeSelf!=front) rims[i].gameObject.SetActive(front);
                slot.anchoredPosition=Vector2.Lerp(new Vector2(530,-114),new Vector2(120+205*i,-223),fly)
                    + Vector2.up*50*Mathf.Sin(fly*Mathf.PI);
                hover[i]=Tilt(slot,ready && owner.zoomOverlay==null,hover[i],dt);
                float rebound=.07f*Mathf.Sin(Mathf.Clamp01((turn-.5f)*2)*Mathf.PI);
                float scale=1.27f*fly*(1+rebound+.05f*hover[i]);
                if(!hasBack) scale*=Mathf.Lerp(.32f,1,turn);
                slot.localScale=new Vector3(scale*(hasBack?Mathf.Abs(Mathf.Cos(turn*Mathf.PI)):1),scale,1);
                shadows[i].color=new Color(0,0,0,.85f*fly);
                captions[i].alpha=Mathf.Clamp01((turn-.5f)*2);
                int rank=CardPool.Rank(batch.Cards[i]);
                if(!front) return;
                if(rank<2) { rims[i].color=RGB(0x675849); return; }
                float pulse=.5f+.5f*Mathf.Sin(age*4+i);
                Color c=rank==6?Color.HSVToRGB((age*.32f+i*.15f)%1,.75f,1):lights[rank];
                rims[i].color=Color.Lerp(c,White,.12f+.44f*pulse);
                if(rank==6)
                    for(int k=0;k<32;k++)
                    {
                        var tint=Color.HSVToRGB((age*.32f+k/32f)%1,.78f,1);
                        tint.a=.45f+.5f*pulse;
                        edges[i,k].color=tint;
                    }
                // Former diagonal glint band swept via finish/age — disabled (foil via ApplyFoil/shader).
                if(glints[i]!=null) { glints[i].color=Color.clear; glints[i].enabled=false; }
            }

            public void Tick(float dt)
            {
                if(Input.GetKeyDown(KeyCode.Escape) && owner.zoomOverlay==null) { CloseShow(); return; }
                dt=Mathf.Min(dt,.08f);
                age+=dt;
                var area=((RectTransform)ui.OverlayRoot.transform).rect;
                ui.Body.localScale=Vector3.one*Mathf.Min(1,Mathf.Min(area.width/1100,area.height/560));
                if(assembly!=null || age<.32f)
                {
                    grip.localScale=Vector3.one*Mathf.SmoothStep(.28f,1,age/.32f);
                    if(assembly!=null && Time.frameCount!=popupFrame && !assembly.MoveNext()) assembly=null;
                    return;
                }
                if(preparation!=null && !preparation.MoveNext()) preparation=null;
                // Only committed opening animations can be skipped. A returning
                // seal must never turn a stray click into pack consumption.
                if(!ready && (seal.AutoPull || seal.Finished) &&
                   (Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0)))
                {
                    skip=true;
                    seal.Skip();
                }
                if(!seal.Finished && age>=.12f) Pointer(dt);
                if(pouch.gameObject.activeSelf) UpdateMotion(dt);
                if(!seal.Finished)
                {
                    // Keep the coordinate system fixed under the cursor while dragging.
                    if(!pressing)
                    {
                        packHover=Tilt(grip,!seal.AutoPull,packHover,dt);
                        grip.localScale=Vector3.one*Mathf.SmoothStep(.28f,1+.05f*packHover,age/.32f);
                    }
                    // Pack-face foil strip used to auto-sweep L→R via (age%3.8f)/.78f — disabled.
                    if(foil.parent.gameObject.activeSelf) foil.parent.gameObject.SetActive(false);
                    bool idle=seal.Progress==0 && !seal.AutoPull;
                    arrow.anchoredPosition=new Vector2(W*seal.Progress+(idle && !pressing ? 5*Mathf.Sin(age*5) : 0),-10);
                    for(int i=0;i<12;i++)
                    {
                        var c=Color.Lerp(amber,White,.5f+.5f*Mathf.Sin(age*6-i*.55f));
                        dashes[i].color=(i+.5f)/12<seal.Progress?Color.clear:c;
                    }
                    Light(seal.Progress,1);
                    bool canSkip=seal.AutoPull || seal.Finished;
                    if(skipHint.gameObject.activeSelf!=canSkip) skipHint.gameObject.SetActive(canSkip);
                    return;
                }
                if(preparation!=null) return;
                if(finish==0)
                {
                    guide.gameObject.SetActive(false);
                    closeBtn.gameObject.SetActive(false);
                    if(audio.StartImpact(peak,1,age)) ModHelper.PlaySound3(owner.id,"gold_shake");
                    if(!skip && audio.Waiting(age))
                    {
                        Light(1,1);
                        streak.color=new Color(1,.84f,.47f,motion.Burst);
                        return;
                    }
                    Results();
                    if(Closed) return;
                }
                float before=finish;
                finish=skip?RevealTiming.End:finish+Mathf.Max(.0001f,dt);
                skip=false;
                PlayReveal(before);
                if(pouch.gameObject.activeSelf)
                {
                    float fly=Mathf.Clamp01(finish/.38f);
                    Light(1,1-fly);
                    streak.color=new Color(1,.86f,.53f,1-fly);
                    streak.rectTransform.localScale=new Vector3(1+fly*.8f,1+fly*3,1);
                    lid.anchoredPosition=new Vector2(W/2+290*fly,-Cut/2+155*fly);
                    lid.localEulerAngles=new Vector3(0,0,-fly*47);
                    float kick=peak>=6?0:Mathf.Sin(age*108)*4*(1-fly);
                    pouch.anchoredPosition=new Vector2(W/2+kick,-H/2-155*fly*fly)+shake;
                    pouchAlpha.alpha=1-fly;
                    if(fly>=1)
                    {
                        glow.color=new Color(1,.55f,.18f,.27f);
                        pouch.gameObject.SetActive(false);
                    }
                }
                trayAlpha.alpha=Mathf.SmoothStep(0,1,(finish-.09f)/.32f);
                ready=finish>=RevealTiming.End;
                totalLabel.alpha=Mathf.Clamp01((RevealTiming.Flip(4,finish)-.5f)*2);
                if(ready && skipHint.gameObject.activeSelf) skipHint.gameObject.SetActive(false);
                if(ready && !Input.GetMouseButton(0)) trayAlpha.blocksRaycasts=true;
                for(int i=0;i<5;i++) AnimateCard(i,dt);
                if (binderLabel != null && trayAlpha.blocksRaycasts)
                {
                    var label=binderLabel;
                    binderLabel=null; // one diagnostic per reveal, after the tray has faded in
                    label.ForceMeshUpdate();
                    int visible=0;
                    for(int j=0;j<label.textInfo.characterCount;j++)
                        if(label.textInfo.characterInfo[j].isVisible) visible++;
                    string info=$"YGO BinderButton font.name={label.font?.name} text={label.text} " +
                        $"color=#{ColorUtility.ToHtmlStringRGBA(label.color)} rect.size={label.rectTransform.rect.size} visible={visible}/{label.text.Length}";
                    if(visible!=label.text.Length) owner.log.Warning(info);
                    else owner.log.Log(info);
                }
                if (flash != null)
                {
                    float energy = Mathf.Clamp01(1 - finish / .45f);
                    flash.color = new Color(1, .76f, .08f, .67f * energy * energy);
                    ui.Body.anchoredPosition = new Vector2(Mathf.Sin(finish * 113), Mathf.Cos(finish * 87)) * energy * 5;
                    if (energy <= 0) UnityEngine.Object.Destroy(flash.gameObject);
                }
            }
        }
    }
}
