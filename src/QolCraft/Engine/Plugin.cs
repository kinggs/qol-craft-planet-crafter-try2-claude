using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using QolCraft.Logic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace QolCraft.Engine
{
    [BepInPlugin(Guid, "QoL-Craft", BuildStamp.SemVer)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "qolcraft.planetcrafter";

        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static ModConfig Cfg;

        public static readonly string DisplayVersion = BuildInfo.Compose(BuildStamp.SemVer, BuildStamp.Stamp);

        private float _nextErrorLog;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Cfg = new ModConfig(Config);

            bool gameOk = GameAccess.Init();
            var harmony = new Harmony(Guid);
            Patch(harmony, typeof(LockFeature.ClickPatch));
            Patch(harmony, typeof(LockFeature.SetDisplayPatch));
            Patch(harmony, typeof(LockFeature.StartPatch));
            Patch(harmony, typeof(LockFeature.SavePatch));
            Patch(harmony, typeof(OptionsTab.StartPatch));

            Log.LogInfo("QoL-Craft " + DisplayVersion + " (" + BuildStamp.RunLabel + ") | game " + Application.version
                + " | Unity " + Application.unityVersion + " | key " + Cfg.Hotkey.Value + " | " + Cfg.DescribePolicy()
                + (gameOk ? "" : " | DEGRADED: game internals not found, transfers disabled"));
        }

        private static void Patch(Harmony harmony, Type patchClass)
        {
            try
            {
                harmony.CreateClassProcessor(patchClass).Patch();
            }
            catch (Exception e)
            {
                Log.LogError("Patch " + patchClass.Name + " failed to attach: " + e);
            }
        }

        private void Update()
        {
            try
            {
                CoopSession.Tick();
                LockFeature.Tick();

                Keyboard keyboard = Keyboard.current;
                if (keyboard != null && Cfg.HotkeyKey != Key.None && keyboard[Cfg.HotkeyKey].wasPressedThisFrame)
                {
                    QuickDepositService.OnHotkey();
                }
            }
            catch (Exception e)
            {
                // At most one line every ten seconds, never one per frame.
                if (Time.unscaledTime >= _nextErrorLog)
                {
                    _nextErrorLog = Time.unscaledTime + 10f;
                    Log.LogError("Update failed: " + e);
                }
            }
        }

        internal static bool DebugEnabled => Cfg != null && Cfg.DebugLogging.Value;

        internal static void Debug(string message)
        {
            if (DebugEnabled)
            {
                Log.LogInfo("[debug] " + message);
            }
        }

        internal static string StatusText()
        {
            string locks = LockFeature.Describe();
            return "STATUS   QoL-Craft " + DisplayVersion + " (" + BuildStamp.RunLabel + ")\n"
                + "Sync: " + CoopSession.Describe() + "\n"
                + "Key: " + Cfg.Hotkey.Value + "  ·  Alt+Click an item to lock it  ·  " + locks;
        }
    }
}
