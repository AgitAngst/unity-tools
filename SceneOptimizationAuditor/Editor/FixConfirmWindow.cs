using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnityTools.SceneOptimization
{
    // Lists every change before it is applied; scene and asset changes are shown apart.
    public sealed class FixConfirmWindow : EditorWindow
    {
        List<AuditIssue> items;
        bool[] selected;
        Action<List<AuditIssue>> onApply;
        Vector2 scroll;
        // The smaller ⓘ variant for this dialog (3.4.0): session-only open state; the list and
        // its checkboxes are untouched, and nothing here hides an error behind an ⓘ.
        readonly HashSet<string> infoOpen = new HashSet<string>();
        [NonSerialized] GUIStyle wrapLabel;
        [NonSerialized] GUIStyle wrapMini;
        [NonSerialized] GUIStyle infoButtonStyle;

        public static void Show(List<AuditIssue> items, Action<List<AuditIssue>> onApply)
        {
            var window = CreateInstance<FixConfirmWindow>();
            window.items = items;
            window.selected = new bool[items.Count];
            for (int i = 0; i < items.Count; i++) window.selected[i] = true;
            window.onApply = onApply;
            window.titleContent = new GUIContent(Strings.Get("ui.fix.title"));
            window.minSize = new Vector2(520f, 340f);
            window.ShowUtility();
        }

        void OnGUI()
        {
            // After a domain reload the list is gone: there is nothing left to confirm.
            if (items == null || selected == null)
            {
                EditorPrefs.SetInt("UnityTools.SceneAudit.ReloadClosedWindow", 1);
                Close();
                return;
            }
            if (wrapLabel == null)
            {
                wrapLabel = new GUIStyle(EditorStyles.label) { wordWrap = true };
                wrapMini = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true };
                infoButtonStyle = new GUIStyle(EditorStyles.miniButton) { fontStyle = FontStyle.Bold, fontSize = 11 };
            }

            EditorGUILayout.LabelField(Strings.Get("ui.fix.intro"), wrapLabel);
            // No horizontal bar (3.4.0 fix): rows wrap inside the window width in both skins.
            scroll = EditorGUILayout.BeginScrollView(scroll, false, true);
            DrawGroup(Strings.Get("ui.fix.groupScene"), false);
            DrawGroup(Strings.Get("ui.fix.groupAssets"), true);
            EditorGUILayout.EndScrollView();

            int count = 0;
            foreach (var on in selected) if (on) count++;
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Strings.Get("ui.fix.cancel"), GUILayout.Width(120f))) Close();
            EditorGUI.BeginDisabledGroup(count == 0);
            if (GUILayout.Button(Strings.Format("ui.fix.apply", count), GUILayout.Width(140f)))
            {
                var chosen = new List<AuditIssue>();
                for (int i = 0; i < items.Count; i++) if (selected[i]) chosen.Add(items[i]);
                var callback = onApply;
                Close();
                if (callback != null) EditorApplication.delayCall += () => callback(chosen);
            }
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();
        }

        void DrawGroup(string title, bool assets)
        {
            bool any = false;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].fixTouchesAsset != assets) continue;
                if (!any)
                {
                    EditorGUILayout.Space();
                    // ⓘ directly beside the header text (3.4.0 fix round): a measured label
                    // rect, so the button neither drifts to the right edge nor widens the row.
                    var headRect = EditorGUILayout.GetControlRect(false, 18f, GUILayout.ExpandWidth(true));
                    float titleW = EditorStyles.boldLabel.CalcSize(new GUIContent(title)).x + 4f;
                    GUI.Label(new Rect(headRect.x, headRect.y, titleW, headRect.height), title, EditorStyles.boldLabel);
                    string infoId = assets ? "fix.assets" : "fix.scene";
                    bool open = infoOpen.Contains(infoId);
                    // Hand-rolled keyboard control (see AuditorWindow.Info): a real
                    // FocusType.Keyboard tab stop with mouse/Space/Return activation.
                    GUI.SetNextControlName("info." + infoId);
                    var btnRect = new Rect(headRect.x + titleW + 2f, headRect.y, 18f, 18f);
                    int ctrl = GUIUtility.GetControlID(FocusType.Keyboard, btnRect);
                    Event ce = Event.current;
                    bool cFocused = GUIUtility.keyboardControl == ctrl;
                    bool cHover = btnRect.Contains(ce.mousePosition);
                    var cContent = new GUIContent("i", Strings.Format("ui.info.more", title));
                    if (ce.type == EventType.Repaint)
                    {
                        infoButtonStyle.Draw(btnRect, cContent, cHover, GUIUtility.hotControl == ctrl, false, cFocused);
                        if (cHover) GUI.tooltip = cContent.tooltip;
                    }
                    if (ce.type == EventType.MouseDown && ce.button == 0 && cHover)
                    {
                        GUIUtility.keyboardControl = ctrl;
                        GUIUtility.hotControl = ctrl;
                        ce.Use();
                    }
                    else if (ce.type == EventType.MouseUp && GUIUtility.hotControl == ctrl)
                    {
                        GUIUtility.hotControl = 0;
                        if (cHover) { if (open) infoOpen.Remove(infoId); else infoOpen.Add(infoId); open = !open; ce.Use(); }
                    }
                    else if (cFocused && ce.type == EventType.KeyDown &&
                             (ce.keyCode == KeyCode.Space || ce.keyCode == KeyCode.Return || ce.keyCode == KeyCode.KeypadEnter))
                    {
                        if (open) infoOpen.Remove(infoId); else infoOpen.Add(infoId);
                        open = !open;
                        ce.Use();
                    }
                    if (open)
                        EditorGUILayout.LabelField(Strings.Get(assets ? "ui.fix.groupAssets.tip" : "ui.fix.groupScene.tip"), wrapMini);
                    any = true;
                }
                var issue = items[i];
                EditorGUILayout.BeginHorizontal();
                selected[i] = EditorGUILayout.Toggle(selected[i], GUILayout.Width(18f));
                EditorGUILayout.BeginVertical();
                EditorGUILayout.LabelField(issue.FixDescription, wrapLabel);
                var location = issue.Location;
                if (AutoFixer.BecomesOverride(issue)) location += "  ·  " + Strings.Get("ui.fix.override");
                EditorGUILayout.LabelField(location, wrapMini);
                EditorGUILayout.EndVertical();
                EditorGUILayout.EndHorizontal();
            }
        }
    }
}
