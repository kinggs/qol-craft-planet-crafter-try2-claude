using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QolCraft.Logic
{
    /// <summary>
    /// Alt+Click instance locks (INV-2). Toggles are staged in memory; <see cref="Commit"/> is called
    /// only from the game's save hook and returns the text for the per-save sidecar file. Reloading a
    /// save calls <see cref="Load"/>, which discards anything staged since the last save, so quitting
    /// without saving rolls locks back in step with the world. Nothing is written into the game save.
    /// </summary>
    public sealed class LockStore
    {
        public const string Header = "# QoL-Craft locked item ids (v1)";
        public const int MaxEntries = 4096;

        private readonly HashSet<int> _live = new HashSet<int>();
        private readonly HashSet<int> _committed = new HashSet<int>();

        public int Count => _live.Count;

        public bool IsDirty => !_live.SetEquals(_committed);

        public bool IsLocked(int id) => _live.Contains(id);

        /// <summary>Toggles a lock in memory and returns the new state.</summary>
        public bool Toggle(int id)
        {
            if (_live.Remove(id))
            {
                return false;
            }
            _live.Add(id);
            return true;
        }

        public IEnumerable<int> LiveIds => _live;

        /// <summary>Replaces all state from sidecar text (null or empty means no locks).</summary>
        public void Load(string text)
        {
            _live.Clear();
            _committed.Clear();
            foreach (int id in Parse(text))
            {
                _live.Add(id);
                _committed.Add(id);
            }
        }

        /// <summary>
        /// Drops locks for items no longer carried (consumed or stored), marks the remainder as
        /// committed and returns the sidecar text to write.
        /// </summary>
        public string Commit(ICollection<int> carriedIds)
        {
            if (carriedIds != null)
            {
                _live.RemoveWhere(id => !carriedIds.Contains(id));
            }
            _committed.Clear();
            foreach (int id in _live)
            {
                _committed.Add(id);
            }
            return Serialize(_committed);
        }

        /// <summary>
        /// Sidecar text for a save written under a different file name (the game's hidden backup
        /// autosave). Does not change what counts as committed for the save being played.
        /// </summary>
        public string Peek(ICollection<int> carriedIds)
        {
            var ids = new List<int>();
            foreach (int id in _live)
            {
                if (carriedIds == null || carriedIds.Contains(id))
                {
                    ids.Add(id);
                }
            }
            return Serialize(ids);
        }

        public static string Serialize(IEnumerable<int> ids)
        {
            var sorted = new List<int>(ids);
            sorted.Sort();
            var sb = new StringBuilder();
            sb.Append(Header).Append('\n');
            foreach (int id in sorted)
            {
                sb.Append(id.ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            return sb.ToString();
        }

        public static List<int> Parse(string text)
        {
            var result = new List<int>();
            if (string.IsNullOrEmpty(text))
            {
                return result;
            }
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }
                if (int.TryParse(line, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && result.Count < MaxEntries)
                {
                    result.Add(id);
                }
            }
            return result;
        }
    }
}
