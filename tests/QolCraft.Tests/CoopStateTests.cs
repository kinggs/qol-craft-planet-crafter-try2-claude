using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using QolCraft.Logic;

namespace QolCraft.Tests
{
    public class CoopStateTests
    {
        private const string Local = "0.2.0+b7.abc1234";

        private static HelloAckMessage Ack(string version = Local, byte protocol = ProtocolCodec.ProtocolVersion)
        {
            return new HelloAckMessage { ProtocolVersion = protocol, DisplayVersion = version };
        }

        [Test]
        public void Handshake_SyncsOnMatchingAck()
        {
            var m = new HandshakeMachine(Local, ProtocolCodec.ProtocolVersion);
            Assert.That(m.BeginGuest(0), Is.EqualTo(HandshakeAction.SendHello));
            Assert.That(m.CanRequest, Is.False);
            m.OnAck(Ack());
            Assert.That(m.State, Is.EqualTo(SyncState.GuestSynced));
            Assert.That(m.CanRequest, Is.True);
        }

        [Test]
        public void Handshake_RetriesOnceThenConcludesVanillaHost()
        {
            var m = new HandshakeMachine(Local, ProtocolCodec.ProtocolVersion, retryAfterSeconds: 3, timeoutAfterSeconds: 8);
            m.BeginGuest(100);
            Assert.That(m.Tick(101), Is.EqualTo(HandshakeAction.None));
            Assert.That(m.Tick(103), Is.EqualTo(HandshakeAction.SendHello));
            Assert.That(m.Tick(104), Is.EqualTo(HandshakeAction.None), "exactly one retry");
            Assert.That(m.Tick(108), Is.EqualTo(HandshakeAction.TimedOut));
            Assert.That(m.State, Is.EqualTo(SyncState.GuestHostVanilla));
            Assert.That(m.CanRequest, Is.False);
            Assert.That(m.Tick(200), Is.EqualTo(HandshakeAction.None), "timeout fires once");
        }

        [Test]
        public void Handshake_LateAckAfterTimeoutStillUpgrades()
        {
            var m = new HandshakeMachine(Local, ProtocolCodec.ProtocolVersion);
            m.BeginGuest(0);
            m.Tick(60);
            m.OnAck(Ack());
            Assert.That(m.State, Is.EqualTo(SyncState.GuestSynced));
        }

        [Test]
        public void Handshake_BuildMismatchWarnsButWorks_ProtocolMismatchBlocks()
        {
            var m = new HandshakeMachine(Local, ProtocolCodec.ProtocolVersion);
            m.BeginGuest(0);
            m.OnAck(Ack("0.2.0+b6.fffffff"));
            Assert.That(m.State, Is.EqualTo(SyncState.GuestVersionMismatch));
            Assert.That(m.CanRequest, Is.True);
            Assert.That(m.Describe(), Does.Contain("MISMATCH").And.Contain("0.2.0+b6.fffffff"));

            m.BeginGuest(0);
            m.OnAck(Ack(Local, protocol: 9));
            Assert.That(m.State, Is.EqualTo(SyncState.GuestProtocolMismatch));
            Assert.That(m.CanRequest, Is.False);
        }

        [Test]
        public void Handshake_HostAndOfflineIgnoreAcks_SessionExitClearsState()
        {
            var m = new HandshakeMachine(Local, ProtocolCodec.ProtocolVersion);
            m.BecomeHost();
            m.OnAck(Ack());
            Assert.That(m.State, Is.EqualTo(SyncState.Host));

            m.BeginGuest(0);
            m.OnAck(Ack());
            m.BecomeOffline();
            Assert.That(m.CanRequest, Is.False);
            Assert.That(m.HostDisplayVersion, Is.Empty);
        }

        [Test]
        public void RequestTracker_OneInFlight_TimeoutThenLateReplyResolvesOnce()
        {
            var t = new RequestTracker(timeoutSeconds: 5);
            uint id = t.Begin(0);
            Assert.That(id, Is.Not.Zero);
            Assert.That(t.Begin(1), Is.Zero, "second key press while pending is refused");
            Assert.That(t.Tick(4), Is.Zero);
            Assert.That(t.Tick(5), Is.EqualTo(id));
            Assert.That(t.Resolve(id), Is.EqualTo(ResolveOutcome.Late));
            Assert.That(t.Resolve(id), Is.EqualTo(ResolveOutcome.Ignored), "a duplicated late reply is shown once");

            uint next = t.Begin(6);
            Assert.That(next, Is.Not.EqualTo(id));
            Assert.That(t.Resolve(12345), Is.EqualTo(ResolveOutcome.Ignored));
            Assert.That(t.Resolve(next), Is.EqualTo(ResolveOutcome.Accepted));
            Assert.That(t.Resolve(next), Is.EqualTo(ResolveOutcome.Ignored));
        }

        // ---- Scripted single-authority simulation: production planner + codec + replay cache ----

        private sealed class SimHost
        {
            public readonly Dictionary<int, List<ItemSnap>> Inventories = new Dictionary<int, List<ItemSnap>>();
            public readonly Dictionary<int, int> Sizes = new Dictionary<int, int>();
            public readonly ReplayCache Replay = new ReplayCache();
            public int Executions;

            public void Add(int inventoryId, int size, params ItemSnap[] items)
            {
                Inventories[inventoryId] = items.ToList();
                Sizes[inventoryId] = size;
            }

            public int TotalUnits => Inventories.Values.Sum(l => l.Count);

            /// <summary>Host handler: dedupe by operation id, plan against live state, commit, reply.</summary>
            public byte[] Handle(ulong client, int backpackId, int lockerId, byte[] wire)
            {
                Assert.That(ProtocolCodec.TryReadRequest(wire, out QuickDepositRequest request), Is.True);
                if (Replay.TryGet(client, request.OperationId, out byte[] recorded))
                {
                    return recorded;
                }
                EffectiveRequest e = PolicyClamp.Apply(request, new HostPolicy());
                var plan = TransferPlanner.Plan(new PlanRequest
                {
                    BackpackInventoryId = backpackId,
                    BackpackFreeSlots = Sizes[backpackId] - Inventories[backpackId].Count,
                    Backpack = Inventories[backpackId].Select(i => { i.Locked = e.LockedIds.Contains(i.Id); return i; }).ToList(),
                    Containers = new List<ContainerSnap>
                    {
                        new ContainerSnap
                        {
                            InventoryId = lockerId,
                            Role = ContainerRole.CommunalStorage,
                            FreeSlots = Sizes[lockerId] - Inventories[lockerId].Count,
                            Items = Inventories[lockerId].ToList(),
                        },
                    },
                    RestockEnabled = e.RestockEnabled,
                    Targets = e.Targets,
                });
                foreach (Move move in plan.Moves)
                {
                    ItemSnap item = Inventories[move.FromInventoryId].Single(i => i.Id == move.ItemId);
                    Assert.That(Inventories[move.ToInventoryId].Count, Is.LessThan(Sizes[move.ToInventoryId]), "capacity respected at commit");
                    Inventories[move.FromInventoryId].Remove(item);
                    Inventories[move.ToInventoryId].Add(item);
                }
                Executions++;
                byte[] reply = ProtocolCodec.WriteResult(new QuickDepositResult { OperationId = request.OperationId, Summary = plan.Summary });
                Replay.Store(client, request.OperationId, reply);
                return reply;
            }
        }

        private static byte[] DepositRequest(uint opId, int waterTarget = 0)
        {
            var r = new QuickDepositRequest { OperationId = opId, Reach = 20f, RestockEnabled = true, PullFromProducers = true };
            r.Targets[(int)StockCategory.Water] = waterTarget;
            return ProtocolCodec.WriteRequest(r);
        }

        [Test]
        public void TwoGuestsRaceForLastSlot_OneWins_UnitsConserved()
        {
            const int Iron = 100, Locker = 10, BackpackA = 1, BackpackB = 2;
            foreach (bool aFirst in new[] { true, false })
            {
                var host = new SimHost();
                host.Add(Locker, 2, new ItemSnap(900, Iron)); // exactly one free slot
                host.Add(BackpackA, 10, new ItemSnap(1, Iron));
                host.Add(BackpackB, 10, new ItemSnap(2, Iron));
                int before = host.TotalUnits;

                var order = aFirst ? new[] { (1UL, BackpackA) }.Concat(new[] { (2UL, BackpackB) }) : new[] { (2UL, BackpackB) }.Concat(new[] { (1UL, BackpackA) });
                var results = new Dictionary<ulong, QuickDepositResult>();
                foreach ((ulong client, int backpack) in order)
                {
                    Assert.That(ProtocolCodec.TryReadResult(host.Handle(client, backpack, Locker, DepositRequest(1)), out QuickDepositResult r), Is.True);
                    results[client] = r;
                }

                ulong winner = aFirst ? 1UL : 2UL;
                ulong loser = aFirst ? 2UL : 1UL;
                Assert.That(results[winner].Summary.Deposited[Iron], Is.EqualTo(1));
                Assert.That(results[loser].Summary.BlockedFull[Iron], Is.EqualTo(1), "the loser is told storage is full");
                Assert.That(host.Inventories[Locker].Count, Is.EqualTo(2));
                Assert.That(host.TotalUnits, Is.EqualTo(before), "no unit duplicated or lost");
            }
        }

        [Test]
        public void TwoGuestsRaceForLastUnit_OneRestocks_OtherReportsLowStock()
        {
            const int Water = 200, Locker = 10, BackpackA = 1, BackpackB = 2;
            var host = new SimHost();
            host.Add(Locker, 5, new ItemSnap(900, Water, StockCategory.Water, 50));
            host.Add(BackpackA, 10);
            host.Add(BackpackB, 10);

            ProtocolCodec.TryReadResult(host.Handle(2, BackpackB, Locker, DepositRequest(1, waterTarget: 1)), out QuickDepositResult b);
            ProtocolCodec.TryReadResult(host.Handle(1, BackpackA, Locker, DepositRequest(1, waterTarget: 1)), out QuickDepositResult a);

            Assert.That(b.Summary.Restocked[Water], Is.EqualTo(1));
            Assert.That(a.Summary.LowStock[(int)StockCategory.Water], Is.EqualTo(1));
            Assert.That(host.Inventories[BackpackA].Count + host.Inventories[BackpackB].Count + host.Inventories[Locker].Count, Is.EqualTo(1));
        }

        [Test]
        public void DelayedReplyThenRetry_SameOperationCommitsExactlyOnce()
        {
            const int Iron = 100, Locker = 10, BackpackA = 1;
            var host = new SimHost();
            host.Add(Locker, 10, new ItemSnap(900, Iron));
            host.Add(BackpackA, 10, new ItemSnap(1, Iron), new ItemSnap(2, Iron));

            var guest = new RequestTracker(timeoutSeconds: 5);
            uint op = guest.Begin(0);
            byte[] wire = DepositRequest(op);

            byte[] delayedReply = host.Handle(1, BackpackA, Locker, wire); // committed, reply stuck in transit
            Assert.That(guest.Tick(5), Is.EqualTo(op), "guest sees an unknown outcome");

            // Disconnect after commit, reconnect, and replay the same operation to reconcile.
            byte[] retryReply = host.Handle(1, BackpackA, Locker, wire);
            Assert.That(host.Executions, Is.EqualTo(1), "exactly one effect per committed operation id");
            Assert.That(retryReply, Is.EqualTo(delayedReply), "the retry returns the recorded outcome");
            Assert.That(host.Inventories[Locker].Count, Is.EqualTo(3));
            Assert.That(host.Inventories[BackpackA], Is.Empty);

            Assert.That(guest.Resolve(op), Is.EqualTo(ResolveOutcome.Late));
            Assert.That(guest.Resolve(op), Is.EqualTo(ResolveOutcome.Ignored), "the duplicate delivery is not shown twice");
        }

        [Test]
        public void ReplayCache_IsBoundedPerClient_AndKeyedByClient()
        {
            var cache = new ReplayCache(perClient: 2);
            cache.Store(1, 1, new byte[] { 1 });
            cache.Store(1, 2, new byte[] { 2 });
            cache.Store(1, 3, new byte[] { 3 });
            Assert.That(cache.TryGet(1, 1, out _), Is.False, "oldest entry evicted");
            Assert.That(cache.TryGet(1, 3, out byte[] r), Is.True);
            Assert.That(r, Is.EqualTo(new byte[] { 3 }));
            Assert.That(cache.TryGet(2, 3, out _), Is.False, "another client's operation ids never collide");
        }
    }
}
