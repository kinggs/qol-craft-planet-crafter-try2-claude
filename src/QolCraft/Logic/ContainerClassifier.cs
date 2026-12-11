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

        // Behaviours that only observe or decorate an inventory.
        private static readonly HashSet<string> BenignInventoryBehaviours = new HashSet<string>(StringComparer.Ordinal)
        {
            "InventoryAssociated",
            "InventoryAssociatedProxy",
            "InventoryShowContent",
            "InventorySpawnContent",
            "InventoryChangeMaterial",
            "InventoryHideIfFull",
            "InventoryAutoClose",
            "InventoryDisplayOptions",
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
            if (!isPlayerBuilt || !hasLinkedInventory || componentTypeNames == null)
            {
                return ContainerRole.Excluded;
            }

            bool producer = false;
            bool anyMachine = false;
            foreach (string name in componentTypeNames)
            {
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }
                if (IsHazard(name))
                {
                    return ContainerRole.Excluded;
                }
                if (Producers.Contains(name))
                {
                    producer = true;
                }
                else if (name.StartsWith("Machine", StringComparison.Ordinal))
                {
                    anyMachine = true;
                }
            }

            if (producer)
            {
                return ContainerRole.ProducerOutput;
            }
            if (anyMachine || !opensAsContainer)
            {
                return ContainerRole.Excluded;
            }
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
