using System;
using System.Collections.Generic;

namespace MatterReplicator
{
    public static class ReplicatorRules
    {
        public const string ModId = "matter_replicator";
        public const string ModDisplayName = "物质复制器 | Matter Replicator";
        public const string MachineItemId = "matter_replicator";
        public const string ManualItemId = "matter_replicator_manual";
        public const string SpriteKey = "matter_replicator";

        // Hypertech machine baseline pricing, power & contraband level
        public const long MachineBasePrice = 20000L;
        public const int BasePowerDraw = 25;
        public const int MachineContrabandLevel = 4; // 4 = CONTRABAND_LEVEL_CRITICAL (高危级违禁品 / Critical-Level Contraband)

        // Workload & Module Formula Constants
        public const long BaseDailyWork = 100L;
        public const long PriceTierStep = 100L;
        public const long ExtraWorkPerPriceTier = 100L;
        public const long HighPriceTierStep = 1000L;
        public const long ExtraWorkPerHighPriceTier = 1000L;
        public const long MinRequiredWork = 1L;
        public const long MaxRequiredWork = 1_000_000_000L;
        public const int QualityStepPerExtraOutput = 250;
        public const int MaxSafeBatchOutputCount = 2500; // Safe upper bound; actual placement is validated by 5x5 output inventory capacity

        // Persistent TagState keys on the Matter Replicator machine
        public const string TagReplicatorMachine = "MATTER_REPLICATOR_MACHINE_TAG";
        public const string TagManualSpawned = "MATTER_REPLICATOR_MANUAL_SPAWNED_BOOL";
        public const string TagTaskActive = "MATTER_REPLICATOR_TASK_ACTIVE_BOOL";
        public const string TagWaitingOutput = "MATTER_REPLICATOR_WAITING_OUTPUT_BOOL";
        public const string TagTemplateItemId = "MATTER_REPLICATOR_TEMPLATE_ID_STR";
        public const string TagTemplateSignature = "MATTER_REPLICATOR_TEMPLATE_SIG_STR";
        public const string TagTemplateUnitValue = "MATTER_REPLICATOR_TEMPLATE_VAL_LONG";
        public const string TagCurrentWork = "MATTER_REPLICATOR_CURRENT_WORK_LONG";
        public const string TagRequiredWork = "MATTER_REPLICATOR_REQUIRED_WORK_LONG";

        private static readonly HashSet<string> ForbiddenItemIds = new HashSet<string>(StringComparer.Ordinal)
        {
            MachineItemId,
            ManualItemId,
            "deed",
            "business_permit",
            "mentor_contract",
            "procurement_slip",
            "newspaper",
            "postit",
            "handnote",
            "lottery_ticket",
            "scratcher",
            "gamblers_coin",
            "luxury_supply_crate",
            "self_refilling_neuroactive_perfume",
            "hypertech_bay",
            "turbo_booster",
            "turbo_booster_adv",
            "turbo_booster_hypertech"
        };

        private static readonly string[] ForbiddenGameItemTypes = new string[]
        {
            "MACHINE",
            "MODULE",
            "NODE",
            "STORAGE",
            "DOCUMENT",
            "ACCESS_CARD",
            "HYDROPONIC_MODULE",
            "ALARM_MODULE",
            "PRINTER_MODULE",
            "EVAPORATOR_MODULE"
        };

        private static readonly string[] ForbiddenTags = new string[]
        {
            // Machines & Systems
            "machinery",
            "STANDARD_MACHINE_TAG",
            "SYSTEM_TAG",
            "SYSTEM_TAG_UTILITY",
            "BROKEN_MACHINE_TAG",
            "PROGRESS_TYPE_MACHINE_TAG",
            "IS_DRAW_TYPE_MACHINE",
            "TURBO_BOOST_HYPERTECH",

            // Modules
            "MODULE_TAG",
            "SHIP_MODULE_TAG",
            "EQUIPMENT_MODULE_TAG",
            "MODULE_TYPE_UNIVERSAL",
            "MODULE_TYPE_PRINTER",
            "MODULE_TYPE_ALARM",
            "MODULE_TYPE_HYDROPONIC",
            "MODULE_TYPE_EVAPORATOR",
            "PRINTER_MELEE_BATCH_MODULE_TAG",

            // Containers & Storage
            "CONTAINER_TAG",
            "BACKPACK_TAG",
            "POUCH_TAG",
            "SAFE_TAG",
            "PRE_CONTAINER_TAG",
            "LOCKED_CONTAINER_TAG",
            "CONTAINER_TOOLTIP_TAG",
            "CAGE_TAG",
            "TOOLBOX_TAG",

            // Documents, Manuals, Notes, Certificates, Permits
            "DOCUMENT",
            "MACHINE_MANUAL_TAG",
            "HANDNOTE_TITLE",
            "PERMIT_TAG",
            "CERTIFICATE_TAG",
            "PAPER_BOOK_TAG",

            // Story / Key / Non-transferable / Special items
            "IMPORTANT_TAG",
            "DISPLAY_ONLY_TAG",
            "JUST_SOLD_TAG"
        };

        /// <summary>
        /// Checks whether an item is allowed to be used as a replication template.
        /// Rules are strictly based on item category and structural properties, never on high price.
        /// </summary>
        public static bool CanReplicate(GameItem item)
        {
            if (item == null)
            {
                return false;
            }

            if (string.IsNullOrEmpty(item.identifier))
            {
                return false;
            }

            // Must be owned by the player
            if (!GeneralHelper.IsItemEffectivelyOwned(item))
            {
                return false;
            }

            // Characters / NPCs are forbidden
            if (item is GameCharacterItem)
            {
                return false;
            }

            // Must have a registered item factory so fresh instances can be safely constructed
            if (DirectoryMaster.GetFactory<GameItem>(item.identifier) == null)
            {
                return false;
            }

            if (ForbiddenItemIds.Contains(item.identifier))
            {
                return false;
            }

            // Any item with an interior content window or examine window (chests, backpacks, pouches,
            // openable documents, cages, tools with battery slots, empty/fermenting wine bottles) is forbidden.
            // Note: Finished wine has contentWindow == null (cleared in WineHelper.FinishFermentation).
            if (item.contentWindow != null || item.examineWindow != null)
            {
                return false;
            }

            // Check forbidden GameItemTypes
            for (int i = 0; i < ForbiddenGameItemTypes.Length; i++)
            {
                if (item.IsGameItemType(ForbiddenGameItemTypes[i]))
                {
                    return false;
                }
            }

            // Check forbidden Tags
            for (int i = 0; i < ForbiddenTags.Length; i++)
            {
                if (item.IsTag(ForbiddenTags[i]))
                {
                    return false;
                }
            }

            // Animals & Fish: live animals, live fish, fish roe, and fish fry are forbidden.
            if (item.IsTag(HusbandryHelper.ANIMAL_ITEM_TAG) && !HusbandryHelper.IsAnimalDead(item))
            {
                return false;
            }

            if (AquacultureHelper.IsFish(item))
            {
                if (AquacultureHelper.IsLiveStock(item) ||
                    !AquacultureHelper.IsDead(item) ||
                    item.IsTag(AquacultureHelper.FISH_ROE_TAG) ||
                    item.IsTag(AquacultureHelper.FISH_FRY_TAG))
                {
                    return false;
                }
            }

            // Wine & Liquid Containers:
            // Finished wine (WineHelper.IsFinishedWine(item)) is explicitly replicable.
            // Unfinished/empty wine bottles or open liquid containers are containers and cannot be replicated.
            if (item.IsTag("WINE_CONTAINER_TAG") && !WineHelper.IsFinishedWine(item))
            {
                return false;
            }

            if (item.IsTag("LIQUID_CONTAINER_TAG") && !WineHelper.IsFinishedWine(item))
            {
                return false;
            }

            // Turbo boosters (tools with battery slots)
            if (MachineTurboBoosterAdv.IsTurboBooster(item))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Reads the template item's actual current single-unit value (including wine aging value,
        /// battery charge, liquid value, and current non-event features, while excluding retail markup,
        /// child items, active store events, and temporary client negotiation/bargain markups).
        /// </summary>
        public static long GetTemplateCurrentUnitValue(GameItem item)
        {
            if (item == null)
            {
                return 1L;
            }

            // Temporarily disable any transient buying/selling/client negotiation features if present,
            // then call vanilla GameItem.GetCurrentValue(useRetailMarkup: false, withChild: false, includeEvents: false, forceMarkup: false, extraMarketMod: 0L).
            List<ItemFeature> tempDisabled = null;
            if (item.itemFeatures != null)
            {
                for (int i = 0; i < item.itemFeatures.Count; i++)
                {
                    ItemFeature feat = item.itemFeatures[i];
                    if (feat == null || feat.isDisabled)
                    {
                        continue;
                    }

                    if (feat.featureType == ItemFeature.FeatureType.Temporary ||
                        feat.featureType == ItemFeature.FeatureType.TemporaryBuying ||
                        feat.featureType == ItemFeature.FeatureType.TemporarySelling ||
                        feat.featureType == ItemFeature.FeatureType.ClientTemporary ||
                        feat.GetValueStage() != ItemFeature.ValueStage.Innate)
                    {
                        if (tempDisabled == null)
                        {
                            tempDisabled = new List<ItemFeature>(4);
                        }
                        feat.isDisabled = true;
                        tempDisabled.Add(feat);
                    }
                }
            }

            long currentUnitVal;
            try
            {
                currentUnitVal = item.GetCurrentValue(
                    useRetailMarkup: false,
                    withChild: false,
                    includeEvents: false,
                    forceMarkup: false,
                    extraMarketMod: 0L);
            }
            finally
            {
                if (tempDisabled != null)
                {
                    for (int i = 0; i < tempDisabled.Count; i++)
                    {
                        tempDisabled[i].isDisabled = false;
                    }
                }
            }

            return Math.Max(1L, currentUnitVal);
        }

        /// <summary>
        /// Converts a single item's actual current value P into required workload:
        /// requiredWork = clamp(P + 100 * floor(P / 100) + 1000 * floor(P / 1000), 1, 1_000_000_000).
        /// Uses overflow-safe 64-bit integer arithmetic and never rejects high-priced items.
        /// </summary>
        public static long CalculateRequiredWork(GameItem item)
        {
            long currentUnitValue = GetTemplateCurrentUnitValue(item);
            return CalculateRequiredWorkFromValue(currentUnitValue);
        }

        /// <summary>
        /// Pure value-to-workload formula:
        /// requiredWork = clamp(P + 100 * floor(P / 100) + 1000 * floor(P / 1000), 1, 1_000_000_000).
        /// </summary>
        public static long CalculateRequiredWorkFromValue(long currentUnitValue)
        {
            if (currentUnitValue <= 0L)
            {
                return MinRequiredWork;
            }

            if (currentUnitValue >= MaxRequiredWork)
            {
                return MaxRequiredWork;
            }

            // Since 0 < currentUnitValue < 1_000_000_000, the three terms sum to at most ~3e9,
            // which is orders of magnitude below long.MaxValue (~9.22e18) and cannot overflow.
            long tier100Bonus = (currentUnitValue / PriceTierStep) * ExtraWorkPerPriceTier;
            long tier1000Bonus = (currentUnitValue / HighPriceTierStep) * ExtraWorkPerHighPriceTier;
            long work = currentUnitValue + tier100Bonus + tier1000Bonus;

            if (work < MinRequiredWork)
            {
                return MinRequiredWork;
            }

            if (work > MaxRequiredWork)
            {
                return MaxRequiredWork;
            }

            return work;
        }

        /// <summary>
        /// Calculates daily workload progress using the machine's vanilla Performance bonus:
        /// dailyWork = max(1, floor(100 * (100 + performanceBonus) / 100)).
        /// Supports both positive and negative performance bonuses, with a hard minimum of 1.
        /// </summary>
        public static long CalculateDailyWork(GameItem machine)
        {
            int perfBonus = 0;
            if (machine != null)
            {
                perfBonus = machine.GetTagReadonly("TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT").GetInt();
            }

            long daily = (BaseDailyWork * (100L + perfBonus)) / 100L;
            return Math.Max(1L, daily);
        }

        /// <summary>
        /// Calculates deterministic batch output count using the machine's vanilla Quality bonus:
        /// outputCount = max(0, 1 + trunc(qualityBonus / 250)).
        /// Symmetric around 0 (+250% => 2, 0% => 1, -100% => 1, -249% => 1, -250% => 0, -500% => 0).
        /// </summary>
        public static int CalculateBatchOutputCount(GameItem machine)
        {
            int qualityBonus = 0;
            if (machine != null)
            {
                qualityBonus = machine.GetTagReadonly("TOTAL_PERCENTAGE_QUALITY_BONUS_INT").GetInt();
            }

            int delta = qualityBonus / QualityStepPerExtraOutput; // C# integer division truncates toward zero
            long total = 1L + delta;
            if (total <= 0L)
            {
                return 0;
            }

            return (int)Math.Min(MaxSafeBatchOutputCount, total);
        }

        /// <summary>
        /// Builds a deterministic identity signature for the template item so that replacing
        /// or mutating the template item is immediately detected and resets the replication task.
        /// </summary>
        public static string BuildTemplateSignature(GameItem item)
        {
            if (item == null)
            {
                return string.Empty;
            }

            long currentVal = GetTemplateCurrentUnitValue(item);
            int age = item.IsTag("AGE_INT") ? item.GetTagReadonly("AGE_INT").GetInt() : 0;
            string purity = item.IsTag("INGOT_PURITY_TAG") ? item.GetTagReadonly("INGOT_PURITY_TAG").GetString() : string.Empty;
            int charge = item.IsTag("CURRENT_CHARGE_TAG") ? item.GetTagReadonly("CURRENT_CHARGE_TAG").GetInt() : 0;
            int featureCount = item.itemFeatures != null ? item.itemFeatures.Count : 0;

            return string.Concat(
                item.identifier ?? string.Empty,
                "|",
                item.uniqueId.ToString(),
                "|",
                item.unitValue.ToString(),
                "|",
                currentVal.ToString(),
                "|",
                age.ToString(),
                "|",
                purity,
                "|",
                charge.ToString(),
                "|",
                featureCount.ToString());
        }
    }
}
