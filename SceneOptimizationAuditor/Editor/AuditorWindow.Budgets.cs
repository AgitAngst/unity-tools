using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UnityTools.SceneOptimization
{
    public sealed partial class AuditorWindow
    {
        // ---- budgets ----

        void DrawBudgetBars(bool full)
        {
            if (result == null) return;
            var b = result.budgets;
            var f = result.frame;
            // A folder is checked in a hidden scene: no frame and no scene totals, texture memory only.
            bool folder = result.scope == ScopeKind.Folder;
            EditorGUILayout.BeginVertical();
            // Triangles and draw calls per frame at the worst viewpoints, against the budgets per frame (2.8.0); the whole
            // scene, which is no frame, only in the line under the bars.
            if (!folder && f != null)
            {
                BudgetBar(Strings.Get("ui.budget.frameTris"), f.tris, b.sceneTrisWarning, b.sceneTrisCritical, "");
                BudgetBar(Strings.Get("ui.budget.frameDrawCalls"), f.drawCalls, b.drawCallsWarning, b.drawCallsCritical, "");
            }
            else if (!folder)
            {
                EmptyBar(Strings.Get("ui.budget.frameTris"));
                EmptyBar(Strings.Get("ui.budget.frameDrawCalls"));
            }
            BudgetBar(Strings.Get("ui.budget.texMem"), result.textureMemoryMB, b.textureMemoryWarningMB, b.textureMemoryCriticalMB, Strings.Get("ui.mb"));
            EditorGUILayout.EndVertical();
            if (!folder) DrawFrameLine();
            if (!full) return;
            GUILayout.Space(4f);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            GUILayout.Label(Strings.Get("ui.budget.note"), hint);
            GUILayout.Space(8f);
            EditorGUILayout.EndHorizontal();
        }

        void BudgetBar(string label, double value, double warning, double critical, string unit)
        {
            var rect = Padded(EditorGUILayout.GetControlRect(false, 18f));
            float labelWidth = Mathf.Min(LabelColumn, rect.width * 0.35f);
            var bar = new Rect(rect.x + labelWidth, rect.y + 2f, rect.width - labelWidth, rect.height - 4f);
            GUI.Label(new Rect(rect.x, rect.y, labelWidth, rect.height), label);
            float fill = critical > 0 ? Mathf.Clamp01((float)(value / critical)) : 0f;
            float filled = Mathf.Round(bar.width * fill);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, EditorGUIUtility.isProSkin ? new Color(0.18f, 0.18f, 0.18f) : new Color(0.78f, 0.78f, 0.78f));
                var color = value > critical ? CriticalColor : value > warning ? WarningColor : OkColor;
                EditorGUI.DrawRect(new Rect(bar.x, bar.y, filled, bar.height), color);
                float mark = critical > 0 ? Mathf.Clamp01((float)(warning / critical)) : 0f;
                EditorGUI.DrawRect(new Rect(bar.x + bar.width * mark, bar.y, 1f, bar.height), new Color(0f, 0f, 0f, 0.5f));
            }
            // The figures change colour at the edge of the fill: near black over it, the skin's text colour after it.
            var text = new GUIContent(Strings.Format("ui.budget.value", FormatNumber(value) + unit, FormatNumber(warning) + unit));
            GUI.BeginClip(new Rect(bar.x, bar.y, filled, bar.height));
            GUI.Label(new Rect(0f, 0f, bar.width, bar.height), text, onFill);
            GUI.EndClip();
            GUI.BeginClip(new Rect(bar.x + filled, bar.y, bar.width - filled, bar.height));
            GUI.Label(new Rect(-filled, 0f, bar.width, bar.height), text, centeredMini);
            GUI.EndClip();
            GUI.Label(bar, new GUIContent("", Strings.Get("ui.budget.tip")), GUIStyle.none);
        }

        // A frame bar without viewpoints: the track only, "no viewpoints" in the middle.
        void EmptyBar(string label)
        {
            var rect = Padded(EditorGUILayout.GetControlRect(false, 18f));
            float labelWidth = Mathf.Min(LabelColumn, rect.width * 0.35f);
            var bar = new Rect(rect.x + labelWidth, rect.y + 2f, rect.width - labelWidth, rect.height - 4f);
            GUI.Label(new Rect(rect.x, rect.y, labelWidth, rect.height), label);
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(bar, EditorGUIUtility.isProSkin ? new Color(0.18f, 0.18f, 0.18f) : new Color(0.78f, 0.78f, 0.78f));
            GUI.Label(bar, new GUIContent(Strings.Get("ui.budget.noPoints"), Strings.Get("ui.budget.place.tip")), centeredMini);
        }

        // Which viewpoints are the worst and the whole scene for reference; without viewpoints a way to place them.
        void DrawFrameLine()
        {
            var f = result.frame;
            var text = f != null
                ? Strings.Format("ui.budget.frame.line", f.drawCallsPoint, f.trisPoint, f.points, FormatNumber(result.sceneTris), FormatNumber(result.drawCallEstimate))
                : Strings.Format("ui.budget.frame.none", FormatNumber(result.sceneTris), FormatNumber(result.drawCallEstimate));
            GUILayout.Space(2f);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            GUILayout.Label(text, wrapMini);
            if (f == null && GUILayout.Button(new GUIContent(Strings.Get("ui.budget.place"), Strings.Get("ui.budget.place.tip")), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                tab = TabViewpoints;
                OnTabChanged();
            }
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(8f);
            EditorGUILayout.EndHorizontal();
        }

        bool budgetsUnsavedNow;

        // One label column for the overview bars and the threshold table (3.4.0): at most
        // LabelColumn, at most 35% of the width — the two verticals now agree at every width.
        static float BudgetColumn(float width)
        {
            return Mathf.Min(LabelColumn, width * 0.35f);
        }

        // The tab body scrolls; the bar with the unsaved notice, Defaults and Save is pinned at
        // the bottom of the tab area (3.4.0), like the window run bar under it.
        [NonSerialized] float budgetsTopY = 86f;

        // Explicit budget drafts (keyboard fix): a plain TextField per threshold, its text kept
        // in a separate buffer keyed by control name. Typing only ever changes the buffer, never
        // the model; a draft is parsed, clamped and written to the model on Enter, on focus
        // loss (detected at the top of the next body pass, before the pinned bar can activate),
        // and explicitly before Save. Escape cancels the draft back to the model text.
        [NonSerialized] readonly Dictionary<string, string> budgetDrafts = new Dictionary<string, string>();
        [NonSerialized] string budgetFocusedKey = "";

        string BudgetShownText(string name, string modelText)
        {
            string draft;
            return budgetDrafts.TryGetValue(name, out draft) ? draft : modelText;
        }

        string DraftTextField(Rect rect, string name, string modelText)
        {
            var e = Event.current;
            if (GUI.GetNameOfFocusedControl() == name && e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    BudgetCommitDraft(name);
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    budgetDrafts.Remove(name);
                    if (budgetFocusedKey == name) budgetFocusedKey = "";
                    e.Use();
                }
            }
            string shown = BudgetShownText(name, modelText);
            GUI.SetNextControlName(name);
            // GUI.TextField, not EditorGUI.TextField: the editor variant does not apply synthetic
            // and some real key events to its TextEditor in this window (measured: the event
            // reaches the focused field, the returned text stays unchanged), while GUI.TextField
            // edits normally. EditorStyles.textField keeps the editor look.
            string edited = GUI.TextField(rect, shown, EditorStyles.textField);
            if (edited != shown)
            {
                budgetDrafts[name] = edited;
                budgetFocusedKey = name;
            }
            if (e.type == EventType.Repaint && GUI.GetNameOfFocusedControl() == name)
                budgetFocusedKey = name;
            return edited;
        }

        void BudgetCommitFocusedIfLost()
        {
            if (budgetFocusedKey.Length == 0) return;
            if (GUI.GetNameOfFocusedControl() != budgetFocusedKey)
                BudgetCommitDraft(budgetFocusedKey);
        }

        void BudgetCommitAllDrafts()
        {
            // Warnings before criticals, so the critical >= warning clamp sees the new warning.
            var keys = new List<string>(budgetDrafts.Keys);
            keys.Sort((a, b) =>
            {
                bool aw = a.EndsWith(".warn"), bw = b.EndsWith(".warn");
                return aw == bw ? string.CompareOrdinal(a, b) : aw ? -1 : 1;
            });
            foreach (var key in keys) BudgetCommitDraft(key);
        }

        void BudgetClearDrafts()
        {
            budgetDrafts.Clear();
            budgetFocusedKey = "";
        }

        static bool TryParseInt(string text, out int value)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        static bool TryParseFloat(string text, out float value)
        {
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)) return true;
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        void BudgetCommitDraft(string name)
        {
            string text;
            if (!budgetDrafts.TryGetValue(name, out text)) return;
            budgetDrafts.Remove(name);
            if (budgetFocusedKey == name) budgetFocusedKey = "";
            const string p = "budget.";
            if (!name.StartsWith(p)) return;
            var key = name.Substring(p.Length);
            int iv;
            float fv;
            switch (key)
            {
                case "ui.b.drawCalls.warn": if (TryParseInt(text, out iv)) budgets.drawCallsWarning = Mathf.Max(0, iv); break;
                case "ui.b.drawCalls.crit": if (TryParseInt(text, out iv)) budgets.drawCallsCritical = Mathf.Max(budgets.drawCallsWarning, iv); break;
                case "ui.b.sceneTris.warn": if (TryParseInt(text, out iv)) budgets.sceneTrisWarning = Mathf.Max(0, iv); break;
                case "ui.b.sceneTris.crit": if (TryParseInt(text, out iv)) budgets.sceneTrisCritical = Mathf.Max(budgets.sceneTrisWarning, iv); break;
                case "ui.b.objectTris.warn": if (TryParseInt(text, out iv)) budgets.objectTrisWarning = Mathf.Max(0, iv); break;
                case "ui.b.objectTris.crit": if (TryParseInt(text, out iv)) budgets.objectTrisCritical = Mathf.Max(budgets.objectTrisWarning, iv); break;
                case "ui.b.texMem.warn": if (TryParseInt(text, out iv)) budgets.textureMemoryWarningMB = Mathf.Max(0, iv); break;
                case "ui.b.texMem.crit": if (TryParseInt(text, out iv)) budgets.textureMemoryCriticalMB = Mathf.Max(budgets.textureMemoryWarningMB, iv); break;
                case "ui.b.texSize.warn": if (TryParseInt(text, out iv)) budgets.textureSizeWarning = Mathf.Max(0, iv); break;
                case "ui.b.texSize.crit": if (TryParseInt(text, out iv)) budgets.textureSizeCritical = Mathf.Max(budgets.textureSizeWarning, iv); break;
                case "ui.b.shadowLights.warn": if (TryParseInt(text, out iv)) budgets.shadowLightsWarning = Mathf.Max(0, iv); break;
                case "ui.b.shadowLights.crit": if (TryParseInt(text, out iv)) budgets.shadowLightsCritical = Mathf.Max(budgets.shadowLightsWarning, iv); break;
                case "ui.b.frameTime.warn": if (TryParseFloat(text, out fv)) budgets.frameTimeWarningMs = Mathf.Max(0f, fv); break;
                case "ui.b.frameTime.crit": if (TryParseFloat(text, out fv)) budgets.frameTimeCriticalMs = Mathf.Max(budgets.frameTimeWarningMs, fv); break;
                case "ui.b.transparent.warn": if (TryParseInt(text, out iv)) budgets.transparentWarningPercent = Mathf.Max(0, iv); break;
                case "ui.b.transparent.crit": if (TryParseInt(text, out iv)) budgets.transparentCriticalPercent = Mathf.Max(budgets.transparentWarningPercent, iv); break;
                case "ui.b.lightmapMem.warn": if (TryParseInt(text, out iv)) budgets.lightmapMemoryWarningMB = Mathf.Max(0, iv); break;
                case "ui.b.lightmapMem.crit": if (TryParseInt(text, out iv)) budgets.lightmapMemoryCriticalMB = Mathf.Max(budgets.lightmapMemoryWarningMB, iv); break;
                case "ui.b.animators.warn": if (TryParseInt(text, out iv)) budgets.animatorsWarning = Mathf.Max(0, iv); break;
                case "ui.b.skinnedTris.warn": if (TryParseInt(text, out iv)) budgets.skinnedTrisWarning = Mathf.Max(0, iv); break;
                case "ui.b.audioSources.warn": if (TryParseInt(text, out iv)) budgets.audioSourcesWarning = Mathf.Max(0, iv); break;
                case "ui.b.colliderTris.warn": if (TryParseInt(text, out iv)) budgets.colliderTrisInfo = Mathf.Max(0, iv); break;
                case "scale":
                    if (TryParseInt(text, out iv) && iv != budgets.renderScale)
                        budgets.ApplyHeadset(budgets.targetHeadset, budgets.refreshRate, iv);
                    break;
            }
        }

        void DrawBudgetsTab()
        {
            // The body scrolls in the flow under the toolbar/tabs; the bar is pinned at the
            // bottom of the tab area (3.4.0). The body's top offset is measured on Repaint
            // passes only (GetLastRect is unreliable on Layout) and reused on Layout passes.
            if (Event.current.type == EventType.Repaint)
                budgetsTopY = GUILayoutUtility.GetLastRect().yMax + 4f;
            float areaH = Mathf.Max(0f, position.height - RunBarActualHeight);
            const float barH = 40f;
            float bodyH = Mathf.Max(60f, areaH - budgetsTopY - barH);
            // Body and bar are explicit areas under the toolbar/tabs flow (3.4.0); the bar's
            // solid underlay covers any row the scroll view paints past its rect.
            GUILayout.BeginArea(new Rect(0f, budgetsTopY, position.width, bodyH));
            pageScroll = EditorGUILayout.BeginScrollView(pageScroll);
            DrawBudgetsBody();
            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();

            var bar = new Rect(0f, areaH - barH, position.width, barH);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, EditorGUIUtility.isProSkin ? new Color(0.235f, 0.235f, 0.235f, 1f) : new Color(0.796f, 0.796f, 0.796f, 1f));
                EditorStyles.toolbar.Draw(bar, false, false, false, false);
                EditorGUI.DrawRect(new Rect(bar.x, bar.y, bar.width, 1f), BarLine);
            }
            GUILayout.BeginArea(bar);
            GUILayout.Space(8f);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            if (budgetsUnsavedNow)
                GUILayout.Label(new GUIContent(Strings.Get("ui.budgets.unsaved"), Strings.Get("ui.budgets.unsaved.note")), EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            bool resetClicked = BarButton("budget.reset", new GUIContent(Strings.Get("ui.budgets.reset"), Strings.Get("ui.budgets.reset.tip")), 130f);
            bool saveClicked = BarButton("budget.save", new GUIContent(Strings.Get("ui.budgets.save")), 130f);
            if (resetClicked)
            {
                budgets = VRBudgets.DefaultsFor(budgets.targetGpu, budgets.targetHeadset, budgets.refreshRate, budgets.renderScale);
                BudgetClearDrafts();
            }
            if (saveClicked)
            {
                BudgetCommitAllDrafts();
                bool saved;
                try { saved = budgets.Save(); }
                catch (System.Exception e)
                {
                    saved = false;
                    Debug.LogError("[SceneAudit] Could not save budgets: " + e.Message);
                }
                if (saved)
                {
                    budgetsSavedJson = JsonUtility.ToJson(budgets, true);
                    budgetsKeptJson = budgetsSavedJson;
                    budgetsKeptUnsaved = false;
                    budgetsUnsavedNow = false;
                }
                else
                {
                    EditorUtility.DisplayDialog(Strings.Get("ui.budgets"),
                        Strings.Format("ui.budgets.saveError", VRBudgets.FilePath), Strings.Get("ui.fix.ok"));
                }
            }
            GUILayout.Space(8f);
            EditorGUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // Hand-rolled keyboard button for the pinned bar (judge round): takes keyboard focus on
        // MouseDown, activates on MouseUp inside, and also on Space/Return when focused. Budget
        // drafts are committed explicitly before Save (BudgetCommitAllDrafts), so activation
        // never depends on focus quirks of the fields above.
        bool BarButton(string name, GUIContent content, float width)
        {
            var rect = GUILayoutUtility.GetRect(width, 24f, GUILayout.Width(width), GUILayout.Height(24f));
            GUI.SetNextControlName(name);
            int ctrl = GUIUtility.GetControlID(FocusType.Keyboard, rect);
            Event e = Event.current;
            bool focused = GUIUtility.keyboardControl == ctrl;
            bool hover = rect.Contains(e.mousePosition);
            if (e.type == EventType.Repaint)
            {
                GUI.skin.button.Draw(rect, content, hover, GUIUtility.hotControl == ctrl, false, focused);
                if (name == "budget.save")
                {
                    var lr = GUILayoutUtility.GetLastRect();
                    TestSaveRect = new Rect(rect.x, rect.y, rect.width, rect.height);
                    TestSaveScreen = GUIUtility.GUIToScreenPoint(rect.center);
                }
            }
            bool clicked = false;
            if (e.type == EventType.MouseDown && e.button == 0 && hover)
            {
                GUIUtility.keyboardControl = ctrl;
                GUIUtility.hotControl = ctrl;
                e.Use();
            }
            else if (e.type == EventType.MouseUp && GUIUtility.hotControl == ctrl)
            {
                GUIUtility.hotControl = 0;
                if (hover) { clicked = true; e.Use(); }
            }
            else if (focused && e.type == EventType.KeyDown &&
                     (e.keyCode == KeyCode.Space || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                clicked = true;
                e.Use();
            }
            return clicked;
        }

        void DrawBudgetsBody()
        {
            // A draft whose field lost focus since the last pass (click on Save/Reset, Tab,
            // another field) commits here, before any field or the pinned bar draws again.
            BudgetCommitFocusedIfLost();
            // Corrections named on load and the unsaved mark (3.3.0); edits are kept in the window
            // state so a script reload brings them back still marked unsaved. The unsaved notice
            // itself moved to the pinned bar under the body (3.4.0).
            // Load corrections stay visible until the next successful Save (Save revalidates and
            // clears them) — clearing them here would erase the text within the same OnGUI pass.
            if (budgets.loadCorrections != null && budgets.loadCorrections.Count > 0)
                GUILayout.Label(Strings.Format("ui.budgets.corrected", string.Join(", ", budgets.loadCorrections.ToArray())), wrapMini);
            bool unsavedNow = budgetsSavedJson.Length > 0 && JsonUtility.ToJson(budgets, true) != budgetsSavedJson;
            budgetsUnsavedNow = unsavedNow;
            budgets.editsUnsaved = unsavedNow;
            budgetsKeptUnsaved = unsavedNow;
            if (unsavedNow) budgetsKeptJson = JsonUtility.ToJson(budgets, true);
            if (result != null)
            {
                SectionTitle(Strings.Get("ui.budgetOverview"));
                DrawBudgetBars(true);
                GUILayout.Space(10f);
            }
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            GUILayout.Label(Strings.Get("ui.budgets"), EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
            InfoButton("budgets.thresholds", Strings.Get("ui.budgets"));
            EditorGUILayout.EndHorizontal();
            InfoText("budgets.thresholds", "ui.budgets.tip");
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            EditorGUILayout.BeginVertical();
            DrawGpuRow();
            DrawHeadsetRows();
            var head = EditorGUILayout.GetControlRect();
            float labelCol = BudgetColumn(head.width);
            float column = (head.width - labelCol) / 2f;
            GUI.Label(new Rect(head.x + labelCol, head.y, column, head.height), Strings.Get("ui.budgets.warning"), EditorStyles.miniBoldLabel);
            GUI.Label(new Rect(head.x + labelCol + column, head.y, column, head.height), Strings.Get("ui.budgets.critical"), EditorStyles.miniBoldLabel);

            IntPair("ui.b.drawCalls", ref budgets.drawCallsWarning, ref budgets.drawCallsCritical);
            IntPair("ui.b.sceneTris", ref budgets.sceneTrisWarning, ref budgets.sceneTrisCritical);
            IntPair("ui.b.objectTris", ref budgets.objectTrisWarning, ref budgets.objectTrisCritical);
            IntPair("ui.b.texMem", ref budgets.textureMemoryWarningMB, ref budgets.textureMemoryCriticalMB);
            IntPair("ui.b.texSize", ref budgets.textureSizeWarning, ref budgets.textureSizeCritical);
            IntPair("ui.b.shadowLights", ref budgets.shadowLightsWarning, ref budgets.shadowLightsCritical);
            FloatPair("ui.b.frameTime", ref budgets.frameTimeWarningMs, ref budgets.frameTimeCriticalMs);
            IntPair("ui.b.transparent", ref budgets.transparentWarningPercent, ref budgets.transparentCriticalPercent);
            IntPair("ui.b.lightmapMem", ref budgets.lightmapMemoryWarningMB, ref budgets.lightmapMemoryCriticalMB);
            IntSingle("ui.b.animators", ref budgets.animatorsWarning);
            IntSingle("ui.b.skinnedTris", ref budgets.skinnedTrisWarning);
            IntSingle("ui.b.audioSources", ref budgets.audioSourcesWarning);
            IntSingle("ui.b.colliderTris", ref budgets.colliderTrisInfo);

            GUILayout.Space(4f);
            GUILayout.Label(VRBudgets.FileExists ? Strings.Format("ui.budgets.file", VRBudgets.FilePath) : Strings.Get("ui.budgets.defaults.note"), wrapMini);
            GUILayout.Label(Strings.Get("ui.budgets.rerun"), wrapMini);
            EditorGUILayout.EndVertical();
            GUILayout.Space(8f);
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(10f);
            DrawAcceptedSection();
        }

        // Target GPU: picking one fills triangles and texture memory with its starting values; the other thresholds
        // are the same for every GPU.
        void DrawGpuRow()
        {
            var rect = EditorGUILayout.GetControlRect();
            float col = BudgetColumn(rect.width);
            EditorGUI.LabelField(new Rect(rect.x, rect.y, col - 22f, rect.height), new GUIContent(Strings.Get("ui.gpu"), Strings.Get("ui.gpu.tip")));
            InfoButton(new Rect(rect.x + col - 22f, rect.y + 1f, 18f, 18f), "budgets.gpu", Strings.Get("ui.gpu"));
            var options = VRBudgets.Gpus.Select(g => Strings.Format("ui.gpu.item", g.name, g.memoryGB)).ToArray();
            int index = System.Array.FindIndex(VRBudgets.Gpus, g => g.id == budgets.targetGpu);
            float width = Mathf.Min(220f, rect.width - col);
            GUI.SetNextControlName("budget.gpu");
            int chosen = EditorGUI.Popup(new Rect(rect.x + col, rect.y, width, rect.height), index, options);
            if (chosen != index && chosen >= 0) budgets.ApplyGpu(VRBudgets.Gpus[chosen].id);
            if (budgets.IsCustom)
                GUI.Label(new Rect(rect.x + col + width + 8f, rect.y, rect.width - col - width - 8f, rect.height),
                    new GUIContent(Strings.Get("ui.gpu.custom"), Strings.Get("ui.gpu.custom.tip")), EditorStyles.miniLabel);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(col);
            GUILayout.Label(Strings.Get("ui.gpu.note"), wrapMini);
            EditorGUILayout.EndHorizontal();
            InfoText("budgets.gpu", "ui.gpu.tip");
            GUILayout.Space(4f);
        }

        // Headset, refresh rate and SteamVR percent; changing any fills the frame time and the transparent share.
        void DrawHeadsetRows()
        {
            var h = budgets.Headset;
            float width = 0f;
            var rect = EditorGUILayout.GetControlRect();
            float col = BudgetColumn(rect.width);
            EditorGUI.LabelField(new Rect(rect.x, rect.y, col - 22f, rect.height), new GUIContent(Strings.Get("ui.hs"), Strings.Get("ui.hs.tip")));
            InfoButton(new Rect(rect.x + col - 22f, rect.y + 1f, 18f, 18f), "budgets.headset", Strings.Get("ui.hs"));
            width = Mathf.Min(220f, rect.width - col);
            int index = System.Array.FindIndex(VRBudgets.Headsets, x => x.id == h.id);
            GUI.SetNextControlName("budget.headset");
            int chosen = EditorGUI.Popup(new Rect(rect.x + col, rect.y, width, rect.height), index, VRBudgets.Headsets.Select(x => x.name).ToArray());
            if (chosen != index && chosen >= 0)
            {
                var next = VRBudgets.Headsets[chosen];
                budgets.ApplyHeadset(next.id, budgets.refreshRate, budgets.renderScale);
            }
            if (budgets.HeadsetCustom)
                GUI.Label(new Rect(rect.x + col + width + 8f, rect.y, rect.width - col - width - 8f, rect.height),
                    new GUIContent(Strings.Get("ui.gpu.custom"), Strings.Get("ui.hs.custom.tip")), EditorStyles.miniLabel);
            InfoText("budgets.headset", "ui.hs.tip");

            h = budgets.Headset;
            rect = EditorGUILayout.GetControlRect();
            EditorGUI.LabelField(new Rect(rect.x, rect.y, col - 22f, rect.height), new GUIContent(Strings.Get("ui.hs.rate"), Strings.Get("ui.hs.rate.tip")));
            InfoButton(new Rect(rect.x + col - 22f, rect.y + 1f, 18f, 18f), "budgets.rate", Strings.Get("ui.hs.rate"));
            int rateIndex = System.Array.IndexOf(h.rates, budgets.refreshRate);
            EditorGUI.BeginDisabledGroup(h.rates.Length < 2);
            GUI.SetNextControlName("budget.rate");
            int rate = EditorGUI.Popup(new Rect(rect.x + col, rect.y, width, rect.height), rateIndex,
                h.rates.Select(r => Strings.Format("ui.hs.hz", r)).ToArray());
            EditorGUI.EndDisabledGroup();
            if (rate != rateIndex && rate >= 0) budgets.ApplyHeadset(h.id, h.rates[rate], budgets.renderScale);
            InfoText("budgets.rate", "ui.hs.rate.tip");

            rect = EditorGUILayout.GetControlRect();
            EditorGUI.LabelField(new Rect(rect.x, rect.y, col - 22f, rect.height), new GUIContent(Strings.Get("ui.hs.scale"), Strings.Get("ui.hs.scale.tip")));
            InfoButton(new Rect(rect.x + col - 22f, rect.y + 1f, 18f, 18f), "budgets.scale", Strings.Get("ui.hs.scale"));
            DraftTextField(new Rect(rect.x + col, rect.y, 70f, rect.height), "budget.scale",
                budgets.renderScale.ToString(CultureInfo.InvariantCulture));
            InfoText("budgets.scale", "ui.hs.scale.tip");

            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(col);
            var note = Strings.Format("ui.hs.note", FormatNumber(budgets.RenderWidth), FormatNumber(budgets.RenderHeight), budgets.refreshRate,
                FormatNumber(VRBudgets.FrameCriticalFor(budgets.refreshRate)), FormatNumber(System.Math.Round(budgets.PixelFactor, 1)));
            // In the note, not beside the rate: a narrow window has no room there.
            if (h.wireless) note = Strings.Get("ui.hs.wireless") + " " + note;
            GUILayout.Label(note, wrapMini);
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(4f);
        }

        // "HTC Vive Pro 2 Wireless, 90 Hz", for the context line.
        static string HeadsetLine(VRBudgets b)
        {
            return Strings.Format(b.HeadsetCustom ? "ui.hs.context.edited" : "ui.hs.context", b.Headset.name, b.refreshRate);
        }

        // "RTX 2070 (8 GB)" or "custom thresholds", for the context line.
        static string GpuLine(VRBudgets b)
        {
            var gpu = b.Gpu;
            if (gpu == null) return Strings.Get("ui.gpu.context.custom");
            return Strings.Format(b.IsCustom ? "ui.gpu.context.edited" : "ui.gpu.context", gpu.name);
        }

        void DrawAcceptedSection()
        {
            var list = Accepted();
            SectionTitle(Strings.Get("ui.acc.section"));
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            EditorGUILayout.BeginVertical();
            GUILayout.Label(Strings.Get("ui.acc.section.note"), wrapMini);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(Strings.Format("ui.acc.marked", list.entries.Count));
            GUILayout.FlexibleSpace();
            EditorGUI.BeginDisabledGroup(list.entries.Count == 0 && list.disabledChecks.Count == 0);
            if (GUILayout.Button(Strings.Get("ui.acc.clearAll"), GUILayout.Width(200f)) &&
                EditorUtility.DisplayDialog(Strings.Get("ui.acc.section"), Strings.Get("ui.acc.clearAll.ask"), Strings.Get("ui.acc.clearAll"), Strings.Get("ui.fix.cancel")))
            {
                if (!list.Clear()) AcceptedSaveFailed();
                else if (result != null)
                {
                    list.Apply(result.issues);
                    ListChanged();
                }
            }
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();
            if (list.disabledChecks.Count == 0)
                GUILayout.Label(Strings.Get("ui.acc.noDisabled"), EditorStyles.miniLabel);
            foreach (var id in list.disabledChecks.ToList())
            {
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(Strings.Has(id + ".title") ? Strings.Get(id + ".title") : id);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(Strings.Get("ui.acc.enable"), EditorStyles.miniButton, GUILayout.Width(120f)))
                {
                    if (!list.Enable(id)) AcceptedSaveFailed();
                    else if (result != null)
                    {
                        list.Apply(result.issues);
                        ListChanged();
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            GUILayout.Label(Strings.Format("ui.acc.file", AcceptedList.FilePath), wrapMini);
            EditorGUILayout.EndVertical();
            GUILayout.Space(8f);
            EditorGUILayout.EndHorizontal();
        }

        void SectionTitle(string text)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            GUILayout.Label(text, EditorStyles.boldLabel);
            EditorGUILayout.EndHorizontal();
        }

        // Explicit draft fields: typing changes only the draft buffer (DraftTextField), the
        // model changes on commit (Enter, focus loss, or before Save), where parsing and the
        // clamps (warning >= 0, critical >= warning) apply. Names keep focus stable across the
        // conditional labels and ⓘ blocks around these rows.
        void IntPair(string key, ref int warning, ref int critical)
        {
            var rect = EditorGUILayout.GetControlRect();
            float col = BudgetColumn(rect.width);
            float column = (rect.width - col) / 2f;
            EditorGUI.LabelField(new Rect(rect.x, rect.y, col, rect.height), Strings.Get(key));
            var warnRect = new Rect(rect.x + col, rect.y, column - 4f, rect.height);
            string warnShown = DraftTextField(warnRect, "budget." + key + ".warn", warning.ToString(CultureInfo.InvariantCulture));
            if (Event.current.type == EventType.Repaint && key == "ui.b.drawCalls")
            {
                TestBudgetWarnRect = warnRect;
                TestBudgetWarnScreen = GUIUtility.GUIToScreenPoint(warnRect.center);
                TestBudgetWarnText = warnShown;
                TestBudgetWarnFocused = GUI.GetNameOfFocusedControl() == "budget." + key + ".warn";
                TestBudgetWarnKb = GUIUtility.keyboardControl;
                TestFocusedName = GUI.GetNameOfFocusedControl();
            }
            DraftTextField(new Rect(rect.x + col + column, rect.y, column - 4f, rect.height), "budget." + key + ".crit", critical.ToString(CultureInfo.InvariantCulture));
        }

        void FloatPair(string key, ref float warning, ref float critical)
        {
            var rect = EditorGUILayout.GetControlRect();
            float col = BudgetColumn(rect.width);
            float column = (rect.width - col) / 2f;
            EditorGUI.LabelField(new Rect(rect.x, rect.y, col, rect.height), Strings.Get(key));
            DraftTextField(new Rect(rect.x + col, rect.y, column - 4f, rect.height), "budget." + key + ".warn", warning.ToString(CultureInfo.CurrentCulture));
            DraftTextField(new Rect(rect.x + col + column, rect.y, column - 4f, rect.height), "budget." + key + ".crit", critical.ToString(CultureInfo.CurrentCulture));
        }

        void IntSingle(string key, ref int value)
        {
            var rect = EditorGUILayout.GetControlRect();
            float col = BudgetColumn(rect.width);
            float column = (rect.width - col) / 2f;
            EditorGUI.LabelField(new Rect(rect.x, rect.y, col, rect.height), Strings.Get(key));
            DraftTextField(new Rect(rect.x + col, rect.y, column - 4f, rect.height), "budget." + key + ".warn", value.ToString(CultureInfo.InvariantCulture));
        }
    }
}
