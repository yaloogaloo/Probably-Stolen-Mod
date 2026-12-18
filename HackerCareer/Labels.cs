using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using static CyberwareManufacturer.Items;
using static CyberwareManufacturer.ModEntry;

namespace CyberwareManufacturer
{
    internal static class Labels
    {
        private const string Category = Prefix + "output_label";
        private const string LabelAction = Prefix + "sync_contraband";
        private const string OwnContraband = Prefix + "label_contraband";
        private const int MidContraband = 2;

        internal static void RestoreSavedLabels()
        {
            foreach (var item in EmporiumEntry.Instance.GetAllItems())
                if (IsCyberware(item)) Refresh(item);
        }

        private static List<ItemCondition> Conditions()
        {
            if (!ItemConditionList.conditionLookup.TryGetValue(Category, out var conditions))
            {
                conditions = new List<ItemCondition>
                {
                    Condition("overlimit", 35), Condition("perfect", 25),
                    Condition("standard", 10), Condition("low", 0)
                };
                ItemConditionList.conditionLookup.Add(Category, conditions);
                ItemFeatureList.CategoryNames[Category] = L("label_category");
                ItemConditionActionList.ItemConditionActionDict[LabelAction] = SyncContraband;
            }
            return conditions;

            ItemCondition Condition(string key, int value) => new ItemCondition
            {
                identifier = Prefix + key, category = Category, display = L("label_" + key),
                modValue = value, modValueDisplay = value, compareValue = value, onActivateActionId = LabelAction
            };
        }

        internal static void Refresh(GameItem item)
        {
            var labels = Conditions();
            var actual = labels[(int)Balance.Grade(Rate(item))];
            var feature = item.FindItemFeatureByCategory(Category);
            if (feature == null)
            {
                feature = new ItemFeature(Category) { identifier = Category, isFeatureMatch = true };
                feature.SetConditions(actual, actual);
                item.AddItemFeature(feature);
            }
            else
            {
                var marked = feature.fakeCondition?.identifier == feature.realCondition?.identifier
                    ? actual : labels.Find(label => label.identifier == feature.fakeCondition?.identifier) ?? actual;
                feature.SetConditions(marked, actual);
            }
            SyncContraband(item);
        }

        internal static void AdoptPreviousContraband(GameItem item)
        {
            if (ContrabandHelper.GetContrabandLevel(item) == MidContraband) item.EnableTag(OwnContraband, false);
        }

        private static void SyncContraband(GameItem item)
        {
            if (!Enabled || !IsCyberware(item)) return;
            var feature = item.FindItemFeatureByCategory(Category);
            if (feature == null) return;

            if (feature.fakeCondition?.identifier == Conditions()[(int)Balance.OutputGrade.Overlimit].identifier)
            {
                if (ContrabandHelper.IsContraband(item) || item.IsGameItemType("CONTRABAND") ||
                    item.IsTag(ContrabandHelper.CONTRABAND_LEVEL)) return;
                ContrabandHelper.InitContrabandItem(item, MidContraband);
                item.EnableTag(OwnContraband, false);
                Log.Log($"Arm {item.uniqueId}: marked overlimit, native contraband level {MidContraband}.");
            }
            else if (item.IsTag(OwnContraband))
            {
                item.DisableTag(OwnContraband, false);
                if (ContrabandHelper.GetContrabandLevel(item) != MidContraband) return;
                ContrabandHelper.RemoveContrabandStatus(item);
                item.RemoveContrabandFeature();
                Log.Log($"Arm {item.uniqueId}: removed label-owned contraband.");
            }
        }

        [HarmonyPatch(typeof(LabelerHelper), nameof(LabelerHelper.CanEditLabel))]
        private static class AllowCyberwareLabels
        {
            private static void Postfix(ItemFeature __0, ref bool __result)
            {
                if (Enabled && __0?.category == Category) __result = true;
            }
        }

        [HarmonyPatch(typeof(LabelerElement), nameof(LabelerElement.SetCurrentlySelectedToDropdownSelection))]
        private static class SelectWithoutEditing
        {
            private static bool Prefix(LabelerElement __instance, ItemFeature __0)
            {
                if (!Enabled || __0?.category != Category) return true;
                int selected = Conditions().FindIndex(label => label.identifier == __0.fakeCondition?.identifier);
                __instance.dropdown.SetValueWithoutNotify(System.Math.Max(0, selected));
                return false;
            }
        }

        // A native contraband assignment made after ours is an independent source.
        [HarmonyPatch]
        private static class TrackForeignContraband
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ContrabandHelper), nameof(ContrabandHelper.InitContrabandItem), new[] { typeof(GameItem) });
                yield return AccessTools.Method(typeof(ContrabandHelper), nameof(ContrabandHelper.InitContrabandItem), new[] { typeof(GameItem), typeof(int) });
            }

            private static void Prefix(GameItem __0)
            {
                if (Enabled && IsCyberware(__0) && __0.IsTag(OwnContraband)) __0.DisableTag(OwnContraband, false);
            }
        }
    }
}
