using System;
using BepInEx.Configuration;
using QolCraft.Logic;
using UnityEngine.InputSystem;

namespace QolCraft.Engine
{
    internal sealed class ModConfig
    {
        public readonly ConfigEntry<bool> QuickDepositEnabled;
        public readonly ConfigEntry<string> Hotkey;
        public readonly ConfigEntry<float> Reach;
        public readonly ConfigEntry<bool> RequireLineOfSight;
        public readonly ConfigEntry<string> PrivateTagText;
        public readonly ConfigEntry<bool> RestockEnabled;
        public readonly ConfigEntry<bool> PullFromProducers;
        public readonly ConfigEntry<int> TargetOxygen;
        public readonly ConfigEntry<int> TargetWater;
        public readonly ConfigEntry<int> TargetFood;
        public readonly ConfigEntry<int> TargetPurify;
        public readonly ConfigEntry<bool> DebugLogging;

        /// <summary>Parsed once and refreshed on change: never parsed per frame.</summary>
        public Key HotkeyKey { get; private set; }

        public ModConfig(ConfigFile file)
        {
            QuickDepositEnabled = file.Bind("Quick Deposit", "QuickDepositEnabled", true,
                "Press the hotkey to deposit matching items into nearby communal storage. As host this also enables it for guests.");
            Hotkey = file.Bind("Quick Deposit", "Hotkey", "G",
                "Keyboard key (Unity Input System Key name) for Quick Deposit + Restock.");
            Reach = file.Bind("Quick Deposit", "Reach", 20f,
                new ConfigDescription("Reach in metres around the player. As host this is the maximum for guests; a guest may only shorten it.",
                    new AcceptableValueRange<float>(PolicyClamp.MinReach, PolicyClamp.HardMaxReach)));
            RequireLineOfSight = file.Bind("Quick Deposit", "RequireLineOfSight", false,
                "Strict hosts: only reach containers with a clear line of sight. Off matches vanilla base automation, which ignores walls.");
            PrivateTagText = file.Bind("Quick Deposit", "PrivateTag", PrivateTag.DefaultTag,
                "Containers whose text label contains this tag (or the bare word inside it) are never touched.");

            RestockEnabled = file.Bind("Restock", "RestockEnabled", true,
                "After depositing, top consumables back up to the target stocks below.");
            PullFromProducers = file.Bind("Restock", "PullFromProducers", true,
                "Allow restock to pull finished outputs from output-only machines (water collectors, auto-crafters). Never pushes into them.");
            TargetOxygen = BindTarget(file, "TargetOxygen", 1, "Oxygen capsules to keep in the backpack.");
            TargetWater = BindTarget(file, "TargetWater", 1, "Water bottles to keep in the backpack.");
            TargetFood = BindTarget(file, "TargetFood", 1, "Food items to keep in the backpack (best quality first).");
            TargetPurify = BindTarget(file, "TargetPurify", 0, "Purification items to keep. Progression-optional, so 0 by default.");

            DebugLogging = file.Bind("Debug", "DebugLogging", false,
                "Log scan counts and Stopwatch timings for every Quick Deposit.");

            Hotkey.SettingChanged += (s, e) => ParseHotkey();
            ParseHotkey();
        }

        private static ConfigEntry<int> BindTarget(ConfigFile file, string key, int value, string description)
        {
            return file.Bind("Restock", key, value,
                new ConfigDescription(description, new AcceptableValueRange<int>(0, ProtocolCodec.MaxTargetStock)));
        }

        private void ParseHotkey()
        {
            HotkeyKey = Enum.TryParse(Hotkey.Value, true, out Key key) ? key : Key.None;
            if (HotkeyKey == Key.None && Plugin.Log != null)
            {
                Plugin.Log.LogWarning("Hotkey '" + Hotkey.Value + "' is not a valid key name; Quick Deposit hotkey is disabled.");
            }
        }

        public HostPolicy HostPolicy()
        {
            return new HostPolicy
            {
                QuickDepositEnabled = QuickDepositEnabled.Value,
                RestockEnabled = RestockEnabled.Value,
                PullFromProducers = PullFromProducers.Value,
                RequireLineOfSight = RequireLineOfSight.Value,
                MaxReach = PolicyClamp.ClampReach(Reach.Value),
            };
        }

        public int[] Targets()
        {
            var targets = new int[StockCategories.Count];
            targets[(int)StockCategory.Oxygen] = TargetOxygen.Value;
            targets[(int)StockCategory.Water] = TargetWater.Value;
            targets[(int)StockCategory.Food] = TargetFood.Value;
            targets[(int)StockCategory.Purify] = TargetPurify.Value;
            return targets;
        }

        public string DescribePolicy()
        {
            return "policy: deposit=" + QuickDepositEnabled.Value + " restock=" + RestockEnabled.Value
                + " producers=" + PullFromProducers.Value + " los=" + RequireLineOfSight.Value + " reach=" + Reach.Value + "m";
        }
    }
}
