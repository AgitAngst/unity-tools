using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityTools.SceneOptimization
{
    // Preview of the optimization queue (ui-guideline: a confirmation window with checkboxes,
    // grouped by kind; lighting behind its own confirmation). Cancelling creates no copy.
    public sealed class AutoOptimizeWindow : EditorWindow
    {
        static readonly AutoOpKind[] GroupOrder =
        {
            AutoOpKind.DuplicateMaterials, AutoOpKind.Textures, AutoOpKind.Instancing,
            AutoOpKind.StaticBatching, AutoOpKind.Shadows, AutoOpKind.LodDistances,
            AutoOpKind.LodGeneration, AutoOpKind.MeshMerge, AutoOpKind.Occlusion, AutoOpKind.Lighting
        };

        AutoOptimizeSession session;
        VRBudgets budgets;
        readonly Dictionary<string, bool> collapsedGroups = new Dictionary<string, bool>();
        readonly HashSet<string> prepExpanded = new HashSet<string>();
        // The smaller ⓘ variant for this dialog (3.4.0): session-only open state, same behaviour
        // as in the main window; errors and refusals stay visible and are never behind an ⓘ.
        readonly HashSet<string> infoOpen = new HashSet<string>();
        [NonSerialized] GUIStyle infoButtonStyle;

        bool InfoButton(string id, string paramText)
        {
            if (infoButtonStyle == null)
                infoButtonStyle = new GUIStyle(EditorStyles.miniButton) { fontStyle = FontStyle.Bold, fontSize = 11 };
            bool open = infoOpen.Contains(id);
            // Hand-rolled keyboard control, same reasoning as the main window helper: a real
            // FocusType.Keyboard tab stop with mouse/Space/Return activation and a focus look.
            GUI.SetNextControlName("info." + id);
            var rect = GUILayoutUtility.GetRect(18f, 18f, GUILayout.Width(18f), GUILayout.Height(18f));
            int ctrl = GUIUtility.GetControlID(FocusType.Keyboard, rect);
            Event e = Event.current;
            bool focused = GUIUtility.keyboardControl == ctrl;
            bool hover = rect.Contains(e.mousePosition);
            var content = new GUIContent("i", Strings.Format("ui.info.more", paramText));
            if (e.type == EventType.Repaint)
            {
                infoButtonStyle.Draw(rect, content, hover, GUIUtility.hotControl == ctrl, false, focused);
                if (hover) GUI.tooltip = content.tooltip;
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
                if (hover) { if (open) infoOpen.Remove(id); else infoOpen.Add(id); open = !open; e.Use(); }
            }
            else if (focused && e.type == EventType.KeyDown &&
                     (e.keyCode == KeyCode.Space || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                if (open) infoOpen.Remove(id); else infoOpen.Add(id);
                open = !open;
                e.Use();
            }
            return open;
        }

        void InfoText(string id, string textKey)
        {
            if (!infoOpen.Contains(id)) return;
            EditorGUILayout.LabelField(Strings.Get(textKey), wrapMini);
        }
        Action onDone;
        Vector2 scroll;
        bool lightingConfirmed;
        string selectedOpId = "";
        [NonSerialized] GUIStyle wrapLabel;
        [NonSerialized] GUIStyle wrapMini;
        [NonSerialized] GUIStyle gainStyle;
        [NonSerialized] GUIStyle titleButton;
        [NonSerialized] GUIStyle titleButtonBold;

        public static void Show(AutoOptimizeSession session, VRBudgets budgets, Action onDone)
        {
            var window = CreateInstance<AutoOptimizeWindow>();
            window.session = session;
            window.budgets = budgets;
            window.onDone = onDone;
            window.titleContent = new GUIContent(Strings.Get("ui.auto.title"));
            window.minSize = new Vector2(520f, 340f);
            window.ShowUtility();
        }

        void OnGUI()
        {
            if (session == null) { EditorPrefs.SetInt("UnityTools.SceneAudit.ReloadClosedWindow", 1); Close(); return; }
            if (wrapLabel == null)
            {
                wrapLabel = new GUIStyle(EditorStyles.label) { wordWrap = true };
                wrapMini = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true };
                gainStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
                gainStyle.normal.textColor = AuditorWindow.TextOk;
                titleButton = new GUIStyle(EditorStyles.label) { wordWrap = true, alignment = TextAnchor.UpperLeft };
                titleButtonBold = new GUIStyle(EditorStyles.boldLabel) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            }

            EditorGUILayout.LabelField(Strings.Get("ui.auto.intro"), wrapLabel);
            EditorGUILayout.LabelField(Strings.Get("ui.auto.savePointsNote"), wrapMini);

            // Balance profile: candidate thresholds only, saved budgets stay untouched.
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(Strings.Get("ui.auto.profile"), GUILayout.Width(90f));
            var labels = new[]
            {
                Strings.Get("ui.auto.profile.conservative"), Strings.Get("ui.auto.profile.balanced"),
                Strings.Get("ui.auto.profile.performance"), Strings.Get("ui.auto.profile.custom")
            };
            int profile = EditorGUILayout.Popup((int)session.profile, labels, GUILayout.Width(240f));
            if (profile != (int)session.profile)
            {
                // A profile switch rebuilds the queue but must never silently reset a stale plan:
                // the old snapshot fingerprint is verified first; on mismatch the user re-runs the
                // analysis instead (review follow-up 2).
                if (!AutoOptimizer.CanRebuild(session))
                {
                    EditorUtility.DisplayDialog(Strings.Get("ui.auto.title"), Strings.Get("ui.auto.stale"), Strings.Get("ui.fix.ok"));
                    Repaint();
                }
                else
                {
                    session.profile = (AutoProfile)profile;
                    EditorPrefs.SetInt("UnityTools.SceneAudit.AutoProfile." + PlayerSettings.productGUID, profile);
                    Rebuild();
                }
            }
            InfoButton("auto.profile", Strings.Get("ui.auto.profile"));
            EditorGUILayout.EndHorizontal();
            InfoText("auto.profile", "ui.auto.profile.tip");
            EditorGUILayout.LabelField(Strings.Get("ui.auto.profile.note"), wrapMini);

            DrawHotspots();

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var kind in GroupOrder)
            {
                bool lighting = kind == AutoOpKind.Lighting;
                var inGroup = session.ops.Where(o => o.kind == kind).ToList();
                if (inGroup.Count == 0) continue;
                EditorGUILayout.Space();
                string groupKey = "kind." + kind;
                bool openGroup;
                if (!collapsedGroups.TryGetValue(groupKey, out openGroup)) openGroup = true;
                EditorGUILayout.BeginHorizontal();
                bool nowOpen = EditorGUILayout.Foldout(openGroup, Strings.Format("ui.auto.group.count", Strings.Get("ui.auto.kind." + kind), inGroup.Count), true, EditorStyles.boldLabel);
                if (nowOpen != openGroup) { collapsedGroups[groupKey] = nowOpen; openGroup = nowOpen; }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(Strings.Get("ui.auto.group.toggleAll"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                {
                    foreach (var op in inGroup) op.selected = true;
                    Repaint();
                }
                if (GUILayout.Button(Strings.Get("ui.auto.group.toggleNone"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                {
                    foreach (var op in inGroup) op.selected = false;
                    Repaint();
                }
                EditorGUILayout.EndHorizontal();
                if (!openGroup) continue;
                if (lighting)
                {
                    EditorGUILayout.LabelField(Strings.Get("ui.auto.lightingNote"), wrapMini);
                    lightingConfirmed = EditorGUILayout.ToggleLeft(Strings.Get("ui.auto.lightingConfirm"), lightingConfirmed);
                    int lightingSelected = inGroup.Count(o => o.selected);
                    GUILayout.Label(Strings.Format("ui.auto.lightingSelected", lightingSelected), wrapMini);
                }
                var prep = inGroup.Where(o => o.prepOnly).ToList();
                foreach (var op in inGroup.Where(o => !o.prepOnly)) DrawOp(op, lighting);
                if (prep.Count > 0) DrawPrepGroup(kind, prep, lighting);
            }
            DrawSkips();
            EditorGUILayout.EndScrollView();

            var chosen = session.ops.Where(o => o.selected && (!o.Lighting || lightingConfirmed)).ToList();
            var total = AutoOptimizer.Total(chosen);
            // The total gets its own row (3.3.0): at the minimum window size it cannot be clipped by the buttons.
            GUILayout.Label(Strings.Format("ui.auto.total", GainText(total.mb, total.drawCalls, total.tris, total.approx)), wrapLabel);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Strings.Get("ui.auto.cancel"), GUILayout.Width(110f))) Close();
            EditorGUI.BeginDisabledGroup(chosen.Count == 0);
            if (GUILayout.Button(Strings.Format("ui.auto.apply", chosen.Count), GUILayout.Width(170f)))
            {
                var callback = onDone;
                var applyList = chosen;
                var applySession = session;
                Close();
                EditorApplication.delayCall += () =>
                {
                    applySession.lightingConfirmed = lightingConfirmed;
                    bool ok = AutoOptimizeApply.Apply(applySession, applyList);
                    if (!ok)
                    {
                        string text = AutoOptimizer.IsStale(applySession)
                            ? Strings.Get("ui.auto.stale")
                            : AutoOptimizer.FailText(applySession);
                        EditorUtility.DisplayDialog(Strings.Get("ui.auto.title"), text, Strings.Get("ui.fix.ok"));
                    }
                    else
                    {
                        var window = EditorWindow.GetWindow<AuditorWindow>(false, null, false);
                        if (window != null) window.ShowNotification(new GUIContent(Strings.Format("ui.auto.appliedNote", applyList.Count)));
                    }
                    if (callback != null) callback();
                };
            }
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();
        }

        void Rebuild()
        {
            var scenes = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && !AutoOptimizer.IsCopyScene(scene.path)) scenes.Add(scene);
            }
            // The queue is rebuilt against the analysis-time snapshot (points, zone, shadows kept in
            // the session), not whatever the viewpoint file on disk holds now; the fingerprint is
            // then recomputed over the current files and the new queue's assets (review P2.8).
            var diskSet = ViewpointSet.Load(session.originalScenes);
            var snapshot = ViewpointSet.Load(session.originalScenes);
            try
            {
                snapshot.zone = session.zoneRects.Select(r => new ZoneRect
                {
                    center = r.center,
                    size = r.size,
                    yaw = r.yaw,
                    height = r.height
                }).ToList();
                snapshot.shadows = session.savedShadows;
                snapshot.placement.onlyZone = session.zoneRects.Count > 0;
                snapshot.points = session.points.Select(p => new Viewpoint
                {
                    id = Guid.NewGuid().ToString("N"),
                    kind = p.kind,
                    number = 1,
                    objectName = p.objectName ?? "",
                    position = p.position,
                    hasYaw = p.hasYaw,
                    yaw = p.yaw,
                    pitch = p.pitch,
                    dirMode = p.dirMode,
                    worst = p.wasEstimated ? 0 : -1,
                    directions = p.wasEstimated
                        ? new List<ViewDirection> { new ViewDirection { yaw = p.worstYaw, pitch = p.worstPitch, hasDiag = true } }
                        : new List<ViewDirection>()
                }).ToList();
                var rebuilt = AutoOptimizer.Build(budgets, session.profile, scenes, snapshot, session.occlusionProbe);
                session.ops.Clear();
                session.ops.AddRange(rebuilt.ops);
                session.skips.Clear();
                session.skips.AddRange(rebuilt.skips);
                session.hotspots.Clear();
                session.hotspots.AddRange(AutoOptimizer.Hotspots(diskSet, budgets));
                // The snapshot is still unsaved while previewing: the fingerprint stays the
                // snapshot one, or IsStaleSnapshot could never match again after a rebuild.
                session.fingerprint = AutoOptimizer.SnapshotFingerprint(session);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(diskSet);
                UnityEngine.Object.DestroyImmediate(snapshot);
            }
        }

        void DrawHotspots()
        {
            EditorGUILayout.Space();
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(Strings.Get("ui.auto.hotspots"), EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
            InfoButton("auto.hotspots", Strings.Get("ui.auto.hotspots"));
            EditorGUILayout.EndHorizontal();
            InfoText("auto.hotspots", "ui.auto.hotspots.tip");
            if (session.hotspots.Count == 0)
            {
                EditorGUILayout.LabelField(Strings.Get("ui.auto.noHotspots"), wrapMini);
                return;
            }
            // One row per place (3.4.0): several viewpoints at the same position ranked by the
            // same numbers used to show the same row three times. The list is ranked worst
            // first, so the first row of a place is its worst; the rest are named in one line.
            var seen = new HashSet<string>();
            var also = new List<string>();
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            foreach (var hot in session.hotspots)
            {
                string place = hot.position.ToString();
                if (!seen.Add(place)) { also.Add(hot.pointName); continue; }
                EditorGUILayout.BeginHorizontal();
                var text = Strings.Format("ui.auto.hotspot", hot.pointName,
                    AuditorWindow.FormatNumber(hot.tris), AuditorWindow.FormatNumber(hot.drawCalls),
                    Strings.Get(hot.causeKey)) + (hot.culpritLabel.Length > 0 ? " · " + hot.culpritLabel : "");
                GUILayout.Label(text, wrapMini, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(new GUIContent(Strings.Get("ui.auto.panel.jumpShort"), Strings.Get("ui.auto.panel.jump")), EditorStyles.miniButton, GUILayout.Width(150f)))
                    JumpTo(hot.position, hot.yaw, hot.pitch);
                EditorGUILayout.EndHorizontal();
            }
            if (also.Count > 0)
                EditorGUILayout.LabelField(Strings.Format("ui.auto.hotspots.also", string.Join(", ", also.ToArray())), wrapMini);
            EditorGUILayout.EndVertical();
        }

        void DrawOp(AutoOp op, bool lighting)
        {
            EditorGUILayout.BeginHorizontal();
            bool on = EditorGUILayout.Toggle(op.selected, GUILayout.Width(18f));
            if (on != op.selected)
            {
                op.selected = on;
                Repaint();
            }
            string title = Strings.Format(op.titleKey, op.titleArgs);
            var style = selectedOpId == op.id ? titleButtonBold : titleButton;
            if (GUILayout.Button(title, style, GUILayout.ExpandWidth(true)))
            {
                selectedOpId = op.id;
                session.selectedOpId = op.id;
                Isolate(op);
                Repaint();
            }
            // One row per operation (3.4.0): the effect carries only its nonzero parts with the
            // ≈ prefix inline; exactness, overlap and prep-only are a short word in the same
            // row (full text in the tooltip) instead of a second line under every operation.
            var gain = new GUIContent(GainText(op),
                Strings.Get(op.prepOnly ? "ui.auto.prepOnly" : op.gainApprox ? "ui.auto.approx" : "ui.auto.exact") +
                (op.hasConflict ? "\n" + Strings.Get("ui.auto.conflict") : ""));
            GUILayout.Label(gain, gainStyle, GUILayout.Width(190f));
            GUILayout.Space(10f);
            EditorGUILayout.EndHorizontal();
        }

        // Preparation-only operations as one aggregated row (3.3.0): its checkbox toggles them all,
        // the details expand into the per-object rows.
        void DrawPrepGroup(AutoOpKind kind, List<AutoOp> prep, bool lighting)
        {
            bool all = prep.All(o => o.selected);
            bool any = prep.Any(o => o.selected);
            EditorGUILayout.BeginHorizontal();
            EditorGUI.showMixedValue = !all && any;
            bool on = EditorGUILayout.Toggle(all, GUILayout.Width(18f));
            EditorGUI.showMixedValue = false;
            if (on != all)
            {
                foreach (var op in prep) op.selected = on;
                Repaint();
            }
            GUILayout.Label(Strings.Format("ui.auto.prepGroup", prep.Count), wrapLabel, GUILayout.ExpandWidth(true));
            string key = "prep." + kind;
            bool expanded = prepExpanded.Contains(key);
            if (GUILayout.Button(Strings.Get(expanded ? "ui.auto.prepHide" : "ui.auto.prepShow"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                if (expanded) prepExpanded.Remove(key); else prepExpanded.Add(key);
                Repaint();
            }
            EditorGUILayout.EndHorizontal();
            if (expanded) foreach (var op in prep) DrawOp(op, lighting);
        }

        void DrawSkips()
        {
            if (session.skips.Count == 0) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(Strings.Get("ui.auto.skipped") + " (" + session.skips.Count + ")", EditorStyles.boldLabel);
            // Every skip is listed (3.3.0); the window scrolls, so nothing is hidden behind a count.
            foreach (var skip in session.skips)
                EditorGUILayout.LabelField(skip.target + " — " + Strings.Get(skip.reasonKey), wrapMini);
        }

        static string GainText(AutoOp op)
        {
            if (op.prepOnly)
                return Strings.Get("ui.auto.prepShort") + (op.hasConflict ? " · " + Strings.Get("ui.auto.conflictShort") : "");
            var text = GainText(op.gainMB, op.gainDrawCalls, op.gainTris, op.gainApprox);
            return op.hasConflict ? text + " · " + Strings.Get("ui.auto.conflictShort") : text;
        }

        // Only the nonzero parts are named (3.4.0): "0 MB, 0 draw calls, 0 tris" was noise in
        // every row. The ≈ prefix marks a rough estimate inline; no prefix means exact.
        static string GainText(double mb, long drawCalls, long tris, bool approx)
        {
            var parts = new List<string>();
            if (mb >= 0.05) parts.Add(Strings.Format("ui.auto.gain.mb", AuditorWindow.FormatNumber(Math.Round(mb, 1))));
            if (drawCalls > 0) parts.Add(Strings.Format("ui.auto.gain.dc", AuditorWindow.FormatNumber(drawCalls)));
            if (tris > 0) parts.Add(Strings.Format("ui.auto.gain.tris", AuditorWindow.FormatNumber(tris)));
            if (parts.Count == 0) return Strings.Get("ui.auto.gain.none");
            var text = string.Join(", ", parts.ToArray());
            return approx ? "≈ " + text : text;
        }

        // Read-only highlight: selects exactly the operation's objects (in the originals, pre-apply).
        static void Isolate(AutoOp op)
        {
            var found = new List<GameObject>();
            var byScene = op.objectKeys
                .Select(k => k.Split(new[] { '|' }, 2))
                .Where(p => p.Length == 2)
                .GroupBy(p => p[0]);
            foreach (var group in byScene)
            {
                var scene = SceneManager.GetSceneByPath(group.Key);
                if (!scene.IsValid() || !scene.isLoaded) continue;
                found.AddRange(AutoOptimizer.FindByKeys(scene, group.Select(p => group.Key + "|" + p[1])));
            }
            if (found.Count > 0) Selection.objects = found.ToArray();
            SceneView.RepaintAll();
        }

        static void JumpTo(Vector3 eye, float yaw, float pitch)
        {
            var view = SceneView.lastActiveSceneView;
            if (view == null) return;
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            const float distance = 1f;
            float size = distance * Mathf.Sin(view.cameraSettings.fieldOfView * 0.5f * Mathf.Deg2Rad);
            view.LookAt(eye + rotation * Vector3.forward * distance, rotation, size, false, false);
            view.Repaint();
        }
    }
}
