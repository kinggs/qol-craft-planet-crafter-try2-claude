using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using QolCraft.Logic;

namespace QolCraft.Tests
{
    public class PlannerTests
    {
        private const int Backpack = 1;
        private const int Iron = 100;
        private const int Cobalt = 101;
        private const int Water = 200;
        private const int Beans = 300;
        private const int Squash = 301;
        private const int Eggplant = 302;
        private const int HqFood = 303;

        private static ContainerSnap Locker(int id, int free, float dist, params ItemSnap[] items)
        {
            return new ContainerSnap { InventoryId = id, Role = ContainerRole.CommunalStorage, FreeSlots = free, DistanceSq = dist, Items = items.ToList() };
        }

        private static ContainerSnap Producer(int id, float dist, params ItemSnap[] items)
        {
            return new ContainerSnap { InventoryId = id, Role = ContainerRole.ProducerOutput, FreeSlots = 5, DistanceSq = dist, Items = items.ToList() };
        }

        private static ItemSnap Food(int id, int group, int quality, bool locked = false) => new ItemSnap(id, group, StockCategory.Food, quality, locked);

        private static ItemSnap Drink(int id, bool locked = false) => new ItemSnap(id, Water, StockCategory.Water, 50, locked);

        private static PlanRequest Request(int free, IEnumerable<ItemSnap> backpack, params ContainerSnap[] containers)
        {
            return new PlanRequest
            {
                BackpackInventoryId = Backpack,
                BackpackFreeSlots = free,
                Backpack = backpack.ToList(),
                Containers = containers.ToList(),
            };
        }

        [Test]
        public void TenIronWithRoomForSeven_MovesSevenAndReportsThreeFull()
        {
            var backpack = Enumerable.Range(1, 10).Select(i => new ItemSnap(i, Iron));
            var plan = TransferPlanner.Plan(Request(0, backpack,
                Locker(10, 4, 1f, new ItemSnap(900, Iron)),
                Locker(11, 3, 2f, new ItemSnap(901, Iron))));

            Assert.That(plan.Moves.Count, Is.EqualTo(7));
            Assert.That(plan.Summary.Deposited[Iron], Is.EqualTo(7));
            Assert.That(plan.Summary.BlockedFull[Iron], Is.EqualTo(3));
            Assert.That(plan.Moves.Count(m => m.ToInventoryId == 10), Is.EqualTo(4), "nearest locker fills first");
            Assert.That(SummaryFormatter.Format(plan.Summary, g => "Iron"), Is.EqualTo("Deposited 7: Iron x7 (full: Iron x3)"));
        }

        [Test]
        public void StrictMatch_NeverPollutesLockersWithoutTheItem()
        {
            var plan = TransferPlanner.Plan(Request(0, new[] { new ItemSnap(1, Iron), new ItemSnap(2, Cobalt) },
                Locker(10, 20, 1f, new ItemSnap(900, Iron)),
                Locker(11, 20, 1f)));

            Assert.That(plan.Moves.Select(m => m.ItemId), Is.EqualTo(new[] { 1 }));
            Assert.That(plan.Summary.Unmatched, Is.EqualTo(1));
        }

        [Test]
        public void LockedItemStays_UnlockedSiblingDeposits()
        {
            var plan = TransferPlanner.Plan(Request(0, new[] { new ItemSnap(1, Iron, locked: true), new ItemSnap(2, Iron) },
                Locker(10, 20, 1f, new ItemSnap(900, Iron))));

            Assert.That(plan.Moves.Select(m => m.ItemId), Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void BusyMatchIsReportedBusy_AndNeverTargeted()
        {
            var busy = Locker(10, 20, 1f, new ItemSnap(900, Iron));
            busy.Busy = true;
            var plan = TransferPlanner.Plan(Request(0, new[] { new ItemSnap(1, Iron), new ItemSnap(2, Iron) }, busy));

            Assert.That(plan.Moves, Is.Empty);
            Assert.That(plan.Summary.BlockedBusy[Iron], Is.EqualTo(2));
            Assert.That(plan.Summary.BusyContainers, Is.EqualTo(1));
        }

        [Test]
        public void BusyLockerSkipped_OpenLockerStillReceives()
        {
            var busy = Locker(10, 20, 1f, new ItemSnap(900, Iron));
            busy.Busy = true;
            var plan = TransferPlanner.Plan(Request(0, new[] { new ItemSnap(1, Iron) }, busy, Locker(11, 5, 9f, new ItemSnap(901, Iron))));

            Assert.That(plan.Moves.Single().ToInventoryId, Is.EqualTo(11));
        }

        [Test]
        public void ProducersAreNeverDepositTargets()
        {
            var req = Request(0, new[] { Drink(1), Drink(2), Drink(3) }, Producer(20, 1f, Drink(900)));
            req.Targets[(int)StockCategory.Water] = 1;
            var plan = TransferPlanner.Plan(req);

            Assert.That(plan.Moves, Is.Empty, "extras are never pushed back into a producer");
            Assert.That(plan.Summary.Unmatched, Is.EqualTo(2));
        }

        [Test]
        public void Restock_PullsHighestQualityFirst()
        {
            var req = Request(5, new ItemSnap[0],
                Locker(10, 0, 1f, Food(900, Eggplant, 25), Food(901, Beans, 60), Food(902, Squash, 40), Food(903, HqFood, 90)));
            req.Targets[(int)StockCategory.Food] = 2;
            var plan = TransferPlanner.Plan(req);

            Assert.That(plan.Moves.Select(m => m.Group), Is.EqualTo(new[] { HqFood, Beans }));
            Assert.That(plan.Moves.All(m => m.IsRestock && m.ToInventoryId == Backpack));
        }

        [Test]
        public void Restock_DrainsProducerBeforeEqualQualityLocker_ButQualityWinsFirst()
        {
            var req = Request(5, new ItemSnap[0],
                Locker(10, 0, 1f, Drink(900)),
                Producer(20, 50f, Drink(901)),
                Locker(11, 0, 2f, new ItemSnap(902, 201, StockCategory.Water, 80)));
            req.Targets[(int)StockCategory.Water] = 2;
            var plan = TransferPlanner.Plan(req);

            Assert.That(plan.Moves.Select(m => m.ItemId), Is.EqualTo(new[] { 902, 901 }));
        }

        [Test]
        public void Restock_RespectsPullFromProducersOff()
        {
            var req = Request(5, new ItemSnap[0], Producer(20, 1f, Drink(901)));
            req.Targets[(int)StockCategory.Water] = 1;
            req.PullFromProducers = false;
            var plan = TransferPlanner.Plan(req);

            Assert.That(plan.Moves, Is.Empty);
            Assert.That(plan.Summary.LowStock[(int)StockCategory.Water], Is.EqualTo(1));
        }

        [Test]
        public void KeepsHighestQuality_DepositsLowerTierExtrasFirst()
        {
            var backpack = new[] { Food(1, Eggplant, 25), Food(2, HqFood, 90), Food(3, Squash, 40), Food(4, Beans, 60) };
            var req = Request(0, backpack,
                Locker(10, 1, 1f, Food(900, Eggplant, 25), Food(901, Squash, 40), Food(902, Beans, 60), Food(903, HqFood, 90)));
            req.Targets[(int)StockCategory.Food] = 2;
            var plan = TransferPlanner.Plan(req);

            Assert.That(plan.Moves.Single().ItemId, Is.EqualTo(1), "only one slot: the lowest tier leaves first");
            Assert.That(plan.Summary.BlockedFull[Squash], Is.EqualTo(1));
            Assert.That(plan.Summary.Restocked, Is.Empty);
        }

        [Test]
        public void LockedConsumableCountsTowardTarget_NoRedundantPull()
        {
            var req = Request(5, new[] { Drink(1, locked: true) }, Locker(10, 0, 1f, Drink(900)));
            req.Targets[(int)StockCategory.Water] = 1;
            var plan = TransferPlanner.Plan(req);

            Assert.That(plan.Moves, Is.Empty);
            Assert.That(plan.Summary.LowStock[(int)StockCategory.Water], Is.EqualTo(0));
        }

        [Test]
        public void OutOfReachShortfall_ReportsLowStock_AndZeroTargetsStaySilent()
        {
            var req = Request(5, new ItemSnap[0]);
            req.Targets[(int)StockCategory.Water] = 2;
            req.Targets[(int)StockCategory.Purify] = 0;
            var plan = TransferPlanner.Plan(req);

            Assert.That(plan.Summary.LowStock[(int)StockCategory.Water], Is.EqualTo(2));
            Assert.That(plan.Summary.LowStock[(int)StockCategory.Purify], Is.EqualTo(0));
            Assert.That(SummaryFormatter.Format(plan.Summary, null), Is.EqualTo("low stock: Water x2"));
        }

        [Test]
        public void FullBackpack_DepositFreesSlotsThenRestocks()
        {
            var req = Request(0, new[] { new ItemSnap(1, Iron) },
                Locker(10, 5, 1f, new ItemSnap(900, Iron), Drink(901)));
            req.Targets[(int)StockCategory.Water] = 1;
            var plan = TransferPlanner.Plan(req);

            Assert.That(plan.Moves.Select(m => m.ItemId), Is.EqualTo(new[] { 1, 901 }), "phase 1 before phase 2");
        }

        [Test]
        public void FullBackpack_NothingDeposited_ReportsBackpackFullForRestock()
        {
            var req = Request(0, new[] { new ItemSnap(1, Cobalt) }, Locker(10, 5, 1f, Drink(901)));
            req.Targets[(int)StockCategory.Water] = 2;
            var plan = TransferPlanner.Plan(req);

            Assert.That(plan.Moves, Is.Empty);
            Assert.That(plan.Summary.BackpackFull[(int)StockCategory.Water], Is.EqualTo(2));
            Assert.That(SummaryFormatter.Format(plan.Summary, null), Does.Contain("backpack full for restock: Water x2"));
        }

        [Test]
        public void RestockDisabled_StillReservesTargetStockFromDeposit()
        {
            var req = Request(0, new[] { Drink(1), Drink(2) }, Locker(10, 5, 1f, Drink(900)));
            req.Targets[(int)StockCategory.Water] = 1;
            req.RestockEnabled = false;
            var plan = TransferPlanner.Plan(req);

            Assert.That(plan.Moves.Count, Is.EqualTo(1));
        }

        [Test]
        public void Conservation_EveryUnitMovesAtMostOnce_AndCapacityIsNeverExceeded()
        {
            var rng = new System.Random(1234);
            for (int round = 0; round < 200; round++)
            {
                int nextId = 1;
                var backpack = new List<ItemSnap>();
                int size = rng.Next(4, 30);
                int held = rng.Next(0, size + 1);
                for (int i = 0; i < held; i++)
                {
                    backpack.Add(RandomItem(rng, nextId++, rng.Next(4) == 0));
                }
                var containers = new List<ContainerSnap>();
                for (int c = 0; c < rng.Next(0, 8); c++)
                {
                    var snap = new ContainerSnap
                    {
                        InventoryId = 100 + c,
                        Role = (ContainerRole)rng.Next(1, 3),
                        FreeSlots = rng.Next(0, 6),
                        DistanceSq = rng.Next(0, 400),
                        Busy = rng.Next(5) == 0,
                    };
                    for (int i = 0; i < rng.Next(0, 10); i++)
                    {
                        snap.Items.Add(RandomItem(rng, nextId++, false));
                    }
                    containers.Add(snap);
                }
                var req = new PlanRequest
                {
                    BackpackInventoryId = Backpack,
                    BackpackFreeSlots = size - held,
                    Backpack = backpack,
                    Containers = containers,
                    RestockEnabled = rng.Next(4) != 0,
                    PullFromProducers = rng.Next(4) != 0,
                };
                foreach (StockCategory category in StockCategories.Stocked)
                {
                    req.Targets[(int)category] = rng.Next(0, 4);
                }

                var plan = TransferPlanner.Plan(req);

                Assert.That(plan.Moves.Select(m => m.ItemId).Distinct().Count(), Is.EqualTo(plan.Moves.Count), "one move per unit");
                var locked = new HashSet<int>(backpack.Where(i => i.Locked).Select(i => i.Id));
                Assert.That(plan.Moves.Any(m => locked.Contains(m.ItemId)), Is.False, "locked items never move");
                foreach (ContainerSnap c in containers)
                {
                    int into = plan.Moves.Count(m => m.ToInventoryId == c.InventoryId);
                    int outOf = plan.Moves.Count(m => m.FromInventoryId == c.InventoryId);
                    if (c.Busy || c.Role == ContainerRole.ProducerOutput)
                    {
                        Assert.That(into, Is.EqualTo(0), "busy containers and producers never receive");
                    }
                    if (c.Busy || (c.Role == ContainerRole.ProducerOutput && !req.PullFromProducers))
                    {
                        Assert.That(outOf, Is.EqualTo(0));
                    }
                    Assert.That(into, Is.LessThanOrEqualTo(c.FreeSlots));
                }
                int deposits = plan.Moves.Count(m => !m.IsRestock);
                int restocks = plan.Moves.Count(m => m.IsRestock);
                Assert.That(held - deposits + restocks, Is.LessThanOrEqualTo(size), "backpack never overflows");
                Assert.That(PlanSummary.Total(plan.Summary.Deposited), Is.EqualTo(deposits));
                Assert.That(PlanSummary.Total(plan.Summary.Restocked), Is.EqualTo(restocks));
            }
        }

        private static ItemSnap RandomItem(System.Random rng, int id, bool locked)
        {
            int kind = rng.Next(6);
            switch (kind)
            {
                case 0: return new ItemSnap(id, Water, StockCategory.Water, 50, locked);
                case 1: return new ItemSnap(id, Beans, StockCategory.Food, 60, locked);
                case 2: return new ItemSnap(id, Eggplant, StockCategory.Food, 25, locked);
                case 3: return new ItemSnap(id, 400, StockCategory.Oxygen, 70, locked);
                case 4: return new ItemSnap(id, Iron, locked: locked);
                default: return new ItemSnap(id, Cobalt, locked: locked);
            }
        }

        [Test]
        public void MarkFailed_RewritesSummaryToWhatWasActuallyCommitted()
        {
            var req = Request(0, new[] { new ItemSnap(1, Iron), new ItemSnap(2, Iron) }, Locker(10, 5, 1f, new ItemSnap(900, Iron)));
            var plan = TransferPlanner.Plan(req);
            plan.Summary.MarkFailed(plan.Moves[1]);

            Assert.That(plan.Summary.Deposited[Iron], Is.EqualTo(1));
            Assert.That(plan.Summary.BlockedFull[Iron], Is.EqualTo(1));
        }
    }
}
