namespace QolCraft.Logic
{
    /// <summary>The request the host will actually execute after applying its own policy.</summary>
    public sealed class EffectiveRequest
    {
        public float Reach;
        public bool RestockEnabled;
        public bool PullFromProducers;
        public bool RequireLineOfSight;
        public int[] Targets = new int[StockCategories.Count];
        public System.Collections.Generic.HashSet<int> LockedIds = new System.Collections.Generic.HashSet<int>();
    }

    /// <summary>
    /// Host-side clamping: a guest may shorten reach, switch restock/producer pull off, and choose
    /// personal targets and locks, but can never exceed what the host allows.
    /// </summary>
    public static class PolicyClamp
    {
        public const float MinReach = 1f;
        public const float HardMaxReach = 100f;

        public static float ClampReach(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return MinReach;
            }
            return value < MinReach ? MinReach : (value > HardMaxReach ? HardMaxReach : value);
        }

        public static EffectiveRequest Apply(QuickDepositRequest request, HostPolicy host)
        {
            var e = new EffectiveRequest();
            float hostReach = ClampReach(host.MaxReach);
            float asked = float.IsNaN(request.Reach) || float.IsInfinity(request.Reach) || request.Reach <= 0f
                ? hostReach
                : ClampReach(request.Reach);
            e.Reach = asked < hostReach ? asked : hostReach;
            e.RestockEnabled = request.RestockEnabled && host.RestockEnabled;
            e.PullFromProducers = request.PullFromProducers && host.PullFromProducers;
            e.RequireLineOfSight = host.RequireLineOfSight;
            for (int i = 1; i < StockCategories.Count; i++)
            {
                int t = request.Targets != null && i < request.Targets.Length ? request.Targets[i] : 0;
                e.Targets[i] = t < 0 ? 0 : (t > ProtocolCodec.MaxTargetStock ? ProtocolCodec.MaxTargetStock : t);
            }
            if (request.LockedIds != null)
            {
                foreach (int id in request.LockedIds)
                {
                    if (e.LockedIds.Count >= ProtocolCodec.MaxLockedIdEntries)
                    {
                        break;
                    }
                    e.LockedIds.Add(id);
                }
            }
            return e;
        }
    }
}
