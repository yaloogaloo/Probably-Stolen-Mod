using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace SharedStorageChest;

internal static class SharedChestItem
{
    internal const string NativeId = "hypertech_bay";
    internal const int Price = 5000;
    internal const string ChestTag = "SHARED_STORAGE_CHEST_RECEIPT";
    internal const string OfferTag = "SHARED_STORAGE_CHEST_OFFER";

    internal static bool IsChest(GameItem item) => item != null && (item.identifier == ModEntry.Id ||
        item.identifier == NativeId && (item.IsTag(OfferTag) || !string.IsNullOrEmpty(Receipt(item))));

    internal static bool HasOfferTag(GameItem item) => item?.identifier == NativeId && item.IsTag(OfferTag);

    internal static bool IsOffer(GameItem item) => HasOfferTag(item) && !GeneralHelper.IsItemOwned(item);

    internal static bool IsPurchased(GameItem item) => item?.identifier == NativeId && GeneralHelper.IsItemOwned(item) &&
        !string.IsNullOrEmpty(Receipt(item)) && Receipt(item) == ModEntry.Get(PlayerStore.Instance, ModEntry.ReceiptKey);

    private static string Receipt(GameItem item) => item.GetTagReadonly(ChestTag)?.GetString();

    internal static GameItem CreateOffer()
    {
        var item = DirectoryMaster.Item(NativeId, false);
        item.EnableTag(OfferTag, false);
        item.SetValue(Price).Validate();
        return item;
    }

    internal static GameGridInventory[] Sheets(PixelWindow window)
    {
        if (window?.childElement is not MachineryPanelRow row ||
            row.GetPanel("storage")?.content is not MachineryTabs tabs || tabs.count != 2 ||
            tabs.GetTabInventory(0) is not GameGridInventory first || tabs.GetTabInventory(1) is not GameGridInventory second)
            return null;
        return new[] { first, second };
    }

    [HarmonyPatch(typeof(GameItem), nameof(GameItem.GetDisplayName))]
    private static class DisplayName
    {
        private static void Postfix(GameItem __instance, ref string __result)
        {
            if (IsChest(__instance) && !GeneralHelper.HasCustomName(__instance))
                __result = ModEntry.Chinese ? "共享储物箱" : "Shared Storage Chest";
        }
    }

    private static Sprite icon;

    internal static void LoadIcon(LoadedMod mod)
    {
        if (mod.Manifest.ID != ModEntry.Id) return;
        if (mod.Sprites.TryGetValue(ModEntry.Id, out var sprite) && sprite != null &&
            sprite.texture.width == 256 && sprite.texture.height == 256)
        {
            icon = sprite;
            return;
        }

        ClearIcon();
        ModEntry.Log?.Error("Could not load the 256x256 icon Textures/Items/shared_storage_chest.png. Using the original Hypertech Storage Bay icon.");
    }

    internal static void ClearIcon() => icon = null;

    [HarmonyPatch(typeof(GameItemElement), "ValidateSelectLocked")]
    private static class SharedSprite
    {
        private static void Postfix(GameItemElement __instance)
        {
            if (icon == null || __instance.identifier != NativeId || !IsChest(__instance)) return;

            ApplyIcon(__instance.background.image);
            ApplyIcon(__instance.fakeBackground.image);
        }

        private static void ApplyIcon(Image image)
        {
            // Draw the whole texture inside the native rect, including when the
            // game's image prefab uses tiled rendering for atlas sprites.
            image.type = Image.Type.Simple;
            image.sprite = icon;
        }
    }

    // Only change the in-memory nodes passed to the game's normal decoder. The
    // original file and global inventory remain recoverable until a native save.
    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.DecodeNodes))]
    private static class UpgradeLegacyShell
    {
        private static void Prefix(List<SaveItemNode> __0)
        {
            try { Upgrade(__0); }
            catch (Exception error) { ModEntry.Report("Legacy shared chest migration paused: " + error.Message); }
        }

        private static void Upgrade(List<SaveItemNode> nodes)
        {
            var purchase = ModEntry.Get(PlayerStore.Instance, ModEntry.ReceiptKey);
            if (string.IsNullOrEmpty(purchase) || nodes == null) return;
            foreach (var node in nodes)
            {
                if (node.identifier != ModEntry.Id || node.childItems?.Count != 0 ||
                    node.itemState?.dict.TryGetValue(ChestTag, out var receipt) != true || receipt.GetString() != purchase)
                    continue;

                var native = DirectoryMaster.Item(NativeId, true);
                try
                {
                    var shape = new GridShapeBuilder(native.shape);
                    var placement = new GridShapeBuilder(native.modifiedShape).SetTransform(node.itemModifiedShape);
                    var state = native.state.Clone();
                    state.GetTag(ChestTag).SetString(purchase);
                    var types = new List<string>(native.itemTypes);
                    node.identifier = NativeId;
                    node.itemShape = shape;
                    node.itemModifiedShape = placement;
                    node.itemState = state;
                    node.spriteAtlasPath = native.spriteAtlasPath;
                    node.spritePath = native.spritePath;
                    node.name = native.name;
                    node.shortDescription = native.shortDescription;
                    node.flavorText = native.flavorText;
                    node.itemTypes = types;
                    ModEntry.Log?.Log("Restored the legacy shared chest as a native Hypertech bay; save overnight to persist the migration.");
                }
                finally { native.Destroy(); }
            }
        }
    }
}
