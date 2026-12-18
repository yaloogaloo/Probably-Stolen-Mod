using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace SharedStorageChestV2
{
    public sealed class ModEntry : IMod
    {
        internal const string Id = "shared_storage_chest_v2";
        internal const string ChestId = "hypertech_bay";
        internal const string Marker = "shared_storage_chest_v2";
        internal const string LegacyId = "shared_storage_chest";
        internal const string LegacyReceipt = "purchase";
        private const string LegacyMarker = "SHARED_STORAGE_CHEST_RECEIPT";
        internal static bool Enabled { get; private set; }

        private static ModLog log;

        public void Init(ModManifest manifest)
        {
            log = new ModLog(manifest);
            ChestSize.Register(manifest.ID);
        }

        public void OnEnable()
        {
            Enabled = true;
            ModHook.OnModAssetsLoaded += ChestIcon.Load;
            ModHook.OnGameLoadedInit += ResetRun;
            ModHook.OnGameLoadedLate += ChestSession.OnLoaded;
            ModHook.OnNewGameStarted += ResetNewGame;
            ModHook.OnPlaceInventorInventoryItemLate += DoctorSales.OfferChest;
            var loaded = ModLoader.Mods.FirstOrDefault(mod => mod.Manifest.ID == Id);
            if (loaded != null)
                ChestIcon.Load(loaded);
        }

        public void OnDisable()
        {
            ModHook.OnModAssetsLoaded -= ChestIcon.Load;
            ModHook.OnGameLoadedInit -= ResetRun;
            ModHook.OnGameLoadedLate -= ChestSession.OnLoaded;
            ModHook.OnNewGameStarted -= ResetNewGame;
            ModHook.OnPlaceInventorInventoryItemLate -= DoctorSales.OfferChest;
            Enabled = false;
            ChestIcon.Clear();
            ResetRun();
        }

        private static void ResetNewGame(string scenario) => ResetRun();

        private static void ResetRun()
        {
            ChestSession.Reset();
            DoctorSales.Reset();
        }

        internal static bool IsShared(GameItem item)
        {
            if (item?.identifier != ChestId)
                return false;

            var tags = item.state?.dict;
            return tags != null &&
                ((tags.TryGetValue(Marker, out var marker) && marker.IsEnabled()) ||
                 (tags.TryGetValue(LegacyMarker, out var receipt) && !string.IsNullOrEmpty(receipt.GetString())));
        }

        internal static void Warn(string message)
        {
            try { log?.Warning(message); }
            catch (Exception) { }
        }

        internal static void Warn(string action, Exception error) => Warn($"{action}：{error.Message}");

        internal static void Log(string message)
        {
            try { log?.Log(message); }
            catch (Exception) { }
        }
    }

    [HarmonyPatch(typeof(GameItem), nameof(GameItem.GetDisplayName))]
    internal static class ChestName
    {
        private static void Postfix(GameItem __instance, bool __0, ref string __result)
        {
            if (ModEntry.Enabled && ModEntry.IsShared(__instance) &&
                (!__0 || !GeneralHelper.HasCustomName(__instance)))
                __result = "共享储物箱";
        }
    }

    [HarmonyPatch(typeof(GameItemElement), "ValidateSelectLocked")]
    internal static class ChestIcon
    {
        private static Sprite icon;

        internal static void Load(LoadedMod mod)
        {
            if (mod.Manifest.ID != ModEntry.Id)
                return;

            Clear();
            if (mod.Sprites.TryGetValue("shared_storage_chest", out var sprite) &&
                sprite && sprite.texture.width == 256 && sprite.texture.height == 256)
                icon = sprite;
        }

        internal static void Clear() => icon = null;

        private static void Postfix(GameItemElement __instance)
        {
            if (ModEntry.Enabled && ModEntry.IsShared(__instance))
            {
                Bind(__instance, __instance.background?.image);
                Bind(__instance, __instance.fakeBackground?.image);
            }
        }

        private static void Bind(GameItemElement element, Image image)
        {
            if (!image)
                return;

            // Keep the native item rect and draw the complete PNG within it, scaled to current footprint.
            if (icon)
            {
                if (image.type != Image.Type.Simple)
                    image.type = Image.Type.Simple;
                if (image.sprite != icon)
                    image.sprite = icon;
            }

            var shape = element.modifiedShape ?? element.shape;
            var ui = UISettings.current;
            if (shape != null && ui != null && ui.gridSize > 0)
            {
                var targetSize = new Vector2(shape.width * ui.gridSize, shape.height * ui.gridSize);
                if (image.rectTransform.sizeDelta != targetSize)
                    image.rectTransform.sizeDelta = targetSize;
            }
        }
    }
}
