using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace QolCraft.Logic
{
    public enum MessageType : byte
    {
        Hello = 1,
        HelloAck = 2,
        QuickDepositReq = 3,
        QuickDepositResult = 4,
        SaveNotice = 5,
    }

    public enum ResultStatus : byte
    {
        Ok = 0,
        DisabledByHost = 1,
        Rejected = 2,
        Throttled = 3,
    }

    public sealed class HostPolicy
    {
        public bool QuickDepositEnabled = true;
        public bool RestockEnabled = true;
        public bool PullFromProducers = true;
        public bool RequireLineOfSight;
        public float MaxReach = 20f;
    }

    public sealed class HelloMessage
    {
        public byte ProtocolVersion;
        public string DisplayVersion = "";
    }

    public sealed class HelloAckMessage
    {
        public byte ProtocolVersion;
        public string DisplayVersion = "";
        public HostPolicy Policy = new HostPolicy();
    }

    public sealed class QuickDepositRequest
    {
        public uint OperationId;
        public float Reach;
        public bool RestockEnabled;
        public bool PullFromProducers;
        public int[] Targets = new int[StockCategories.Count];
        public List<int> LockedIds = new List<int>();
    }

    public sealed class QuickDepositResult
    {
        public uint OperationId;
        public ResultStatus Status;
        public PlanSummary Summary = new PlanSummary();
    }

    /// <summary>
    /// Versioned binary framing for the opt-in co-op protocol. Every reader is bounds-checked, clamps
    /// counts to hard limits, and treats fields past end-of-buffer as defaults so an older peer's
    /// shorter payload still parses (backward-safe EOF parsing).
    /// </summary>
    public static class ProtocolCodec
    {
        public const string MessageName = "QolCraft.v1";
        public const byte Magic = 0x51; // 'Q'
        public const byte ProtocolVersion = 1;
        public const int MaxPayloadBytes = 8192;
        public const int MaxVersionChars = 64;
        public const int MaxLockedIdEntries = 256;
        public const int MaxTargetEntries = 16;
        public const int MaxSummaryEntries = 64;
        public const int MaxTargetStock = 20;

        public static bool TryPeekType(byte[] data, out MessageType type)
        {
            type = 0;
            if (data == null || data.Length < 2 || data.Length > MaxPayloadBytes || data[0] != Magic)
            {
                return false;
            }
            type = (MessageType)data[1];
            return type >= MessageType.Hello && type <= MessageType.SaveNotice;
        }

        public static byte[] WriteHello(HelloMessage m)
        {
            return Build(MessageType.Hello, w =>
            {
                w.Write(m.ProtocolVersion);
                WriteString(w, m.DisplayVersion);
            });
        }

        public static bool TryReadHello(byte[] data, out HelloMessage m)
        {
            m = new HelloMessage();
            var r = Open(data, MessageType.Hello);
            if (r == null)
            {
                return false;
            }
            m.ProtocolVersion = r.U8();
            if (r.Eof)
            {
                return false;
            }
            m.DisplayVersion = r.Str();
            return true;
        }

        public static byte[] WriteHelloAck(HelloAckMessage m)
        {
            return Build(MessageType.HelloAck, w =>
            {
                w.Write(m.ProtocolVersion);
                WriteString(w, m.DisplayVersion);
                w.Write(PolicyFlags(m.Policy));
                w.Write(m.Policy.MaxReach);
            });
        }

        public static bool TryReadHelloAck(byte[] data, out HelloAckMessage m)
        {
            m = new HelloAckMessage();
            var r = Open(data, MessageType.HelloAck);
            if (r == null)
            {
                return false;
            }
            m.ProtocolVersion = r.U8();
            if (r.Eof)
            {
                return false;
            }
            m.DisplayVersion = r.Str();
            if (!r.Eof)
            {
                byte flags = r.U8();
                float reach = r.F32();
                if (!r.Eof)
                {
                    m.Policy.QuickDepositEnabled = (flags & 1) != 0;
                    m.Policy.RestockEnabled = (flags & 2) != 0;
                    m.Policy.PullFromProducers = (flags & 4) != 0;
                    m.Policy.RequireLineOfSight = (flags & 8) != 0;
                    m.Policy.MaxReach = reach;
                }
            }
            return !r.Truncated;
        }

        public static byte[] WriteRequest(QuickDepositRequest m)
        {
            return Build(MessageType.QuickDepositReq, w =>
            {
                w.Write(m.OperationId);
                w.Write(m.Reach);
                w.Write((byte)((m.RestockEnabled ? 1 : 0) | (m.PullFromProducers ? 2 : 0)));
                int targets = Math.Min(StockCategories.Count - 1, MaxTargetEntries);
                w.Write((byte)targets);
                for (int i = 1; i <= targets; i++)
                {
                    w.Write((byte)i);
                    w.Write((ushort)Clamp(m.Targets != null && i < m.Targets.Length ? m.Targets[i] : 0, 0, ushort.MaxValue));
                }
                int locks = Math.Min(m.LockedIds?.Count ?? 0, MaxLockedIdEntries);
                w.Write((ushort)locks);
                for (int i = 0; i < locks; i++)
                {
                    w.Write(m.LockedIds[i]);
                }
            });
        }

        public static bool TryReadRequest(byte[] data, out QuickDepositRequest m)
        {
            m = new QuickDepositRequest();
            var r = Open(data, MessageType.QuickDepositReq);
            if (r == null)
            {
                return false;
            }
            m.OperationId = r.U32();
            m.Reach = r.F32();
            byte flags = r.U8();
            if (r.Eof || m.OperationId == 0)
            {
                return false;
            }
            m.RestockEnabled = (flags & 1) != 0;
            m.PullFromProducers = (flags & 2) != 0;

            int targets = r.U8();
            if (targets > MaxTargetEntries)
            {
                return false;
            }
            for (int i = 0; i < targets; i++)
            {
                byte category = r.U8();
                int value = r.U16();
                if (r.Eof)
                {
                    return false;
                }
                if (category > 0 && category < StockCategories.Count)
                {
                    m.Targets[category] = Clamp(value, 0, MaxTargetStock);
                }
            }

            int locks = r.U16();
            if (locks > MaxLockedIdEntries)
            {
                return false;
            }
            for (int i = 0; i < locks; i++)
            {
                int id = r.I32();
                if (r.Eof)
                {
                    return false;
                }
                m.LockedIds.Add(id);
            }
            return !r.Truncated;
        }

        public static byte[] WriteResult(QuickDepositResult m)
        {
            return Build(MessageType.QuickDepositResult, w =>
            {
                PlanSummary s = m.Summary ?? new PlanSummary();
                w.Write(m.OperationId);
                w.Write((byte)m.Status);
                WriteMap(w, s.Deposited);
                WriteMap(w, s.BlockedFull);
                WriteMap(w, s.BlockedBusy);
                WriteMap(w, s.Restocked);
                w.Write((byte)StockCategories.Count);
                for (int i = 0; i < StockCategories.Count; i++)
                {
                    w.Write((ushort)Clamp(s.LowStock[i], 0, ushort.MaxValue));
                    w.Write((ushort)Clamp(s.BackpackFull[i], 0, ushort.MaxValue));
                }
                w.Write((ushort)Clamp(s.Unmatched, 0, ushort.MaxValue));
                w.Write((ushort)Clamp(s.BusyContainers, 0, ushort.MaxValue));
            });
        }

        public static bool TryReadResult(byte[] data, out QuickDepositResult m)
        {
            m = new QuickDepositResult();
            var r = Open(data, MessageType.QuickDepositResult);
            if (r == null)
            {
                return false;
            }
            m.OperationId = r.U32();
            byte status = r.U8();
            if (r.Eof || status > (byte)ResultStatus.Throttled)
            {
                return false;
            }
            m.Status = (ResultStatus)status;
            PlanSummary s = m.Summary;
            if (!ReadMap(r, s.Deposited) || !ReadMap(r, s.BlockedFull) || !ReadMap(r, s.BlockedBusy) || !ReadMap(r, s.Restocked))
            {
                return false;
            }
            int categories = r.U8();
            for (int i = 0; i < categories; i++)
            {
                int low = r.U16();
                int full = r.U16();
                if (r.Eof)
                {
                    return false;
                }
                if (i < StockCategories.Count)
                {
                    s.LowStock[i] = low;
                    s.BackpackFull[i] = full;
                }
            }
            s.Unmatched = r.U16();
            s.BusyContainers = r.U16();
            return !r.Truncated;
        }

        public static byte[] WriteSaveNotice()
        {
            return Build(MessageType.SaveNotice, w => { });
        }

        private static byte PolicyFlags(HostPolicy p)
        {
            return (byte)((p.QuickDepositEnabled ? 1 : 0) | (p.RestockEnabled ? 2 : 0) | (p.PullFromProducers ? 4 : 0) | (p.RequireLineOfSight ? 8 : 0));
        }

        private static byte[] Build(MessageType type, Action<BinaryWriter> body)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write(Magic);
                w.Write((byte)type);
                body(w);
                w.Flush();
                return ms.ToArray();
            }
        }

        private static SafeReader Open(byte[] data, MessageType expected)
        {
            if (!TryPeekType(data, out MessageType type) || type != expected)
            {
                return null;
            }
            return new SafeReader(data, 2);
        }

        private static void WriteString(BinaryWriter w, string value)
        {
            value = value ?? "";
            if (value.Length > MaxVersionChars)
            {
                value = value.Substring(0, MaxVersionChars);
            }
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            w.Write((ushort)bytes.Length);
            w.Write(bytes);
        }

        private static void WriteMap(BinaryWriter w, SortedDictionary<int, int> map)
        {
            int n = Math.Min(map.Count, MaxSummaryEntries);
            w.Write((ushort)n);
            int i = 0;
            foreach (KeyValuePair<int, int> kv in map)
            {
                if (i++ >= n)
                {
                    break;
                }
                w.Write(kv.Key);
                w.Write((ushort)Clamp(kv.Value, 0, ushort.MaxValue));
            }
        }

        private static bool ReadMap(SafeReader r, SortedDictionary<int, int> map)
        {
            int n = r.U16();
            if (r.Eof)
            {
                return true; // older, shorter payload: remaining summary stays empty
            }
            if (n > MaxSummaryEntries)
            {
                return false;
            }
            for (int i = 0; i < n; i++)
            {
                int group = r.I32();
                int count = r.U16();
                if (r.Eof)
                {
                    return false;
                }
                if (count > 0)
                {
                    map[group] = count;
                }
            }
            return true;
        }

        private static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);

        private sealed class SafeReader
        {
            private readonly byte[] _data;
            private int _pos;

            public bool Eof { get; private set; }

            public bool Truncated { get; private set; }

            public SafeReader(byte[] data, int start)
            {
                _data = data;
                _pos = start;
            }

            private bool Need(int n)
            {
                if (Eof || _pos + n > _data.Length)
                {
                    // A field cut in half is corruption; a clean end is an older, shorter payload.
                    if (!Eof && _pos < _data.Length)
                    {
                        Truncated = true;
                    }
                    Eof = true;
                    return false;
                }
                return true;
            }

            public byte U8() => Need(1) ? _data[_pos++] : (byte)0;

            public int U16()
            {
                if (!Need(2))
                {
                    return 0;
                }
                int v = _data[_pos] | (_data[_pos + 1] << 8);
                _pos += 2;
                return v;
            }

            public int I32()
            {
                if (!Need(4))
                {
                    return 0;
                }
                int v = BitConverter.ToInt32(_data, _pos);
                _pos += 4;
                return v;
            }

            public uint U32() => unchecked((uint)I32());

            public float F32()
            {
                if (!Need(4))
                {
                    return 0f;
                }
                float v = BitConverter.ToSingle(_data, _pos);
                _pos += 4;
                return v;
            }

            public string Str()
            {
                int len = U16();
                if (Eof || len > MaxVersionChars * 4 || !Need(len))
                {
                    Eof = true;
                    return "";
                }
                string s = Encoding.UTF8.GetString(_data, _pos, len);
                _pos += len;
                return s.Length > MaxVersionChars ? s.Substring(0, MaxVersionChars) : s;
            }
        }
    }
}
