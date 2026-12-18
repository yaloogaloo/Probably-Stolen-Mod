using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using static CyberwareManufacturer.Balance;
using static CyberwareManufacturer.Items;
using static CyberwareManufacturer.ModEntry;

namespace CyberwareManufacturer
{
    internal static class Scavenging
    {
        private const string DumpingGroundTableGroup = "dumpingGroundTG";
        private const string RareLoot = Prefix + "scavenge_rare";
        private const string OverlimitRareLoot = Prefix + "scavenge_rare_overlimit";
        private const string ExpandedContraband = Prefix + "scavenge_contraband";

        private static readonly (int Wear, int Failure, int Wound) NormalRisk = (2, 1, 8);
        private static readonly Bonus Low = new Bonus(.65f, 1, 1, 1, 0, 0, 0, NormalRisk);
        private static readonly Bonus Standard = new Bonus(1, 1.25f, 1.75f, 2.5f, 0, 20, 0, NormalRisk);
        private static readonly Bonus Perfect = new Bonus(.50f, 1.5f, 2.2f, 3.5f, 1, 35, 0, NormalRisk);
        private static readonly Bonus Overlimit = new Bonus(.75f, 1.75f, 3, 5, 1, 45, 1, (4, 6, 12));
        private static Attempt attempt;

        internal static void RegisterExpandedLoot()
        {
            var rare = new[]
            {
                ("rare_electronic", 25f), ("advanced_flux_agent", 25f), ("system_module_streamlining", 20f),
                ("module_extractor_advanced", 12f), ("furnace_module_blast", 9f), ("xray_scanner", 5f),
                ("printer_module_cnc", 3f), ("hypertech_electronic", 1f)
            };
            ModHelper.RegisterLootTable(Id, RareLoot, rare);
            ModHelper.RegisterLootTable(Id, OverlimitRareLoot, rare.Concat(new[]
            {
                ("evaporator_module_solvent_recovery", 4f), ("chem_module", 4f)
            }).ToArray());
            ModHelper.RegisterLootTable(Id, ExpandedContraband, ("restricted_chemical", 3f), ("unlicensed_phagimycin_pill", 2f));
        }

        internal static void RemoveExpandedLoot()
        {
            ModHelper.ClearLootTable(Id, RareLoot);
            ModHelper.ClearLootTable(Id, OverlimitRareLoot);
            ModHelper.ClearLootTable(Id, ExpandedContraband);
        }

        internal static string BenefitDescription(int output) =>
            L("scav_" + Grade(output).ToString().ToLowerInvariant());

        private static Bonus Profile(OutputGrade grade) => grade switch
        {
            OutputGrade.Overlimit => Overlimit,
            OutputGrade.Perfect => Perfect,
            OutputGrade.Standard => Standard,
            _ => Low
        };

        private static bool AtDumpingGround() => Enabled && PlayerStore.HasInstance &&
            ModHelper.GetCurrentAfterhourLocationId() == AfterhourLocation.DUMPING_GROUND;

        private static GameItem CarriedArm(int selected)
        {
            if (selected <= 0) return null;
            var shop = EmporiumEntry.Instance;
            return shop.GetAllAfterhourOwnedItems().FirstOrDefault(item =>
                item.uniqueId == selected && IsCyberware(item) && Integrity(item) > 0 &&
                !GraphUtils.FindParentEquals(item, shop.afterhourInventory));
        }

        private static Bonus? ActiveProfile()
        {
            if (attempt != null) return attempt.Arm == null ? (Bonus?)null : attempt.Profile;
            return AtDumpingGround() && CarriedArm(ActiveId) is GameItem arm ? Profile(Grade(Rate(arm))) : (Bonus?)null;
        }

        private static void ApplyWear(GameItem arm, Bonus profile)
        {
            int output = Rate(arm);
            int excess = Math.Max(0, output - StandardOutput);
            int integrity = Math.Max(0, Integrity(arm) - profile.Risk.Wear - excess / 10);
            if (integrity > 0 && RNG.Roll(Math.Min(100, profile.Risk.Failure + excess / 2))) integrity = 0;
            Set(arm, Condition, integrity);
            Refresh(arm);

            bool injured = false;
            if (integrity == 0)
            {
                Select(0);
                injured = RNG.Roll(Math.Min(100, profile.Risk.Wound + excess / 2));
                if (injured)
                {
                    HealthData.ReceiveMinorWound();
                    RunStats.OnScavengeInjury(false);
                }
                Notify(injured ? "failure_wound" : "failure");
            }
            Log.Log($"Scavenge with arm {arm.uniqueId}: output={output}%, condition={integrity}, wound={injured}.");
        }

        [HarmonyPatch(typeof(ScavHelper), nameof(ScavHelper.GetMaxScavAttempts))]
        private static class AttemptLimit
        {
            private static void Postfix(ref int __result)
            {
                int original = __result;
                if (__result > 0) __result += ActiveProfile()?.ExtraAttempts ?? 0;
                if (attempt != null) attempt.Cap = $"{original}->{__result}";
            }
        }

        [HarmonyPatch]
        private static class WoundChance
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ScavHelper), nameof(ScavHelper.GetMinorWoundChance));
                yield return AccessTools.Method(typeof(ScavHelper), nameof(ScavHelper.GetMajorWoundChance));
            }

            private static void Postfix(MethodBase __originalMethod, ref float __result)
            {
                float original = __result;
                if (__result > 0 && ActiveProfile() is Bonus bonus) __result *= bonus.InjuryMultiplier;
                if (attempt == null) return;
                string chance = $"{original:0.##}->{__result:0.##}%";
                if (__originalMethod.Name == nameof(ScavHelper.GetMinorWoundChance)) attempt.Minor = chance;
                else attempt.Major = chance;
            }
        }

        [HarmonyPatch(typeof(ScavHelper), nameof(ScavHelper.ScavengeDumpingGrounds))]
        private static class Search
        {
            private static void Prefix(out Attempt __state)
            {
                __state = attempt;
                attempt = AtDumpingGround() ? new Attempt(ActiveId) : null;
            }

            private static void Finalizer(Attempt __state)
            {
                var completed = attempt;
                attempt = __state;
                if (completed == null || PlayerStore.Instance.scavengingAttempts <= completed.Used) return;
                var ground = EmporiumEntry.Instance.afterhourInventory;
                string drops = completed.Loot == null ? "none" : string.Join(",", completed.Loot
                    .Where(item => item != null).Select(item => $"{item.identifier}@{(item.parentInventory == ground ? "ground" : "other")}"));
                Log.Log($"Scavenge attempt={completed.Used + 1} selected={completed.Selected} arm={completed.Arm?.uniqueId} " +
                    $"actual={completed.Actual} effective={completed.Effective} cap={completed.Cap} minor={completed.Minor} " +
                    $"major={completed.Major} primaryPool={completed.Pool} drops={drops}.");
            }
        }

        [HarmonyPatch(typeof(ScavHelper), nameof(ScavHelper.GetRandomScavengedItem), new[] { typeof(GameItem) },
            new[] { ArgumentType.Ref })]
        private static class SuccessfulSearch
        {
            private static void Postfix(List<GameItem> __result)
            {
                if (attempt == null || attempt.Loot != null) return;
                attempt.Loot = __result;
                if (attempt.Arm != null) ApplyWear(attempt.Arm, attempt.Profile);
            }
        }

        [HarmonyPatch(typeof(ScavHelper), nameof(ScavHelper.SpawnDumpingGroundLoot))]
        private static class ExpandedPool
        {
            private static bool Prefix(ref GameItem __result)
            {
                if (attempt == null || attempt.Pool != "none") return true;
                attempt.Pool = "native";
                if (attempt.Arm == null || attempt.Profile.RareChance == 0) return true;
                var profile = attempt.Profile;
                string table;
                if (profile.ContrabandChance > 0 && RNG.Roll(profile.ContrabandChance))
                    table = ExpandedContraband;
                else if (RNG.Roll(profile.RareChance))
                    table = attempt.EffectiveGrade == OutputGrade.Overlimit ? OverlimitRareLoot : RareLoot;
                else return true;
                __result = ModHelper.SpawnFromLootTable(table);
                if (__result != null) attempt.Pool = table;
                return __result == null;
            }
        }

        [HarmonyPatch(typeof(LootRegistry), nameof(LootRegistry.RollGroup), new[] { typeof(string), typeof(Func<string, float>) })]
        private static class NativePoolWeights
        {
            private static void Prefix(string __0, ref Func<string, float> __1)
            {
                if (attempt?.Arm == null || attempt.Profile.RareChance == 0 || __0 != DumpingGroundTableGroup) return;
                var profile = attempt.Profile;
                var nativeScale = __1;
                __1 = table => (nativeScale?.Invoke(table) ?? 1f) * profile.WeightMultiplier(table);
            }
        }

        private sealed class Attempt
        {
            internal readonly int Selected, Used;
            internal readonly GameItem Arm;
            internal readonly string Actual = "none", Effective = "none";
            internal readonly OutputGrade EffectiveGrade;
            internal readonly Bonus Profile;
            internal string Cap = "skipped", Minor = "skipped", Major = "skipped", Pool = "none";
            internal List<GameItem> Loot;

            internal Attempt(int selected)
            {
                Selected = selected;
                Used = PlayerStore.Instance.scavengingAttempts;
                Arm = CarriedArm(selected);
                if (Arm == null) return;
                int output = Rate(Arm);
                EffectiveGrade = Grade(output);
                Actual = $"{EffectiveGrade}({output}%)";
                Effective = EffectiveGrade.ToString();
                Profile = Scavenging.Profile(EffectiveGrade);
            }
        }

        private readonly struct Bonus
        {
            internal readonly float InjuryMultiplier;
            internal readonly int ExtraAttempts;
            internal readonly int RareChance, ContrabandChance;
            internal readonly (int Wear, int Failure, int Wound) Risk;
            private readonly float tools, tier1, tier2;

            internal Bonus(float injuryMultiplier, float tools, float tier1, float tier2, int extraAttempts,
                int rareChance, int contrabandChance, (int Wear, int Failure, int Wound) risk)
            {
                InjuryMultiplier = injuryMultiplier;
                this.tools = tools;
                this.tier1 = tier1;
                this.tier2 = tier2;
                ExtraAttempts = extraAttempts;
                RareChance = rareChance;
                ContrabandChance = contrabandChance;
                Risk = risk;
            }

            internal float WeightMultiplier(string table) => table switch
            {
                "toolTable" => tools,
                "t1moduleTable" => tier1,
                "t2moduleTable" => tier2,
                _ => 1f
            };
        }
    }
}
