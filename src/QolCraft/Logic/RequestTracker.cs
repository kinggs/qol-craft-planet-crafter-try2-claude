using System.Collections.Generic;

namespace QolCraft.Logic
{
    public enum ResolveOutcome
    {
        /// <summary>The reply matches the request in flight.</summary>
        Accepted,

        /// <summary>The reply arrived after the timeout; the outcome is now known and shown once.</summary>
        Late,

        /// <summary>Unknown or already-resolved id: must be ignored.</summary>
        Ignored,
    }

    /// <summary>
    /// Guest-side request state machine. One request in flight at a time; a missing reply is an
    /// unknown outcome, never a local mutation. Every operation id resolves at most once.
    /// </summary>
    public sealed class RequestTracker
    {
        private readonly double _timeoutSeconds;
        private readonly HashSet<uint> _timedOut = new HashSet<uint>();
        private uint _next = 1;
        private uint _pending;
        private double _sentAt;

        public RequestTracker(double timeoutSeconds = 5.0)
        {
            _timeoutSeconds = timeoutSeconds;
        }

        public bool HasPending => _pending != 0;

        /// <summary>Starts a request and returns its id, or 0 while another is still in flight.</summary>
        public uint Begin(double now)
        {
            if (_pending != 0)
            {
                return 0;
            }
            _pending = _next++;
            if (_next == 0)
            {
                _next = 1;
            }
            _sentAt = now;
            return _pending;
        }

        /// <summary>Returns the id that just timed out, or 0.</summary>
        public uint Tick(double now)
        {
            if (_pending == 0 || now - _sentAt < _timeoutSeconds)
            {
                return 0;
            }
            uint id = _pending;
            _pending = 0;
            if (_timedOut.Count >= 32)
            {
                _timedOut.Clear();
            }
            _timedOut.Add(id);
            return id;
        }

        public ResolveOutcome Resolve(uint operationId)
        {
            if (operationId != 0 && operationId == _pending)
            {
                _pending = 0;
                return ResolveOutcome.Accepted;
            }
            return _timedOut.Remove(operationId) ? ResolveOutcome.Late : ResolveOutcome.Ignored;
        }

        public void Reset()
        {
            _pending = 0;
            _timedOut.Clear();
        }
    }
}
