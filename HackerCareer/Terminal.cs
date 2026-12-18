using System;
using static CyberwareManufacturer.Items;
using static CyberwareManufacturer.ModEntry;

namespace CyberwareManufacturer
{
    internal static class Terminal
    {
        private const string Work = Prefix + "unlock_work", Difficulty = Prefix + "unlock_difficulty";
        private const string Result = Prefix + "unlock_result";
        private const string ManualIssued = Prefix + "manual_issued", Manual = Prefix + "terminal_manual";
        private const string Sprite = "unlock_terminal", LegacySprite = "unlock_terminal_legacy";

        internal static void RestorePlacements()
        {
            foreach (var machine in EmporiumEntry.Instance.GetAllItems())
            {
                if (machine.identifier != Items.Terminal || !HasLegacyFootprint(machine)) continue;
                // Only expand after all neighboring items have been restored.
                if (machine.parentInventory is GameGridInventory grid && TryExpand(machine, grid))
                {
                    machine.SetSprite(Id, Sprite);
                    machine.shortDescription = L("terminal_desc");
                    Log.Log($"Terminal {machine.uniqueId} expanded in place to 3x3.");
                }
                else Log.Log($"Terminal {machine.uniqueId} retained its 2x2 placement for recovery.");
            }
        }

        private static bool TryExpand(GameItem machine, GameGridInventory grid)
        {
            var oldShape = machine.shape;
            var oldPlacement = machine.modifiedShape;
            var footprint = new GridShapeBuilder(3, 3).SetDataFill(1).SetTransform(oldPlacement).Build();
            // The native calculator uses both shapes to anchor rotated items. Preview them together.
            machine.shape = footprint;
            machine.modifiedShape = footprint;
            bool fits = false;
            try
            {
                var (placement, _, _, state) = machine.ComputeModifiedShapeState(null, null, null, null, null);
                fits = grid.CheckInventorySlotStillValid(machine, placement, state);
            }
            finally
            {
                if (!fits)
                {
                    machine.shape = oldShape;
                    machine.modifiedShape = oldPlacement;
                }
            }
            if (fits) machine.ValidateShapeState();
            return fits;
        }

        private static bool HasLegacyFootprint(GameItem machine) => machine.shape.width == 2 && machine.shape.height == 2;

        internal static GameItem Create()
        {
            var machine = Make(Items.Terminal, "terminal", Balance.TerminalPrice, Sprite);
            var battery = new GameSlotInventory(2, 2);
            var modules = new GameGridInventory(MachineHelper.DEFAULT_MODULE_BAY_CONFIG, MachineHelper.DEFAULT_MODULE_BAY_WIDTH);
            // The mask overload draws individual cells. Zero denotes an open cell.
            var input = new GameGridInventory("0000", 2);
            var output = new GameGridInventory("0000", 2);
            var manual = new GameSlotInventory();
            input.onSlotAddItemFunc += NormalizeTrayPosition;
            output.onSlotAddItemFunc += NormalizeTrayPosition;
            MachineHelper.SetupManualSlot(manual);
            manual.onSlotAddItemEndFunc += (note, inv, slot) =>
            {
                if (!note.IsTag(Manual)) return;
                note.SetGameItemType("DOCUMENT");
                note.EnableTag("IMPORTANT_TAG", false);
                note.mayActivateSlotItemFunc = (_, _, _) => true;
                note.canActivateSlotItemFunc = note.mayActivateSlotItemFunc;
                note.onActivateSlotItemFunc = (item, _, _) => HandnoteUIManager.Instance.OpenPanel(item);
            };
            GameItem transferring = null;
            input.mayInventoryAddItemFunc = (item, inv) => IsCyberware(item) &&
                item.IsGameItemType(CyberwareType) && Integrity(item) > 0;
            output.mayInventoryAddItemFunc = (item, inv) => ReferenceEquals(item, transferring);

            GameItem Input() => input.childItems.Count == 0 ? null : input.childItems[0];

            bool CanWork(GameItem part) => Enabled && IsCyberware(part) && Integrity(part) > 0 &&
                GeneralHelper.IsItemEffectivelyOwned(machine) && GeneralHelper.IsItemEffectivelyOwned(part);

            void Refresh()
            {
                var part = Input();
                int difficulty = part == null ? 0 : Get(part, Difficulty);
                int work = part == null ? 0 : Get(part, Work);
                Set(machine, MachineProgressHelper.MACHINE_PROGRESS_CURRENT_TAG, work / Balance.WorkUnitsPerPoint);
                Set(machine, MachineProgressHelper.MACHINE_PROGRESS_TARGET_TAG, difficulty / Balance.WorkUnitsPerPoint);
                machine.ModifyTag(MachineProgressHelper.MACHINE_STATE_TAG, tag =>
                    tag.SetString(difficulty > work ? MachineProgressHelper.STATE_WORKING : MachineProgressHelper.STATE_READY), false);
            }

            void Deliver(GameItem part)
            {
                if (transferring != null || !CanWork(part)) return;
                int difficulty = Get(part, Difficulty);
                if (difficulty <= 0 || Get(part, Work) < difficulty) return;

                transferring = part;
                try
                {
                    GraphUtils.TryAcceptAll(output, part, 1);
                    if (part.parentInventory != output) return;

                    // A full output leaves all paid work attached to the input instance.
                    int result = Get(part, Result);
                    SetRate(part, result);
                    RemoveTag(part, Work);
                    RemoveTag(part, Difficulty);
                    RemoveTag(part, Result);
                    Log.Log($"Terminal {machine.uniqueId} delivered arm {part.uniqueId} at {result}%.");
                }
                finally { transferring = null; }
            }

            // Keep the existing SaveItemNode inventory indices (power 2, modules 3, input 4, output 5).
            machine.SetContentWindow(MachineHelper.CreateMachineryWindow(true,
                MachineHelper.PowerPanel(battery), MachineHelper.Panel(L("modules"), modules, "module"),
                MachineHelper.Panel(L("input"), input, "input"), MachineHelper.Panel(L("output"), output, "output"),
                MachineHelper.NotePanel(manual)));

            MachineProgressHelper.InitProgressTypeMachine(machine, 50, true);
            MachineHelper.SetupBatterySlot(battery, machine);
            MachineHelper.SetupModuleBay(modules, machine);
            input.onSlotAddItemEndFunc += (_, inv, slot) => Refresh();
            input.onSlotRemoveItemEndFunc += (_, inv, slot) => Refresh();
            machine.onLoaded = _ =>
            {
                RemoveTag(machine, Prefix + "running");
                if (HasLegacyFootprint(machine))
                {
                    machine.SetSprite(Id, LegacySprite);
                    machine.shortDescription = L("terminal_legacy_placement");
                }
                machine.EnableTag(MachineProgressHelper.PROGRESS_TYPE_MACHINE_TAG, false);
                machine.EnableTag(MachineProgressHelper.PROGRESS_TYPE_DEFAULT_TOOLTIP, false);
                Refresh();
            };
            machine.onOneSecondItemFunc = (_, inv, slot) =>
            {
                Deliver(Input());
                if (Enabled && manual.childItem == null && Get(machine, ManualIssued) == 0 &&
                    GeneralHelper.IsItemEffectivelyOwned(machine))
                {
                    var note = CreateManual();
                    GraphUtils.TryAcceptAll(manual, note, 1);
                    if (note.parentInventory == manual) Set(machine, ManualIssued, 1);
                    else GraphUtils.DestroyIfUnplaced(note, "Cyberware terminal manual");
                }
            };
            machine.onCycleEndSlotItemFunc = (_, inv, slot) =>
            {
                var part = Input();
                if (!CanWork(part)) return;

                int difficulty = Get(part, Difficulty), work = Get(part, Work);
                if (difficulty > 0 && work >= difficulty)
                {
                    Deliver(part);
                    Refresh();
                    return;
                }

                int current = Rate(part);
                if (current == int.MaxValue) return;
                int draw = Balance.NightPower(Get(machine, ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT));
                if (battery.childItem == null || !PowerHelper.DrawPowerSource(battery.childItem, draw)) return;

                if (difficulty == 0)
                {
                    difficulty = Balance.Difficulty(current) * Balance.WorkUnitsPerPoint;
                    Set(part, Difficulty, difficulty);
                    Set(part, Result, Balance.UnlockResult(current, Get(machine, ModuleHelper.TOTAL_PERCENTAGE_QUALITY_BONUS_INT)));
                }

                long speed = Balance.NightWork(Get(machine, ModuleHelper.TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT));
                int next = (int)Math.Min(difficulty, work + speed);
                Set(part, Work, next);
                Log.Log($"Terminal {machine.uniqueId} charged {draw} for arm {part.uniqueId}; speed={speed / 2m}, work={next / 2m}/{difficulty / 2m}.");
                Deliver(part);
                Refresh();
            };
            return machine;
        }

        // SaveManager restores children via UncheckedAccept before final shape validation.
        private static void NormalizeTrayPosition(GameItem item, GameInventory inventory, SlotMarker slot)
        {
            if (!IsCyberware(item) || (item.shape.minX == 0 && item.shape.minY == 0 &&
                item.modifiedShape.minX == 0 && item.modifiedShape.minY == 0)) return;
            item.shape = new GridShapeBuilder(item.shape).SetPosition(0, 0).Build();
            item.modifiedShape = new GridShapeBuilder(item.modifiedShape).SetPosition(0, 0).Build();
        }

        private static GameItem CreateManual()
        {
            var note = SpawnOwned("postit");
            note.name = L("manual_name");
            note.shortDescription = L("manual_body");
            note.flavorText = note.shortDescription.Replace(" | ", "\n");
            note.unitValue = 0;
            note.EnableTag(MachineHelper.MANUAL_TAG, false);
            note.EnableTag(Manual, false);
            note.ModifyTag("HANDNOTE_TITLE", tag => tag.SetString(note.name), false);
            note.ModifyTag("HANDNOTE_BODY", tag => tag.SetString(note.flavorText), false);
            return note;
        }

        internal static void RestoreOldJob(GameItem item)
        {
            const string oldTargetBp = Prefix + "target_bp", oldNights = Prefix + "job_nights";
            const string oldTarget = Prefix + "target", oldWork = Prefix + "work";
            int target = Balance.RoundOldRate(Get(item, oldTargetBp));
            int paidNights = Get(item, oldNights);
            if (target == 0)
            {
                target = Get(item, oldTarget);
                paidNights = Get(item, oldWork) > 0 ? 1 : 0;
            }

            int rate = Rate(item);
            if (paidNights > 0 && target >= rate && Get(item, Difficulty) == 0)
            {
                int difficulty = Balance.Difficulty(rate);
                Set(item, Difficulty, difficulty * Balance.WorkUnitsPerPoint);
                Set(item, Work, difficulty * Math.Min(2, paidNights));
                Set(item, Result, target);
            }
            RemoveTag(item, oldTargetBp);
            RemoveTag(item, oldNights);
            RemoveTag(item, oldTarget);
            RemoveTag(item, oldWork);
        }
    }
}
