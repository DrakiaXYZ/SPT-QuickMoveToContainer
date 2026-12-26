using BepInEx;
using BepInEx.Unity.IL2CPP;
using Bsg.GameSettings;
using DrakiaXYZ.QuickMoveToContainer.Helpers;
using DrakiaXYZ.QuickMoveToContainer.VersionChecker;
using EFT.InventoryLogic;
using EFT.Settings.Game;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;
using Il2CppCollections = Il2CppSystem.Collections.Generic;
using Il2CppEnumerable = Il2CppSystem.Linq.Enumerable;

namespace DrakiaXYZ.QuickMoveToContainer
{
    [BepInPlugin("xyz.drakia.quickmovetocontainer", "DrakiaXYZ-QuickMoveToContainer", "1.6.0")]
    [BepInDependency("com.sptushonka.core", "~5.0.0")]
    public class QuickMovePlugin : BasePlugin
    {
        public override void Load()
        {
            if (!TarkovVersion.CheckEftVersion(Log, MetadataHelper.GetMetadata(this), Config))
            {
                // Don't throw here, BepInEx 6 drops a plugin that throws in Load and the config menu error would never be shown
                return;
            }

            Settings.Init(Config);

            new QuickFindPatch().Enable();
            new DisablePriorityWindowPatch().Enable();

            ModulePatch.Summarise("QuickMoveToContainer");
        }
    }

    public class QuickFindPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(
                typeof(ItemManipulator),
                nameof(ItemManipulator.QuickFindAppropriatePlace),
                new[] { typeof(Item), typeof(ItemController), typeof(Il2CppCollections.IEnumerable<CompoundItem>), typeof(ItemManipulator.EMoveItemOrder), typeof(bool) });
        }

        [PatchPrefix]
        public static void PatchPrefix(Item item, ref Il2CppCollections.IEnumerable<CompoundItem> targets, ItemManipulator.EMoveItemOrder order)
        {
            // If `order` doesn't have `MoveToAnotherSide` set, don't do anything
            if (!order.HasFlag(ItemManipulator.EMoveItemOrder.MoveToAnotherSide))
            {
                return;
            }

            // Find the currently active containers
            var itemContainer = item.Parent.Container;
            Il2CppCollections.List<CompoundItem> newTargets = FindTargetContainers(itemContainer);
            if (newTargets.Count == 0)
            {
                return;
            }

            // Our containers go first, followed by the original targets
            newTargets.AddRange(targets);
            targets = newTargets.Cast<Il2CppCollections.IEnumerable<CompoundItem>>();
        }

        private static Il2CppCollections.List<CompoundItem> FindTargetContainers(IContainer itemContainer)
        {
            var gridWindowList = new Il2CppCollections.List<CompoundItem>();

            var openWindowList = ItemUiContext.Instance._windows;
            for (int i = openWindowList.Count - 1; i >= 0; i--)
            {
                GridWindow gridWindow = openWindowList[i].Window.TryCast<GridWindow>();
                if (gridWindow != null)
                {
                    CompoundItem windowLootItem = gridWindow._item;

                    // Skip if the gridWindow contains the container the item is coming from
                    if (Il2CppEnumerable.Contains(windowLootItem.Containers, itemContainer))
                    {
                        continue;
                    }

                    gridWindowList.Add(windowLootItem);

                    // If we're only checking the topmost container, exit here
                    if (!Settings.AllOpenContainers.Value)
                    {
                        break;
                    }
                }
            }

            return gridWindowList;
        }
    }

    public class DisablePriorityWindowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            // The interop type also has an IntPtr constructor, so ask for the game's one explicitly
            return AccessTools.DeclaredConstructor(typeof(GameSettingsGroup), Type.EmptyTypes);
        }

        [PatchPostfix]
        public static void PatchPostfix(GameSettingsGroup __instance)
        {
            // The game runs every new value through the pre-processor, so the setting can never be anything but Disabled
            Il2CppSystem.Func<GameSettingsGroup.EPriorityWindowMode, GameSettingsGroup.EPriorityWindowMode> preProcessor =
                new Func<GameSettingsGroup.EPriorityWindowMode, GameSettingsGroup.EPriorityWindowMode>(AlwaysDisabled);

            __instance.PriorityWindowMode = new StateGameSetting<GameSettingsGroup.EPriorityWindowMode>(
                "Settings/Game/PriorityWindowMode",
                GameSettingsGroup.EPriorityWindowMode.Disabled,
                preProcessor);
        }

        private static GameSettingsGroup.EPriorityWindowMode AlwaysDisabled(GameSettingsGroup.EPriorityWindowMode value)
        {
            return GameSettingsGroup.EPriorityWindowMode.Disabled;
        }
    }
}
