using System.Collections.Generic;

namespace QolCraft.Logic
{
    /// <summary>Consumable categories that can carry a target stock. Values are wire-stable.</summary>
    public enum StockCategory : byte
    {
        None = 0,
        Oxygen = 1,
        Water = 2,
        Food = 3,
        Purify = 4,
    }

    public static class StockCategories
    {
        public const int Count = 5;

        public static readonly StockCategory[] Stocked =
        {
            StockCategory.Oxygen, StockCategory.Water, StockCategory.Food, StockCategory.Purify,
        };
    }

    /// <summary>Asymmetric container roles. Anything not positively classified is Excluded.</summary>
    public enum ContainerRole : byte
    {
        Excluded = 0,
        CommunalStorage = 1,
        ProducerOutput = 2,
    }

    public struct ItemSnap
    {
        public int Id;
        public int Group;
        public StockCategory Category;
        public int Quality;

        /// <summary>True for a QoL-Craft instance lock or a vanilla in-inventory lock.</summary>
        public bool Locked;

        public ItemSnap(int id, int group, StockCategory category = StockCategory.None, int quality = 0, bool locked = false)
        {
            Id = id;
            Group = group;
            Category = category;
            Quality = quality;
            Locked = locked;
        }
    }

    public sealed class ContainerSnap
    {
        public int InventoryId;
        public ContainerRole Role;
        public int FreeSlots;
        public float DistanceSq;

        /// <summary>Open in another peer's UI: reported, never mutated.</summary>
        public bool Busy;

        public List<ItemSnap> Items = new List<ItemSnap>();
    }

    public sealed class PlanRequest
    {
        public int BackpackInventoryId;
        public int BackpackFreeSlots;
        public List<ItemSnap> Backpack = new List<ItemSnap>();
        public List<ContainerSnap> Containers = new List<ContainerSnap>();
        public bool DepositEnabled = true;
        public bool RestockEnabled = true;
        public bool PullFromProducers = true;

        /// <summary>Target stock per <see cref="StockCategory"/>, indexed by its byte value.</summary>
        public int[] Targets = new int[StockCategories.Count];

        public int TargetFor(StockCategory category)
        {
            int i = (int)category;
            return Targets != null && i > 0 && i < Targets.Length ? Targets[i] : 0;
        }
    }

    public struct Move
    {
        public int ItemId;
        public int Group;
        public StockCategory Category;
        public int FromInventoryId;
        public int ToInventoryId;
        public bool IsRestock;
    }

    public sealed class PlanSummary
    {
        public SortedDictionary<int, int> Deposited = new SortedDictionary<int, int>();
        public SortedDictionary<int, int> BlockedFull = new SortedDictionary<int, int>();
        public SortedDictionary<int, int> BlockedBusy = new SortedDictionary<int, int>();
        public SortedDictionary<int, int> Restocked = new SortedDictionary<int, int>();
        public int[] LowStock = new int[StockCategories.Count];
        public int[] BackpackFull = new int[StockCategories.Count];
        public int Unmatched;
        public int BusyContainers;

        public static void Add(SortedDictionary<int, int> map, int group, int delta)
        {
            map.TryGetValue(group, out int n);
            n += delta;
            if (n <= 0)
            {
                map.Remove(group);
            }
            else
            {
                map[group] = n;
            }
        }

        public static int Total(SortedDictionary<int, int> map)
        {
            int total = 0;
            foreach (var kv in map)
            {
                total += kv.Value;
            }
            return total;
        }

        /// <summary>
        /// Rewrites the summary when the authority refused a planned move at execution time, so the
        /// report only ever claims units that were actually committed.
        /// </summary>
        public void MarkFailed(Move move)
        {
            if (move.IsRestock)
            {
                Add(Restocked, move.Group, -1);
                int i = (int)move.Category;
                if (i > 0 && i < LowStock.Length)
                {
                    LowStock[i]++;
                }
            }
            else
            {
                Add(Deposited, move.Group, -1);
                Add(BlockedFull, move.Group, 1);
            }
        }
    }

    public sealed class TransferPlan
    {
        public List<Move> Moves = new List<Move>();
        public PlanSummary Summary = new PlanSummary();
    }
}
