namespace QolCraft.Logic
{
    public enum SyncState
    {
        Offline,
        Host,
        GuestPending,
        GuestSynced,
        GuestVersionMismatch,
        GuestProtocolMismatch,
        GuestHostVanilla,
    }

    public enum HandshakeAction
    {
        None,
        SendHello,
        TimedOut,
    }

    /// <summary>
    /// Client-initiated opt-in handshake. The guest sends Hello once, retries once, then concludes the
    /// host is vanilla. The host never sends anything first, so vanilla peers see zero custom traffic.
    /// Driven by an injected clock so it can be tested without an engine.
    /// </summary>
    public sealed class HandshakeMachine
    {
        private readonly string _localDisplayVersion;
        private readonly byte _protocolVersion;
        private readonly double _retryAfter;
        private readonly double _timeoutAfter;
        private double _startedAt;
        private bool _retried;

        public HandshakeMachine(string localDisplayVersion, byte protocolVersion, double retryAfterSeconds = 3.0, double timeoutAfterSeconds = 8.0)
        {
            _localDisplayVersion = localDisplayVersion ?? "";
            _protocolVersion = protocolVersion;
            _retryAfter = retryAfterSeconds;
            _timeoutAfter = timeoutAfterSeconds;
        }

        public SyncState State { get; private set; } = SyncState.Offline;

        public string HostDisplayVersion { get; private set; } = "";

        public HostPolicy HostPolicy { get; private set; }

        /// <summary>Host-assisted features are allowed only on a same-protocol acknowledged host.</summary>
        public bool CanRequest => State == SyncState.GuestSynced || State == SyncState.GuestVersionMismatch;

        public void BecomeOffline()
        {
            State = SyncState.Offline;
            HostDisplayVersion = "";
            HostPolicy = null;
            _retried = false;
        }

        public void BecomeHost()
        {
            BecomeOffline();
            State = SyncState.Host;
        }

        public HandshakeAction BeginGuest(double now)
        {
            BecomeOffline();
            State = SyncState.GuestPending;
            _startedAt = now;
            return HandshakeAction.SendHello;
        }

        public HandshakeAction Tick(double now)
        {
            if (State != SyncState.GuestPending)
            {
                return HandshakeAction.None;
            }
            double elapsed = now - _startedAt;
            if (elapsed >= _timeoutAfter)
            {
                State = SyncState.GuestHostVanilla;
                return HandshakeAction.TimedOut;
            }
            if (!_retried && elapsed >= _retryAfter)
            {
                _retried = true;
                return HandshakeAction.SendHello;
            }
            return HandshakeAction.None;
        }

        /// <summary>A late ack after the timeout still upgrades the session.</summary>
        public void OnAck(HelloAckMessage ack)
        {
            if (State == SyncState.Offline || State == SyncState.Host || ack == null)
            {
                return;
            }
            HostDisplayVersion = ack.DisplayVersion ?? "";
            HostPolicy = ack.Policy;
            if (ack.ProtocolVersion != _protocolVersion)
            {
                State = SyncState.GuestProtocolMismatch;
            }
            else if (HostDisplayVersion != _localDisplayVersion)
            {
                State = SyncState.GuestVersionMismatch;
            }
            else
            {
                State = SyncState.GuestSynced;
            }
        }

        public string Describe()
        {
            switch (State)
            {
                case SyncState.Host:
                    return "Solo / Host (authoritative)";
                case SyncState.GuestPending:
                    return "Guest: waiting for host handshake";
                case SyncState.GuestSynced:
                    return "Guest: synced, host build matches";
                case SyncState.GuestVersionMismatch:
                    return "Guest: synced, BUILD MISMATCH (host " + HostDisplayVersion + ")";
                case SyncState.GuestProtocolMismatch:
                    return "Guest: incompatible host protocol (host " + HostDisplayVersion + ")";
                case SyncState.GuestHostVanilla:
                    return "Guest: host does not have QoL-Craft";
                default:
                    return "Not in a world";
            }
        }
    }
}
