using System.Linq;
using NUnit.Framework;
using QolCraft.Logic;

namespace QolCraft.Tests
{
    public class ProtocolTests
    {
        [Test]
        public void Hello_RoundTripsDisplayVersion()
        {
            byte[] data = ProtocolCodec.WriteHello(new HelloMessage { ProtocolVersion = 1, DisplayVersion = "0.2.0+b7.abc1234" });
            Assert.That(ProtocolCodec.TryReadHello(data, out HelloMessage m), Is.True);
            Assert.That(m.ProtocolVersion, Is.EqualTo(1));
            Assert.That(m.DisplayVersion, Is.EqualTo("0.2.0+b7.abc1234"));
        }

        [Test]
        public void HelloAck_RoundTripsPolicy_AndToleratesOlderShortPayload()
        {
            var ack = new HelloAckMessage { ProtocolVersion = 1, DisplayVersion = "0.2.0+b7.abc1234" };
            ack.Policy.RestockEnabled = false;
            ack.Policy.RequireLineOfSight = true;
            ack.Policy.MaxReach = 35f;
            byte[] data = ProtocolCodec.WriteHelloAck(ack);

            Assert.That(ProtocolCodec.TryReadHelloAck(data, out HelloAckMessage m), Is.True);
            Assert.That(m.Policy.RestockEnabled, Is.False);
            Assert.That(m.Policy.RequireLineOfSight, Is.True);
            Assert.That(m.Policy.MaxReach, Is.EqualTo(35f));

            byte[] older = data.Take(data.Length - 5).ToArray(); // peer that never sent policy
            Assert.That(ProtocolCodec.TryReadHelloAck(older, out HelloAckMessage o), Is.True);
            Assert.That(o.DisplayVersion, Is.EqualTo("0.2.0+b7.abc1234"));
            Assert.That(o.Policy.MaxReach, Is.EqualTo(20f), "defaults survive a short payload");
        }

        [Test]
        public void Request_RoundTripsTargetsAndLockedIds_AndIgnoresTrailingBytes()
        {
            var req = new QuickDepositRequest { OperationId = 9, Reach = 12.5f, RestockEnabled = true, PullFromProducers = false };
            req.Targets[(int)StockCategory.Water] = 3;
            req.Targets[(int)StockCategory.Food] = 2;
            req.LockedIds.AddRange(new[] { 101, 202, -3 });
            byte[] data = ProtocolCodec.WriteRequest(req).Concat(new byte[] { 1, 2, 3 }).ToArray(); // newer peer's extra fields

            Assert.That(ProtocolCodec.TryReadRequest(data, out QuickDepositRequest m), Is.True);
            Assert.That(m.OperationId, Is.EqualTo(9u));
            Assert.That(m.Reach, Is.EqualTo(12.5f));
            Assert.That(m.RestockEnabled, Is.True);
            Assert.That(m.PullFromProducers, Is.False);
            Assert.That(m.Targets[(int)StockCategory.Water], Is.EqualTo(3));
            Assert.That(m.Targets[(int)StockCategory.Food], Is.EqualTo(2));
            Assert.That(m.LockedIds, Is.EqualTo(new[] { 101, 202, -3 }));
        }

        [Test]
        public void Request_WriterCapsLockedIds_ReaderRejectsOversizedCounts()
        {
            var req = new QuickDepositRequest { OperationId = 1, Reach = 20f };
            req.LockedIds.AddRange(Enumerable.Range(0, 1000));
            byte[] data = ProtocolCodec.WriteRequest(req);
            Assert.That(ProtocolCodec.TryReadRequest(data, out QuickDepositRequest m), Is.True);
            Assert.That(m.LockedIds.Count, Is.EqualTo(ProtocolCodec.MaxLockedIdEntries));

            // Forge a count above the hard bound: [magic,type,opId(4),reach(4),flags,targetCount=0,lockCount=0xFFFF]
            byte[] forged = { ProtocolCodec.Magic, (byte)MessageType.QuickDepositReq, 1, 0, 0, 0, 0, 0, 160, 65, 0, 0, 0xFF, 0xFF };
            Assert.That(ProtocolCodec.TryReadRequest(forged, out _), Is.False);
        }

        [Test]
        public void Request_ClampsTargetsAndRejectsTruncationAndZeroOpId()
        {
            var req = new QuickDepositRequest { OperationId = 5, Reach = 20f };
            req.Targets[(int)StockCategory.Water] = 60000;
            byte[] data = ProtocolCodec.WriteRequest(req);
            Assert.That(ProtocolCodec.TryReadRequest(data, out QuickDepositRequest m), Is.True);
            Assert.That(m.Targets[(int)StockCategory.Water], Is.EqualTo(ProtocolCodec.MaxTargetStock));

            // A cut exactly at an optional-section boundary is an older, shorter payload and parses
            // with defaults. A cut anywhere inside the header or a declared list must be rejected.
            const int headerEnd = 2 + 4 + 4 + 1;
            int targetsEnd = headerEnd + 1 + (StockCategories.Count - 1) * 3;
            for (int cut = 0; cut < data.Length; cut++)
            {
                bool parsed = ProtocolCodec.TryReadRequest(data.Take(cut).ToArray(), out QuickDepositRequest t);
                bool boundary = cut == headerEnd || cut == targetsEnd;
                Assert.That(parsed, Is.EqualTo(boundary), "cut at " + cut + " bytes");
                Assert.That(t.LockedIds, Is.Empty);
            }
            req.OperationId = 0;
            Assert.That(ProtocolCodec.TryReadRequest(ProtocolCodec.WriteRequest(req), out _), Is.False);
        }

        [Test]
        public void Result_RoundTripsSummary()
        {
            var result = new QuickDepositResult { OperationId = 77, Status = ResultStatus.Ok };
            result.Summary.Deposited[100] = 7;
            result.Summary.BlockedFull[100] = 3;
            result.Summary.BlockedBusy[101] = 2;
            result.Summary.Restocked[200] = 1;
            result.Summary.LowStock[(int)StockCategory.Oxygen] = 1;
            result.Summary.BackpackFull[(int)StockCategory.Food] = 2;
            result.Summary.Unmatched = 4;
            result.Summary.BusyContainers = 1;

            Assert.That(ProtocolCodec.TryReadResult(ProtocolCodec.WriteResult(result), out QuickDepositResult m), Is.True);
            Assert.That(m.OperationId, Is.EqualTo(77u));
            Assert.That(m.Summary.Deposited[100], Is.EqualTo(7));
            Assert.That(m.Summary.BlockedFull[100], Is.EqualTo(3));
            Assert.That(m.Summary.BlockedBusy[101], Is.EqualTo(2));
            Assert.That(m.Summary.Restocked[200], Is.EqualTo(1));
            Assert.That(m.Summary.LowStock[(int)StockCategory.Oxygen], Is.EqualTo(1));
            Assert.That(m.Summary.BackpackFull[(int)StockCategory.Food], Is.EqualTo(2));
            Assert.That(m.Summary.Unmatched, Is.EqualTo(4));
            Assert.That(m.Summary.BusyContainers, Is.EqualTo(1));
        }

        [Test]
        public void MalformedPayloads_AreRejectedWithoutThrowing()
        {
            var rng = new System.Random(99);
            Assert.That(ProtocolCodec.TryPeekType(null, out _), Is.False);
            Assert.That(ProtocolCodec.TryPeekType(new byte[] { 0x00, 1 }, out _), Is.False, "wrong magic");
            Assert.That(ProtocolCodec.TryPeekType(new byte[] { ProtocolCodec.Magic, 99 }, out _), Is.False, "unknown type");
            Assert.That(ProtocolCodec.TryPeekType(new byte[ProtocolCodec.MaxPayloadBytes + 1], out _), Is.False);
            for (int i = 0; i < 2000; i++)
            {
                byte[] junk = new byte[rng.Next(0, 80)];
                rng.NextBytes(junk);
                if (junk.Length > 1)
                {
                    junk[0] = ProtocolCodec.Magic;
                    junk[1] = (byte)rng.Next(1, 6);
                }
                Assert.DoesNotThrow(() =>
                {
                    ProtocolCodec.TryReadHello(junk, out _);
                    ProtocolCodec.TryReadHelloAck(junk, out _);
                    ProtocolCodec.TryReadRequest(junk, out QuickDepositRequest r);
                    ProtocolCodec.TryReadResult(junk, out _);
                    Assert.That(r.LockedIds.Count, Is.LessThanOrEqualTo(ProtocolCodec.MaxLockedIdEntries));
                });
            }
        }

        [Test]
        public void PolicyClamp_GuestMayShortenButNeverExceedHost()
        {
            var host = new HostPolicy { MaxReach = 20f, RestockEnabled = true, PullFromProducers = false, RequireLineOfSight = true };
            var req = new QuickDepositRequest { OperationId = 1, Reach = 500f, RestockEnabled = true, PullFromProducers = true };
            req.Targets[(int)StockCategory.Water] = 999;
            req.LockedIds.AddRange(Enumerable.Range(0, 5000));

            EffectiveRequest e = PolicyClamp.Apply(req, host);
            Assert.That(e.Reach, Is.EqualTo(20f));
            Assert.That(e.PullFromProducers, Is.False, "host switched producer pull off");
            Assert.That(e.RequireLineOfSight, Is.True);
            Assert.That(e.Targets[(int)StockCategory.Water], Is.EqualTo(ProtocolCodec.MaxTargetStock));
            Assert.That(e.LockedIds.Count, Is.EqualTo(ProtocolCodec.MaxLockedIdEntries));

            req.Reach = 8f;
            Assert.That(PolicyClamp.Apply(req, host).Reach, Is.EqualTo(8f), "guest may shorten reach");
            req.Reach = float.NaN;
            Assert.That(PolicyClamp.Apply(req, host).Reach, Is.EqualTo(20f));
            host.MaxReach = 100000f;
            req.Reach = 100000f;
            Assert.That(PolicyClamp.Apply(req, host).Reach, Is.EqualTo(PolicyClamp.HardMaxReach));
        }
    }
}
