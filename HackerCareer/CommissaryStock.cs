using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static CyberwareManufacturer.ModEntry;

namespace CyberwareManufacturer
{
    internal static class CommissaryStock
    {
        private const string StockType = Prefix + "equipment";
        private const string RowPrefix = Prefix + "commissary.";
        private static StockLayout layout;
        private static readonly (string Id, string Label, int StampPrice)[] Catalog =
        {
            (Items.Terminal, "terminal", 25),
            (Items.Chip, "chip", 6),
            ("printer", "printer", 35),
            ("printer_module_metal", "printer_module", 10),
            ("furnace", "furnace", 15),
            (Items.Battery, "battery", 6),
            ("system_module_quality", "quality_module", 10)
        };

        internal static void Restore()
        {
            var player = PlayerStore.Instance;
            player.afterhourState?.Remove(Prefix + "supplies");
            EnsureStock(player.commissaryData);
        }

        private static void EnsureStock(CommissaryData data)
        {
            foreach (var entry in Catalog)
            {
                if (data.GetItemData(entry.Id) != null) continue;
                data.commissaryItemDatas.Add(new CommissaryItemData
                {
                    identifier = entry.Id, price = entry.StampPrice, mainType = StockType,
                    StockCount = 1, maxStock = 1, restockPerDay = 1
                });
            }
        }

        internal static void HideRows()
        {
            var manager = CommissaryUIManager.Instance;
            if (manager == null) return;
            foreach (var row in manager.elementParent.GetComponentsInChildren<CommissaryElement>(true))
                if (row.name.StartsWith(RowPrefix, StringComparison.Ordinal)) row.gameObject.SetActive(false);
            layout?.Restore();
            layout = null;
        }

        [HarmonyPatch(typeof(CommissaryData), "RestockTypes")]
        private static class DailyRestock
        {
            private static void Postfix(CommissaryData __instance)
            {
                if (Enabled) __instance.HandleTypeRestock(StockType);
            }
        }

        [HarmonyPatch(typeof(CommissaryUIManager), nameof(CommissaryUIManager.OpenUI))]
        private static class NativeRows
        {
            private static void Prefix()
            {
                if (Enabled) EnsureStock(PlayerStore.Instance.commissaryData);
            }

            private static void Postfix(CommissaryUIManager __instance)
            {
                if (!Enabled) return;
                var rows = __instance.elementParent.GetComponentsInChildren<CommissaryElement>(true);
                var template = rows.FirstOrDefault(row => !row.name.StartsWith(RowPrefix, StringComparison.Ordinal));
                if (template == null) return;
                if (layout == null || layout.Panel != __instance.panel.transform)
                    layout = new StockLayout(__instance, (RectTransform)template.transform);
                foreach (var entry in Catalog)
                {
                    var row = rows.FirstOrDefault(candidate => candidate.id == entry.Id);
                    if (row == null)
                    {
                        row = UnityEngine.Object.Instantiate(template, template.transform.parent);
                        row.name = RowPrefix + entry.Id;
                        row.id = entry.Id;
                        if (row.productName.GetComponent("LocalizeStringEvent") is Behaviour localizer)
                            localizer.enabled = false;
                        var item = DirectoryMaster.Create<GameItem>(entry.Id);
                        var icon = row.GetComponentsInChildren<Image>(true).FirstOrDefault(image => image.name == "Image");
                        if (item is GameItemElement preview && icon != null)
                        {
                            icon.sprite = preview.ResolveSpriteByName(preview.spritePath);
                            icon.preserveAspect = true;
                        }
                        item?.Destroy();
                        row.buyButton.onClick = new Button.ButtonClickedEvent();
                        row.buyButton.onClick.AddListener(row.OnBuyClick);
                    }
                    if (row.name != RowPrefix + entry.Id) continue;
                    row.productName.text = L(entry.Label);
                    row.gameObject.SetActive(true);
                }
            }
        }

        private sealed class StockLayout
        {
            internal readonly RectTransform Panel;
            private readonly RectTransform list;
            private readonly AdvancedHorizontalFlowLayoutGroup flow;
            private readonly RectTransform[] footer;
            private readonly float addedHeight, originalSpacing;

            internal StockLayout(CommissaryUIManager manager, RectTransform template)
            {
                const float rowSpacing = 16;
                Panel = (RectTransform)manager.panel.transform;
                list = (RectTransform)template.parent;
                flow = list.GetComponent<AdvancedHorizontalFlowLayoutGroup>();
                originalSpacing = flow.spacingY;
                footer = new[] { Panel.Find("RedeemButton"), Panel.Find("RedeemLotteryButton") }
                    .OfType<RectTransform>().ToArray();
                addedHeight = template.rect.height + rowSpacing;
                flow.spacingY = rowSpacing;
                Resize(addedHeight);
            }

            internal void Restore()
            {
                if (Panel == null) return;
                flow.spacingY = originalSpacing;
                Resize(-addedHeight);
            }

            private void Resize(float height)
            {
                Panel.sizeDelta += Vector2.up * height;
                list.sizeDelta += Vector2.up * height;
                foreach (var button in footer) button.anchoredPosition -= Vector2.up * (height / 2);
            }
        }
    }
}
