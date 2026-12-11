using System;
using System.Collections.Generic;
using HarmonyLib;
using SpaceCraft;

namespace QolCraft.Engine
{
    /// <summary>
    /// Every private game member the mod touches, bound once at startup. Verified by static
    /// inspection against Steam build 27285103; if any is missing the dependent feature turns off
    /// instead of throwing mid-transfer.
    /// </summary>
    internal static class GameAccess
    {
        /// <summary>Typed open delegate for the private InventoriesHandler.DirtyInventory(int, ulong, bool).</summary>
        public static Action<InventoriesHandler, int, ulong, bool> DirtyInventory;

        public static AccessTools.FieldRef<InventoriesHandler, Dictionary<int, Dictionary<ulong, uint>>> Watchers;
        public static AccessTools.FieldRef<InventoryBlock, WorldObject> BlockWorldObject;
        public static AccessTools.FieldRef<InventoryDisplayer, Inventory> DisplayerInventory;
        public static AccessTools.FieldRef<UiWindowContainer, Inventory> ContainerRightInventory;

        public static bool TransfersAvailable { get; private set; }

        public static bool LockUiAvailable { get; private set; }

        public static bool Init()
        {
            try
            {
                var dirty = AccessTools.Method(typeof(InventoriesHandler), "DirtyInventory", new[] { typeof(int), typeof(ulong), typeof(bool) });
                if (dirty != null)
                {
                    DirtyInventory = (Action<InventoriesHandler, int, ulong, bool>)Delegate.CreateDelegate(
                        typeof(Action<InventoriesHandler, int, ulong, bool>), dirty);
                }
                Watchers = Field<InventoriesHandler, Dictionary<int, Dictionary<ulong, uint>>>("_clientInventoryWatchers");
                ContainerRightInventory = Field<UiWindowContainer, Inventory>("_inventoryRight");
                BlockWorldObject = Field<InventoryBlock, WorldObject>("worldObject");
                DisplayerInventory = Field<InventoryDisplayer, Inventory>("_inventory");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Binding game internals failed: " + e);
            }

            TransfersAvailable = DirtyInventory != null && Watchers != null && ContainerRightInventory != null;
            LockUiAvailable = BlockWorldObject != null && DisplayerInventory != null;
            if (!TransfersAvailable)
            {
                Plugin.Log.LogError("InventoriesHandler internals changed in this game build: Quick Deposit is disabled.");
            }
            if (!LockUiAvailable)
            {
                Plugin.Log.LogError("Inventory UI internals changed in this game build: Alt+Click locking is disabled.");
            }
            return TransfersAvailable && LockUiAvailable;
        }

        private static AccessTools.FieldRef<T, F> Field<T, F>(string name)
        {
            if (AccessTools.Field(typeof(T), name) == null)
            {
                Plugin.Log.LogError("Missing field " + typeof(T).Name + "." + name);
                return null;
            }
            return AccessTools.FieldRefAccess<T, F>(name);
        }
    }
}
