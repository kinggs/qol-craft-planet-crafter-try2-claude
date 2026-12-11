using System.Collections.Generic;
using QolCraft.Logic;
using SpaceCraft;
using Unity.Netcode;
using UnityEngine;

namespace QolCraft.Engine
{
    /// <summary>
    /// Host-side snapshot builder. Culls on plain data (planet hash, squared distance, linked
    /// inventory) before touching any GameObject, and caches prefab roles by stable group hash.
    /// </summary>
    internal static class WorldScanner
    {
        private static readonly Dictionary<int, ContainerRole> RoleCache = new Dictionary<int, ContainerRole>();
        private static readonly HashSet<int> LoggedRoles = new HashSet<int>();
        private static readonly Dictionary<int, string> RoleNotes = new Dictionary<int, string>();
        private static readonly Dictionary<int, KeyValuePair<StockCategory, int>> ItemCache = new Dictionary<int, KeyValuePair<StockCategory, int>>();
        private static readonly List<string> NameBuffer = new List<string>();

        public struct Stats
        {
            public int Constructed;
            public int InReach;
            public int Communal;
            public int Producers;
            public int Private;
            public int Busy;
            public int NoLineOfSight;
        }

        public static PlanRequest Scan(Vector3 origin, EffectiveRequest e, ulong requesterClientId, Inventory backpack, out Stats stats)
        {
            stats = default;
            InventoriesHandler inventories = InventoriesHandler.Instance;
            WorldObjectsHandler world = WorldObjectsHandler.Instance;

            var request = new PlanRequest
            {
                BackpackInventoryId = backpack.GetId(),
                BackpackFreeSlots = backpack.GetSize() - backpack.GetInsideWorldObjects().Count,
                RestockEnabled = e.RestockEnabled,
                PullFromProducers = e.PullFromProducers,
                Targets = e.Targets,
            };
            foreach (WorldObject item in backpack.GetInsideWorldObjects())
            {
                if (item == null)
                {
                    continue;
                }
                ItemSnap snap = Snapshot(item);
                snap.Locked = e.LockedIds.Contains(snap.Id) || item.GetIsLockedInInventory();
                request.Backpack.Add(snap);
            }

            PlanetLoader planetLoader = Managers.GetManager<PlanetLoader>();
            PlanetData planet = planetLoader != null ? planetLoader.GetCurrentPlanetData() : null;
            if (planet == null)
            {
                return request;
            }
            int planetHash = planet.GetPlanetHash();
            float reachSq = e.Reach * e.Reach;
            string privateTag = Plugin.Cfg.PrivateTagText.Value;

            Dictionary<int, Dictionary<ulong, uint>> watchers = GameAccess.Watchers(inventories);
            int hostOpenInventoryId = HostOpenContainerInventoryId();
            const ulong hostClientId = NetworkManager.ServerClientId;

            foreach (WorldObject wo in world.GetConstructedWorldObjects())
            {
                stats.Constructed++;
                if (wo == null || !wo.HasLinkedInventory() || wo.GetPlanetHash() != planetHash)
                {
                    continue;
                }
                float distSq = (wo.GetPosition() - origin).sqrMagnitude;
                if (distSq > reachSq)
                {
                    continue;
                }
                stats.InReach++;

                ContainerRole role = RoleFor(wo);
                if (role == ContainerRole.Excluded || (role == ContainerRole.ProducerOutput && !e.PullFromProducers))
                {
                    continue;
                }
                if (PrivateTag.IsPrivate(wo.GetText(), privateTag))
                {
                    stats.Private++;
                    continue;
                }
                Inventory inventory = inventories.GetInventoryById(wo.GetLinkedInventoryId());
                if (inventory == null || inventory == backpack || inventory.IsEmpty())
                {
                    continue; // strict match: an empty container can neither receive nor supply
                }

                var snap = new ContainerSnap
                {
                    InventoryId = inventory.GetId(),
                    Role = role,
                    FreeSlots = inventory.GetSize() - inventory.GetInsideWorldObjects().Count,
                    DistanceSq = distSq,
                };
                bool anyStocked = false;
                foreach (WorldObject item in inventory.GetInsideWorldObjects())
                {
                    if (item == null)
                    {
                        continue;
                    }
                    ItemSnap s = Snapshot(item);
                    s.Locked = item.GetIsLockedInInventory();
                    anyStocked |= s.Category != StockCategory.None;
                    snap.Items.Add(s);
                }
                if (role == ContainerRole.ProducerOutput && !anyStocked)
                {
                    continue; // producers are only ever a restock source
                }
                if (e.RequireLineOfSight && !HasLineOfSight(origin, wo))
                {
                    stats.NoLineOfSight++;
                    continue;
                }

                watchers.TryGetValue(snap.InventoryId, out Dictionary<ulong, uint> watching);
                snap.Busy = WatcherRules.IsOpenByOtherPeer(watching, requesterClientId, hostClientId, hostOpenInventoryId == snap.InventoryId);
                if (snap.Busy)
                {
                    stats.Busy++;
                }
                if (role == ContainerRole.CommunalStorage)
                {
                    stats.Communal++;
                }
                else
                {
                    stats.Producers++;
                }
                request.Containers.Add(snap);
            }
            return request;
        }

        private static ItemSnap Snapshot(WorldObject item)
        {
            Group group = item.GetGroup();
            int hash = group.stableHashCode;
            if (!ItemCache.TryGetValue(hash, out KeyValuePair<StockCategory, int> info))
            {
                StockCategory category = StockCategory.None;
                int quality = 0;
                if (group is GroupItem groupItem)
                {
                    // Data-driven quality: the game's own restore value, no hardcoded item table.
                    quality = groupItem.GetGroupValue();
                    switch (groupItem.GetUsableType())
                    {
                        case DataConfig.UsableType.Breathable:
                            category = StockCategory.Oxygen;
                            break;
                        case DataConfig.UsableType.Drinkable:
                            category = StockCategory.Water;
                            break;
                        case DataConfig.UsableType.Eatable:
                            category = StockCategory.Food;
                            break;
                        case DataConfig.UsableType.Purify:
                            category = StockCategory.Purify;
                            break;
                    }
                }
                info = new KeyValuePair<StockCategory, int>(category, quality);
                ItemCache[hash] = info;
            }
            return new ItemSnap(item.GetId(), hash, info.Key, info.Value);
        }

        private static ContainerRole RoleFor(WorldObject wo)
        {
            int hash = wo.GetGroup().stableHashCode;
            if (RoleCache.TryGetValue(hash, out ContainerRole cached))
            {
                // Roles cached before DebugLogging was switched on are still explained once.
                if (Plugin.DebugEnabled && LoggedRoles.Add(hash) && RoleNotes.TryGetValue(hash, out string note))
                {
                    Plugin.Debug(note);
                }
                return cached;
            }
            GameObject go = wo.GetGameObject();
            if (go == null)
            {
                return ContainerRole.Excluded; // not instantiated yet: do not cache
            }
            NameBuffer.Clear();
            bool opensAsContainer = false;
            foreach (MonoBehaviour behaviour in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null)
                {
                    continue;
                }
                NameBuffer.Add(behaviour.GetType().Name);
                if (behaviour is ActionOpenable openable && openable.uiType == DataConfig.UiType.Container && !openable.notAContainer)
                {
                    opensAsContainer = true;
                }
            }
            // Cached per prefab type, so it must not depend on this one object's inventory link;
            // the scan loop has already required a linked inventory.
            bool playerBuilt = wo.GetGroup() is GroupConstructible;
            ContainerRole role = ContainerClassifier.Classify(playerBuilt, true, opensAsContainer, NameBuffer, out string reason);
            RoleCache[hash] = role;
            var distinct = new SortedSet<string>(NameBuffer, System.StringComparer.Ordinal);
            RoleNotes[hash] = "classified " + wo.GetGroup().GetId() + " as " + role + " (" + reason + ") playerBuilt=" + playerBuilt
                + " opensAsContainer=" + opensAsContainer
                + " components=[" + string.Join(",", distinct) + "]";
            if (Plugin.DebugEnabled && LoggedRoles.Add(hash))
            {
                Plugin.Debug(RoleNotes[hash]);
            }
            return role;
        }

        private static int HostOpenContainerInventoryId()
        {
            WindowsHandler windows = Managers.GetManager<WindowsHandler>();
            if (windows == null || !windows.GetHasUiOpen())
            {
                return -1;
            }
            UiWindowContainer container = windows.GetWindowViaUiId(windows.GetOpenedUi()) as UiWindowContainer;
            if (container == null)
            {
                return -1;
            }
            Inventory right = GameAccess.ContainerRightInventory(container);
            return right != null ? right.GetId() : -1;
        }

        private static bool HasLineOfSight(Vector3 origin, WorldObject wo)
        {
            Vector3 from = origin + Vector3.up * 1.5f;
            Vector3 to = wo.GetPosition() + Vector3.up * 0.5f;
            if (!Physics.Linecast(from, to, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
            {
                return true;
            }
            GameObject go = wo.GetGameObject();
            return (go != null && hit.transform.IsChildOf(go.transform)) || (hit.point - to).sqrMagnitude < 1f;
        }
    }
}
