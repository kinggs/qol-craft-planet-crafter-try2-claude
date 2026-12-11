using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using QolCraft.Logic;
using SpaceCraft;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace QolCraft.Engine
{
    /// <summary>
    /// Alt+Click item locking (INV-2). Locks are keyed by WorldObject id, staged in memory, and
    /// flushed to a per-save sidecar under BepInEx/config only from the game's save hook, so
    /// quitting without saving rolls them back together with the world. The game save is untouched.
    /// </summary>
    internal static class LockFeature
    {
        private const string OverlayName = "QolCraftLockOverlay";
        private static readonly Color Gold = new Color(1f, 0.78f, 0.2f, 1f);

        private static readonly LockStore Store = new LockStore();
        private static string _sessionKey;
        private static float _nextSessionCheck;
        private static Sprite _borderSprite;

        public static string Describe()
        {
            if (_sessionKey == null)
            {
                return "Locks: none loaded";
            }
            return "Locks: " + Store.Count + (Store.IsDirty ? " (unsaved until the next game save)" : "");
        }

        private static string SidecarPath(string key)
        {
            return Path.Combine(Paths.ConfigPath, "QolCraft", "locks", key + ".txt");
        }

        private static Inventory LocalBackpack()
        {
            PlayersManager players = Managers.GetManager<PlayersManager>();
            PlayerMainController me = players != null ? players.GetActivePlayerController() : null;
            return me != null && me.GetPlayerBackpack() != null ? me.GetPlayerBackpack().GetInventory() : null;
        }

        /// <summary>Detects entering and leaving a world; (re)loads the sidecar for that save.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _nextSessionCheck)
            {
                return;
            }
            _nextSessionCheck = Time.unscaledTime + 0.5f;

            NetworkManager net = NetworkManager.Singleton;
            bool inWorld = net != null && net.IsListening && LocalBackpack() != null;
            if (!inWorld)
            {
                if (_sessionKey != null)
                {
                    Plugin.Debug("locks: left world, discarding " + (Store.IsDirty ? "unsaved" : "no") + " staged changes");
                    _sessionKey = null;
                    Store.Load(null);
                }
                return;
            }
            if (_sessionKey != null)
            {
                return;
            }

            SavedDataHandler saved = Managers.GetManager<SavedDataHandler>();
            if (net.IsServer)
            {
                _sessionKey = SaveKey.ForLocalSave(saved != null ? saved.GetCurrentSaveFileName() : null);
            }
            else
            {
                string host = saved != null ? (string.IsNullOrEmpty(saved.hostId) ? saved.serverJoinAddress : saved.hostId) : null;
                _sessionKey = SaveKey.ForGuest(host);
            }
            string text = null;
            try
            {
                string path = SidecarPath(_sessionKey);
                if (File.Exists(path))
                {
                    text = File.ReadAllText(path);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not read lock sidecar: " + e.Message);
            }
            Store.Load(text);
            Plugin.Log.LogInfo("Locks loaded for " + _sessionKey + ": " + Store.Count);
        }

        public static List<int> CarriedLockedIds(int max)
        {
            var ids = new List<int>();
            Inventory backpack = LocalBackpack();
            if (backpack == null || Store.Count == 0)
            {
                return ids;
            }
            foreach (WorldObject item in backpack.GetInsideWorldObjects())
            {
                if (item != null && Store.IsLocked(item.GetId()) && ids.Count < max)
                {
                    ids.Add(item.GetId());
                }
            }
            return ids;
        }

        /// <summary>Host/solo: the game just wrote <paramref name="saveFileName"/>.</summary>
        private static void OnGameSaved(string saveFileName)
        {
            NetworkManager net = NetworkManager.Singleton;
            if (_sessionKey == null || net == null || !net.IsServer)
            {
                return;
            }
            // The game also writes a hidden backup autosave under another file name. That file gets
            // its own sidecar, but only a save of the file being played commits the staged locks.
            string key = SaveKey.ForLocalSave(saveFileName);
            bool playedSave = key == _sessionKey;
            Flush(key, playedSave);
            if (playedSave)
            {
                CoopSession.BroadcastSaveNotice();
            }
        }

        /// <summary>Guest: the host reported a save.</summary>
        public static void OnHostSaved()
        {
            if (_sessionKey != null)
            {
                Flush(_sessionKey, true);
            }
        }

        private static void Flush(string key, bool commit)
        {
            try
            {
                var carried = new HashSet<int>();
                Inventory backpack = LocalBackpack();
                if (backpack != null)
                {
                    foreach (WorldObject item in backpack.GetInsideWorldObjects())
                    {
                        if (item != null)
                        {
                            carried.Add(item.GetId());
                        }
                    }
                }
                ICollection<int> carriedOrNull = backpack != null ? carried : null;
                string text = commit ? Store.Commit(carriedOrNull) : Store.Peek(carriedOrNull);
                string path = SidecarPath(key);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".tmp";
                File.WriteAllText(temp, text);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(temp, path);
                Plugin.Debug("locks: flushed " + Store.Count + " to sidecar " + key);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not write lock sidecar: " + e.Message);
            }
        }

        private static void SyncOverlay(InventoryBlock block, WorldObject item)
        {
            if (block == null)
            {
                return;
            }
            bool locked = item != null && Store.IsLocked(item.GetId());
            Transform existing = block.transform.Find(OverlayName);
            if (!locked)
            {
                if (existing != null)
                {
                    existing.gameObject.SetActive(false);
                }
                return;
            }
            if (existing == null)
            {
                existing = CreateOverlay(block);
            }
            existing.gameObject.SetActive(true);
            existing.SetAsLastSibling();
        }

        /// <summary>
        /// A dedicated child that the game's own Start()/SetDisplay() never touches: gold border plus a
        /// small padlock badge, top-left. The item icon stays full brightness and clickable.
        /// </summary>
        private static Transform CreateOverlay(InventoryBlock block)
        {
            var root = new GameObject(OverlayName, typeof(RectTransform));
            var rect = (RectTransform)root.transform;
            rect.SetParent(block.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            root.AddComponent<LayoutElement>().ignoreLayout = true;

            Image border = root.AddComponent<Image>();
            border.sprite = BorderSprite();
            border.type = Image.Type.Sliced;
            border.color = Gold;
            border.raycastTarget = false;

            var badge = new GameObject("Badge", typeof(RectTransform));
            var badgeRect = (RectTransform)badge.transform;
            badgeRect.SetParent(rect, false);
            badgeRect.anchorMin = new Vector2(0f, 0.68f);
            badgeRect.anchorMax = new Vector2(0.32f, 1f);
            badgeRect.offsetMin = new Vector2(3f, 0f);
            badgeRect.offsetMax = new Vector2(0f, -3f);
            Image badgeImage = badge.AddComponent<Image>();
            Image native = block.lockedImage != null ? block.lockedImage.GetComponentInChildren<Image>(true) : null;
            if (native != null && native.sprite != null)
            {
                badgeImage.sprite = native.sprite; // the game's own padlock art
                badgeImage.preserveAspect = true;
            }
            badgeImage.color = Gold;
            badgeImage.raycastTarget = false;
            return rect;
        }

        private static Sprite BorderSprite()
        {
            if (_borderSprite != null)
            {
                return _borderSprite;
            }
            const int size = 16;
            const int thickness = 2;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.HideAndDontSave;
            var clear = new Color(1f, 1f, 1f, 0f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool edge = x < thickness || y < thickness || x >= size - thickness || y >= size - thickness;
                    texture.SetPixel(x, y, edge ? Color.white : clear);
                }
            }
            texture.Apply();
            _borderSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(4, 4, 4, 4));
            _borderSprite.hideFlags = HideFlags.HideAndDontSave;
            return _borderSprite;
        }

        [HarmonyPatch(typeof(InventoryDisplayer), "OnImageClicked")]
        internal static class ClickPatch
        {
            private static bool Prefix(InventoryDisplayer __instance, EventTriggerCallbackData eventTriggerCallbackData)
            {
                try
                {
                    if (!GameAccess.LockUiAvailable || _sessionKey == null || eventTriggerCallbackData == null
                        || eventTriggerCallbackData.worldObject == null || eventTriggerCallbackData.pointerEventData == null
                        || eventTriggerCallbackData.pointerEventData.button != PointerEventData.InputButton.Left)
                    {
                        return true;
                    }
                    Keyboard keyboard = Keyboard.current;
                    if (keyboard == null || !(keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed))
                    {
                        return true;
                    }
                    Inventory backpack = LocalBackpack();
                    if (backpack == null || GameAccess.DisplayerInventory(__instance) != backpack)
                    {
                        return true; // only carried items can be locked
                    }
                    bool locked = Store.Toggle(eventTriggerCallbackData.worldObject.GetId());
                    Plugin.Debug("locks: " + (locked ? "locked" : "unlocked") + " item " + eventTriggerCallbackData.worldObject.GetId() + " (staged until save)");
                    __instance.RefreshContent();
                    return false; // swallow the click: Alt+Click never transfers or equips
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("Alt+Click lock failed: " + e.Message);
                    return true;
                }
            }
        }

        [HarmonyPatch(typeof(InventoryBlock), "SetDisplay")]
        internal static class SetDisplayPatch
        {
            private static void Postfix(InventoryBlock __instance, WorldObject _worldObject)
            {
                SyncOverlay(__instance, _worldObject);
            }
        }

        /// <summary>
        /// SetDisplay runs on an inactive slot and Unity then calls Start() on frame 1, which resets
        /// the native lock visuals. Re-syncing here keeps the badge through that lifecycle.
        /// </summary>
        [HarmonyPatch(typeof(InventoryBlock), "Start")]
        internal static class StartPatch
        {
            private static void Postfix(InventoryBlock __instance)
            {
                if (GameAccess.LockUiAvailable)
                {
                    SyncOverlay(__instance, GameAccess.BlockWorldObject(__instance));
                }
            }
        }

        /// <summary>The game's save hook: the only place the sidecar is ever written on a host.</summary>
        [HarmonyPatch(typeof(JSONExport), nameof(JSONExport.SaveToJson))]
        internal static class SavePatch
        {
            private static void Postfix(string _saveFileName)
            {
                try
                {
                    OnGameSaved(_saveFileName);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("Lock sidecar save hook failed: " + e.Message);
                }
            }
        }
    }
}
