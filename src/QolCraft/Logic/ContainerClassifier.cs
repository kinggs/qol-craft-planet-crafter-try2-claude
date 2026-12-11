using System;
using System.Collections.Generic;

namespace QolCraft.Logic
{
    /// <summary>
    /// Classifies a constructed object into a container role from the component type names found on
    /// its prefab. Strict by design: an unknown machine or inventory behaviour is Excluded, so a game
    /// update can only ever make the mod touch fewer containers.
    /// </summary>
    public static class ContainerClassifier
    {
        private static readonly HashSet<string> Producers = new HashSet<string>(StringComparer.Ordinal)
        {
            "MachineGenerator",
            "MachineAutoCrafter",
        };

        // Inventory behaviours that leave a container an ordinary container. Checked against the
        // prefab table of game build 27285103 (tests/QolCraft.Tests/PrefabFixtures.cs):
        // InventorySetFirstItemAsLinked drives the icon screen on every vanilla locker.
        // Everything else named Inventory* is excluded: item filters (InventoryAuthorizedGroups),
        // display stands (InventoryShowContent, InventoryChangeMaterial, InventorySpawnContent),
        // world loot and story locks.
        private static readonly HashSet<string> BenignInventoryBehaviours = new HashSet<string>(StringComparer.Ordinal)
        {
            "InventoryAssociated",
            "InventoryAssociatedProxy",
            "InventorySetFirstItemAsLinked",
            "InventoryAutoClose",
            "InventoryDisplayOptions",
        };

        // Machine* helpers that do not touch the inventory (MachineFloater keeps water props afloat).
        private static readonly HashSet<string> NeutralMachines = new HashSet<string>(StringComparer.Ordinal)
        {
            "MachineFloater",
            "MachineGeneratorMoveAndDisableDependingOnVein",
        };

        // Seed/input/destructor/rocket hazards: never push, never pull.
        private static readonly string[] HazardPrefixes =
        {
            "MachineGrower",
            "MachineRocket",
            "MachineFlockSpawner",
            "MachinePortal",
        };

        private static readonly HashSet<string> Hazards = new HashSet<string>(StringComparer.Ordinal)
        {
            "MachineConvertRecipe",
            "MachineDestructInventoryIfFull",
            "MachineDisintegrator",
            "MachineOptimizer",
            "MachineDroneStation",
            "MachineDeparturePlatform",
            "MachineDepartureRocket",
            "MachinePlanetChanger",
            "WorldUnitGenerationViaInventory",
            "WorldUnitMultiplierViaInventory",
            "WorldObjectFromScene",
            "ActionDestroyInventory",
            "ActionRecycle",
            "ActionSendInSpace",
        };

        public static ContainerRole Classify(bool isPlayerBuilt, bool hasLinkedInventory, bool opensAsContainer, IEnumerable<string> componentTypeNames)
        {
            return Classify(isPlayerBuilt, hasLinkedInventory, opensAsContainer, componentTypeNames, out _);
        }

        /// <summary>As above, and names the deciding fact for the debug log.</summary>
        public static ContainerRole Classify(bool isPlayerBuilt, bool hasLinkedInventory, bool opensAsContainer, IEnumerable<string> componentTypeNames, out string reason)
        {
            if (!isPlayerBuilt)
            {
                reason = "not player-built";
                return ContainerRole.Excluded;
            }
            if (!hasLinkedInventory)
            {
                reason = "no linked inventory";
                return ContainerRole.Excluded;
            }
            if (componentTypeNames == null)
            {
                reason = "no components";
                return ContainerRole.Excluded;
            }

            bool producer = false;
            string unknownMachine = null;
            foreach (string name in componentTypeNames)
            {
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }
                if (IsHazard(name))
                {
                    reason = "hazard " + name;
                    return ContainerRole.Excluded;
                }
                if (Producers.Contains(name))
                {
                    producer = true;
                }
                else if (name.StartsWith("Machine", StringComparison.Ordinal) && !NeutralMachines.Contains(name))
                {
                    unknownMachine = name;
                }
            }

            if (producer)
            {
                reason = "output-only producer";
                return ContainerRole.ProducerOutput;
            }
            if (unknownMachine != null)
            {
                reason = "unrecognised machine " + unknownMachine;
                return ContainerRole.Excluded;
            }
            if (!opensAsContainer)
            {
                reason = "does not open as a container window";
                return ContainerRole.Excluded;
            }
            reason = "plain storage";
            return ContainerRole.CommunalStorage;
        }

        public static bool IsHazard(string name)
        {
            if (Hazards.Contains(name))
            {
                return true;
            }
            foreach (string prefix in HazardPrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return name.StartsWith("Inventory", StringComparison.Ordinal) && !BenignInventoryBehaviours.Contains(name)
                && name != "Inventory";
        }
    }
}
