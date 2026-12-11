using System;
using System.Collections.Generic;
using QolCraft.Logic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace QolCraft.Engine
{
    /// <summary>
    /// Opt-in co-op protocol over NGO named messages. Unregistered named messages are dropped
    /// silently by Unity.Netcode (verified by inspection of CustomMessagingManager.InvokeNamedMessage),
    /// and the host never sends anything to a client that has not said Hello first.
    /// </summary>
    internal static class CoopSession
    {
        private const double MinSecondsBetweenRequests = 0.2;

        private static readonly HandshakeMachine Handshake = new HandshakeMachine(Plugin.DisplayVersion, ProtocolCodec.ProtocolVersion);
        private static readonly RequestTracker Requests = new RequestTracker();
        private static readonly ReplayCache Replay = new ReplayCache();
        private static readonly HashSet<ulong> AckedGuests = new HashSet<ulong>();
        private static readonly Dictionary<ulong, double> LastRequestAt = new Dictionary<ulong, double>();

        private static CustomMessagingManager _bound;
        private static NetworkManager _boundNet;
        private static bool _guestStarted;
        private static bool _vanillaHostToastShown;

        private static double Now => Time.realtimeSinceStartupAsDouble;

        public static bool IsGuest => Handshake.State != SyncState.Offline && Handshake.State != SyncState.Host;

        public static string Describe()
        {
            string text = Handshake.Describe();
            if (Handshake.State == SyncState.Host && AckedGuests.Count > 0)
            {
                text += " · " + AckedGuests.Count + " modded guest" + (AckedGuests.Count == 1 ? "" : "s");
            }
            return text;
        }

        public static void Tick()
        {
            NetworkManager net = NetworkManager.Singleton;
            bool listening = net != null && net.IsListening && !net.ShutdownInProgress && net.CustomMessagingManager != null;
            if (!listening)
            {
                if (_bound != null)
                {
                    Unbind();
                }
                return;
            }
            if (_bound != net.CustomMessagingManager)
            {
                Bind(net);
            }
            if (net.IsServer)
            {
                return;
            }

            if (!_guestStarted)
            {
                if (!net.IsConnectedClient)
                {
                    return;
                }
                _guestStarted = true;
                Handshake.BeginGuest(Now);
                SendHello(net, "sent");
            }
            switch (Handshake.Tick(Now))
            {
                case HandshakeAction.SendHello:
                    SendHello(net, "retry");
                    break;
                case HandshakeAction.TimedOut:
                    Plugin.Log.LogInfo("[guest] handshake timeout: host does not have QoL-Craft; host-assisted features stay off");
                    break;
            }
            if (Requests.Tick(Now) != 0)
            {
                Plugin.Log.LogWarning("[guest] QuickDeposit: no reply from host (outcome unknown; inventories stay host-authoritative)");
                Ui.Toast("No reply from host yet; your inventory will update when it arrives");
            }
        }

        private static void Bind(NetworkManager net)
        {
            Unbind();
            _bound = net.CustomMessagingManager;
            _boundNet = net;
            _bound.RegisterNamedMessageHandler(ProtocolCodec.MessageName, OnMessage);
            if (net.IsServer)
            {
                Handshake.BecomeHost();
                net.OnClientDisconnectCallback += OnClientDisconnected;
                Plugin.Log.LogInfo("[host] session started; waiting for guest Hello (host never initiates custom traffic)");
            }
        }

        /// <summary>Session exit clears negotiated state; the replay cache is cleared with it because
        /// operation ids are only meaningful within one host session.</summary>
        private static void Unbind()
        {
            if (_boundNet != null)
            {
                _boundNet.OnClientDisconnectCallback -= OnClientDisconnected;
            }
            _bound = null;
            _boundNet = null;
            _guestStarted = false;
            _vanillaHostToastShown = false;
            AckedGuests.Clear();
            LastRequestAt.Clear();
            Replay.Clear();
            Requests.Reset();
            if (Handshake.State != SyncState.Offline)
            {
                Plugin.Log.LogInfo("[coop] session ended");
            }
            Handshake.BecomeOffline();
        }

        private static void OnClientDisconnected(ulong clientId)
        {
            // Forget the capability, keep the replay entries so a quick reconnect can reconcile.
            if (AckedGuests.Remove(clientId))
            {
                Plugin.Log.LogInfo("[host] modded guest " + clientId + " disconnected");
            }
            LastRequestAt.Remove(clientId);
        }

        public static void SendRequest(QuickDepositRequest request)
        {
            NetworkManager net = NetworkManager.Singleton;
            if (!Handshake.CanRequest)
            {
                if (Handshake.State == SyncState.GuestHostVanilla)
                {
                    Ui.Toast("Quick Deposit requires the host to have QoL-Craft");
                    if (!_vanillaHostToastShown)
                    {
                        _vanillaHostToastShown = true;
                        Plugin.Log.LogInfo("[guest] QuickDeposit blocked: vanilla host; local state untouched");
                    }
                }
                else if (Handshake.State == SyncState.GuestProtocolMismatch)
                {
                    Ui.Toast("Quick Deposit: host runs an incompatible QoL-Craft (" + Handshake.HostDisplayVersion + ")");
                }
                else
                {
                    Ui.Toast("Quick Deposit: still syncing with host");
                }
                return;
            }
            HostPolicy policy = Handshake.HostPolicy;
            if (policy != null && !policy.QuickDepositEnabled)
            {
                Ui.Toast(SummaryFormatter.StatusText(ResultStatus.DisabledByHost));
                return;
            }
            uint id = Requests.Begin(Now);
            if (id == 0)
            {
                return; // one request in flight
            }
            request.OperationId = id;
            Send(net, NetworkManager.ServerClientId, ProtocolCodec.WriteRequest(request));
            Plugin.Debug("[guest] QuickDepositReq op=" + id + " reach=" + request.Reach + " locks=" + request.LockedIds.Count);
        }

        /// <summary>Host: tell acknowledged guests the world was saved so their lock sidecars flush in step.</summary>
        public static void BroadcastSaveNotice()
        {
            NetworkManager net = NetworkManager.Singleton;
            if (net == null || !net.IsServer || _bound == null || AckedGuests.Count == 0)
            {
                return;
            }
            byte[] notice = ProtocolCodec.WriteSaveNotice();
            foreach (ulong guest in AckedGuests)
            {
                Send(net, guest, notice);
            }
        }

        private static void SendHello(NetworkManager net, string phase)
        {
            Send(net, NetworkManager.ServerClientId, ProtocolCodec.WriteHello(new HelloMessage
            {
                ProtocolVersion = ProtocolCodec.ProtocolVersion,
                DisplayVersion = Plugin.DisplayVersion,
            }));
            Plugin.Log.LogInfo("[guest] Hello " + phase + " (" + Plugin.DisplayVersion + ")");
        }

        private static void Send(NetworkManager net, ulong target, byte[] payload)
        {
            if (net == null || net.CustomMessagingManager == null)
            {
                return;
            }
            using (var writer = new FastBufferWriter(payload.Length, Allocator.Temp))
            {
                writer.WriteBytesSafe(payload, payload.Length);
                net.CustomMessagingManager.SendNamedMessage(ProtocolCodec.MessageName, target, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private static void OnMessage(ulong sender, FastBufferReader reader)
        {
            try
            {
                int length = reader.Length - reader.Position;
                if (length < 2 || length > ProtocolCodec.MaxPayloadBytes)
                {
                    return;
                }
                byte[] data = new byte[length];
                reader.ReadBytesSafe(ref data, length);
                if (!ProtocolCodec.TryPeekType(data, out MessageType type))
                {
                    return;
                }
                NetworkManager net = NetworkManager.Singleton;
                if (net == null)
                {
                    return;
                }
                if (net.IsServer)
                {
                    OnHostMessage(net, sender, type, data);
                }
                else if (sender == NetworkManager.ServerClientId)
                {
                    OnGuestMessage(type, data);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[coop] dropped a malformed message from " + sender + ": " + e.Message);
            }
        }

        private static void OnHostMessage(NetworkManager net, ulong sender, MessageType type, byte[] data)
        {
            if (type == MessageType.Hello)
            {
                if (!ProtocolCodec.TryReadHello(data, out HelloMessage hello))
                {
                    return;
                }
                AckedGuests.Add(sender);
                Send(net, sender, ProtocolCodec.WriteHelloAck(new HelloAckMessage
                {
                    ProtocolVersion = ProtocolCodec.ProtocolVersion,
                    DisplayVersion = Plugin.DisplayVersion,
                    Policy = Plugin.Cfg.HostPolicy(),
                }));
                bool match = hello.DisplayVersion == Plugin.DisplayVersion && hello.ProtocolVersion == ProtocolCodec.ProtocolVersion;
                string line = "[host] Hello from client " + sender + " (" + hello.DisplayVersion + ", protocol " + hello.ProtocolVersion + ") -> HelloAck";
                if (match)
                {
                    Plugin.Log.LogInfo(line);
                }
                else
                {
                    Plugin.Log.LogWarning(line + " | BUILD MISMATCH: host is " + Plugin.DisplayVersion);
                }
                return;
            }

            if (type != MessageType.QuickDepositReq || !AckedGuests.Contains(sender))
            {
                return; // only acknowledged guests may request; everything else is ignored
            }
            if (!ProtocolCodec.TryReadRequest(data, out QuickDepositRequest request))
            {
                Plugin.Log.LogWarning("[host] rejected a malformed QuickDepositReq from client " + sender);
                return;
            }
            if (Replay.TryGet(sender, request.OperationId, out byte[] recorded))
            {
                Send(net, sender, recorded); // duplicate or retry: same outcome, no second effect
                return;
            }
            QuickDepositResult result;
            if (LastRequestAt.TryGetValue(sender, out double last) && Now - last < MinSecondsBetweenRequests)
            {
                result = new QuickDepositResult { OperationId = request.OperationId, Status = ResultStatus.Throttled };
            }
            else
            {
                LastRequestAt[sender] = Now;
                result = QuickDepositService.ExecuteOnHost(sender, request);
            }
            byte[] reply = ProtocolCodec.WriteResult(result);
            Replay.Store(sender, request.OperationId, reply);
            Send(net, sender, reply);
        }

        private static void OnGuestMessage(MessageType type, byte[] data)
        {
            switch (type)
            {
                case MessageType.HelloAck:
                    if (!ProtocolCodec.TryReadHelloAck(data, out HelloAckMessage ack))
                    {
                        return;
                    }
                    Handshake.OnAck(ack);
                    if (Handshake.State == SyncState.GuestSynced)
                    {
                        Plugin.Log.LogInfo("[guest] HelloAck: synced with host " + ack.DisplayVersion);
                        Ui.Toast("synced with host (" + ack.DisplayVersion + ")");
                    }
                    else
                    {
                        Plugin.Log.LogWarning("[guest] HelloAck: " + Handshake.Describe() + " | local " + Plugin.DisplayVersion);
                        Ui.Toast(Handshake.Describe());
                    }
                    break;

                case MessageType.QuickDepositResult:
                    if (!ProtocolCodec.TryReadResult(data, out QuickDepositResult result))
                    {
                        return;
                    }
                    ResolveOutcome outcome = Requests.Resolve(result.OperationId);
                    if (outcome == ResolveOutcome.Ignored)
                    {
                        return;
                    }
                    PlanSummary s = result.Summary;
                    Plugin.Log.LogInfo("[guest] QuickDeposit op=" + result.OperationId + " " + result.Status
                        + (outcome == ResolveOutcome.Late ? " (late)" : "")
                        + " deposited=" + PlanSummary.Total(s.Deposited) + " restocked=" + PlanSummary.Total(s.Restocked)
                        + " full=" + PlanSummary.Total(s.BlockedFull) + " busy=" + PlanSummary.Total(s.BlockedBusy));
                    QuickDepositService.ShowResult(result);
                    break;

                case MessageType.SaveNotice:
                    LockFeature.OnHostSaved();
                    break;
            }
        }
    }
}
