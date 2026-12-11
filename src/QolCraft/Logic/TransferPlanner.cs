using System.Collections.Generic;

namespace QolCraft.Logic
{
    /// <summary>
    /// Deterministic two-phase planner. Phase 1 deposits extras into communal storage that already
    /// holds the same item (strict match). Phase 2 restocks consumables up to their target stock,
    /// highest quality first, draining producers before equal-quality lockers.
    /// Pure: no engine types, never mutates its input.
    /// </summary>
    public static class TransferPlanner
    {
        public static TransferPlan Plan(PlanRequest request)
        {
            var plan = new TransferPlan();
            PlanSummary summary = plan.Summary;
            int backpackFree = request.BackpackFreeSlots < 0 ? 0 : request.BackpackFreeSlots;

            var containers = new List<ContainerSnap>(request.Containers);
            containers.Sort(CompareContainers);

            var free = new Dictionary<int, int>();
            var communalByGroup = new Dictionary<int, List<ContainerSnap>>();
            var busyGroups = new HashSet<int>();
            var seen = new HashSet<int>();
            foreach (ContainerSnap c in containers)
            {
                free[c.InventoryId] = c.FreeSlots < 0 ? 0 : c.FreeSlots;
                if (c.Busy)
                {
                    summary.BusyContainers++;
                }
                if (c.Role != ContainerRole.CommunalStorage)
                {
                    continue;
                }
                seen.Clear();
                foreach (ItemSnap item in c.Items)
                {
                    if (!seen.Add(item.Group))
                    {
                        continue;
                    }
                    if (c.Busy)
                    {
                        busyGroups.Add(item.Group);
                        continue;
                    }
                    if (!communalByGroup.TryGetValue(item.Group, out List<ContainerSnap> list))
                    {
                        list = new List<ContainerSnap>();
                        communalByGroup[item.Group] = list;
                    }
                    list.Add(c);
                }
            }

            // Reserve: locked items always stay; each stocked category keeps its best `target` units,
            // with locked units counting toward the target first.
            var keep = new HashSet<int>();
            foreach (ItemSnap item in request.Backpack)
            {
                if (item.Locked)
                {
                    keep.Add(item.Id);
                }
            }
            foreach (StockCategory category in StockCategories.Stocked)
            {
                int target = request.TargetFor(category);
                if (target <= 0)
                {
                    continue;
                }
                var owned = new List<ItemSnap>();
                foreach (ItemSnap item in request.Backpack)
                {
                    if (item.Category == category)
                    {
                        owned.Add(item);
                    }
                }
                owned.Sort(CompareKeepOrder);
                for (int i = 0; i < owned.Count && i < target; i++)
                {
                    keep.Add(owned[i].Id);
                }
            }

            var deposited = new HashSet<int>();
            if (request.DepositEnabled)
            {
                var candidates = new List<KeyValuePair<int, ItemSnap>>();
                for (int i = 0; i < request.Backpack.Count; i++)
                {
                    if (!keep.Contains(request.Backpack[i].Id))
                    {
                        candidates.Add(new KeyValuePair<int, ItemSnap>(i, request.Backpack[i]));
                    }
                }
                candidates.Sort(CompareDepositOrder);

                foreach (KeyValuePair<int, ItemSnap> entry in candidates)
                {
                    ItemSnap item = entry.Value;
                    if (!deposited.Add(item.Id))
                    {
                        continue; // a duplicated snapshot row must never move a unit twice
                    }
                    if (communalByGroup.TryGetValue(item.Group, out List<ContainerSnap> matches))
                    {
                        ContainerSnap target = null;
                        foreach (ContainerSnap c in matches)
                        {
                            if (free[c.InventoryId] > 0)
                            {
                                target = c;
                                break;
                            }
                        }
                        if (target != null)
                        {
                            free[target.InventoryId]--;
                            backpackFree++;
                            plan.Moves.Add(new Move
                            {
                                ItemId = item.Id,
                                Group = item.Group,
                                Category = item.Category,
                                FromInventoryId = request.BackpackInventoryId,
                                ToInventoryId = target.InventoryId,
                                IsRestock = false,
                            });
                            PlanSummary.Add(summary.Deposited, item.Group, 1);
                            continue;
                        }
                        deposited.Remove(item.Id);
                        PlanSummary.Add(summary.BlockedFull, item.Group, 1);
                    }
                    else if (busyGroups.Contains(item.Group))
                    {
                        deposited.Remove(item.Id);
                        PlanSummary.Add(summary.BlockedBusy, item.Group, 1);
                    }
                    else
                    {
                        deposited.Remove(item.Id);
                        summary.Unmatched++;
                    }
                }
            }

            if (request.RestockEnabled)
            {
                foreach (StockCategory category in StockCategories.Stocked)
                {
                    int target = request.TargetFor(category);
                    if (target <= 0)
                    {
                        continue;
                    }
                    int have = 0;
                    foreach (ItemSnap item in request.Backpack)
                    {
                        if (item.Category == category && !deposited.Contains(item.Id))
                        {
                            have++;
                        }
                    }
                    int shortfall = target - have;
                    if (shortfall <= 0)
                    {
                        continue;
                    }

                    var sources = new List<Source>();
                    foreach (ContainerSnap c in containers)
                    {
                        if (c.Busy)
                        {
                            continue;
                        }
                        bool eligible = c.Role == ContainerRole.CommunalStorage
                            || (c.Role == ContainerRole.ProducerOutput && request.PullFromProducers);
                        if (!eligible)
                        {
                            continue;
                        }
                        foreach (ItemSnap item in c.Items)
                        {
                            if (item.Category == category && !item.Locked)
                            {
                                sources.Add(new Source { Item = item, Container = c });
                            }
                        }
                    }
                    sources.Sort(CompareSources);

                    var pulled = new HashSet<int>();
                    foreach (Source source in sources)
                    {
                        if (shortfall == 0)
                        {
                            break;
                        }
                        if (backpackFree == 0)
                        {
                            summary.BackpackFull[(int)category] = shortfall;
                            shortfall = 0;
                            break;
                        }
                        if (!pulled.Add(source.Item.Id))
                        {
                            continue;
                        }
                        backpackFree--;
                        free[source.Container.InventoryId]++;
                        shortfall--;
                        plan.Moves.Add(new Move
                        {
                            ItemId = source.Item.Id,
                            Group = source.Item.Group,
                            Category = category,
                            FromInventoryId = source.Container.InventoryId,
                            ToInventoryId = request.BackpackInventoryId,
                            IsRestock = true,
                        });
                        PlanSummary.Add(summary.Restocked, source.Item.Group, 1);
                    }
                    if (shortfall > 0)
                    {
                        summary.LowStock[(int)category] = shortfall;
                    }
                }
            }

            return plan;
        }

        private struct Source
        {
            public ItemSnap Item;
            public ContainerSnap Container;
        }

        private static int CompareContainers(ContainerSnap a, ContainerSnap b)
        {
            int c = a.DistanceSq.CompareTo(b.DistanceSq);
            return c != 0 ? c : a.InventoryId.CompareTo(b.InventoryId);
        }

        // Locked first (they count toward the target), then best quality, then stable by id.
        private static int CompareKeepOrder(ItemSnap a, ItemSnap b)
        {
            if (a.Locked != b.Locked)
            {
                return a.Locked ? -1 : 1;
            }
            int c = b.Quality.CompareTo(a.Quality);
            return c != 0 ? c : a.Id.CompareTo(b.Id);
        }

        // Lowest-quality consumable extras leave first; everything else keeps backpack order.
        private static int CompareDepositOrder(KeyValuePair<int, ItemSnap> a, KeyValuePair<int, ItemSnap> b)
        {
            bool aStock = a.Value.Category != StockCategory.None;
            bool bStock = b.Value.Category != StockCategory.None;
            if (aStock != bStock)
            {
                return aStock ? -1 : 1;
            }
            if (aStock)
            {
                int c = a.Value.Quality.CompareTo(b.Value.Quality);
                if (c != 0)
                {
                    return c;
                }
            }
            return a.Key.CompareTo(b.Key);
        }

        // Highest quality first; within a tier drain producers before lockers, then nearest first.
        private static int CompareSources(Source a, Source b)
        {
            int c = b.Item.Quality.CompareTo(a.Item.Quality);
            if (c != 0)
            {
                return c;
            }
            bool aProducer = a.Container.Role == ContainerRole.ProducerOutput;
            bool bProducer = b.Container.Role == ContainerRole.ProducerOutput;
            if (aProducer != bProducer)
            {
                return aProducer ? -1 : 1;
            }
            c = CompareContainers(a.Container, b.Container);
            return c != 0 ? c : a.Item.Id.CompareTo(b.Item.Id);
        }
    }
}
