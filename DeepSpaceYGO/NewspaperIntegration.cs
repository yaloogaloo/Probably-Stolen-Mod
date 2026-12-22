using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceYGO
{
    // Coordinates follow the 728 x 932 newspaper panel in the shipped scene.
    // The panel itself supplies the aged paper, masthead and double rule.
    internal sealed class TcgNewspaperPager : MonoBehaviour
    {
        private NewsUIManager mgr;
        private RectTransform sheet, page, button;
        private TextMeshProUGUI flipLabel, folio;
        private RawImage corner;
        private bool showing, pendingAudit;
        private readonly List<GameObject> suppressed=new List<GameObject>();
        private readonly TextMeshProUGUI[] titles=new TextMeshProUGUI[4], bodies=new TextMeshProUGUI[4];
        private readonly RawImage[] photos=new RawImage[4];
        private readonly List<TextMeshProUGUI> labels=new List<TextMeshProUGUI>();
        private static readonly Dictionary<string,Texture2D> newsTexCache=new Dictionary<string,Texture2D>();
        private static readonly Color Ink=new Color32(42,38,31,255);
        private static readonly Color Red=new Color32(123,63,46,255);
        private static readonly Color Olive=new Color32(59,82,51,255);
        private static readonly Color Sepia=new Color32(79,68,51,255);
        private static readonly Color Rule=new Color32(116,112,98,184);

        internal void Bind(NewsUIManager manager)
        {
            mgr=manager;
            sheet=manager.uiGameObject.GetComponent<RectTransform>();
            if(sheet==null) return;
            if(page==null) Build();
            ResetToNativePage();
        }

        private static RectTransform Region(Transform parent,string name,float x,float y,float w,float h)
        {
            var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent,false);
            r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
            r.anchoredPosition=new Vector2(x,-y);
            r.sizeDelta=new Vector2(w,h);
            return r;
        }

        private static Image Print(Transform parent,string name,float x,float y,float w,float h,Color ink)
        {
            var image=Region(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
            image.color=ink;
            image.raycastTarget=false;
            return image;
        }

        private static void BindChinese(TextMeshProUGUI label)
        {
            var loader=FontLoader.Instance;
            if(loader!=null && loader.simplifiedChineseFont!=null)
                label.font=loader.simplifiedChineseFont;
        }

        private TextMeshProUGUI Text(Transform parent,string name,float x,float y,float w,float h,
            float size,Color color,bool body=false)
        {
            var t=Region(parent,name,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            BindChinese(t);
            t.richText=false;
            t.color=color;
            t.fontStyle=body ? FontStyles.Normal : FontStyles.Bold;
            t.alignment=body ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Center;
            t.enableWordWrapping=body;
            t.fontSize=t.fontSizeMax=size;
            t.fontSizeMin=12;
            t.enableAutoSizing=true;
            t.overflowMode=TextOverflowModes.Truncate;
            t.raycastTarget=false;
            labels.Add(t);
            return t;
        }

        private TextMeshProUGUI Ribbon(string name,int y,Color color,bool section=false)
        {
            float w=section ? 134 : 108;
            var tab=Print(page,name,52,y,w,27,color);
            Print(page,name+" rule",52+w+11,y+13,626-w-11,section?2:1.5f,section?Ink:Rule);
            return Text(tab.transform,"Label",4,0,w-8,27,18,Color.white);
        }

        // Both local illustrations are 240 x 150. Letterbox any future replacements.
        private RawImage Photo(string name,float x,float y,float width)
        {
            float height=width*150/240;
            var frame=Print(page,name,x-2,y-2,width+4,height+4,Sepia);
            var slot=Region(frame.transform,"Inset",2,2,width,height);
            var img=Region(slot,"Print",0,0,width,height).gameObject.AddComponent<RawImage>();
            img.raycastTarget=false;
            return img;
        }

        private void Build()
        {
            // No graphic on this root: never duplicate the paper sprite or its printed rules.
            page=Region(sheet,"TCG_Newspaper_Page3",0,0,728,932);
            Ribbon("Section",218,new Color32(130,56,46,255),true).text="YGO 专版";
            Print(page,"Column divider",411,256,1.5f,348,Sepia);
            titles[0]=Text(page,"Champion title",52,251,344,50,32,Red);
            bodies[0]=Text(page,"Champion copy",54,314,340,57,19,Ink,true);
            photos[0]=Photo("Champion",54,383,340);

            titles[2]=Text(page,"Market title",428,251,250,50,27,Olive);
            photos[2]=Photo("Market",430,312,246);
            bodies[2]=Text(page,"Market copy",428,479,250,127,18,Ink,true);

            titles[1]=Ribbon("Ban",644,Red);
            bodies[1]=Text(page,"Ban copy",52,690,626,88,19,Ink,true);
            var byline=Text(page,"Byline",388,798,290,28,16,new Color32(89,83,72,255));
            byline.alignment=TextAlignmentOptions.MidlineRight;
            byline.fontStyle=FontStyles.Italic;
            byline.text="—— 卡牌委员会";
            Text(page,"Page number",280,895,168,32,19,Ink).text="第三版 | 共三版";

            // Use the live newspaper's corner art only when that renderer is present.
            corner=Region(page,"Return corner",0,848,144,84).gameObject.AddComponent<RawImage>();
            corner.uvRect=new Rect(1,0,-1,1);
            var cornerButton=corner.gameObject.AddComponent<Button>();
            cornerButton.targetGraphic=corner;
            cornerButton.onClick.AddListener(()=>SetPage(false));

            // Stay outside the native 144-unit folded corner and the centred folio.
            button=Region(sheet,"TCG_Newspaper_FlipBtn",449,894,126,34);
            var hit=button.gameObject.AddComponent<Image>();
            hit.color=new Color32(128,89,46,14);
            var edge=new Color32(87,69,46,156);
            Print(button,"Top",0,0,126,1,edge);
            Print(button,"Bottom",0,33,126,1,edge);
            Print(button,"Left",0,1,1,32,edge);
            Print(button,"Right",125,1,1,32,edge);
            flipLabel=Text(button,"Label",4,1,118,32,16,Sepia);
            var turn=button.gameObject.AddComponent<Button>();
            turn.targetGraphic=hit;
            turn.onClick.AddListener(()=>SetPage(!showing));
            page.gameObject.SetActive(false);
        }

        private void Suppress(GameObject go)
        {
            if(go==null || !go.activeSelf) return;
            suppressed.Add(go);
            go.SetActive(false);
        }

        private void HideArticles()
        {
            var nav=sheet.Find("Newspaper page navigation");
            var fold=nav!=null ? nav.GetComponentsInChildren<RawImage>(true)
                .FirstOrDefault(img=>img.name=="Turn page" && img.gameObject.activeInHierarchy && img.texture!=null) : null;
            corner.texture=fold!=null ? fold.texture : null;
            corner.gameObject.SetActive(corner.texture!=null);
            Suppress(mgr.layout1);
            Suppress(mgr.layout2);
            Suppress(mgr.layout3);
            Suppress(mgr.layout4);
            // Optional illustrated newspaper adds its own graphics outside Layout1..4.
            // Hide navigation as a unit so the original wheel/turn handlers also pause.
            foreach(var r in sheet.GetComponentsInChildren<RectTransform>(true))
            {
                if(!r.gameObject.activeInHierarchy || r.IsChildOf(page) || r.IsChildOf(button)) continue;
                switch(r.name)
                {
                    case "Newspaper page navigation":
                    case "Folio rule":
                    case "柜台笑谈":
                    case "街头剪贴":
                    case "Column rule":
                    case "News column divider":
                    case "Companion photograph":
                    case "News photograph":
                    case "Printed photograph":
                        Suppress(r.gameObject);
                        break;
                }
            }
            if(folio!=null && folio.gameObject.activeInHierarchy) Suppress(folio.gameObject);
        }

        internal static string ThreePages(string value) => value
            .Replace("共二版","共三版").Replace("共2版","共3版")
            .Replace("1/2","1/3").Replace("2/2","2/3")
            .Replace("1 / 2","1 / 3").Replace("2 / 2","2 / 3");

        private void SyncFolio()
        {
            // The other pager creates Folio after PopulateUI and rewrites it on every turn.
            if(folio==null)
            {
                var nav=sheet.Find("Newspaper page navigation");
                var node=nav!=null ? nav.Find("Folio") : null;
                if(node!=null) folio=node.GetComponent<TextMeshProUGUI>();
                if(nav!=null)
                    foreach(Transform child in nav)
                        if(child.name=="Folio rule" && ((RectTransform)child).anchoredPosition.x>0)
                            child.gameObject.SetActive(false);
            }
            if(folio==null || string.IsNullOrEmpty(folio.text)) return;
            var current=folio.text;
            var revised=ThreePages(current);
            if(revised!=current) folio.text=revised;
        }

        internal void ResetToNativePage()
        {
            showing=pendingAudit=false;
            if(page==null) return;
            page.gameObject.SetActive(false);
            foreach(var go in suppressed) if(go!=null) go.SetActive(true);
            suppressed.Clear();
            BindChinese(flipLabel);
            flipLabel.text="▶ YGO 专版";
            button.SetAsLastSibling();
            SyncFolio();
        }

        private void OnDisable()
        {
            if(showing) ResetToNativePage();
        }

        private void SetPage(bool third)
        {
            if(page==null || showing==third) return;
            if(mgr.audioSourcePickup!=null) mgr.audioSourcePickup.Play();
            if(!third) { ResetToNativePage(); return; }
            var entry=Entry.Active;
            if(entry==null) return;
            var blocks=entry.BuildNewspaperPage3Blocks();
            for(int i=0;i<blocks.Length;i++)
            {
                titles[i].text=blocks[i].title;
                bodies[i].text=blocks[i].body;
                if(photos[i]==null) continue;
                var img=photos[i];
                var tex=LoadNewsTexture(entry.ModId,blocks[i].texPath);
                img.transform.parent.parent.gameObject.SetActive(tex!=null);
                if(tex==null) continue;
                img.texture=tex;
                var slot=(RectTransform)img.transform.parent;
                var fit=CardImages.Fit(tex.width,tex.height,slot.rect.width,slot.rect.height);
                img.rectTransform.sizeDelta=new Vector2(fit.width,fit.height);
                img.rectTransform.anchoredPosition=new Vector2((slot.rect.width-fit.width)/2,(fit.height-slot.rect.height)/2);
            }
            HideArticles();
            showing=pendingAudit=true;
            page.gameObject.SetActive(true);
            page.SetAsLastSibling();
            button.SetAsLastSibling();
            flipLabel.text="◀ 返回原版";
        }

        private void Update()
        {
            if(page==null) return;
            if(!showing && (Input.GetKeyDown(KeyCode.RightArrow)||Input.GetKeyDown(KeyCode.PageDown))) SetPage(true);
            else if(showing && (Input.GetKeyDown(KeyCode.LeftArrow)||Input.GetKeyDown(KeyCode.PageUp))) SetPage(false);
        }

        private void LateUpdate()
        {
            if(page==null) return;
            if(!showing) { SyncFolio(); return; }
            if(!pendingAudit || FontLoader.Instance==null || FontLoader.Instance.simplifiedChineseFont==null) return;
            pendingAudit=false;
            foreach(var t in labels) Audit(t);
        }

        private static bool Han(char c) => c >= '\u3400' && c <= '\u9fff';

        private static void Audit(TextMeshProUGUI label)
        {
            BindChinese(label);
            label.ForceMeshUpdate();
            var info = label.textInfo;
            int visible = 0, han = 0, expected = label.text.Count(Han);
            for (int i = 0; i < info.characterCount; i++)
            {
                var c = info.characterInfo[i];
                if (!c.isVisible) continue;
                visible++;
                if (Han(c.character) && c.index < label.text.Length && c.character == label.text[c.index]) han++;
            }
            string msg = $"[DeepSpaceYGO] News3 {label.transform.parent.name}/{label.name} font.name={label.font.name} text={label.text} visible={visible} han={han}/{expected} size={label.fontSize} rect={label.rectTransform.rect.size} overflow={label.isTextOverflowing}";
            if (han != expected || label.isTextOverflowing || label.isTextTruncated) Debug.LogWarning(msg);
            else Debug.Log(msg);
        }

        private static Texture2D LoadNewsTexture(string modId, string relPath)
        {
            if (newsTexCache.TryGetValue(relPath, out var cached) && cached != null) return cached;
            var bytes = ModHelper.ReadModFileBytes(modId, relPath);
            if (bytes == null || bytes.Length < 16) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(tex, bytes, true))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            newsTexCache[relPath] = tex;
            return tex;
        }

    }

    public sealed partial class Entry
    {
        internal string ModId => id;

        internal readonly struct NewsBlock
        {
            public readonly string title;
            public readonly string body;
            public readonly string texPath;
            public NewsBlock(string title, string body, string texPath)
            {
                this.title = title;
                this.body = body;
                this.texPath = texPath;
            }
        }

        internal NewsBlock[] BuildNewspaperPage3Blocks()
        {
            var week = league?.current;
            var result = league?.result;
            bool hasResult = result != null && result.Settled;

            // 1. 上周夺冠
            string champBody;
            if (hasResult)
            {
                string champName = result.players[result.order[0]].name;
                champBody = $"恭喜{champName}选手夺得冠军。";
            }
            else
            {
                champBody = "首届决斗大赛正在火热进行中，本周日将揭晓首位冠军！";
            }

            // 2. 禁卡
            string banBody;
            if (hasResult && result.banned != null && result.banned.Length >= 2)
            {
                string ban1 = CardName(result.banned[0]);
                string ban2 = CardName(result.banned[1]);
                banBody = result.banned.Length > 2
                    ? $"经过卡牌委员会讨论，{ban1}、{ban2}等 {result.banned.Length} 张卡太过强势，将设为禁卡。"
                    : $"经过卡牌委员会讨论，{ban1}和{ban2}卡太过强势，将设为禁卡。";
            }
            else if (hasResult && result.banned != null && result.banned.Length == 1)
            {
                string ban1 = CardName(result.banned[0]);
                banBody = $"经过卡牌委员会讨论，{ban1}卡太过强势，将设为禁卡。";
            }
            else
            {
                banBody = "卡牌委员会正在评估本周赛事表现，首期禁卡名单将于下周一公布。";
            }

            // 3. 卡牌价格波动
            string marketBody;
            if (hasResult)
            {
                string champName = result.players[result.order[0]].name;
                var coldIds = (result.cold != null && result.cold.Length > 0)
                    ? result.cold
                    : (result.players[result.order[result.order.Length - 1]].deck ?? Array.Empty<string>());
                var coldNames = coldIds.Select(CardName).Where(n => !string.IsNullOrEmpty(n)).Distinct().Take(2).ToArray();
                string coldMention = coldNames.Length >= 2
                    ? $"{coldNames[0]}、{coldNames[1]}等卡"
                    : (coldNames.Length == 1 ? $"{coldNames[0]}等卡" : "部分冷门卡");
                marketBody = $"{champName}选手的主力卡成为热门卡，价格大涨；{coldMention}则成为冷门卡。";
            }
            else
            {
                marketBody = "本周赛事尚未结算，热门卡与冷门卡行情将在下周一同步更新。";
            }

            return new[]
            {
                new NewsBlock("上周夺冠", champBody, "Textures/news_champion.png"),
                new NewsBlock("禁卡公告", banBody, null),
                new NewsBlock("卡牌价格波动", marketBody, "Textures/news_market.png")
            };
        }
    }

    [HarmonyPatch(typeof(NewsUIManager))]
    internal static class NewsUIManagerPatch
    {
        [HarmonyPostfix, HarmonyPatch("PopulateUI")]
        private static void OnPopulate(NewsUIManager __instance)
        {
            if (Entry.Active == null || __instance == null || __instance.uiGameObject == null) return;
            var uiObj = __instance.uiGameObject;
            var pager = uiObj.GetComponent<TcgNewspaperPager>() ?? uiObj.AddComponent<TcgNewspaperPager>();
            pager.Bind(__instance);
        }

        [HarmonyPostfix, HarmonyPatch("CloseUI")]
        private static void OnClose(NewsUIManager __instance)
        {
            __instance?.uiGameObject?.GetComponent<TcgNewspaperPager>()?.ResetToNativePage();
        }
    }
}
