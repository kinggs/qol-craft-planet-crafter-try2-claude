using SpaceCraft;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QolCraft.Engine
{
    internal static class Ui
    {
        /// <summary>True while any text field owns keyboard focus (chat, rename, save name ...).</summary>
        public static bool TextInputFocused()
        {
            EventSystem es = EventSystem.current;
            GameObject selected = es != null ? es.currentSelectedGameObject : null;
            if (selected == null)
            {
                return false;
            }
            TMP_InputField tmp = selected.GetComponent<TMP_InputField>();
            if (tmp != null && tmp.isFocused)
            {
                return true;
            }
            InputField legacy = selected.GetComponent<InputField>();
            return legacy != null && legacy.isFocused;
        }

        /// <summary>One native side notification; falls back to the HUD hover line.</summary>
        public static void Toast(string text)
        {
            string line = "QoL-Craft: " + text;
            try
            {
                DisplayersHandler displayers = Managers.GetManager<DisplayersHandler>();
                InformationsDisplayer info = displayers != null ? displayers.GetInformationsDisplayer() : null;
                if (info != null)
                {
                    info.AddInformation(5f, line, DataConfig.UiInformationsType.Tutorial);
                    return;
                }
                BaseHudHandler hud = Managers.GetManager<BaseHudHandler>();
                if (hud != null)
                {
                    hud.DisplayCursorText(string.Empty, 5f, line, string.Empty, true);
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning("Toast failed (" + e.Message + "): " + line);
            }
        }

        public static string GroupName(int groupHash)
        {
            Group group = GroupsHandler.GetGroupFromHash(groupHash);
            return group != null ? Readable.GetGroupName(group) : null;
        }
    }
}
