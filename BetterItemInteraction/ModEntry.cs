using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;

namespace BetterItemInteraction
{
    public sealed class ModEntry : IMod
    {
        internal static ModLog Log;
        public void Init(ModManifest manifest)
        {
            Log = new ModLog(manifest);
            HoverEscapeClose.Enabled = ModHelper.GetConfig(manifest.ID).Define(
                "esc_hover_close", false, null,
                () => "ESC优先关闭鼠标悬停窗口",
                () => "默认关闭。手动开启并应用后，ESC 优先关闭鼠标悬停的窗口；关闭时，完全使用游戏原版 ESC 关闭顺序。应用后立即生效。\nDisabled by default. Enable and Apply to prioritize the hovered window; otherwise use the original ESC close order. No restart required.",
                requiresRestart: false);
            Log.Log($"Config registered: esc_hover_close={HoverEscapeClose.Enabled.Value}; Apply takes effect immediately");
            MultiQuickTransfer.Initialize();
            MultiTrash.Initialize();
            WaterFilterSwap.Initialize();
            HoverEscapeClose.Install("mod." + manifest.ID);
            Log.Log($"Loaded {manifest.ModVersion}");
        }
        public void OnEnable() { }
        public void OnDisable() { WaterFilterSwap.CancelCarry(); }
    }

    [HarmonyPatch(typeof(ItemMultiSelectHandler), "EndGroupDrag")]
    internal static class GroupDropPatch
    {
        static void Prefix()
        {
            VendingSceneDrop.Reset();
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = AccessTools.Method(typeof(GraphUtils), nameof(GraphUtils.TryAcceptAll));
            var calls = code.Where(i => i.Calls(original)).ToList();
            // First call: auto-insert into target GameItem. Second: explicit inventory drop (unchanged).
            if (calls.Count != 2) throw new InvalidOperationException("Expected two EndGroupDrag accept calls; found " + calls.Count);
            calls[0].operand = AccessTools.Method(typeof(AutoStorePatch), nameof(AutoStorePatch.StoreGroup));
            var raycast = AccessTools.Method(typeof(RenderHandler), "RaycastElement").MakeGenericMethod(typeof(GameItem));
            var targets = code.Where(i => i.Calls(raycast)).ToList();
            if (targets.Count != 1) throw new InvalidOperationException("Expected one EndGroupDrag item raycast");
            code.Insert(code.IndexOf(targets[0]) + 1, new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(VendingSceneDrop), nameof(VendingSceneDrop.ResolveGroupTarget))));
            return code;
        }
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
    internal static class AutoStorePatch
    {
        static MachineryTabs targetTabs;
        static GameInventory targetInventory;
        static void Prefix(ref GameItem ___lastItem, GameInventory ___lastInventory, GameItemElement ___currentItem)
        {
            VendingSceneDrop.Reset();
            if (___lastItem == null && ___lastInventory == null)
                ___lastItem = VendingSceneDrop.ResolveTarget(null, ___currentItem?.fakeBackground);
            targetTabs = null;
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = AccessTools.Method(typeof(GameItem), nameof(GameItem.TryFindOneValidInventorySlot));
            var matches = code.Where(i => i.Calls(original)).ToList();
            if (matches.Count != 1)
                throw new InvalidOperationException("Expected one EndDrag auto-store call; found " + matches.Count);
            // Preserve labels/exception boundaries and the two existing stack arguments.
            matches[0].opcode = OpCodes.Call;
            matches[0].operand = AccessTools.Method(typeof(AutoStorePatch), nameof(FindSelectedSlot));
            return code;
        }

        internal static int StoreGroup(GraphNodeStorage target, GameItem item, int amount)
        {
            targetTabs = null; targetInventory = null;
            if (!(target is GameItem box)) return GraphUtils.TryAcceptAll(target, item, amount);
            if (VendingSceneDrop.IsTarget(box)) return VendingSceneDrop.StoreGroup(item, amount);
            FindSelectedSlot(box, item);
            if (targetTabs == null) return GraphUtils.TryAcceptAll(target, item, amount);
            return GraphUtils.TryAcceptAll(targetInventory, item, amount);
        }

        static SlotMarker FindSelectedSlot(GameItem box, GameItem item)
        {
            if (VendingSceneDrop.IsTarget(box)) return VendingSceneDrop.FindSlot(item);
            var row = box.contentWindow?.childElement as MachineryPanelRow;
            var tabs = row?.GetPanel("storage")?.content as MachineryTabs;
            if (box.identifier != "storage_bay" && box.identifier != "storage_bay_gun" &&
                box.identifier != "storage_bay_chem" && box.identifier != "storage_bay_large")
                return box.TryFindOneValidInventorySlot(item);
            if (StorageExpansionHelper.GetExtraTabs(box) < 1 || tabs == null || tabs.count < 2)
                return box.TryFindOneValidInventorySlot(item);

            targetTabs = tabs;
            int selected = tabs.selected;
            // Closed windows restore this saved selection only when Show() runs.
            // Expansion creates exactly one tab group: the storage panel.
            if (!box.contentWindow.IsVisible() && box.IsTag("CONTENT_TABS_STRING"))
            {
                string saved = box.GetTagReadonly("CONTENT_TABS_STRING").GetString().Split(',')[0];
                if (int.TryParse(saved, out int remembered) && remembered >= 0 && remembered < tabs.count)
                    selected = remembered;
            }
            var inventory = tabs.GetTabInventory(selected);
            targetInventory = inventory;
            return inventory?.TryFindOneValidInventorySlot(item);
        }
    }
}
