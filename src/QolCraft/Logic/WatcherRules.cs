using System.Collections.Generic;

namespace QolCraft.Logic
{
    /// <summary>
    /// Decides whether a container is open in another peer's UI from the host's native watcher
    /// table (clientId -> watch count).
    ///
    /// Game build 27285103: display behaviours (InventoryShowContent, InventoryChangeMaterial, ...)
    /// register one permanent watch per client, so "any other watcher" would mark every display
    /// locker busy forever. Opening the container UI adds exactly one more watch. The host runs the
    /// same prefab scripts as every guest, so its own count (minus its own open UI) is the baseline.
    /// </summary>
    public static class WatcherRules
    {
        public static bool IsOpenByOtherPeer(IEnumerable<KeyValuePair<ulong, uint>> watchers, ulong requesterClientId, ulong hostClientId, bool hostHasUiOpen)
        {
            if (watchers == null)
            {
                return false;
            }
            long hostCount = 0;
            foreach (KeyValuePair<ulong, uint> w in watchers)
            {
                if (w.Key == hostClientId)
                {
                    hostCount = w.Value;
                }
            }
            long baseline = hostCount - (hostHasUiOpen ? 1 : 0);
            if (baseline < 0)
            {
                baseline = 0;
            }
            foreach (KeyValuePair<ulong, uint> w in watchers)
            {
                if (w.Key == requesterClientId)
                {
                    continue;
                }
                if (w.Key == hostClientId)
                {
                    if (hostHasUiOpen)
                    {
                        return true;
                    }
                    continue;
                }
                if (w.Value > baseline)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
