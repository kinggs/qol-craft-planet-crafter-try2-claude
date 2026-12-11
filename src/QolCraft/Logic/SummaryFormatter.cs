using System;
using System.Collections.Generic;
using System.Text;

namespace QolCraft.Logic
{
    /// <summary>Turns an executed summary into one concise, actionable toast line.</summary>
    public static class SummaryFormatter
    {
        public const int MaxNamesPerSection = 4;

        public static string Format(PlanSummary s, Func<int, string> groupName)
        {
            var parts = new List<string>();
            int deposited = PlanSummary.Total(s.Deposited);
            if (deposited > 0)
            {
                parts.Add("Deposited " + deposited + ": " + Names(s.Deposited, groupName));
            }
            if (s.BlockedFull.Count > 0)
            {
                parts.Add("full: " + Names(s.BlockedFull, groupName));
            }
            if (s.BlockedBusy.Count > 0)
            {
                parts.Add("busy: " + Names(s.BlockedBusy, groupName));
            }
            if (s.Restocked.Count > 0)
            {
                parts.Add("Restocked " + Names(s.Restocked, groupName));
            }
            string low = Categories(s.LowStock);
            if (low.Length > 0)
            {
                parts.Add("low stock: " + low);
            }
            string full = Categories(s.BackpackFull);
            if (full.Length > 0)
            {
                parts.Add("backpack full for restock: " + full);
            }
            if (parts.Count == 0)
            {
                if (s.Unmatched > 0)
                {
                    return "No matching storage in reach (" + s.Unmatched + " unmatched)";
                }
                return s.BusyContainers > 0 ? "Nothing to move (" + s.BusyContainers + " storage busy)" : "Nothing to deposit or restock";
            }

            // "Deposited 7: Iron x7 (full: Iron x3)" keeps the blocked units next to what moved.
            var sb = new StringBuilder(parts[0]);
            for (int i = 1; i < parts.Count; i++)
            {
                bool blocked = parts[i].StartsWith("full:", StringComparison.Ordinal) || parts[i].StartsWith("busy:", StringComparison.Ordinal);
                sb.Append(blocked ? " (" + parts[i] + ")" : " · " + parts[i]);
            }
            return sb.ToString();
        }

        public static string StatusText(ResultStatus status)
        {
            switch (status)
            {
                case ResultStatus.DisabledByHost:
                    return "Quick Deposit is disabled by the host";
                case ResultStatus.Throttled:
                    return "Quick Deposit: too fast, try again";
                case ResultStatus.Rejected:
                    return "Quick Deposit was rejected by the host";
                default:
                    return "";
            }
        }

        private static string Names(SortedDictionary<int, int> map, Func<int, string> groupName)
        {
            var entries = new List<KeyValuePair<string, int>>();
            foreach (KeyValuePair<int, int> kv in map)
            {
                string name = groupName != null ? groupName(kv.Key) : null;
                entries.Add(new KeyValuePair<string, int>(string.IsNullOrEmpty(name) ? "#" + kv.Key : name, kv.Value));
            }
            entries.Sort((a, b) =>
            {
                int c = b.Value.CompareTo(a.Value);
                return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
            });
            var sb = new StringBuilder();
            for (int i = 0; i < entries.Count && i < MaxNamesPerSection; i++)
            {
                if (i > 0)
                {
                    sb.Append(", ");
                }
                sb.Append(entries[i].Key).Append(" x").Append(entries[i].Value);
            }
            if (entries.Count > MaxNamesPerSection)
            {
                sb.Append(" +").Append(entries.Count - MaxNamesPerSection).Append(" more");
            }
            return sb.ToString();
        }

        private static string Categories(int[] counts)
        {
            var sb = new StringBuilder();
            foreach (StockCategory category in StockCategories.Stocked)
            {
                int n = counts[(int)category];
                if (n <= 0)
                {
                    continue;
                }
                if (sb.Length > 0)
                {
                    sb.Append(", ");
                }
                sb.Append(category).Append(" x").Append(n);
            }
            return sb.ToString();
        }
    }
}
