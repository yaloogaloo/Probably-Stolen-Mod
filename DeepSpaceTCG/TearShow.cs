using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static DeepSpaceTCG.CardUI;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        private sealed partial class TearShow : IOpenShow
        {
            const int N = 32, FoilCount = 12;
            const float W = 220, H = 380;
            readonly float Cut;
            readonly bool isPremium;
            readonly Entry owner;
            readonly GameItem pack;
            readonly CardUI ui;
            readonly Seal seal = new Seal();
            RectTransform grip, pouch, lid, guide, tray, closeBtn, foil, arrow;
            Vector2 trayBasePos;
            RawImage glow, nebulaHalo, anamorphicFlare, impactFlash, streak;
            Image[] trayRims, totalBarRims;
            TextMeshProUGUI skipHint;
            readonly RectTransform[] slots = new RectTransform[5], backs = new RectTransform[5];
            readonly TextMeshProUGUI[] captions = new TextMeshProUGUI[5];
            readonly RawImage[] shadows = new RawImage[5], preGlows = new RawImage[5], urRings = new RawImage[5];
            readonly Image[,] edges = new Image[5,32];
            readonly float[] hover = new float[5], flipStarts = new float[5], urRingTimes = new float[5];
            readonly bool[] urTriggered = new bool[5], cardCounted = new bool[5];
            readonly int[] cardPrices = new int[5];
            readonly Image[] goldFoils = new Image[FoilCount];
            readonly Vector2[] foilOrigin = new Vector2[FoilCount], foilVel = new Vector2[FoilCount];
            readonly float[] foilTimer = new float[FoilCount], foilSpin = new float[FoilCount];
            float revealEnd = RevealTiming.End, urShakeTimer;
            int targetTotal, lastShownTotal = -1;
            float displayedTotal, totalPopTimer, totalGoldTimer;
            Color totalBaseColor;
            readonly Color amber = RGB(0xffc670);
            bool pressing, dragged, skip, ready;
            Vector2 down;
            float packHover;
            CanvasGroup pouchAlpha, trayAlpha;
            readonly RawImage[] tabs = new RawImage[N], beams = new RawImage[N];
            readonly Image[] motes = new Image[N], rims = new Image[5];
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
            static readonly Color[] motePremium = { RGB(0xE9D5FF), RGB(0xA855F7), RGB(0xFFD97D), RGB(0xFFFFFF) };
            static readonly Color[] trayRimColors = { RGB(0xE8B959), RGB(0x8B5CF6), RGB(0xC084FC), RGB(0xD4AF37) };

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
                if (isPremium && tier < 5)
                {
                    float wave = 0.5f + 0.5f * Mathf.Sin(phase * Mathf.PI * 2f);
                    Color pg = Color.Lerp(RGB(0x9F67FF), RGB(0xFFD466), Mathf.Clamp01(wave * 0.65f + along * 0.35f));
                    return Color.Lerp(pg, RGB(0xFFF6D6), along * 0.28f);
                }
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

            // Particle tints (RR+ light sparks, SR/SAR/UR rich layers).
            static Color OverflowMote(int tier, int i)
            {
                switch (tier)
                {
                    case 3: return Color.Lerp(RGB(0xC084FC), RGB(0xF5F3FF), (i * .37f) % 1f);
                    case 4: return Color.Lerp(RGB(0x86EFAC), RGB(0xF0FDF4), (i * .37f) % 1f);
                    case 5: return overflowSR[overflowSR.Length - 1];
                    case 6: return moteSAR[i % moteSAR.Length];
                    case 7: return Color.Lerp(RGB(0xFFE082), RGB(0xFFF8DC), (i * .618f) % 1f);
                    default: return White;
                }
            }

            static float BackOut(float t, float s = 1.15f)
            {
                t = Mathf.Clamp01(t);
                float u = t - 1f;
                return 1f + u * u * ((s + 1f) * u + s);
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
            int pendingAccentRank = -1, lastAccentRank = -1;
            float lastAccentTime = -10f;
            float zipEnd;
            bool consumed, settled, disposed;
            float age, finish;
            Image flash;
            RawImage seamCore; // soft feathered seal filament; geometry fixed after create
            TextMeshProUGUI tearHint;
            TextMeshProUGUI binderLabel,totalLabel;
            public bool Closed => disposed || ui == null || ui.OverlayRoot == null;

            public TearShow(Entry owner, GameItem pack, string skin, Batch demo, List<PackPage> pages = null)
            {
                this.pages = pages;
                this.owner = owner;
                this.pack = pack;
                isPremium = (pages?.Count == 1 && pages[0].Premium) || (pack != null && pack.identifier == Market.PremiumPack) ||
                    string.Equals(skin, "premium_pack", StringComparison.OrdinalIgnoreCase);
                Cut = isPremium ? 28f : 42f;
                ui = CardUI.CreateOverlay(owner.art, "TCG_TearOverlay", 1100, 560, 850, isPremium ? 0.86f : 0.78f, OnCloseCleanup);
                if (pages != null)
                {
                    allCards = pages.SelectMany(p => p.Cards).ToList();
                    consumed = true;
                }
                if (ui == null)
                {
                    if (allCards != null) owner.StoreCardsIntoBinder(allCards);
                    disposed = true;
                    return;
                }
                var p = ui.Body;

                canvas = ui.OverlayRoot.GetComponent<Canvas>();
                var rootCanvas = canvas != null ? canvas.rootCanvas : null;
                camera = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? rootCanvas.worldCamera : null;
                if (pages != null)
                {
                    try { ShowPage(0); }
                    catch
                    {
                        Dispose();
                        throw;
                    }
                    return;
                }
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
                    if(texture==null) { CloseShow(); owner.Report(L.Ui("TearShow.missing")); yield break; }
                    preview.texture=texture;
                    preview.enabled=true;
                    yield return 0;
                }
                glow=Node(p,230,-16,640,580).gameObject.AddComponent<RawImage>();
                glow.texture=owner.art.Glow();
                glow.color=Color.clear;
                glow.raycastTarget=false;
                glow.transform.SetAsFirstSibling();
                if (isPremium)
                {
                    nebulaHalo = Node(p, 110, -100, 880, 760).gameObject.AddComponent<RawImage>();
                    nebulaHalo.texture = owner.art.Glow();
                    nebulaHalo.color = Color.clear;
                    nebulaHalo.raycastTarget = false;
                    nebulaHalo.transform.SetAsFirstSibling();
                }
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
                // Soft feathered seal filament using radial glow (no hard rectangle edges).
                seamCore = Node(pouch, -W * .04f, Cut - 6f, W * 1.08f, 12f).gameObject.AddComponent<RawImage>();
                seamCore.texture = owner.art.Glow();
                seamCore.color = Color.clear;
                seamCore.raycastTarget = false;
                float fw = W * 2.6f, fh = 34f;
                anamorphicFlare = Node(pouch, W * .5f - fw * .5f, Cut - fh * .5f, fw, fh).gameObject.AddComponent<RawImage>();
                anamorphicFlare.texture = owner.art.Glow();
                anamorphicFlare.color = Color.clear;
                anamorphicFlare.raycastTarget = false;
                // Raise motes above beams (+ seam & anamorphic flare) so dust/stars are not swallowed by glow columns.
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
                tearHint=Label(guide,L.Ui("TearShow.hint"), -40,-83,300,32,17,amber);
                skipHint=Label(p,L.Ui("TearShow.skip"),350,500,400,32,16,RGB(0xd7bc91));
                skipHint.gameObject.SetActive(false);
                streak = Node(pouch, -W * .08f, Cut - 10f, W * 1.16f, 20f).gameObject.AddComponent<RawImage>();
                streak.texture = owner.art.Glow();
                streak.color = Color.clear;
                streak.raycastTarget = false;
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
                    var drawn = owner.DrawOpening(pack).ToList();
                    var fresh = new HashSet<string>(drawn.Where(c => !owner.album.Known.Contains(c.Id)).Select(c => c.Id));
                    batch = new Batch(drawn, fresh, "", false);
                }
                ranks=batch.Cards.Select(c=>CardPool.Rank(c)).ToArray();
                peak = Math.Max(0, Math.Min(lights.Length - 1, Seal.Peak(batch.Cards)));

            }

            void CreateTray()
            {
                tray=Box(ui.Body,20,66,1060,428,RGB(0x211c19)).rectTransform;
                tray.GetComponent<Image>().raycastTarget = true;
                trayBasePos=tray.anchoredPosition;
                tray.SetAsFirstSibling();
                if (glow != null) glow.transform.SetAsFirstSibling();
                if (nebulaHalo != null) nebulaHalo.transform.SetAsFirstSibling();
                if (isPremium)
                {
                    trayRims = new[]
                    {
                        Box(tray, 0, 0, 1060, 2, trayRimColors[0]),
                        Box(tray, 0, 426, 1060, 2, trayRimColors[1]),
                        Box(tray, 0, 2, 2, 424, trayRimColors[2]),
                        Box(tray, 1058, 2, 2, 424, trayRimColors[3])
                    };
                    for (int i = 0; i < trayRims.Length; i++) trayRims[i].raycastTarget = false;
                }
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
                ItemMultiSelectHandler.current?.Cancel();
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
                if (ResultVisible) owner.resultClosedFrame = Time.frameCount;
                disposed = true;
                if (settle && consumed && !settled && batch?.Demo != true)
                {
                    settled = true;
                    owner.StoreCardsIntoBinder(SettlementCards);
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
                    owner.StoreCardsIntoBinder(SettlementCards);
                    owner.log.Log($"已将 {SettlementCards.Count} 张新开卡牌存入宝可梦卡册");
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
                    foreach (var c in SettlementCards)
                    {
                        if (owner.PlaceCardToBagOrCounter(c)) placed++;
                        else overflow.Add(c);
                    }
                    owner.Remember(SettlementCards);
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
                    if (peak >= 3 || isPremium)
                    {
                        float dens = MoteDensity(peak);
                        float tierScale = peak >= 5 ? 1f : (peak == 4 ? 0.55f : peak == 3 ? 0.38f : peak == 2 ? 0.34f : 0.28f);
                        Color mote = (isPremium && peak < 5) ? motePremium[i % motePremium.Length] : OverflowMote(peak, i);
                        if (i < 22)
                        {
                            // Layer A: fast tiny outward-spreading sparks near the seam.
                            float au = (i + .5f) / 22f;
                            float ax = au * W;
                            float aOpen = Mathf.Clamp01((progress - au) * 22f + .5f);
                            float speed = 1.65f + .70f * ((i * 7 % 11) / 10f);
                            float t = (age * speed + i * .618f) % 1f;
                            float eased = 1f - (1f - t) * (1f - t);
                            float hSpan = 35f + 47f * ((i * 5 % 13) / 12f);
                            float sz = (2.5f + 2.0f * ((i * 3 % 7) / 6f)) * (peak >= 5 ? Mathf.Min(1.2f, dens) : 0.9f) * (isPremium ? 0.80f : 1f);
                            float dir = (au - .5f) * 2f;
                            if (Mathf.Abs(dir) < .15f) dir = (i % 2 == 0 ? .25f : -.25f);
                            float spread = dir * (14f + 18f * ((i * 3 % 9) / 8f)) * eased * (isPremium ? 1.28f : 1f);
                            float pulse = Mathf.Sin(t * Mathf.PI);
                            float lifeFade = t > .6f ? Mathf.Clamp01(1f - (t - .6f) / .4f) : 1f;
                            mote.a = Mathf.Clamp01(power * aOpen * pulse * lifeFade * tierScale * (peak == 7 ? 1.15f : 1f));
                            motes[i].color = mote;
                            motes[i].rectTransform.sizeDelta = new Vector2(sz, sz);
                            motes[i].rectTransform.anchoredPosition = new Vector2(ax + spread, -Cut + eased * hSpan * Mathf.Clamp01(power + .25f));
                            motes[i].rectTransform.localEulerAngles = new Vector3(0, 0, age * 110f + i * 29f);
                        }
                        else
                        {
                            // Layer B: slower drifting elongated light streaks.
                            int j = i - 22;
                            float bu = (j + .5f) / 10f;
                            float bx = bu * W;
                            float bOpen = Mathf.Clamp01((progress - bu) * 10f + .5f);
                            float speed = 0.65f + .30f * ((j * 7 % 10) / 9f);
                            float t = (age * speed + j * .373f) % 1f;
                            float eased = 1f - (1f - t) * (1f - t);
                            float hSpan = 95f + 73f * ((j * 3 % 9) / 8f);
                            float sw = (2.5f + 0.5f * (j % 3)) * (isPremium ? 0.80f : 1f);
                            float sh = 14f + 12f * ((j * 5 % 7) / 6f);
                            float sway = Mathf.Sin(age * 2.8f + j * 1.7f) * (6f + 5f * t) * (isPremium ? 1.28f : 1f);
                            float bSpread = isPremium ? (bu - .5f) * 28f * eased : 0f;
                            float fadeIn = Mathf.Clamp01(t / .18f);
                            float fadeOut = Mathf.Clamp01((1f - t) / .32f);
                            mote.a = Mathf.Clamp01(power * bOpen * fadeIn * fadeOut * tierScale * (peak >= 6 ? .92f : .78f));
                            motes[i].color = mote;
                            motes[i].rectTransform.sizeDelta = new Vector2(sw, sh);
                            motes[i].rectTransform.anchoredPosition = new Vector2(bx + sway + bSpread, -Cut + eased * hSpan * Mathf.Clamp01(power + .25f));
                            motes[i].rectTransform.localEulerAngles = new Vector3(0, 0, -sway * .6f);
                        }
                    }
                    else motes[i].color = Color.clear;
                }

                // Soft feathered seal core & flare; extinguish quickly once fly-off begins (fade < 1).
                float seamFade = fade >= 0.999f ? 1f : Mathf.Clamp01((fade - 0.72f) / 0.28f);
                if (seamCore != null)
                {
                    if (seamFade <= 0f) seamCore.color = Color.clear;
                    else
                    {
                        float seam = Mathf.Clamp01(progress * seamFade) * (1f + .4f * boost);
                        var core = (isPremium && peak < 5)
                            ? Color.Lerp(RGB(0xF3E8FF), RGB(0xFFF3C4), 0.5f + 0.5f * Mathf.Sin(age * 5f))
                            : new Color(1f, 1f, .98f, 0f);
                        core.a = Mathf.Clamp01(seam * (peak <= 1 ? .2f : peak < 5 ? .55f : .85f));
                        seamCore.color = core;
                    }
                }
                if (anamorphicFlare != null)
                {
                    if (seamFade <= 0f) anamorphicFlare.color = Color.clear;
                    else
                    {
                        Color flare = Color.Lerp(OverflowTint(peak, 0.75f, (age * 0.6f) % 1f), White, (isPremium && peak < 5) ? 0.32f : 0.45f);
                        float breath = 0.86f + 0.14f * Mathf.Sin(age * 6.5f);
                        float flareBase = peak <= 1 ? 0.24f : peak < 5 ? 0.52f : 0.82f;
                        flare.a = Mathf.Clamp01(progress * seamFade * (1f + .36f * boost) * flareBase * breath);
                        anamorphicFlare.color = flare;
                        float sx = (0.65f + 0.55f * progress) * (0.94f + 0.06f * Mathf.Sin(age * 4.8f + 0.7f));
                        float sy = 0.85f + 0.35f * progress;
                        anamorphicFlare.rectTransform.localScale = new Vector3(sx, sy, 1f);
                    }
                }
            }

            void Frame()
            {
                Box(tray,2,2,1056,424,RGB(0x92714c));
                Box(tray,5,5,1050,418,RGB(0x342b23));
                Box(tray,10,10,1040,58,RGB(0x241e19));
                Box(tray,10,69,1040,2,RGB(0xc58c49));
                Box(tray,10,74,1040,344,RGB(0x171615));
                if (isPremium)
                {
                    totalBarRims = new[]
                    {
                        Box(tray, 30, 13, 596, 1, trayRimColors[0]),
                        Box(tray, 30, 64, 596, 2, trayRimColors[1]),
                        Box(tray, 30, 13, 2, 53, trayRimColors[2]),
                        Box(tray, 624, 13, 2, 53, trayRimColors[3])
                    };
                    for (int i = 0; i < totalBarRims.Length; i++) totalBarRims[i].raycastTarget = false;
                }
                for(int side=0;side<2;side++)
                    for(int row=0;row<2;row++)
                    {
                        int x=side*1032+11,y=row*400+11;
                        Box(tray,x,y,6,6,RGB(0x725432));
                        Box(tray,x,y,6,2,RGB(0xc9a779));
                    }
                for(int i=0;i<3;i++) Box(tray,40+i*6,26,3,26,amber);
                if (pages?.Count > 1) PageSummary();
                else
                {
                    var heading=Label(tray,L.Ui("TearShow.total"),70,13,96,52,21,RGB(0xe5cfaa));
                    heading.overflowMode=TextOverflowModes.Overflow;
                }
                binderLabel=ui.BinderButton(tray,SettleToBinder);
                var close=Box(tray,1001,18,40,42,RGB(0x594332));
                Click(close,SettleToBag);
                Label(close.transform,"×",0,0,40,42,25,amber);
                Label(tray,L.Ui("TearShow.bag"),650,20,180,38,15,RGB(0xcbb89c));
            }

            IEnumerator<int> preparation;

            void Results()
            {
                if (!batch.Demo && !consumed)
                {
                    if (!Consume(pack)) { CloseShow(); owner.Report(L.Ui("TearShow.changed")); return; }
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
                float cur = 0.81f;
                for (int i = 0; i < 5; i++)
                {
                    if (i > 0) cur += 0.17f;
                    if (ranks[i] == 6) cur += (i == 0 ? 0.18f : 0.20f);
                    else if (ranks[i] == 7) cur += (i == 0 ? 0.24f : 0.28f);
                    flipStarts[i] = cur;
                    urRingTimes[i] = -1f;
                    urTriggered[i] = false;
                    cardCounted[i] = false;
                }
                revealEnd = flipStarts[4] + 0.30f;
                yield return 0;
                CreateTray();
                Frame();
                yield return 0;
                foreach (int step in BuildResultCards()) yield return step;
                BuildTotal();
                var flashRect = Node(ui.Body, 0, 0, 960, 960);
                flashRect.anchorMin = flashRect.anchorMax = new Vector2(.5f, .5f);
                flashRect.anchoredPosition = Vector2.zero;
                impactFlash = flashRect.gameObject.AddComponent<RawImage>();
                impactFlash.texture = owner.art.Glow();
                impactFlash.color = Color.clear;
                impactFlash.raycastTarget = false;
                impactFlash.rectTransform.localScale = Vector3.one * 0.35f;
                impactFlash.transform.SetAsLastSibling();
                if (peak == 7 && ui.OverlayRoot != null)
                {
                    flash = Box(ui.OverlayRoot.transform, -4000, -4000, 8000, 8000, Color.clear);
                    flash.rectTransform.anchorMin = flash.rectTransform.anchorMax = new Vector2(.5f, .5f);
                }
            }

            IEnumerable<int> BuildResultCards()
            {
                var cardBack=pages == null ? owner.art.CardBack() : null;
                hasBack=cardBack!=null;
                if(pages == null && !hasBack) owner.log.Warning("Missing Textures/card_back.png; using scaled reveal");
                // Create UR back-layer radial rings & gold foil specks before slots so they sit strictly behind card art & text.
                for (int i = 0; i < 5; i++)
                {
                    if (pages != null || ranks[i] != 7) continue;
                    urRings[i] = Node(tray, (120f + 205f * i) - 110f, 223f - 110f, 220f, 220f).gameObject.AddComponent<RawImage>();
                    urRings[i].texture = owner.art.Glow();
                    urRings[i].color = Color.clear;
                    urRings[i].raycastTarget = false;
                }
                for (int k = 0; k < FoilCount; k++)
                {
                    foilTimer[k] = -1f;
                    if (pages != null || peak != 7) continue;
                    goldFoils[k] = Box(tray, 0, 0, 4, 4, Color.clear);
                    goldFoils[k].raycastTarget = false;
                }
                yield return 0;
                for(int i=0;i<5;i++)
                {
                    var c=batch.Cards[i];
                    float x=30+i*205;
                    int price=owner.market.Price(c,owner.market.Premium(owner.league.StatusOf(c,owner.pool)));
                    cardPrices[i]=price;
                    shadows[i]=Node(tray,x-12,326,204,52).gameObject.AddComponent<RawImage>();
                    shadows[i].texture=owner.art.Glow();
                    shadows[i].raycastTarget=false;
                    captions[i]=Label(tray,$"{L.Grade(c.Rarity)}  ·  {price:N0}¢",x-8,365,196,38,19,amber);
                    var slot=slots[i]=Node(tray,x+20,122,140,202);
                    if (ranks[i] >= 5)
                    {
                        preGlows[i] = Node(slot, (140f - 176f) * .5f, (202f - 240f) * .5f, 176f, 240f).gameObject.AddComponent<RawImage>();
                        preGlows[i].texture = owner.art.Glow();
                        preGlows[i].color = Color.clear;
                        preGlows[i].raycastTarget = false;
                    }
                    var face=rims[i]=ui.Face(slot,c,0,0,1);
                    Click(face,()=>owner.ShowCardZoom(c));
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
                    var back=backs[i]=Node(slot,0,0,140,202);
                    if(cardBack!=null)
                    {
                        var image=back.gameObject.AddComponent<RawImage>();
                        image.texture=cardBack;
                        image.raycastTarget=false;
                    }
                    if(i<4) yield return i+1;
                }
            }

            void BuildTotal()
            {
                totalLabel=Label(tray,"0¢",178,11,440,54,33,RGB(0xffd37e));
                totalLabel.alignment=TextAlignmentOptions.MidlineLeft;
                totalLabel.alpha=0f;
                totalBaseColor=totalLabel.color;
                targetTotal=0;
                displayedTotal=0f;
                lastShownTotal=0;
            }

            void PlayReveal(float before)
            {
                if(pendingAccent!=null && age>=zipEnd)
                {
                    ModHelper.PlaySound2(owner.id,pendingAccent);
                    lastAccentRank=pendingAccentRank;
                    lastAccentTime=age;
                    pendingAccent=null;
                    pendingAccentRank=-1;
                }
                if(before>=revealEnd) return;
                var cues=PackAudio.Crossed(before,finish,ranks,flipStarts);
                // The native channels interrupt themselves. Keep flips separate from
                // the zipper (2) and impact (3), then alternate rare-card accents.
                if(cues.flip) ModHelper.PlaySound(owner.id,"flip");
                if(cues.reveal<0) return;
                int rank=ranks[cues.reveal];
                bool firstPeak=rank==peak && !announcedPeak;
                if(rank>=5 || (firstPeak && rank>=2))
                {
                    bool suppressClash = (age - lastAccentTime) < 0.14f && rank < lastAccentRank;
                    if (!suppressClash)
                    {
                        string cue=PackAudio.Cue(rank);
                        if(alternateCue)
                        {
                            ModHelper.PlaySound3(owner.id,cue);
                            lastAccentRank=rank;
                            lastAccentTime=age;
                            alternateCue=false;
                        }
                        else if(age<zipEnd)
                        {
                            if(rank>=pendingAccentRank)
                            {
                                pendingAccent=cue;
                                pendingAccentRank=rank;
                            }
                            alternateCue=true;
                        }
                        else
                        {
                            ModHelper.PlaySound2(owner.id,cue);
                            lastAccentRank=rank;
                            lastAccentTime=age;
                            alternateCue=true;
                        }
                    }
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
                Color baseAura=isPremium ? RGB(0x4C1D95) : new Color(1,.55f,.18f);
                var aura=Color.Lerp(baseAura,tint,energy);
                aura.a=.27f+.09f*Mathf.Sin(age*2.6f)+.39f*energy;
                glow.color=aura;
            }

            void UpdatePremiumVisuals()
            {
                if (!isPremium) return;
                float trayFade = (tray != null && tray.gameObject.activeSelf && trayAlpha != null) ? trayAlpha.alpha : 0f;
                if (nebulaHalo != null)
                {
                    float breath = 0.5f + 0.5f * Mathf.Sin(age * 1.45f);
                    Color hc = Color.Lerp(RGB(0x2E1659), RGB(0x4C1D95), breath);
                    float preA = Mathf.Lerp(0.34f, 0.46f, breath);
                    float postA = Mathf.Lerp(0.18f, 0.22f, breath);
                    hc.a = Mathf.Lerp(preA, postA, trayFade);
                    nebulaHalo.color = hc;
                    nebulaHalo.rectTransform.localScale = Vector3.one * (1f + 0.03f * Mathf.Sin(age * 1.1f));
                }
                if (tray != null && tray.gameObject.activeSelf)
                {
                    if (trayRims != null)
                    {
                        for (int i = 0; i < trayRims.Length; i++)
                        {
                            float b = 0.5f + 0.5f * Mathf.Sin(age * 1.8f + i * 0.9f);
                            Color rc = trayRimColors[i];
                            rc.a = Mathf.Lerp(0.42f, 0.58f, b);
                            trayRims[i].color = rc;
                        }
                    }
                    if (totalBarRims != null)
                    {
                        float b = 0.5f + 0.5f * Mathf.Sin(age * 1.8f + 0.5f);
                        float a = Mathf.Lerp(0.36f, 0.54f, b);
                        for (int i = 0; i < totalBarRims.Length; i++)
                        {
                            Color rc = trayRimColors[i];
                            rc.a = a;
                            totalBarRims[i].color = rc;
                        }
                    }
                }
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

            void TriggerUrImpact(int i)
            {
                urRingTimes[i] = 0f;
                urShakeTimer = 0.24f;
                Vector2 origin = new Vector2(120f + 205f * i, -223f);
                for (int k = 0; k < FoilCount; k++)
                {
                    if (goldFoils[k] == null) continue;
                    float angle = (k / (float)FoilCount) * Mathf.PI * 2f + 0.23f * k;
                    float r = 24f + (k % 4) * 14f;
                    foilOrigin[k] = origin + new Vector2(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r * 0.7f + 35f);
                    foilVel[k] = new Vector2(Mathf.Cos(angle) * (28f + (k % 3) * 18f), -(55f + (k % 4) * 22f));
                    foilTimer[k] = 0f;
                    foilSpin[k] = (k % 2 == 0 ? 1f : -1f) * (140f + (k % 5) * 45f);
                    goldFoils[k].rectTransform.sizeDelta = new Vector2(3f + (k % 4), 3f + ((k + 2) % 4));
                }
            }

            void AnimateCard(int i,float dt)
            {
                var slot=slots[i];
                float t=RevealTiming.Flight(i,finish);
                float fly=Mathf.SmoothStep(0f,1f,t);
                float turn=Mathf.Clamp01((finish-flipStarts[i])/0.26f);
                bool front=!hasBack || turn>=.5f;
                int rank=ranks[i];
                if(backs[i].gameObject.activeSelf==front) backs[i].gameObject.SetActive(!front);
                if(rims[i].gameObject.activeSelf!=front) rims[i].gameObject.SetActive(front);

                // Arc entry with BackOut overshoot damping + subtle lateral arc.
                float arcSin=Mathf.Sin(t*Mathf.PI);
                Vector2 pos=Vector2.LerpUnclamped(new Vector2(530f,-114f),new Vector2(120f+205f*i,-223f),BackOut(t,1.15f))
                    + Vector2.up*(56f*arcSin)
                    + Vector2.right*((i-2)*14f*arcSin);

                // Pre-flip SR/SAR/UR anticipation glow + restrained micro-tremble.
                if(!front && t>0.65f && rank>=5)
                {
                    float glowIn=Mathf.Clamp01((t-0.65f)/0.35f);
                    float breath=.5f+.5f*Mathf.Sin(age*(rank==7?7.5f:rank==6?6.2f:5.0f)+i*1.3f);
                    if(preGlows[i]!=null)
                    {
                        Color gc=rank==7?RGB(0xFFD86B):rank==6?RGB(0xD8B4FE):RGB(0xFF6B6B);
                        gc.a=(rank==7?Mathf.Lerp(0.38f,0.72f,breath):rank==6?Mathf.Lerp(0.30f,0.58f,breath):Mathf.Lerp(0.22f,0.46f,breath))*glowIn;
                        preGlows[i].color=gc;
                        preGlows[i].rectTransform.localScale=Vector3.one*Mathf.Lerp(0.97f,1.05f,breath);
                    }
                    float tremble=(rank==7?2.1f:rank==6?1.5f:1.0f)*glowIn;
                    pos+=new Vector2(Mathf.Sin(age*47f+i*3.1f),Mathf.Cos(age*53f+i*2.3f))*tremble;
                }
                else if(preGlows[i]!=null && preGlows[i].color.a>0f)
                {
                    preGlows[i].color=Color.clear;
                }

                // SAR/UR pre-flip anticipation lift & scale boost.
                float preScale=1f;
                if(rank>=6)
                {
                    float pause=rank==7?0.26f:0.19f;
                    float preStart=flipStarts[i]-pause;
                    float lift=0f;
                    if(finish>=preStart && finish<flipStarts[i])
                        lift=Mathf.SmoothStep(0f,1f,(finish-preStart)/pause);
                    else if(finish>=flipStarts[i] && turn<1f)
                        lift=1f-Mathf.SmoothStep(0f,1f,turn);
                    if(lift>0f)
                    {
                        pos+=Vector2.up*(lift*(rank==7?14f:10f));
                        preScale=1f+lift*(rank==7?0.08f:0.06f);
                    }
                }

                slot.anchoredPosition=pos;
                hover[i]=Tilt(slot,ready && owner.zoomOverlay==null,hover[i],dt);
                if(t<1f)
                {
                    float entryRot=(i-2)*-6.5f*(1f-fly)+Mathf.Sin(t*Mathf.PI*2f)*(1f-t)*2.0f;
                    slot.localRotation=Quaternion.Euler(0f,0f,entryRot);
                }

                float rebound=.07f*Mathf.Sin(Mathf.Clamp01((turn-.5f)*2)*Mathf.PI);
                float scale=1.27f*fly*(1+rebound+.05f*hover[i])*preScale;
                if(!hasBack) scale*=Mathf.Lerp(.32f,1,turn);
                slot.localScale=new Vector3(scale*(hasBack?Mathf.Abs(Mathf.Cos(turn*Mathf.PI)):1),scale,1);
                shadows[i].color=new Color(0,0,0,.85f*fly);
                captions[i].alpha=Mathf.Clamp01((turn-.5f)*2);
                if(!front) return;

                if(!cardCounted[i])
                {
                    cardCounted[i]=true;
                    targetTotal+=cardPrices[i];
                    totalPopTimer=0.22f;
                    if(rank>=6) totalGoldTimer=0.55f;
                }
                if(rank==7 && !urTriggered[i])
                {
                    urTriggered[i]=true;
                    TriggerUrImpact(i);
                }

                if(rank<2) { rims[i].color=RGB(0x675849); return; }
                float pulse=.5f+.5f*Mathf.Sin(age*4+i);
                if(rank==7)
                {
                    // Keep steady-state UR tray rim restrained after the burst ring settles.
                    Color urRim=Color.Lerp(RGB(0x8C6B28),lights[7],.28f+.22f*pulse);
                    urRim.a=.55f+.15f*pulse;
                    rims[i].color=urRim;
                    return;
                }
                Color c=rank==6?Color.HSVToRGB((age*.32f+i*.15f)%1,.75f,1):lights[rank];
                rims[i].color=Color.Lerp(c,White,.12f+.44f*pulse);
                if(rank==6)
                    for(int k=0;k<32;k++)
                    {
                        var tint=Color.HSVToRGB((age*.32f+k/32f)%1,.78f,1);
                        tint.a=.45f+.5f*pulse;
                        edges[i,k].color=tint;
                    }

            }

            public void Tick(float dt)
            {
                if(Input.GetKeyDown(KeyCode.Escape) && owner.zoomOverlay==null) { CloseShow(); return; }
                dt=Mathf.Min(dt,.08f);
                age+=dt;
                var area=((RectTransform)ui.OverlayRoot.transform).rect;
                ui.Body.localScale=Vector3.one*Mathf.Min(1,Mathf.Min(area.width/1100,area.height/560));
                if (pages != null) { TickPage(dt); return; }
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
                UpdatePremiumVisuals();
                if(!seal.Finished)
                {
                    // Keep the coordinate system fixed under the cursor while dragging.
                    if(!pressing)
                    {
                        packHover=Tilt(grip,!seal.AutoPull,packHover,dt);
                        grip.localScale=Vector3.one*Mathf.SmoothStep(.28f,1+.05f*packHover,age/.32f);
                    }
                    foil.anchoredPosition=new Vector2(-130+490*Mathf.Clamp01((age%3.8f)/.78f),-H/2);
                    bool idle=seal.Progress==0 && !seal.AutoPull;
                    if(foil.parent.gameObject.activeSelf!=idle) foil.parent.gameObject.SetActive(idle);
                    arrow.anchoredPosition=new Vector2(W*seal.Progress+(idle && !pressing ? 5*Mathf.Sin(age*5) : 0),-10);
                    for(int i=0;i<12;i++)
                    {
                        var c=Color.Lerp(amber,White,.5f+.5f*Mathf.Sin(age*6-i*.55f));
                        dashes[i].color=(i+.5f)/12<seal.Progress?Color.clear:c;
                    }
                    Light(seal.Progress,1);
                    if(isPremium && streak!=null)
                    {
                        if(seal.Progress>0.001f)
                        {
                            float pMix=0.5f+0.5f*Mathf.Sin(age*8f);
                            Color sc=peak<5
                                ? Color.Lerp(RGB(0x9F67FF),RGB(0xFFD466),pMix)
                                : Color.Lerp(new Color(1f,.86f,.53f),RGB(0xC084FC),0.25f*pMix);
                            sc.a=0.28f*seal.Progress;
                            streak.color=sc;
                        }
                        else if(streak.color.a>0f) streak.color=Color.clear;
                    }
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
                        if(isPremium)
                        {
                            float pMix=0.5f+0.5f*Mathf.Sin(age*11f);
                            Color sc=peak<5
                                ? Color.Lerp(RGB(0x9F67FF),RGB(0xFFD466),pMix)
                                : Color.Lerp(new Color(1f,.84f,.47f),RGB(0xC084FC),0.25f);
                            sc.a=motion.Burst;
                            streak.color=sc;
                        }
                        else streak.color=new Color(1,.84f,.47f,motion.Burst);
                        return;
                    }
                    Results();
                    if(Closed) return;
                }
                float before=finish;
                finish=skip?revealEnd:finish+Mathf.Max(.0001f,dt);
                skip=false;
                PlayReveal(before);
                if(impactFlash!=null)
                {
                    if(finish>0f && finish<0.22f)
                    {
                        float peakAlpha=peak>=6?0.88f:peak>=4?0.72f:0.56f;
                        Color fc;
                        if(finish<=0.055f)
                        {
                            float u=finish/0.055f;
                            fc=isPremium
                                ? Color.Lerp(RGB(0xE9D5FF),RGB(0xFFF9E6),u)
                                : Color.Lerp(White,RGB(0xFFF3C4),peak>=5?0.55f:0.25f);
                            impactFlash.rectTransform.localScale=Vector3.one*Mathf.Lerp(0.35f,1.95f,u);
                            fc.a=peakAlpha*u;
                        }
                        else
                        {
                            float u=(finish-0.055f)/0.165f;
                            float fade=1f-u;
                            fc=isPremium
                                ? (u<0.45f
                                    ? Color.Lerp(RGB(0xFFF9E6),RGB(0xFFD670),u/0.45f)
                                    : Color.Lerp(RGB(0xFFD670),RGB(0xA855F7),(u-0.45f)/0.55f))
                                : Color.Lerp(White,RGB(0xFFF3C4),peak>=5?0.55f:0.25f);
                            impactFlash.rectTransform.localScale=Vector3.one*Mathf.Lerp(1.95f,2.40f,u);
                            fc.a=peakAlpha*fade*fade;
                        }
                        impactFlash.color=fc;
                    }
                    else if(impactFlash.color.a>0f)
                    {
                        impactFlash.color=Color.clear;
                    }
                }
                if(pouch.gameObject.activeSelf)
                {
                    float fly=Mathf.Clamp01(finish/.38f);
                    Light(1,1-fly);
                    if(streak!=null && streak.gameObject.activeSelf)
                    {
                        float streakFade=Mathf.Clamp01(1f-fly*4.5f);
                        if(streakFade<=0f)
                        {
                            streak.color=Color.clear;
                            streak.gameObject.SetActive(false);
                        }
                        else
                        {
                            if(isPremium)
                            {
                                Color sc=peak<5
                                    ? Color.Lerp(RGB(0xFFD466),RGB(0x9F67FF),fly*0.7f)
                                    : Color.Lerp(new Color(1f,.86f,.53f),RGB(0xC084FC),0.22f*fly);
                                sc.a=0.55f*streakFade;
                                streak.color=sc;
                            }
                            else streak.color=new Color(1,.86f,.53f,0.55f*streakFade);
                            streak.rectTransform.localScale=new Vector3(1+fly*.25f,1+fly*.6f,1);
                        }
                    }
                    lid.anchoredPosition=new Vector2(W/2+290*fly,-Cut/2+155*fly);
                    lid.localEulerAngles=new Vector3(0,0,-fly*47);
                    float kick=peak>=6?0:Mathf.Sin(age*108)*4*(1-fly);
                    pouch.anchoredPosition=new Vector2(W/2+kick,-H/2-155*fly*fly)+shake;
                    pouchAlpha.alpha=1-fly;
                    if(fly>=1)
                    {
                        glow.color=isPremium ? new Color(0.45f,0.24f,0.72f,0.20f) : new Color(1,.55f,.18f,.27f);
                        pouch.gameObject.SetActive(false);
                    }
                }
                trayAlpha.alpha=Mathf.SmoothStep(0,1,(finish-.09f)/.32f);
                ready=finish>=revealEnd;
                if(ready && skipHint.gameObject.activeSelf) skipHint.gameObject.SetActive(false);
                if(ready && !Input.GetMouseButton(0)) trayAlpha.blocksRaycasts=true;
                for(int i=0;i<5;i++) AnimateCard(i,dt);

                // UR back-layer radial rings, tray micro-shake & drifting gold foil specks.
                for(int i=0;i<5;i++)
                {
                    if(urRings[i]==null || urRingTimes[i]<0f) continue;
                    urRingTimes[i]+=dt;
                    float u=urRingTimes[i]/0.55f;
                    if(u>=1f)
                    {
                        urRings[i].color=Color.clear;
                        urRingTimes[i]=-1f;
                    }
                    else
                    {
                        float sc=Mathf.Lerp(0.45f,2.65f,1f-(1f-u)*(1f-u));
                        urRings[i].rectTransform.localScale=Vector3.one*sc;
                        Color rc=RGB(0xFFE082);
                        float fade=1f-u;
                        rc.a=0.85f*fade*fade;
                        urRings[i].color=rc;
                    }
                }
                if(urShakeTimer>0f)
                {
                    urShakeTimer=Mathf.Max(0f,urShakeTimer-dt);
                    float u=urShakeTimer/0.24f;
                    float amp=4.5f*u*u;
                    tray.anchoredPosition=trayBasePos+new Vector2(Mathf.Sin(age*95f)*amp,Mathf.Cos(age*113f)*amp*0.8f);
                    if(urShakeTimer<=0f) tray.anchoredPosition=trayBasePos;
                }
                for(int k=0;k<FoilCount;k++)
                {
                    if(goldFoils[k]==null || foilTimer[k]<0f) continue;
                    foilTimer[k]+=dt;
                    float t=foilTimer[k]/1.1f;
                    if(t>=1f)
                    {
                        goldFoils[k].color=Color.clear;
                        foilTimer[k]=-1f;
                    }
                    else
                    {
                        float el=foilTimer[k];
                        float flutter=Mathf.Sin(el*7.5f+k*1.9f)*14f*t;
                        goldFoils[k].rectTransform.anchoredPosition=foilOrigin[k]+new Vector2(foilVel[k].x*el*0.7f+flutter,foilVel[k].y*el-24f*el*el);
                        goldFoils[k].rectTransform.localEulerAngles=new Vector3(0f,0f,foilSpin[k]*el);
                        Color gc=Color.Lerp(RGB(0xFFD54F),RGB(0xFFF8DC),(k*0.37f)%1f);
                        float fade=t<0.12f?t/0.12f:Mathf.Clamp01(1f-(t-0.55f)/0.45f);
                        gc.a=0.92f*fade;
                        goldFoils[k].color=gc;
                    }
                }

                // Total value rolling counter, pop-bounce & SAR/UR warm-gold highlight.
                bool anyCounted=cardCounted[0]||cardCounted[1]||cardCounted[2]||cardCounted[3]||cardCounted[4];
                totalLabel.alpha=anyCounted?1f:Mathf.Clamp01((finish-flipStarts[0]-0.10f)/0.18f);
                if(displayedTotal<targetTotal)
                {
                    if(finish>=revealEnd && targetTotal-displayedTotal<1f)
                        displayedTotal=targetTotal;
                    else
                        displayedTotal=Mathf.MoveTowards(displayedTotal,targetTotal,Mathf.Max(120f,(targetTotal-displayedTotal)*9.5f)*dt);
                }
                int shown=Mathf.RoundToInt(displayedTotal);
                if(shown!=lastShownTotal)
                {
                    lastShownTotal=shown;
                    totalLabel.text=$"{shown:N0}¢";
                }
                if(totalPopTimer>0f)
                {
                    totalPopTimer=Mathf.Max(0f,totalPopTimer-dt);
                    float u=1f-totalPopTimer/0.22f;
                    totalLabel.rectTransform.localScale=Vector3.one*(1f+0.18f*Mathf.Sin(u*Mathf.PI));
                }
                else if(totalLabel.rectTransform.localScale.x!=1f)
                {
                    totalLabel.rectTransform.localScale=Vector3.one;
                }
                if(totalGoldTimer>0f)
                {
                    totalGoldTimer=Mathf.Max(0f,totalGoldTimer-dt);
                    float u=totalGoldTimer/0.55f;
                    Color tc=Color.Lerp(totalBaseColor,RGB(0xFFE57F),u*u);
                    tc.a=totalLabel.alpha;
                    totalLabel.color=tc;
                }
                else if(totalLabel.color.r!=totalBaseColor.r || totalLabel.color.g!=totalBaseColor.g || totalLabel.color.b!=totalBaseColor.b)
                {
                    Color tc=totalBaseColor;
                    tc.a=totalLabel.alpha;
                    totalLabel.color=tc;
                }
                if (binderLabel != null && trayAlpha.blocksRaycasts)
                {
                    var label=binderLabel;
                    binderLabel=null; // one diagnostic per reveal, after the tray has faded in
                    label.ForceMeshUpdate();
                    int visible=0;
                    for(int j=0;j<label.textInfo.characterCount;j++)
                        if(label.textInfo.characterInfo[j].isVisible) visible++;
                    string info=$"TCG BinderButton font.name={label.font?.name} text={label.text} " +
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
