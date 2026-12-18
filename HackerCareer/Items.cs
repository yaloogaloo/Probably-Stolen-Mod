using System;
using HarmonyLib;
using static CyberwareManufacturer.ModEntry;

namespace CyberwareManufacturer
{
    internal static class Items
    {
        internal const string Arm = Prefix + "salvage_arm", Chip = Prefix + "salvage_arm_chip";
        internal const string Terminal = Prefix + "unlock_terminal", Battery = "energy_credit";
        internal const string Condition = Prefix + "condition";
        internal const string CyberwareType = Prefix + "cyberware";
        private const string Output = Prefix + "output_percent", Active = "active_cyberware";

        internal static GameItem Make(string id, string key, int value, string sprite = null)
        {
            var item = ItemDirectory.CreateEmptyItem(id);
            item.name = L(key);
            item.shortDescription = L(key + "_desc");
            item.SetSpriteAndShapeFromMod(Id, sprite ?? key);
            return item.SetValue(value).SetStack(1);
        }

        internal static GameItem SpawnOwned(string id) => ModHelper.SetItemOwnerShip(ModHelper.SpawnItem(id), true);
        internal static bool IsCyberware(GameItem item) => item?.identifier == Arm;
        internal static int Rate(GameItem item) => Math.Max(Balance.InitialOutput, Get(item, Output));
        internal static int Integrity(GameItem item) => Math.Clamp(Get(item, Condition), 0, Balance.MaxCondition);
        internal static void Select(int itemId) => ModHelper.SetAfterhourCounter(Id, Active, itemId);
        internal static int ActiveId => PlayerStore.HasInstance ? ModHelper.GetAfterhourCounter(Id, Active, 0) : 0;

        internal static GameItem CreateArm()
        {
            var item = Make(Arm, "arm", Balance.ArmBasePrice);
            // The transparent hand still occupies, and can be picked up from, all four cells.
            item.SetShape(new GridShapeBuilder(2, 2).SetDataFill(1).Build());
            if (item is GameItemElement element)
                element.background.image.alphaHitTestMinimumThreshold = 0f;
            item.SetType("TOOL");
            item.SetGameItemType(CyberwareType);
            Set(item, Output, Balance.InitialOutput);
            Set(item, Condition, Balance.MaxCondition);
            item.onLoaded = RestoreArm;
            item.mayActivateSlotItemFunc = (part, inv, slot) => CanToggle(part);
            item.canActivateSlotItemFunc = item.mayActivateSlotItemFunc;
            item.onActivateSlotItemFunc = (part, inv, slot) => Toggle(part);
            Refresh(item);
            return item;
        }

        private static void RestoreArm(GameItem item)
        {
            const string oldHundredths = Prefix + "output_bp", oldWhole = Prefix + "output";
            if (item.state.dict.TryGetValue(oldHundredths, out var fraction))
                Set(item, Output, Math.Max(Balance.InitialOutput, Balance.RoundOldRate(fraction.GetInt())));
            else if (item.state.dict.TryGetValue(oldWhole, out var oldOutput))
            {
                int previous = oldOutput.GetInt();
                Set(item, Output, Math.Max(Balance.InitialOutput, previous));
                if (item.state.dict.ContainsKey(Prefix + "quality") && previous > 100)
                    Labels.AdoptPreviousContraband(item);
            }
            RemoveTag(item, oldHundredths);
            RemoveTag(item, oldWhole);
            RemoveTag(item, Prefix + "quality");
            item.SetGameItemType(CyberwareType);
            CyberwareManufacturer.Terminal.RestoreOldJob(item);
            Refresh(item);
        }

        internal static void SetRate(GameItem item, int rate)
        {
            Set(item, Output, rate);
            Labels.Refresh(item);
            Refresh(item);
        }

        internal static void Refresh(GameItem item)
        {
            int output = Rate(item), condition = Integrity(item);
            item.SetValue(Balance.ArmPrice(output, condition));
            item.shortDescription = L(condition == 0 ? "arm_scrapped" : "arm_stats",
                output, condition, Scavenging.BenefitDescription(output));
        }

        private static bool CanToggle(GameItem item) => Enabled && PlayerStore.HasInstance &&
            item.parentInventory != null && GeneralHelper.IsItemEffectivelyOwned(item) && Integrity(item) > 0;

        private static void Toggle(GameItem item)
        {
            if (!CanToggle(item)) return;
            bool enable = ActiveId != item.uniqueId;
            Select(enable ? item.uniqueId : 0);
            Notify(enable ? "enabled" : "disabled");
            Log.Log($"Cyberware {item.uniqueId} enabled={enable}.");
        }

        internal static int Get(GameItem item, string key) =>
            item.modifiedState.dict.TryGetValue(key, out var tag) ? tag.GetInt() : 0;

        internal static void Set(GameItem item, string key, int value) => item.ModifyTag(key, tag => tag.SetInt(value), false);

        internal static void RemoveTag(GameItem item, string key)
        {
            item.state.dict.Remove(key);
            item.modifiedState.dict.Remove(key);
        }

        [HarmonyPatch(typeof(TypeHelper), nameof(TypeHelper.GetTypeDisplayName))]
        private static class CyberwareDisplayName
        {
            private static bool Prefix(string __0, ref string __result)
            {
                if (!Enabled || __0 != CyberwareType) return true;
                __result = L("cyberware_type");
                return false;
            }
        }
    }
}

