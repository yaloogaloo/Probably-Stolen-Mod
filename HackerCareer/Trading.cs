using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using static CyberwareManufacturer.Items;
using static CyberwareManufacturer.ModEntry;

namespace CyberwareManufacturer
{
    internal static class Trading
    {
        private const string Material = "MATERIAL", Weapon = "WEAPON";

        private static bool HasTradeTag(GameItem item, string tag) => item.IsTag(tag) ||
            (Enabled && IsCyberware(item) && (tag == Material || tag == Weapon));

        private static List<string> TradeTypes(GameItem item)
        {
            var native = item.GetGameItemType();
            if (!Enabled || !IsCyberware(item)) return native;

            var types = new List<string>(native);
            if (!types.Contains(Material)) types.Add(Material);
            if (!types.Contains(Weapon)) types.Add(Weapon);
            return types;
        }

        // Keep every native refusal and only widen the category check in the buy path.
        [HarmonyPatch(typeof(StoreClient), nameof(StoreClient.IsClientBuyingThisItem), typeof(GameItem), typeof(bool))]
        private static class BuyingCategories
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
                instructions.MethodReplacer(AccessTools.Method(typeof(GameItem), nameof(GameItem.IsTag), new[] { typeof(string) }),
                    AccessTools.Method(typeof(Trading), nameof(HasTradeTag)));
        }

        // Stock can attract normal material and weapons customers without changing the item's types.
        [HarmonyPatch]
        private static class DisplayCategories
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ShowcaseHelper), "CountsAsDisplayType");
                yield return AccessTools.Method(typeof(ShowcaseHelper), nameof(ShowcaseHelper.GetTypeCount));
                yield return AccessTools.Method(typeof(PlayerStore), nameof(PlayerStore.GetTypesByValue));
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
                instructions.MethodReplacer(AccessTools.Method(typeof(GameItem), nameof(GameItem.GetGameItemType)),
                    AccessTools.Method(typeof(Trading), nameof(TradeTypes)));
        }
    }
}
