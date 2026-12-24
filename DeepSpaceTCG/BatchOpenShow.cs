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
        // Quick opening starts at the settled frame of the manual reveal.
        private sealed partial class TearShow
        {
            readonly List<PackPage> pages;
            readonly List<Card> allCards;
            readonly List<Card> depositedCards;
            List<Card> SettlementCards => depositedCards ?? allCards ?? batch.Cards;
            internal bool ResultVisible => tray != null && tray.gameObject.activeSelf;
            int pageIndex;
            long grandTotal;
            Transform navigation;

            void ShowPage(int index)
            {
                if (index < 0 || index >= pages.Count || disposed) return;
                if (tray != null)
                {
                    if (index == pageIndex) return;
                    tray.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(tray.gameObject);
                }
                else grandTotal = pages.Sum(p => p.TotalValue);

                pageIndex = index;
                var page = pages[index];
                DrawCards(new Batch(page.Cards.ToList(), new HashSet<string>(), ""));
                CreateTray();
                Frame();
                foreach (var _ in BuildResultCards()) { }
                if (pages.Count == 1)
                {
                    BuildTotal();
                    totalLabel.text = $"{page.TotalValue:N0}¢";
                    totalLabel.alpha = 1f;
                }
                else PageControls();
                ready = true;
                finish = revealEnd + 1f;
                trayAlpha.alpha = 1f;
                trayAlpha.blocksRaycasts = true;
                tray.gameObject.SetActive(true);
                for (int i = 0; i < slots.Length; i++)
                {
                    hover[i] = 0;
                    cardCounted[i] = urTriggered[i] = true;
                    AnimateCard(i, 0);
                }
            }

            void PageSummary()
            {
                var page = pages[pageIndex];
                var summary = Label(tray, L.F("BatchOpen.summary", pages.Count, $"{grandTotal:N0}¢"),
                    76, 12, 548, 30, 21, Gold);
                var sub = Label(tray, L.F("BatchOpen.packTotal", $"{page.TotalValue:N0}¢", CardPool.Grades[page.MaxRank]),
                    76, 41, 548, 24, 15, RGB(0xc8b9a6));
                summary.alignment = sub.alignment = TextAlignmentOptions.MidlineLeft;
                ScriptFontSwap.Apply(summary, summary.text);
                ScriptFontSwap.Apply(sub, sub.text);
            }

            void PageControls()
            {
                if (navigation != null)
                {
                    navigation.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(navigation.gameObject);
                }
                var bar = Box(ui.Body, 380, 504, 340, 44, RGB(0x1b1715));
                bar.raycastTarget = true;
                navigation = bar.transform;
                Box(navigation, 0, 0, 340, 2, RGB(0x52463f));
                var label = Label(navigation, L.F("BatchOpen.page", pageIndex + 1, pages.Count),
                    74, 5, 192, 34, 18, Gold);
                ScriptFontSwap.Apply(label, label.text);
                Arrow(8, "<", pageIndex - 1);
                Arrow(274, ">", pageIndex + 1);
            }

            void Arrow(int x, string symbol, int target)
            {
                bool available = target >= 0 && target < pages.Count;
                var button = Box(navigation, x, 5, 58, 34, RGB(available ? 0x4b3b30 : 0x231d1a));
                button.raycastTarget = true;
                Label(button.transform, symbol, 0, 0, 58, 34, 22, available ? Gold : RGB(0x66594f));
                if (available) Click(button, () => ShowPage(target));
            }

            void TickPage(float dt)
            {
                if (pages.Count > 1 && owner.zoomOverlay == null)
                {
                    float scroll = Input.mouseScrollDelta.y;
                    if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A) || scroll > .1f)
                        ShowPage(pageIndex - 1);
                    else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D) || scroll < -.1f)
                        ShowPage(pageIndex + 1);
                }
                UpdatePremiumVisuals();
                for (int i = 0; i < slots.Length; i++) AnimateCard(i, dt);
            }
        }
    }
}
