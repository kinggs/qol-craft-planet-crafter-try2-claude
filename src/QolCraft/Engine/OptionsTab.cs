using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using HarmonyLib;
using SpaceCraft;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QolCraft.Engine
{
    /// <summary>
    /// Native Options → QoL-Craft tab built by cloning the game's own scroll view, toggle row and
    /// slider row. No IMGUI. Everything is discovered at runtime and every step is defensive: if the
    /// Options hierarchy changes, the tab is skipped with one log line and the mod keeps working
    /// from its .cfg file.
    /// </summary>
    internal static class OptionsTab
    {
        private const string ContentName = "Scroll View QoL-Craft";
        private const string ButtonName = "Tab QoL-Craft";
        private const string Title = "QoL-Craft";

        [HarmonyPatch(typeof(OptionsPanel), "Start")]
        internal static class StartPatch
        {
            private static void Postfix(OptionsPanel __instance)
            {
                try
                {
                    Attach(__instance);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Options tab could not be built (settings remain available in the .cfg file): " + e);
                }
            }
        }

        private sealed class Builder
        {
            public RectTransform List;
            public GameObject ToggleRow;
            public GameObject SliderRow;
            public GameObject TextRow;
            public int SliderValueTextIndex = -1;
            public readonly List<Action> Refreshers = new List<Action>();
        }

        private static void Attach(OptionsPanel panel)
        {
            if (panel.tabsContent == null || panel.tabsButtons == null || panel.tabsContent.Count == 0
                || panel.tabsContent.Count != panel.tabsButtons.Count)
            {
                Plugin.Log.LogWarning("Options panel has an unexpected shape; QoL-Craft tab skipped");
                return;
            }
            foreach (GameObject existing in panel.tabsContent)
            {
                if (existing != null && existing.name == ContentName)
                {
                    return;
                }
            }

            GameObject source = null;
            foreach (GameObject tab in panel.tabsContent)
            {
                if (tab == null || tab.GetComponentInChildren<ScrollRect>(true) == null)
                {
                    continue;
                }
                if (source == null)
                {
                    source = tab;
                }
                if (tab.name.IndexOf("Game", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    source = tab;
                    break;
                }
            }
            if (source == null)
            {
                Plugin.Log.LogWarning("No scrollable Options tab found to clone; QoL-Craft tab skipped");
                return;
            }

            // Clone under an inactive holder so no native OnEnable binder ever runs on our copies.
            var holder = new GameObject("QolCraftTemplates");
            holder.SetActive(false);
            holder.transform.SetParent(panel.transform, false);

            GameObject content = UnityEngine.Object.Instantiate(source, holder.transform, false);
            content.name = ContentName;
            ScrollRect scroll = content.GetComponentInChildren<ScrollRect>(true);
            var builder = new Builder { List = scroll.content };
            if (builder.List == null)
            {
                UnityEngine.Object.Destroy(holder);
                Plugin.Log.LogWarning("Cloned Options tab has no scroll content; QoL-Craft tab skipped");
                return;
            }

            FindTemplates(builder);
            StripNativeBehaviours(content);
            if (builder.ToggleRow != null)
            {
                builder.ToggleRow.transform.SetParent(holder.transform, false);
            }
            if (builder.SliderRow != null)
            {
                builder.SliderRow.transform.SetParent(holder.transform, false);
            }
            if (builder.TextRow != null)
            {
                builder.TextRow.transform.SetParent(holder.transform, false);
            }
            for (int i = builder.List.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(builder.List.GetChild(i).gameObject);
            }
            EnsureVerticalLayout(builder.List);

            TMP_Text status = AddText(builder, Plugin.StatusText(), true);
            ModConfig cfg = Plugin.Cfg;
            AddToggle(builder, "Quick Deposit (" + cfg.Hotkey.Value + ")", cfg.QuickDepositEnabled);
            AddSlider(builder, "Reach (m)", cfg.Reach, 1f, 100f);
            AddToggle(builder, "Require line of sight", cfg.RequireLineOfSight);
            AddToggle(builder, "Restock consumables to target", cfg.RestockEnabled);
            AddToggle(builder, "Pull from producers (water collectors, auto-crafters)", cfg.PullFromProducers);
            AddSlider(builder, "Target stock: Oxygen", cfg.TargetOxygen, 0, 10);
            AddSlider(builder, "Target stock: Water", cfg.TargetWater, 0, 10);
            AddSlider(builder, "Target stock: Food", cfg.TargetFood, 0, 10);
            AddSlider(builder, "Target stock: Purify", cfg.TargetPurify, 0, 10);
            AddToggle(builder, "Debug logging (scan counts + timings)", cfg.DebugLogging);
            AddText(builder, "Label a container " + cfg.PrivateTagText.Value + " (or just \"private\") to keep QoL-Craft out of it.", false);

            StatusUpdater updater = content.AddComponent<StatusUpdater>();
            updater.Status = status;
            updater.Refreshers = builder.Refreshers;

            content.transform.SetParent(source.transform.parent, false);
            content.SetActive(false);

            int index = panel.tabsContent.Count;
            GameObject button = BuildTabButton(panel, index);
            if (button == null)
            {
                UnityEngine.Object.Destroy(content);
                UnityEngine.Object.Destroy(holder);
                Plugin.Log.LogWarning("Options tab button could not be cloned; QoL-Craft tab skipped");
                return;
            }
            panel.tabsContent.Add(content);
            panel.tabsButtons.Add(button);
            Plugin.Log.LogInfo("Options → QoL-Craft tab attached (toggle row " + (builder.ToggleRow != null ? "ok" : "MISSING")
                + ", slider row " + (builder.SliderRow != null ? "ok" : "MISSING") + ")");
        }

        private static GameObject BuildTabButton(OptionsPanel panel, int index)
        {
            GameObject template = panel.tabsButtons[panel.tabsButtons.Count - 1];
            if (template == null || template.GetComponent<Selectable>() == null)
            {
                return null;
            }
            GameObject button = UnityEngine.Object.Instantiate(template, template.transform.parent, false);
            button.name = ButtonName;
            StripNativeBehaviours(button);
            SetAllTexts(button, Title);

            Button click = button.GetComponent<Button>();
            if (click == null)
            {
                UnityEngine.Object.Destroy(button);
                return null;
            }
            click.onClick = new Button.ButtonClickedEvent(); // drops the cloned persistent OnClickTab(<old index>)
            click.onClick.AddListener(() => panel.OnClickTab(index));
            click.interactable = true;

            // Without a layout group the clone sits on top of its template: continue the row manually.
            Transform parent = template.transform.parent;
            if (parent != null && parent.GetComponent<LayoutGroup>() == null && panel.tabsButtons.Count >= 2)
            {
                var last = template.transform as RectTransform;
                var previous = panel.tabsButtons[panel.tabsButtons.Count - 2].transform as RectTransform;
                var mine = button.transform as RectTransform;
                if (last != null && previous != null && mine != null)
                {
                    mine.anchoredPosition = last.anchoredPosition + (last.anchoredPosition - previous.anchoredPosition);
                }
            }
            button.transform.SetAsLastSibling();
            return button;
        }

        private static void FindTemplates(Builder builder)
        {
            foreach (Toggle toggle in builder.List.GetComponentsInChildren<Toggle>(true))
            {
                // TMP_Dropdown embeds a hidden template Toggle: cloning that turns a checkbox into a dropdown.
                if (toggle.GetComponentInParent<TMP_Dropdown>(true) != null || toggle.GetComponentInParent<Dropdown>(true) != null)
                {
                    continue;
                }
                builder.ToggleRow = RowOf(toggle, builder.List);
                break;
            }
            foreach (Slider slider in builder.List.GetComponentsInChildren<Slider>(true))
            {
                if (slider.GetComponentInParent<TMP_Dropdown>(true) != null || slider.GetComponentInParent<Scrollbar>(true) != null)
                {
                    continue;
                }
                builder.SliderRow = RowOf(slider, builder.List);
                break;
            }
            if (builder.SliderRow != null)
            {
                TMP_Text[] texts = builder.SliderRow.GetComponentsInChildren<TMP_Text>(true);
                UiSliderFloat helper = builder.SliderRow.GetComponentInChildren<UiSliderFloat>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    bool isValue = helper != null && helper.textValue != null
                        ? texts[i] == helper.textValue
                        : float.TryParse(texts[i].text, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
                            || float.TryParse(texts[i].text, NumberStyles.Float, CultureInfo.CurrentCulture, out _);
                    if (isValue)
                    {
                        builder.SliderValueTextIndex = i;
                        break;
                    }
                }
                if (builder.SliderValueTextIndex < 0 && texts.Length >= 2)
                {
                    builder.SliderValueTextIndex = texts.Length - 1;
                }
            }

            GameObject labelSource = builder.ToggleRow ?? builder.SliderRow ?? builder.List.gameObject;
            TMP_Text label = labelSource.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                builder.TextRow = UnityEngine.Object.Instantiate(label.gameObject, builder.List, false);
                builder.TextRow.name = "QolCraftText";
            }
        }

        /// <summary>The largest ancestor below the list that still contains exactly one control.</summary>
        private static GameObject RowOf(Selectable control, Transform list)
        {
            Transform row = control.transform;
            while (row.parent != null && row.parent != list && CountControls(row.parent) == 1)
            {
                row = row.parent;
            }
            return row.gameObject;
        }

        private static int CountControls(Transform root)
        {
            int count = 0;
            foreach (Selectable s in root.GetComponentsInChildren<Selectable>(true))
            {
                if (s is Scrollbar || s.GetComponentInParent<TMP_Dropdown>(true) != null && !(s is TMP_Dropdown))
                {
                    continue;
                }
                count++;
            }
            return count;
        }

        /// <summary>Removes native option binders, slider helpers and localisers from a clone.</summary>
        private static void StripNativeBehaviours(GameObject root)
        {
            foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null)
                {
                    continue;
                }
                Type type = behaviour.GetType();
                if (type.Namespace == "GameOptionsUtility" || behaviour is UiSliderFloat || behaviour is LocalizedText)
                {
                    UnityEngine.Object.DestroyImmediate(behaviour);
                }
            }
        }

        private static void EnsureVerticalLayout(RectTransform list)
        {
            if (list.GetComponent<LayoutGroup>() == null)
            {
                VerticalLayoutGroup layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.childControlHeight = false;
                layout.childControlWidth = false;
                layout.childForceExpandHeight = false;
                layout.childForceExpandWidth = false;
                layout.spacing = 12f;
                layout.padding = new RectOffset(20, 20, 20, 20);
                layout.childAlignment = TextAnchor.UpperLeft;
            }
            if (list.GetComponent<ContentSizeFitter>() == null)
            {
                list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
        }

        private static TMP_Text AddText(Builder builder, string text, bool header)
        {
            if (builder.TextRow == null)
            {
                return null;
            }
            GameObject row = UnityEngine.Object.Instantiate(builder.TextRow, builder.List, false);
            row.name = header ? "QolCraftStatus" : "QolCraftNote";
            TMP_Text label = row.GetComponent<TMP_Text>();
            label.text = text;
            label.raycastTarget = false;
            label.alignment = TextAlignmentOptions.TopLeft;
            if (header)
            {
                label.fontStyle = FontStyles.Bold;
            }
            LayoutElement element = row.GetComponent<LayoutElement>() ?? row.AddComponent<LayoutElement>();
            element.minHeight = header ? 110f : 60f;
            element.flexibleWidth = 1f;
            var rect = (RectTransform)row.transform;
            float width = Mathf.Max(rect.sizeDelta.x, 900f);
            rect.sizeDelta = new Vector2(width, header ? 110f : 60f);
            row.SetActive(true);
            return label;
        }

        private static void AddToggle(Builder builder, string title, ConfigEntry<bool> entry)
        {
            if (builder.ToggleRow == null)
            {
                return;
            }
            GameObject row = UnityEngine.Object.Instantiate(builder.ToggleRow, builder.List, false);
            row.name = "QolCraft " + entry.Definition.Key;
            Toggle toggle = row.GetComponentInChildren<Toggle>(true);
            toggle.onValueChanged = new Toggle.ToggleEvent(); // drop cloned persistent listeners
            toggle.group = null;
            toggle.SetIsOnWithoutNotify(entry.Value);
            toggle.onValueChanged.AddListener(value => entry.Value = value);
            SetAllTexts(row, title);
            row.SetActive(true);
            toggle.gameObject.SetActive(true);
            builder.Refreshers.Add(() => toggle.SetIsOnWithoutNotify(entry.Value));
        }

        private static void AddSlider(Builder builder, string title, ConfigEntry<int> entry, int min, int max)
        {
            AddSlider(builder, title, min, max, () => entry.Value, v => entry.Value = Mathf.RoundToInt(v));
        }

        private static void AddSlider(Builder builder, string title, ConfigEntry<float> entry, float min, float max)
        {
            AddSlider(builder, title, min, max, () => entry.Value, v => entry.Value = Mathf.Round(v));
        }

        private static void AddSlider(Builder builder, string title, float min, float max, Func<float> get, Action<float> set)
        {
            if (builder.SliderRow == null)
            {
                return;
            }
            GameObject row = UnityEngine.Object.Instantiate(builder.SliderRow, builder.List, false);
            row.name = "QolCraft " + title;
            Slider slider = row.GetComponentInChildren<Slider>(true);
            slider.onValueChanged = new Slider.SliderEvent();
            slider.wholeNumbers = true;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(get());

            // Both the title and the numeric readout must follow the handle.
            TMP_Text[] texts = row.GetComponentsInChildren<TMP_Text>(true);
            TMP_Text valueText = builder.SliderValueTextIndex >= 0 && builder.SliderValueTextIndex < texts.Length
                ? texts[builder.SliderValueTextIndex]
                : null;
            Action<float> show = value =>
            {
                string number = Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture);
                foreach (TMP_Text text in texts)
                {
                    if (text == valueText)
                    {
                        text.text = number;
                    }
                    else
                    {
                        text.text = valueText != null ? title : title + ": " + number;
                    }
                }
            };
            show(slider.value);
            slider.onValueChanged.AddListener(value =>
            {
                set(value);
                show(value);
            });
            row.SetActive(true);
            slider.gameObject.SetActive(true);
            builder.Refreshers.Add(() =>
            {
                slider.SetValueWithoutNotify(get());
                show(slider.value);
            });
        }

        private static void SetAllTexts(GameObject root, string text)
        {
            foreach (TMP_Text label in root.GetComponentsInChildren<TMP_Text>(true))
            {
                label.text = text;
            }
            foreach (Text label in root.GetComponentsInChildren<Text>(true))
            {
                label.text = text;
            }
        }

        /// <summary>Keeps the STATUS header live while the tab is visible (Options slows timeScale).</summary>
        internal sealed class StatusUpdater : MonoBehaviour
        {
            public TMP_Text Status;
            public List<Action> Refreshers;
            private float _next;

            private void OnEnable()
            {
                _next = 0f;
                if (Refreshers == null)
                {
                    return;
                }
                foreach (Action refresh in Refreshers)
                {
                    refresh();
                }
            }

            private void Update()
            {
                if (Status == null || Time.unscaledTime < _next)
                {
                    return;
                }
                _next = Time.unscaledTime + 0.5f;
                Status.text = Plugin.StatusText();
            }
        }
    }
}
