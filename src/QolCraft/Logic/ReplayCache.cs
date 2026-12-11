using System.Collections.Generic;

namespace QolCraft.Logic
{
    /// <summary>
    /// Host-side replay protection. The recorded reply for an operation id is returned verbatim on a
    /// duplicate delivery or retry, so each committed operation takes effect exactly once. Entries
    /// outlive a disconnect (bounded per client) so a reconnecting guest can still reconcile.
    /// </summary>
    public sealed class ReplayCache
    {
        private readonly int _perClient;
        private readonly Dictionary<ulong, LinkedList<KeyValuePair<uint, byte[]>>> _byClient =
            new Dictionary<ulong, LinkedList<KeyValuePair<uint, byte[]>>>();

        public ReplayCache(int perClient = 8)
        {
            _perClient = perClient < 1 ? 1 : perClient;
        }

        public bool TryGet(ulong clientKey, uint operationId, out byte[] reply)
        {
            reply = null;
            if (!_byClient.TryGetValue(clientKey, out LinkedList<KeyValuePair<uint, byte[]>> list))
            {
                return false;
            }
            foreach (KeyValuePair<uint, byte[]> entry in list)
            {
                if (entry.Key == operationId)
                {
                    reply = entry.Value;
                    return true;
                }
            }
            return false;
        }

        public void Store(ulong clientKey, uint operationId, byte[] reply)
        {
            if (!_byClient.TryGetValue(clientKey, out LinkedList<KeyValuePair<uint, byte[]>> list))
            {
                list = new LinkedList<KeyValuePair<uint, byte[]>>();
                _byClient[clientKey] = list;
            }
            list.AddLast(new KeyValuePair<uint, byte[]>(operationId, reply));
            while (list.Count > _perClient)
            {
                list.RemoveFirst();
            }
        }

        public void Clear()
        {
            _byClient.Clear();
        }
    }
}
