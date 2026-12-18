using System;
using System.Collections.Generic;
using UnityEngine;

namespace MatterReplicator
{
    public static class MachineMatterReplicator
    {
        public static GameItem CreateMachine()
        {
            var windowParts = CreateMachineInventoryWindow(
                isDraggable: true,
                out GameSlotInventory powerSlot,
                out GameGridInventory moduleBay,
                out GameSlotInventory inputSlot,
                out GameGridInventory outputGrid,
                out GameSlotInventory noteSlot);

            GameItem machine = ItemDirectory.CreateEmptyItem(null)
                .SetContentWindow(windowParts)
                .SetSpriteAndShapeFromMod(ReplicatorRules.ModId, ReplicatorRules.SpriteKey);

            machine.name = ModHelper.GetLocalized(ReplicatorRules.ModId, "item_matter_replicator_name");
            machine.shortDescription = ModHelper.GetLocalized(ReplicatorRules.ModId, "item_matter_replicator_desc");
            machine.unitValue = ReplicatorRules.MachineBasePrice;

            // Core vanilla machine tags
            machine.SetGameItemType("MACHINE");
            machine.EnableTag("CONTAINER_TAG", false);
            machine.EnableTag("manufacture", false);
            machine.EnableTag("STANDARD_MACHINE_TAG", false);
            machine.EnableTag("IMPORTANT_TAG", false);
            machine.EnableTag(ReplicatorRules.TagReplicatorMachine, false);

            // Hypertech contraband tier (level 4 = CONTRABAND_LEVEL_CRITICAL, 高危级违禁品)
            ContrabandHelper.InitContrabandItem(machine, ReplicatorRules.MachineContrabandLevel);

            // Vanilla power & right-click Toggle initialization (base power 25, isTogglable = true)
            MachineryHelper.InitMachinery(machine, ReplicatorRules.BasePowerDraw, true);

            // Base processing speed tag so ModuleHelper.ApplyBasicModuleEffect computes performance & power draw cleanly
            machine.ModifyTag("BASE_PROCESSING_SPEED_TAG", s => s.Enable().SetInt((int)ReplicatorRules.BaseDailyWork), false);
            machine.ModifyTag("CURRENT_PROCESSING_SPEED_TAG", s => s.Enable().SetInt((int)ReplicatorRules.BaseDailyWork), false);

            // Initialize persistent replication state tags
            InitReplicatorStateTags(machine);

            // 1. Power slot setup (Node 0)
            MachineHelper.SetupBatterySlot(powerSlot, machine);

            // 2. Module bay setup (Node 1 - supports vanilla universal modules & 2-stage module bay expansion)
            MachineHelper.SetupModuleBay(
                moduleBay,
                machine,
                () =>
                {
                    MachineryHelper.UpdatePowerUsageProcessTypeMachine(machine);
                    OverlayHandler.current?.UpdateInventoryStateUI();
                },
                new string[] { "MODULE_TYPE_UNIVERSAL" });

            // 3. Input Template slot setup (Node 2)
            SetupInputTemplateSlot(machine, inputSlot);

            // 4. Output 5x5 inventory setup (Node 3)
            SetupOutputInventory(outputGrid);

            // 5. Manual note slot setup (Node 4) & bind machine manual document
            MachineHelper.SetupManualSlot(noteSlot);
            if (!SaveManager.IsDecoding)
            {
                EnsureManualInNoteSlot(machine, noteSlot);
            }

            // Right-click Toggle rules:
            // Redefined as task cancellation / manual start (no persistent "Stopped" state):
            // - While a replication task is active: cancels the task, resets workload to 0, unlocks input & modules,
            //   keeps the template item and any existing output items intact, and returns to idle WITHOUT re-locking.
            // - While idle with a valid template in the input slot: starts a new replication task from 0 and locks input & modules.
            machine.mayToggleSlotItemFunc = (item, inv, slot) =>
            {
                if (!GeneralHelper.IsItemEffectivelyOwned(item))
                {
                    return false;
                }
                if (item.GetTagReadonly(ReplicatorRules.TagTaskActive).GetBool())
                {
                    return true;
                }
                GameItem candidate = inputSlot?.childItem;
                return candidate != null &&
                       ReplicatorRules.CanReplicate(candidate) &&
                       MachineHelper.CanPower(item);
            };
            machine.canToggleSlotItemFunc = machine.mayToggleSlotItemFunc;

            machine.onToggleSlotItemFunc = (item, inv, slot) =>
            {
                // Keep vanilla machinery toggle flag ON so the machine never enters an artificial "Stopped" state
                item.EnableTag("IS_ITEM_TOGGLE_ON_TAG", false);

                if (item.GetTagReadonly(ReplicatorRules.TagTaskActive).GetBool())
                {
                    CancelReplicationTask(item, inputSlot);
                }
                else
                {
                    GameItem candidate = inputSlot?.childItem;
                    if (candidate != null &&
                        ReplicatorRules.CanReplicate(candidate) &&
                        MachineHelper.CanPower(item))
                    {
                        StartReplicationTask(item, inputSlot, candidate);
                    }
                }
                OverlayHandler.current?.UpdateInventoryStateUI();
            };

            // Nightly production settlement hook (called once per night in PlayerStore.EndNight)
            machine.onCycleEndSlotItemFunc = (item, parentInv, slot) =>
            {
                OnNightCycleEnd(item, powerSlot, moduleBay, inputSlot, outputGrid);
            };

            // Save/Load restoration hook (called in PlayerStore.DecodeSaveItem)
            machine.onLoaded = loadedMachine =>
            {
                loadedMachine.SetSpriteAndShapeFromMod(ReplicatorRules.ModId, ReplicatorRules.SpriteKey);
                EnsureStateTagsAfterLoad(loadedMachine, inputSlot, noteSlot);
            };

            // Audio & container tooltip tags
            AudioHelper.InitMetalMachine(machine);
            ContainerHelper.AddContainerTooltipTag(machine);
            ModHelper.SetSource(machine, ReplicatorRules.ModId, ReplicatorRules.ModDisplayName);

            return machine;
        }

        public static GameItem CreateManualItem()
        {
            string title = ModHelper.GetLocalized(ReplicatorRules.ModId, "ui_matter_replicator_manual_title");
            string body = ModHelper.GetLocalized(ReplicatorRules.ModId, "ui_matter_replicator_manual_desc");

            // Exact vanilla MachineHelper.CreateManual("postit", ...) structure:
            // "postit" item with DOCUMENT type, IMPORTANT_TAG, MACHINE_MANUAL_TAG (2x tooltip width), unitValue = 0.
            GameItem note = DirectoryMaster.Item("postit", true);
            ApplyManualMetadata(note, title, body, true);
            return note;
        }

        private static void ApplyManualMetadata(GameItem note, string title, string body, bool isOwned)
        {
            if (note == null)
            {
                return;
            }

            note.name = title;
            note.shortDescription = string.Empty;
            note.flavorText = body;
            note.SetGameItemType("DOCUMENT");
            note.EnableTag("IMPORTANT_TAG", false);
            note.EnableTag("MACHINE_MANUAL_TAG", false);
            note.DisableTag("IS_TOOLTIP_DISABLED_TAG", false);
            note.DisableTag("HANDNOTE_TITLE", false);
            note.DisableTag("HANDNOTE_BODY", false);
            note.DisableTag("HANDNOTE_SIGN", false);
            note.DisableTag("HANDNOTE_FONT", false);
            note.canActivateSlotItemFunc = null;
            note.mayActivateSlotItemFunc = null;
            note.onActivateSlotItemFunc = null;
            note.unitValue = 0L;

            GeneralHelper.SetItemOwned(note, isOwned);
            GeneralHelper.UnlockItem(note);
            ModHelper.SetSource(note, ReplicatorRules.ModId, ReplicatorRules.ModDisplayName);
        }

        private static void EnsureManualInNoteSlot(GameItem machine, GameSlotInventory fallbackNoteSlot)
        {
            if (machine == null)
            {
                return;
            }

            GameSlotInventory noteSlot = (MachineHelper.GetBodyStorage(machine, 4) as GameSlotInventory) ?? fallbackNoteSlot;
            if (noteSlot == null)
            {
                return;
            }

            string title = ModHelper.GetLocalized(ReplicatorRules.ModId, "ui_matter_replicator_manual_title");
            string body = ModHelper.GetLocalized(ReplicatorRules.ModId, "ui_matter_replicator_manual_desc");
            bool isOwned = GeneralHelper.IsItemEffectivelyOwned(machine);

            // In-place repair if a manual already exists in noteSlot (no duplication)
            if (noteSlot.childItem != null)
            {
                if (noteSlot.childItem.identifier == "postit")
                {
                    ApplyManualMetadata(noteSlot.childItem, title, body, isOwned);
                    machine.ModifyTag(ReplicatorRules.TagManualSpawned, s => s.Enable().SetBool(true), false);
                }
                return;
            }

            // If noteSlot is empty (e.g. upgraded from v0.1.1 or newly created), place the vanilla postit manual
            GameItem manual = CreateManualItem();
            if (manual != null)
            {
                ApplyManualMetadata(manual, title, body, isOwned);
                int remaining = GraphUtils.TryAcceptAll(noteSlot, manual, 1);
                if (remaining != 0 || noteSlot.childItem == null)
                {
                    noteSlot.UncheckedAccept(manual);
                }
                machine.ModifyTag(ReplicatorRules.TagManualSpawned, s => s.Enable().SetBool(true), false);
            }
        }

        private static PixelWindow CreateMachineInventoryWindow(
            bool isDraggable,
            out GameSlotInventory powerSlot,
            out GameGridInventory moduleBay,
            out GameSlotInventory inputSlot,
            out GameGridInventory outputGrid,
            out GameSlotInventory noteSlot)
        {
            // Node 0: Power Slot
            powerSlot = new GameSlotInventory();

            // Node 1: Module Bay (standard 7-wide cross layout so MachineHelper.GetModuleInv & UpgradeModuleInv work natively)
            moduleBay = new GameGridInventory("10000010001000001110000010001000001", 7);

            // Node 2: Input Template Slot (3x3 display slot so 1x1, 1x2, 2x2, or 2x3 items display cleanly)
            inputSlot = new GameSlotInventory(3, 3, false, false);
            inputSlot.SetBackgroundFadeSprite("Items/items_misc", "blank_card", 0.35f, 0.35f);

            // Node 3: 5x5 Output Grid Inventory (25 cells)
            outputGrid = new GameGridInventory(5, 5);

            // Node 4: Manual Note Slot
            noteSlot = new GameSlotInventory();

            string moduleLabel = LocHelper.GetLocalizedMechanic("mech_printer_label_module", Array.Empty<object>());
            string inputLabel = ModHelper.GetLocalized(ReplicatorRules.ModId, "ui_matter_replicator_panel_input");
            string outputLabel = ModHelper.GetLocalized(ReplicatorRules.ModId, "ui_matter_replicator_panel_output");

            PixelWindow window = MachineHelper.CreateMachineryWindow(
                isDraggable,
                new MachineryPanel[]
                {
                    MachineHelper.PowerPanel(powerSlot),
                    MachineHelper.Panel(moduleLabel, moduleBay, "module", true),
                    MachineHelper.Panel(inputLabel, inputSlot, "input", true),
                    MachineHelper.Panel(outputLabel, outputGrid, "output", true),
                    MachineHelper.NotePanel(noteSlot)
                });

            powerSlot.slotPriorityFunc = (_, _, _) => 3;
            moduleBay.slotPriorityFunc = (_, _, _) => 3;
            inputSlot.slotPriorityFunc = (_, _, _) => 2;
            outputGrid.slotPriorityFunc = (_, _, _) => 1;
            noteSlot.slotPriorityFunc = (_, _, _) => 3;

            return window;
        }

        private static void SetupInputTemplateSlot(GameItem machine, GameSlotInventory inputSlot)
        {
            inputSlot.mayInventoryAddItemFunc = (candidate, inv) =>
            {
                if (!GeneralHelper.IsItemEffectivelyOwned(machine))
                {
                    return false;
                }
                if (machine.GetTagReadonly(ReplicatorRules.TagTaskActive).GetBool())
                {
                    return false;
                }
                return ReplicatorRules.CanReplicate(candidate);
            };

            inputSlot.onSlotAddItemEndFunc = (addedItem, inv, slot) =>
            {
                AudioManager.Instance?.Play3("module_insert");
                // Do NOT start or lock the task simply because an item was placed in the input slot.
                // Like vanilla MachinePrinter, the task is established and locked only when production
                // legitimately starts (with valid power) on cycle settlement or powered manual start.
                OverlayHandler.current?.UpdateInventoryStateUI();
            };

            inputSlot.onSlotRemoveItemEndFunc = (removedItem, inv, slot) =>
            {
                AudioManager.Instance?.Play3("module_remove");
                if (removedItem != null)
                {
                    GeneralHelper.UnlockItem(removedItem);
                }
                CancelReplicationTask(machine, inputSlot);
                OverlayHandler.current?.UpdateInventoryStateUI();
            };

            inputSlot.onSlotChangeAmountItemFunc = (changedItem, inv, slot) =>
            {
                if (inputSlot.childItem == null || !ReplicatorRules.CanReplicate(inputSlot.childItem))
                {
                    CancelReplicationTask(machine, inputSlot);
                }
                OverlayHandler.current?.UpdateInventoryStateUI();
            };
        }

        private static void SetupOutputInventory(GameGridInventory outputGrid)
        {
            ContainerHelper.AllowOnlyOwnedItemsExcludeContainers(outputGrid);
        }

        private static void InitReplicatorStateTags(GameItem machine)
        {
            machine.ModifyTag(ReplicatorRules.TagTaskActive, s => s.Enable().SetBool(false), false);
            machine.ModifyTag(ReplicatorRules.TagWaitingOutput, s => s.Enable().SetBool(false), false);
            machine.ModifyTag(ReplicatorRules.TagTemplateItemId, s => s.Enable().SetString(string.Empty), false);
            machine.ModifyTag(ReplicatorRules.TagTemplateSignature, s => s.Enable().SetString(string.Empty), false);
            machine.ModifyTag(ReplicatorRules.TagTemplateUnitValue, s => s.Enable().SetLong(0L), false);
            machine.ModifyTag(ReplicatorRules.TagCurrentWork, s => s.Enable().SetLong(0L), false);
            machine.ModifyTag(ReplicatorRules.TagRequiredWork, s => s.Enable().SetLong(0L), false);
        }

        private static void EnsureStateTagsAfterLoad(GameItem machine, GameSlotInventory inputSlot, GameSlotInventory noteSlot)
        {
            // Refresh localized name, description, and critical-level contraband tier on loaded machines
            machine.name = ModHelper.GetLocalized(ReplicatorRules.ModId, "item_matter_replicator_name");
            machine.shortDescription = ModHelper.GetLocalized(ReplicatorRules.ModId, "item_matter_replicator_desc");
            ContrabandHelper.InitContrabandItem(machine, ReplicatorRules.MachineContrabandLevel);

            // Keep vanilla machinery toggle flag ON so there is no persistent "Stopped" state
            machine.EnableTag("IS_ITEM_TOGGLE_ON_TAG", false);

            // Ensure the machine manual is present in the right-side manual slot (or refresh its text if already present)
            EnsureManualInNoteSlot(machine, noteSlot);

            if (!machine.IsTag(ReplicatorRules.TagTaskActive))
            {
                InitReplicatorStateTags(machine);
            }

            GameItem template = inputSlot?.childItem;
            if (template == null || !ReplicatorRules.CanReplicate(template))
            {
                CancelReplicationTask(machine, inputSlot);
                return;
            }

            bool isActive = machine.GetTagReadonly(ReplicatorRules.TagTaskActive).GetBool();
            if (isActive)
            {
                string savedId = machine.GetTagReadonly(ReplicatorRules.TagTemplateItemId).GetString();
                if (!string.Equals(savedId, template.identifier, StringComparison.Ordinal))
                {
                    CancelReplicationTask(machine, inputSlot);
                }
                else
                {
                    // Refresh signature after load (in case uniqueId was remapped during decode),
                    // while preserving the existing task's locked TagRequiredWork and TagCurrentWork,
                    // and restore vanilla input + module bay locking.
                    string sig = ReplicatorRules.BuildTemplateSignature(template);
                    machine.ModifyTag(ReplicatorRules.TagTemplateSignature, s => s.Enable().SetString(sig), false);
                    LockTask(machine, inputSlot);
                }
            }
            else
            {
                // Idle / cancelled / completed machine: ensure input and module bay remain unlocked
                UnlockTask(machine, inputSlot);
            }
        }

        private static void LockTask(GameItem machine, GameSlotInventory inputSlot)
        {
            if (machine == null)
            {
                return;
            }

            MachineHelper.LockModuleInv(machine);
            inputSlot?.LockInv();
            if (inputSlot?.childItem != null)
            {
                GeneralHelper.LockItem(inputSlot.childItem);
            }
        }

        private static void UnlockTask(GameItem machine, GameSlotInventory inputSlot)
        {
            if (machine == null)
            {
                return;
            }

            MachineHelper.UnlockModuleInv(machine);
            inputSlot?.UnlockInv();
            if (inputSlot?.childItem != null)
            {
                GeneralHelper.UnlockItem(inputSlot.childItem);
            }
        }

        /// <summary>
        /// Resets all active replication task state and sets accumulated workload back to 0.
        /// Does not touch the template item or any already-produced output items.
        /// </summary>
        public static void ResetReplicationTask(GameItem machine)
        {
            if (machine == null)
            {
                return;
            }

            machine.ModifyTag(ReplicatorRules.TagTaskActive, s => s.Enable().SetBool(false), false);
            machine.ModifyTag(ReplicatorRules.TagWaitingOutput, s => s.Enable().SetBool(false), false);
            machine.ModifyTag(ReplicatorRules.TagTemplateItemId, s => s.Enable().SetString(string.Empty), false);
            machine.ModifyTag(ReplicatorRules.TagTemplateSignature, s => s.Enable().SetString(string.Empty), false);
            machine.ModifyTag(ReplicatorRules.TagTemplateUnitValue, s => s.Enable().SetLong(0L), false);
            machine.ModifyTag(ReplicatorRules.TagCurrentWork, s => s.Enable().SetLong(0L), false);
            machine.ModifyTag(ReplicatorRules.TagRequiredWork, s => s.Enable().SetLong(0L), false);
        }

        /// <summary>
        /// Establishes a new replication task for `template`, locks requiredWork from its current unit value,
        /// resets currentWork to 0, and locks both the input template and module bay via vanilla APIs.
        /// </summary>
        public static void StartReplicationTask(GameItem machine, GameSlotInventory inputSlot, GameItem template)
        {
            if (machine == null || template == null || !ReplicatorRules.CanReplicate(template))
            {
                return;
            }

            string sig = ReplicatorRules.BuildTemplateSignature(template);
            long currentUnitVal = ReplicatorRules.GetTemplateCurrentUnitValue(template);
            long requiredWork = ReplicatorRules.CalculateRequiredWork(template);

            machine.ModifyTag(ReplicatorRules.TagTaskActive, s => s.Enable().SetBool(true), false);
            machine.ModifyTag(ReplicatorRules.TagWaitingOutput, s => s.Enable().SetBool(false), false);
            machine.ModifyTag(ReplicatorRules.TagTemplateItemId, s => s.Enable().SetString(template.identifier), false);
            machine.ModifyTag(ReplicatorRules.TagTemplateSignature, s => s.Enable().SetString(sig), false);
            machine.ModifyTag(ReplicatorRules.TagTemplateUnitValue, s => s.Enable().SetLong(currentUnitVal), false);
            machine.ModifyTag(ReplicatorRules.TagCurrentWork, s => s.Enable().SetLong(0L), false);
            machine.ModifyTag(ReplicatorRules.TagRequiredWork, s => s.Enable().SetLong(requiredWork), false);

            LockTask(machine, inputSlot);
        }

        /// <summary>
        /// Cancels any active replication task, clears progress and locked target, unlocks input & module bay,
        /// and leaves the template item & existing output items untouched in an idle, interactive state.
        /// </summary>
        public static void CancelReplicationTask(GameItem machine, GameSlotInventory inputSlot)
        {
            if (machine == null)
            {
                return;
            }

            ResetReplicationTask(machine);
            UnlockTask(machine, inputSlot);
        }

        /// <summary>
        /// Nightly settlement callback driven once per night by vanilla PlayerStore.EndNight().
        /// Fastest completion is 1 night; at most 1 batch can complete per night.
        /// Upon completion, delivers replicas via vanilla GraphUtils.EmporiumTryAdd and unlocks input & modules.
        /// </summary>
        private static void OnNightCycleEnd(
            GameItem machine,
            GameSlotInventory powerSlot,
            GameGridInventory moduleBay,
            GameSlotInventory inputSlot,
            GameGridInventory outputGrid)
        {
            if (machine == null || !GeneralHelper.IsItemEffectivelyOwned(machine))
            {
                return;
            }

            // 1. Validate template in input slot
            GameItem template = inputSlot?.childItem;
            if (template == null || !ReplicatorRules.CanReplicate(template))
            {
                CancelReplicationTask(machine, inputSlot);
                return;
            }

            // 2. Check power availability (battery or ship grid) BEFORE starting a new task.
            int powerNeeded = MachineryHelper.GetMachinePowerUsage(machine);
            GameItem battery = powerSlot?.childItem;
            bool hasPower = MachineHelper.CanPower(machine, powerSlot) &&
                            (battery == null || PowerHelper.CanDrawPowerSource(battery, powerNeeded));

            bool isTaskActive = machine.GetTagReadonly(ReplicatorRules.TagTaskActive).GetBool();

            if (!isTaskActive)
            {
                // Machine has not started yet: if power is insufficient, stay idle and DO NOT lock input or modules.
                if (!hasPower)
                {
                    UnlockTask(machine, inputSlot);
                    return;
                }

                // Power is valid: officially establish task, lock requiredWork, and lock input + modules.
                StartReplicationTask(machine, inputSlot, template);
            }
            else
            {
                // Task already started on an earlier cycle: maintain locks even if power is temporarily lost.
                LockTask(machine, inputSlot);
                if (!hasPower)
                {
                    return;
                }
            }

            long requiredWork = Math.Max(
                ReplicatorRules.MinRequiredWork,
                machine.GetTagReadonly(ReplicatorRules.TagRequiredWork).GetLong());
            long currentWork = Math.Max(
                0L,
                machine.GetTagReadonly(ReplicatorRules.TagCurrentWork).GetLong());

            // 3. Draw power from battery if a battery is slotted; grid power is handled by vanilla UpdatePowerState
            if (battery != null)
            {
                PowerHelper.DrawPowerSource(battery, powerNeeded);
            }

            // Trigger vanilla machine action hooks (wear/durability/stats on modules)
            MachineHelper.OnMachineActioned(machine, moduleBay);

            // 4. Advance workload by dailyWork (supports both positive and negative Performance bonuses, min 1)
            long dailyWork = ReplicatorRules.CalculateDailyWork(machine);
            long nextWork;
            if (currentWork > requiredWork - dailyWork)
            {
                nextWork = requiredWork;
            }
            else
            {
                nextWork = currentWork + dailyWork;
            }

            // 5. Check if batch is completed tonight (at most 1 batch per night)
            if (nextWork >= requiredWork)
            {
                int batchCount = ReplicatorRules.CalculateBatchOutputCount(machine);
                if (batchCount > 0)
                {
                    DeliverReplicasViaVanillaOutput(template, outputGrid, batchCount);
                }

                // Task complete: clear progress and UNLOCK input + modules so player has an interactive window.
                // Do NOT immediately re-lock or start a new task in the same call chain.
                CancelReplicationTask(machine, inputSlot);
            }
            else
            {
                machine.ModifyTag(ReplicatorRules.TagCurrentWork, s => s.Enable().SetLong(nextWork), false);
                machine.ModifyTag(ReplicatorRules.TagWaitingOutput, s => s.Enable().SetBool(false), false);
            }
        }

        /// <summary>
        /// Creates `batchCount` independent single-unit replicas and submits each to the vanilla
        /// GraphUtils.EmporiumTryAdd(outputGrid, clone) pipeline (handles output grid placement,
        /// stacking, hopper routing, and store overflow natively).
        /// </summary>
        private static void DeliverReplicasViaVanillaOutput(GameItem template, GameGridInventory outputGrid, int batchCount)
        {
            if (template == null || outputGrid == null || batchCount <= 0)
            {
                return;
            }

            for (int i = 0; i < batchCount; i++)
            {
                GameItem clone = CreateSingleUnitReplica(template);
                if (clone == null)
                {
                    continue;
                }

                GraphUtils.EmporiumTryAdd(outputGrid, clone);
            }
        }

        /// <summary>
        /// Creates a fresh, independent single-unit (unitCount = 1) replica of the template item
        /// with its own uniqueId, inheriting legitimate state, quality, and innate features while
        /// stripping temporary merchant/event/stolen/locked flags.
        /// </summary>
        public static GameItem CreateSingleUnitReplica(GameItem template)
        {
            if (template == null || string.IsNullOrEmpty(template.identifier))
            {
                return null;
            }

            GameItem clone = DirectoryMaster.Item(template.identifier, true);
            if (clone == null)
            {
                return null;
            }

            // Copy sprite & grid shape
            if (template.useSpriteFromMod)
            {
                clone.SetSpriteAndShapeFromMod(template.spriteAtlasPath, template.spritePath);
            }
            else if (!string.IsNullOrEmpty(template.spriteAtlasPath) && !string.IsNullOrEmpty(template.spritePath))
            {
                clone.SetSprite(template.spriteAtlasPath, template.spritePath);
            }

            if (template.shape != null)
            {
                clone.shape = template.shape.Clone();
            }
            if (template.modifiedShape != null)
            {
                clone.modifiedShape = template.modifiedShape.Clone();
            }

            // Copy value & descriptive fields (including wine aging value and custom names)
            clone.unitValue = template.unitValue;
            clone.unitBaseValue = template.unitBaseValue;
            clone.lateUnitValue = template.lateUnitValue;
            clone.backupUnitValue = template.backupUnitValue;
            clone.name = template.name;
            clone.shortDescription = template.shortDescription;
            clone.flavorText = template.flavorText;
            clone.customText = template.customText;

            if (template.itemTypes != null)
            {
                clone.itemTypes = new List<string>(template.itemTypes);
            }

            // Deep-clone TagSystem state & modifiedState (vanilla TagSystem.Clone() only shallow-copies the dictionary,
            // sharing TagState instances! Deep-cloning each TagState ensures wine state, age, purity, battery charge,
            // seed genetics, and IS_OWNED_TAG are 100% independent between template, replicas, and sold items).
            clone.state = DeepCloneTagSystem(template.state);
            clone.modifiedState = DeepCloneTagSystem(template.modifiedState);

            // Single unit per replica, never copying stack count
            clone.unitCount = 1;

            // Clean ownership & transient status tags on the fresh clone
            GeneralHelper.SetItemOwned(clone, true);
            GeneralHelper.UnlockItem(clone);
            clone.DisableTag("JUST_SOLD_TAG", false);
            clone.DisableTag("BOUGHT_PRICE_TAG", false);
            clone.DisableTag("IS_PINNED_TAG", false);
            clone.DisableTag("STOLEN_TAG", false);

            // Copy innate ItemFeatures as independent instances bound to clone.uniqueId
            clone.RemoveAllFeature();
            if (template.itemFeatures != null)
            {
                for (int i = 0; i < template.itemFeatures.Count; i++)
                {
                    ItemFeature srcFeature = template.itemFeatures[i];
                    if (srcFeature == null || srcFeature.isDisabled)
                    {
                        continue;
                    }

                    // Only inherit innate features (quality, purity, condition, freshness, etc.),
                    // never temporary event or negotiation markups
                    if (srcFeature.featureType != ItemFeature.FeatureType.Normale ||
                        srcFeature.GetValueStage() != ItemFeature.ValueStage.Innate)
                    {
                        continue;
                    }

                    ItemFeature clonedFeature = CloneInnateFeature(srcFeature, clone.GetUniqueID());
                    if (clonedFeature != null)
                    {
                        clone.AddItemFeature(clonedFeature);
                    }
                }
            }

            clone.Validate();
            return clone;
        }

        private static TagSystem DeepCloneTagSystem(TagSystem source)
        {
            if (source == null)
            {
                return null;
            }

            TagSystem copy = new TagSystem();
            if (source.dict != null)
            {
                foreach (KeyValuePair<string, TagState> entry in source.dict)
                {
                    if (entry.Value != null)
                    {
                        copy.dict[entry.Key] = entry.Value.Clone();
                    }
                }
            }

            return copy;
        }

        private static ItemFeature CloneInnateFeature(ItemFeature src, int newParentUniqueId)
        {
            ItemFeature copy = new ItemFeature(src.GetCategory());
            copy.identifier = src.identifier;
            copy.featureType = src.featureType;
            copy.valueStage = src.valueStage;
            copy.isExposable = src.isExposable;
            copy.isPublicHidden = src.isPublicHidden;
            copy.customIntValue1 = src.customIntValue1;
            copy.isDisabled = src.isDisabled;
            copy.isFeatureMatch = src.isFeatureMatch;
            copy.SetPublicDisplay(src.GetBaseFakeDisplay());
            copy.SetActualDisplay(src.GetBaseRealDisplay());
            copy.SetValueModifier(src.GetActualValueModifier());
            copy.SetPreExposedValueMod(src.GetFakeValueModifier(), src.GetFakeValueModifier() != src.GetActualValueModifier());
            copy.SetTool(src.GetToolNeeded());
            copy.SetFeatureDiscovered(src.IsFeatureDiscovered());

            if (src.useCondition)
            {
                ItemCondition fakeCopy = CloneCondition(src.fakeCondition);
                ItemCondition realCopy = CloneCondition(src.realCondition);
                copy.SetConditions(fakeCopy, realCopy);
            }

            copy.SetExposed(src.IsExposed());
            copy.parentItemUniqueId = newParentUniqueId;
            return copy;
        }

        private static ItemCondition CloneCondition(ItemCondition src)
        {
            if (src == null)
            {
                return null;
            }

            return new ItemCondition
            {
                display = src.display,
                identifier = src.identifier,
                modValue = src.modValue,
                modValueDisplay = src.modValueDisplay,
                isTransformative = src.isTransformative,
                category = src.category,
                hiddenAsPublic = src.hiddenAsPublic,
                customValue = src.customValue,
                onActivateActionId = src.onActivateActionId,
                compareValue = src.compareValue
            };
        }

        private static GameSlotInventory GetInputTemplateSlot(GameItem machine)
        {
            if (machine == null)
            {
                return null;
            }

            return MachineHelper.GetBodyStorage(machine, 2) as GameSlotInventory;
        }

        /// <summary>
        /// Appends concise Matter Replicator task status, workload progress, and daily workload to the machine's tooltip
        /// via ModHook.OnCreateTooltipLate. Does NOT duplicate vanilla power warnings or module bonuses, and NEVER
        /// mutates or re-locks a cancelled/completed task on hover.
        /// </summary>
        public static void AppendMachineTooltip(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || item == null || !item.IsTag(ReplicatorRules.TagReplicatorMachine))
            {
                return;
            }

            bool isTaskActive = item.GetTagReadonly(ReplicatorRules.TagTaskActive).GetBool();
            long currentWork = Math.Max(0L, item.GetTagReadonly(ReplicatorRules.TagCurrentWork).GetLong());
            long requiredWork = Math.Max(0L, item.GetTagReadonly(ReplicatorRules.TagRequiredWork).GetLong());
            string templateId = item.GetTagReadonly(ReplicatorRules.TagTemplateItemId).GetString();
            long dailyWork = ReplicatorRules.CalculateDailyWork(item);

            builder.AddEmptyLine(8);

            GameSlotInventory inputSlot = GetInputTemplateSlot(item);
            GameItem liveTemplate = inputSlot?.childItem;

            if (isTaskActive && !string.IsNullOrEmpty(templateId) && requiredWork > 0L)
            {
                string templateName = (liveTemplate != null && !string.IsNullOrEmpty(liveTemplate.name))
                    ? liveTemplate.name
                    : GeneralHelper.GetDisplayNameFromID(templateId);
                if (string.IsNullOrEmpty(templateName))
                {
                    templateName = templateId;
                }

                builder.AddLine(
                    ModHelper.GetLocalized(ReplicatorRules.ModId, "ui_matter_replicator_status_active", templateName),
                    true,
                    RenderHandler.ColorPalette.Green);

                double pct = Math.Min(100.0, (currentWork * 100.0) / requiredWork);
                builder.AddLine(
                    ModHelper.GetLocalized(
                        ReplicatorRules.ModId,
                        "ui_matter_replicator_work_progress",
                        currentWork.ToString("N0"),
                        requiredWork.ToString("N0"),
                        pct.ToString("0")),
                    true,
                    RenderHandler.ColorPalette.LightCyan);
            }
            else if (liveTemplate != null && ReplicatorRules.CanReplicate(liveTemplate))
            {
                long previewWork = ReplicatorRules.CalculateRequiredWork(liveTemplate);
                builder.AddLine(
                    ModHelper.GetLocalized(
                        ReplicatorRules.ModId,
                        "ui_matter_replicator_preview_work",
                        previewWork.ToString("N0")),
                    true,
                    RenderHandler.ColorPalette.LightCyan);
            }

            builder.AddLine(
                ModHelper.GetLocalized(
                    ReplicatorRules.ModId,
                    "ui_matter_replicator_daily_work",
                    dailyWork.ToString("N0")),
                true,
                RenderHandler.ColorPalette.LightCyan);
        }
    }
}
