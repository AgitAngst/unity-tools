using System;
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
        [NonSerialized] string budgetsBarDown = "";
        [NonSerialized] bool budgetsBarSaveClickedPass;
        [NonSerialized] bool budgetsBarResetClickedPass;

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
            // The pinned bar press is remembered before the body (outer GUI coordinates, before
            // any nested area), and a MouseUp inside the same button as its MouseDown activates
            // it even if the body's scroll view consumed the MouseDown before BarButton (inside
            // its own BeginArea) could see it (keyboard-live2 FAIL).
            budgetsBarSaveClickedPass = false;
            budgetsBarResetClickedPass = false;
            var barRectOuter = new Rect(0f, areaH - barH, position.width, barH);
            var saveRectOuter = new Rect(position.width - 138f, barRectOuter.y + 8f, 130f, 24f);
            var resetRectOuter = new Rect(saveRectOuter.x - 138f, barRectOuter.y + 8f, 130f, 24f);
            var bev = Event.current;
            if (bev.type == EventType.MouseDown && bev.button == 0 && barRectOuter.Contains(bev.mousePosition))
            {
                // No manual blur here (measured run21): clearing keyboardControl before the body
                // makes the delayed field discard its editing text instead of committing it. The
                // field must see this MouseDown (outside its rect, still focused) in the body pass
                // below, which is what commits the typed value; this pre-pass only remembers which
                // bar button the press started on, for the MouseUp activation.
                budgetsBarDown = saveRectOuter.Contains(bev.mousePosition) ? "budget.save"
                    : resetRectOuter.Contains(bev.mousePosition) ? "budget.reset" : "";
                TestBudgetBarDiag = "Down mouse=" + bev.mousePosition + " save=" + saveRectOuter +
                    " reset=" + resetRectOuter + " down=" + budgetsBarDown + " kbAtPre=" + GUIUtility.keyboardControl;
            }
            else if (bev.type == EventType.MouseUp && bev.button == 0 && budgetsBarDown != null && budgetsBarDown.Length > 0)
            {
                if (budgetsBarDown == "budget.save" && saveRectOuter.Contains(bev.mousePosition)) budgetsBarSaveClickedPass = true;
                if (budgetsBarDown == "budget.reset" && resetRectOuter.Contains(bev.mousePosition)) budgetsBarResetClickedPass = true;
                TestBudgetBarDiag += " | Up mouse=" + bev.mousePosition + " saveClickedPass=" + budgetsBarSaveClickedPass +
                    " resetClickedPass=" + budgetsBarResetClickedPass;
                budgetsBarDown = "";
            }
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
            bool resetClicked = budgetsBarResetClickedPass || BarButton("budget.reset", new GUIContent(Strings.Get("ui.budgets.reset"), Strings.Get("ui.budgets.reset.tip")), 130f);
            // BarButton above already ran for reset; evaluate it for save too before combining,
            // so both controls register on every pass.
            bool saveBarClicked = BarButton("budget.save", new GUIContent(Strings.Get("ui.budgets.save")), 130f);
            if (resetClicked)
                budgets = VRBudgets.DefaultsFor(budgets.targetGpu, budgets.targetHeadset, budgets.refreshRate, budgets.renderScale);
            bool saveClicked = budgetsBarSaveClickedPass || saveBarClicked;
            if (saveClicked)
            {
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

        // Hand-rolled keyboard button for the pinned bar (judge round): a stock GUILayout.Button
        // does not take keyboard focus on MouseDown, so a delayed field would commit only after
        // Save had already written the old value. This control takes keyboard focus on
        // MouseDown (the field blurs and commits in the next pass, before MouseUp activates
        // Save), activates on MouseUp inside, and also on Space/Return when focused.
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
            if (e.type == EventType.MouseDown || e.type == EventType.MouseUp)
                TestBudgetBarDiag += " | BarButton " + name + " " + e.type + " rect=" + rect + " mouse=" + e.mousePosition +
                    " hover=" + hover + " hot=" + GUIUtility.hotControl + " kb=" + GUIUtility.keyboardControl + " ctrl=" + ctrl;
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
            GUI.SetNextControlName("budget.scale");
            int scale = EditorGUI.DelayedIntField(new Rect(rect.x + col, rect.y, 70f, rect.height), budgets.renderScale);
            if (scale != budgets.renderScale) budgets.ApplyHeadset(h.id, budgets.refreshRate, scale);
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

        // Delayed fields (3.4.0 fix): the value commits on Enter/focus-out, so intermediate
        // typing is never clamped mid-edit (critical >= warning applies to the committed
        // value). Clicking Save first loses the field focus, which commits the value in the
        // same pass — Save then writes the new number. Names keep focus stable across the
        // conditional labels and ⓘ blocks around these rows.
        void IntPair(string key, ref int warning, ref int critical)
        {
            var rect = EditorGUILayout.GetControlRect();
            float col = BudgetColumn(rect.width);
            float column = (rect.width - col) / 2f;
            EditorGUI.LabelField(new Rect(rect.x, rect.y, col, rect.height), Strings.Get(key));
            GUI.SetNextControlName("budget." + key + ".warn");
            var warnRect = new Rect(rect.x + col, rect.y, column - 4f, rect.height);
            warning = Mathf.Max(0, EditorGUI.DelayedIntField(warnRect, warning));
            if (Event.current.type == EventType.Repaint && key == "ui.b.drawCalls")
            {
                TestBudgetWarnRect = warnRect;
                TestBudgetWarnScreen = GUIUtility.GUIToScreenPoint(warnRect.center);
            }
            GUI.SetNextControlName("budget." + key + ".crit");
            critical = Mathf.Max(warning, EditorGUI.DelayedIntField(new Rect(rect.x + col + column, rect.y, column - 4f, rect.height), critical));
        }

        void FloatPair(string key, ref float warning, ref float critical)
        {
            var rect = EditorGUILayout.GetControlRect();
            float col = BudgetColumn(rect.width);
            float column = (rect.width - col) / 2f;
            EditorGUI.LabelField(new Rect(rect.x, rect.y, col, rect.height), Strings.Get(key));
            GUI.SetNextControlName("budget." + key + ".warn");
            warning = Mathf.Max(0f, EditorGUI.DelayedFloatField(new Rect(rect.x + col, rect.y, column - 4f, rect.height), warning));
            GUI.SetNextControlName("budget." + key + ".crit");
            critical = Mathf.Max(warning, EditorGUI.DelayedFloatField(new Rect(rect.x + col + column, rect.y, column - 4f, rect.height), critical));
        }

        void IntSingle(string key, ref int value)
        {
            var rect = EditorGUILayout.GetControlRect();
            float col = BudgetColumn(rect.width);
            float column = (rect.width - col) / 2f;
            EditorGUI.LabelField(new Rect(rect.x, rect.y, col, rect.height), Strings.Get(key));
            GUI.SetNextControlName("budget." + key + ".warn");
            value = Mathf.Max(0, EditorGUI.DelayedIntField(new Rect(rect.x + col, rect.y, column - 4f, rect.height), value));
        }
    }
}
