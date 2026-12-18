using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SharedStorageChestV2
{
    internal static class ChestSize
    {
        private const string ConfigKey = "compact_storage_chest";
        private static ConfigEntry<bool> compactEntry;

        internal static void Register(string modId)
        {
            if (compactEntry != null)
                return;

            compactEntry = ModHelper.GetConfig(modId).Define(
                ConfigKey,
                false,
                null,
                () => IsChinese() ? "紧凑型储物箱（2×2）" : "Compact Storage Chest (2×2)",
                () => IsChinese()
                    ? "默认关闭（3×3）。开启后共享储物箱占格变为 2×2，内部两张 16×30 存储页与共享功能不变；仅影响共享储物箱。若恢复 3×3 时当前位置空间不足，将在移动到有足够 3×3 空间的位置或重新读档时安全应用。"
                    : "Disabled by default (3×3). When enabled, the Shared Storage Chest uses a 2×2 footprint while keeping both 16×30 storage sheets and all sharing features unchanged. Only affects the Shared Storage Chest. If the current spot lacks 3×3 space when disabled, it will apply safely once moved to a spot with enough room or reloaded.",
                requiresRestart: false);
            compactEntry.OnChanged += _ => ApplyToActiveWorld();
        }

        internal static bool IsCompactEnabled()
        {
            try { return compactEntry?.Value == true; }
            catch (Exception) { return false; }
        }

        internal static int TargetDimension() => IsCompactEnabled() ? 2 : 3;

        internal static void ApplyToActiveWorld()
        {
            if (!ModEntry.Enabled)
                return;

            try
            {
                if (PlayerStore.Instance == null || EmporiumEntry.Instance == null)
                    return;

                foreach (var chest in ChestSession.FindOwnedChests())
                    TryApply(chest);

                var offer = DoctorSales.CurrentOffer;
                if (offer != null)
                    TryApply(offer);
            }
            catch (Exception error)
            {
                ModEntry.Warn("应用共享箱尺寸设置失败", error);
            }
        }

        internal static bool TryApply(GameItem chest)
        {
            if (!ModEntry.Enabled || chest == null || !ModEntry.IsShared(chest))
                return false;

            try
            {
                int dim = TargetDimension();
                var current = chest.shape;
                if (current != null && current.width == dim && current.height == dim && IsSolidRect(current))
                    return true;

                var builder = current != null
                    ? new GridShapeBuilder(dim, dim)
                        .SetTransform(current.minX, current.minY, current.flipped, current.orientation)
                    : new GridShapeBuilder(dim, dim);
                var candidate = builder.SetDataFill(1).Build();

                var parent = chest.parentInventory;
                if (parent != null && !CanResizeInPlace(parent, chest, candidate, out var reason))
                {
                    ModEntry.Warn($"共享储物箱当前位置无法切换为 {dim}×{dim}（{reason}），暂保持 {current?.width ?? 3}×{current?.height ?? 3}，移动到足够空间后将自动切换");
                    return false;
                }

                chest.SetShape(candidate);
                parent?.Validate();
                OverlayHandler.current?.UpdateInventoryStateUI();
                return true;
            }
            catch (Exception error)
            {
                ModEntry.Warn("调整共享箱占格尺寸失败", error);
                return false;
            }
        }

        private static bool CanResizeInPlace(GameInventory parent, GameItem chest, GridShape candidate, out string reason)
        {
            if (parent is GameGridInventory || parent is GameGridScrollableInventory)
            {
                var ignored = new List<GameItem> { chest };
                if (parent.CheckShapePlacement(chest, candidate, ignored))
                {
                    var slot = new SlotMarker
                    {
                        item = chest,
                        inventory = parent,
                        itemGridShape = candidate
                    };
                    if (parent.CheckChangeParentShapeStateModifier(chest, slot, candidate, chest.modifiedState))
                    {
                        reason = null;
                        return true;
                    }
                    reason = "父级形状修正冲突";
                    return false;
                }

                reason = DescribePlacementFailure(parent, chest, candidate);
                return false;
            }

            if (parent.CheckInventorySlotStillValid(chest, candidate, chest.modifiedState))
            {
                reason = null;
                return true;
            }
            reason = "目标槽位校验未通过";
            return false;
        }

        private static string DescribePlacementFailure(GameInventory parent, GameItem chest, GridShape candidate)
        {
            if (parent is GameGridInventory grid)
            {
                if (!candidate.FullyIntersects(grid.inventoryShape, (b, bo) => b != 1 || bo == 0))
                    return "超出网格边界";
            }
            else if (parent is GameGridScrollableInventory scrollable)
            {
                if (!candidate.FullyIntersectsRect(scrollable.width, scrollable.height, (b, bo) => b != 1 || bo == 0))
                    return "超出滚动网格边界";
            }

            foreach (var other in parent.childItems)
            {
                if (!ReferenceEquals(other, chest) && candidate.Intersects(other.modifiedShape, null))
                    return $"与物品「{other.GetDisplayName(true)}」占格冲突";
            }
            return "物品状态校验未通过";
        }

        private static bool IsSolidRect(GridShape shape)
        {
            for (int y = 0; y < shape.height; y++)
                for (int x = 0; x < shape.width; x++)
                    if (shape.GetLocal(x, y) == 0)
                        return false;
            return true;
        }

        private static bool IsChinese()
        {
            try
            {
                var code = LocHelper.GetCurrentLocaleCode();
                return !string.IsNullOrEmpty(code) &&
                    code.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(GameGridInventory), nameof(GameGridInventory.UncheckedAccept))]
    internal static class ChestPlacementSizeSync
    {
        private static void Postfix(GameItem __0, bool __result)
        {
            if (__result && ModEntry.Enabled && !SaveManager.IsDecoding && ModEntry.IsShared(__0))
                ChestSize.TryApply(__0);
        }
    }

    [HarmonyPatch(typeof(GameGridScrollableInventory), nameof(GameGridScrollableInventory.UncheckedAccept))]
    internal static class ChestScrollablePlacementSizeSync
    {
        private static void Postfix(GameItem __0, bool __result)
        {
            if (__result && ModEntry.Enabled && !SaveManager.IsDecoding && ModEntry.IsShared(__0))
                ChestSize.TryApply(__0);
        }
    }
}
