using System.Collections.Generic;
using System.Diagnostics;
using QolCraft.Logic;
using SpaceCraft;
using Unity.Netcode;

namespace QolCraft.Engine
{
    internal static class QuickDepositService
    {
        private static bool _executing;

        /// <summary>Local key press. Hosts execute directly; guests ask the host.</summary>
        public static void OnHotkey()
        {
            PlayersManager players = Managers.GetManager<PlayersManager>();
            WindowsHandler windows = Managers.GetManager<WindowsHandler>();
            NetworkManager net = NetworkManager.Singleton;
            if (players == null || windows == null || net == null || !net.IsListening || players.GetActivePlayerController() == null)
            {
                return; // main menu or loading
            }
            if (!SafeUiPolicy.Allows(windows.GetOpenedUi().ToString(), Ui.TextInputFocused()))
            {
                return;
            }
            if (!Plugin.Cfg.QuickDepositEnabled.Value)
            {
                Ui.Toast("Quick Deposit is switched off (Options → QoL-Craft)");
                return;
            }

            var request = new QuickDepositRequest
            {
                Reach = PolicyClamp.ClampReach(Plugin.Cfg.Reach.Value),
                RestockEnabled = Plugin.Cfg.RestockEnabled.Value,
                PullFromProducers = Plugin.Cfg.PullFromProducers.Value,
                Targets = Plugin.Cfg.Targets(),
                LockedIds = LockFeature.CarriedLockedIds(ProtocolCodec.MaxLockedIdEntries),
            };

            if (net.IsServer)
            {
                request.OperationId = 1;
                QuickDepositResult result = ExecuteOnHost(net.LocalClientId, request);
                ShowResult(result);
            }
            else
            {
                CoopSession.SendRequest(request);
            }
        }

        public static void ShowResult(QuickDepositResult result)
        {
            string text = result.Status == ResultStatus.Ok
                ? SummaryFormatter.Format(result.Summary, Ui.GroupName)
                : SummaryFormatter.StatusText(result.Status);
            Ui.Toast(text);
        }

        /// <summary>
        /// Authoritative execution. Both the backpack and every container live on the host, so the
        /// whole plan commits in one tick; nothing is reserved and nothing is predicted on the guest.
        /// </summary>
        public static QuickDepositResult ExecuteOnHost(ulong clientId, QuickDepositRequest request)
        {
            var result = new QuickDepositResult { OperationId = request.OperationId };
            var stopwatch = Stopwatch.StartNew();

            HostPolicy policy = Plugin.Cfg.HostPolicy();
            if (!policy.QuickDepositEnabled)
            {
                result.Status = ResultStatus.DisabledByHost;
                return result;
            }
            NetworkManager net = NetworkManager.Singleton;
            PlayersManager players = Managers.GetManager<PlayersManager>();
            if (_executing || !GameAccess.TransfersAvailable || net == null || !net.IsServer || players == null
                || InventoriesHandler.Instance == null || WorldObjectsHandler.Instance == null)
            {
                result.Status = ResultStatus.Rejected;
                return result;
            }

            // Proximity is resolved from the host's own view of the sender, never a client-claimed position.
            PlayerMainController player = clientId == net.LocalClientId
                ? players.GetActivePlayerController()
                : players.GetOwnedPlayerController(clientId);
            Inventory backpack = player != null && player.GetPlayerBackpack() != null ? player.GetPlayerBackpack().GetInventory() : null;
            if (backpack == null)
            {
                result.Status = ResultStatus.Rejected;
                return result;
            }

            EffectiveRequest effective = PolicyClamp.Apply(request, policy);
            _executing = true; // guard against inventory callbacks re-entering a transfer
            WorldScanner.Stats stats;
            TransferPlan plan;
            int committed;
            try
            {
                PlanRequest planRequest = WorldScanner.Scan(player.transform.position, effective, clientId, backpack, out stats);
                plan = TransferPlanner.Plan(planRequest);
                committed = Commit(plan);
            }
            finally
            {
                _executing = false;
            }
            stopwatch.Stop();
            result.Summary = plan.Summary;

            PlanSummary s = plan.Summary;
            double ms = stopwatch.Elapsed.TotalMilliseconds;
            Plugin.Log.LogInfo("[host] QuickDeposit client=" + clientId + " moved=" + committed
                + " deposited=" + PlanSummary.Total(s.Deposited) + " restocked=" + PlanSummary.Total(s.Restocked)
                + " full=" + PlanSummary.Total(s.BlockedFull) + " busy=" + PlanSummary.Total(s.BlockedBusy)
                + " unmatched=" + s.Unmatched + " " + ms.ToString("0.00") + " ms");
            Plugin.Debug("scan constructed=" + stats.Constructed + " inReach=" + stats.InReach + " communal=" + stats.Communal
                + " producers=" + stats.Producers + " private=" + stats.Private + " busy=" + stats.Busy + " noLos=" + stats.NoLineOfSight
                + " reach=" + effective.Reach + "m locks=" + effective.LockedIds.Count + " elapsed=" + ms.ToString("0.000") + " ms");
            return result;
        }

        private static int Commit(TransferPlan plan)
        {
            InventoriesHandler inventories = InventoriesHandler.Instance;
            WorldObjectsHandler world = WorldObjectsHandler.Instance;
            var touched = new HashSet<int>();
            int committed = 0;

            foreach (Move move in plan.Moves)
            {
                Inventory from = inventories.GetInventoryById(move.FromInventoryId);
                Inventory to = inventories.GetInventoryById(move.ToInventoryId);
                WorldObject item = world.GetWorldObjectViaId(move.ItemId);

                // Same checks, same order as the vanilla transfer RPC: add first, remove only on success.
                bool ok = from != null && to != null && item != null && !item.GetIsLockedInInventory()
                    && from.ContainWorldObject(item) && to.AddItem(item);
                if (!ok)
                {
                    plan.Summary.MarkFailed(move);
                    continue;
                }
                from.RemoveItem(item);
                from.PropagateModification(item, false);
                to.PropagateModification(item, true);
                touched.Add(move.FromInventoryId);
                touched.Add(move.ToInventoryId);
                committed++;
            }

            // One native snapshot per touched inventory, sent to every watcher including the requester.
            foreach (int inventoryId in touched)
            {
                GameAccess.DirtyInventory(inventories, inventoryId, NetworkManager.ServerClientId, true);
                Inventory inventory = inventories.GetInventoryById(inventoryId);
                if (inventory != null)
                {
                    inventory.RefreshDisplayerContent();
                }
            }
            return committed;
        }
    }
}
