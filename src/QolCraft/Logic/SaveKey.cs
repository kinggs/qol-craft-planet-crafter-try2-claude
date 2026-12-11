using System.Globalization;
using System.Text;

namespace QolCraft.Logic
{
    /// <summary>Builds per-save sidecar file names without leaking host identifiers to disk.</summary>
    public static class SaveKey
    {
        public static string ForLocalSave(string saveFileName)
        {
            return "save-" + Sanitize(string.IsNullOrEmpty(saveFileName) ? "unnamed" : saveFileName);
        }

        /// <summary>A guest never owns the save file, so key by a hash of the host identity.</summary>
        public static string ForGuest(string hostIdentity)
        {
            return "guest-" + Fnv1a(string.IsNullOrEmpty(hostIdentity) ? "unknown-host" : hostIdentity)
                .ToString("x8", CultureInfo.InvariantCulture);
        }

        public static string Sanitize(string name)
        {
            var sb = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                bool safe = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_';
                sb.Append(safe ? c : '_');
            }
            if (sb.Length > 80)
            {
                sb.Length = 80;
            }
            return sb.Length == 0 ? "unnamed" : sb.ToString();
        }

        public static uint Fnv1a(string text)
        {
            uint hash = 2166136261;
            foreach (byte b in Encoding.UTF8.GetBytes(text))
            {
                hash ^= b;
                hash *= 16777619;
            }
            return hash;
        }
    }
}
