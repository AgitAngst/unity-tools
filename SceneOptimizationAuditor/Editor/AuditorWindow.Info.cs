using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnityTools.SceneOptimization
{
    public sealed partial class AuditorWindow
    {
        // ---- info buttons (3.4.0) ----
        // One ⓘ helper for every tab: an 18 px miniButton beside a short label. Pressing it
        // toggles the explanation under the row (the same texts as the tooltips); pressing again
        // hides it. The value of the setting it sits beside never changes, and the open state
        // lives only in this window session — nothing is written per project. Errors and things
        // that need attention stay visible in place, never behind an ⓘ.

        [NonSerialized] HashSet<string> infoOpen;

        bool InfoIsOpen(string id)
        {
            if (infoOpen == null) infoOpen = new HashSet<string>();
            return infoOpen.Contains(id);
        }

        bool InfoToggle(string id)
        {
            if (infoOpen == null) infoOpen = new HashSet<string>();
            if (infoOpen.Contains(id)) { infoOpen.Remove(id); return false; }
            infoOpen.Add(id);
            return true;
        }

        // The editor font has no circled-i glyph (it drew a box), so the button carries a bold
        // "i"; the accessible name still says what it explains.
        [NonSerialized] GUIStyle infoButtonStyle;

        GUIContent InfoContent(string paramText)
        {
            return new GUIContent("i", Strings.Format("ui.info.more", paramText));
        }

        GUIStyle InfoButtonStyle
        {
            get
            {
                if (infoButtonStyle == null)
                    infoButtonStyle = new GUIStyle(EditorStyles.miniButton) { fontStyle = FontStyle.Bold, fontSize = 11 };
                return infoButtonStyle;
            }
        }

        // In a horizontal row: returns the open state after this press. The control name is
        // stable across layout changes (a neighbouring ⓘ opening must not move keyboard focus),
        // and the tooltip carries the accessible name «Подробнее: <parameter>».
        bool InfoButton(string id, string paramText)
        {
            bool open = InfoIsOpen(id);
            GUI.SetNextControlName("info." + id);
            if (GUILayout.Button(InfoContent(paramText), InfoButtonStyle, GUILayout.Width(18f), GUILayout.Height(18f)))
                open = InfoToggle(id);
            return open;
        }

        // In a rect-drawn row (budgets fields): same button on an explicit rect.
        bool InfoButton(Rect rect, string id, string paramText)
        {
            bool open = InfoIsOpen(id);
            GUI.SetNextControlName("info." + id);
            if (GUI.Button(rect, InfoContent(paramText), InfoButtonStyle))
                open = InfoToggle(id);
            return open;
        }

        // Like InfoText, for a composed text (a summary's parts) instead of a Strings key.
        void InfoLabel(string id, string text)
        {
            if (!InfoIsOpen(id) || string.IsNullOrEmpty(text)) return;
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            GUILayout.Label(text, wrapMini);
            GUILayout.Space(8f);
            EditorGUILayout.EndHorizontal();
        }

        // The explanation under the row, shown only while its ⓘ is open.
        void InfoText(string id, string textKey)
        {
            if (!InfoIsOpen(id)) return;
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            GUILayout.Label(Strings.Get(textKey), wrapMini);
            GUILayout.Space(8f);
            EditorGUILayout.EndHorizontal();
        }
    }
}
