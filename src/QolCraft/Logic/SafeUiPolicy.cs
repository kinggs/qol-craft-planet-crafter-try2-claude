using System;
using System.Collections.Generic;

namespace QolCraft.Logic
{
    /// <summary>
    /// Explicit safe-UI allowlist (INP-3): the hotkey works in the world and on the Inventory and
    /// Container screens, and is blocked everywhere else and whenever a text field has focus.
    /// Keyed by the game's UiType enum names so a new window type is blocked by default.
    /// </summary>
    public static class SafeUiPolicy
    {
        private static readonly HashSet<string> Allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "Null",      // world gameplay, no window
            "Equipment", // backpack + equipment screen
            "Container", // locker / machine container screen
        };

        public static bool Allows(string openedUiName, bool textInputFocused)
        {
            if (textInputFocused || openedUiName == null)
            {
                return false;
            }
            return Allowed.Contains(openedUiName);
        }
    }
}
