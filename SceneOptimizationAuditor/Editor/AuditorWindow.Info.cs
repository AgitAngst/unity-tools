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

        // Test capture (keyboard functional test, reports/polish-keyboard-live.md): the exact
        // rects as drawn on Repaint, so SendEvent clicks target the real controls instead of
        // guessed coordinates. Internal only; the functional test reads them by reflection.
        internal static Rect[] TestCardRects = new Rect[3];
        internal static int[] TestCardIds = new int[3];
        internal static Rect TestInfoRect;
        internal static string TestInfoName;
        internal static Rect TestSearchRect;
        internal static Rect TestSaveRect;
        internal static Rect TestBudgetWarnRect;
        // Screen-space captures for the scroll-view budget field and the pinned Save button:
        // GUIToScreenPoint accounts for every clip (scroll view, bar area), and the GUI origin
        // captured on Repaint converts back to window GUI coordinates for SendEvent exactly.
        internal static Vector2 TestGuiOriginScreen;
        internal static Vector2 TestBudgetWarnScreen;
        internal static Vector2 TestSaveScreen;
        internal static string TestBudgetWarnText = "";
        internal static bool TestBudgetWarnFocused;
        internal static int TestBudgetWarnKb;
        internal static string TestFocusedName = "";

        // A hand-rolled keyboard-focusable button (judge round): GUI.Button/GUI.Toggle register
        // as passive controls in this editor — a click does not reliably take keyboard focus
        // and Tab/Space/Enter cannot be relied on. GetControlID(FocusType.Keyboard) makes the
        // control a real tab stop; mouse and Space/Return activation are handled here, and the
        // style is drawn with the focus flag so the focused button is visible.
        bool InfoButton(Rect rect, string id, string paramText)
        {
            bool open = InfoIsOpen(id);
            string name = "info." + id;
            GUI.SetNextControlName(name);
            int ctrl = GUIUtility.GetControlID(FocusType.Keyboard, rect);
            Event e = Event.current;
            bool focused = GUIUtility.keyboardControl == ctrl;
            bool hover = rect.Contains(e.mousePosition);
            if (e.type == EventType.Repaint)
            {
                InfoButtonStyle.Draw(rect, InfoContent(paramText), hover, GUIUtility.hotControl == ctrl, false, focused);
                if (hover) GUI.tooltip = InfoContent(paramText).tooltip;
                TestInfoRect = rect;
                TestInfoName = name;
            }
            if (e.type == EventType.MouseDown && e.button == 0 && hover)
            {
                GUIUtility.keyboardControl = ctrl;
                GUIUtility.hotControl = ctrl;
                e.Use();
            }
            else if (e.type == EventType.MouseUp && GUIUtility.hotControl == ctrl)
            {
                GUIUtility.hotControl = 0;
                if (hover) { open = InfoToggle(id); e.Use(); }
            }
            else if (focused && e.type == EventType.KeyDown &&
                     (e.keyCode == KeyCode.Space || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                open = InfoToggle(id);
                e.Use();
            }
            return open;
        }

        // In a horizontal row: returns the open state after this press. The control name is
        // stable across layout changes (a neighbouring ⓘ opening must not move keyboard focus),
        // and the tooltip carries the accessible name «Подробнее: <parameter>».
        bool InfoButton(string id, string paramText)
        {
            var rect = GUILayoutUtility.GetRect(18f, 18f, GUILayout.Width(18f), GUILayout.Height(18f));
            return InfoButton(rect, id, paramText);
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
