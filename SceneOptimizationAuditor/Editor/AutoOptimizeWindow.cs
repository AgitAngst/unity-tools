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
            if (session == null) { Close(); return; }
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
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField(Strings.Get("ui.auto.profile.note"), wrapMini);

            DrawHotspots();

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var kind in GroupOrder)
            {
                bool lighting = kind == AutoOpKind.Lighting;
                var inGroup = session.ops.Where(o => o.kind == kind).ToList();
                if (inGroup.Count == 0) continue;
                EditorGUILayout.Space();
                EditorGUILayout.LabelField(Strings.Get("ui.auto.kind." + kind), EditorStyles.boldLabel);
                if (lighting)
                {
                    EditorGUILayout.LabelField(Strings.Get("ui.auto.lightingNote"), wrapMini);
                    lightingConfirmed = EditorGUILayout.ToggleLeft(Strings.Get("ui.auto.lightingConfirm"), lightingConfirmed);
                }
                foreach (var op in inGroup) DrawOp(op, lighting);
            }
            DrawSkips();
            EditorGUILayout.EndScrollView();

            var chosen = session.ops.Where(o => o.selected && (!o.Lighting || lightingConfirmed)).ToList();
            var total = AutoOptimizer.Total(chosen);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(Strings.Format("ui.auto.total", GainText(total.mb, total.drawCalls, total.tris, total.approx)), wrapMini, GUILayout.ExpandWidth(true));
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
                            : applySession.failError;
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
                session.fingerprint = AutoOptimizer.SessionFingerprint(session);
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
            EditorGUILayout.LabelField(Strings.Get("ui.auto.hotspots"), EditorStyles.boldLabel);
            if (session.hotspots.Count == 0)
            {
                EditorGUILayout.LabelField(Strings.Get("ui.auto.noHotspots"), wrapMini);
                return;
            }
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            foreach (var hot in session.hotspots)
            {
                EditorGUILayout.BeginHorizontal();
                var text = Strings.Format("ui.auto.hotspot", hot.pointName,
                    AuditorWindow.FormatNumber(hot.tris), AuditorWindow.FormatNumber(hot.drawCalls),
                    Strings.Get(hot.causeKey)) + (hot.culpritLabel.Length > 0 ? " · " + hot.culpritLabel : "");
                GUILayout.Label(text, wrapMini, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(new GUIContent(Strings.Get("ui.auto.panel.jumpShort"), Strings.Get("ui.auto.panel.jump")), EditorStyles.miniButton, GUILayout.Width(110f)))
                    JumpTo(hot.position, hot.yaw, hot.pitch);
                EditorGUILayout.EndHorizontal();
            }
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
            GUILayout.Label(GainText(op), gainStyle, GUILayout.Width(160f));
            EditorGUILayout.EndHorizontal();

            var flags = new List<string>();
            if (op.prepOnly) flags.Add(Strings.Get("ui.auto.prepOnly"));
            else flags.Add(Strings.Get(op.gainApprox ? "ui.auto.approx" : "ui.auto.exact"));
            if (op.hasConflict) flags.Add(Strings.Get("ui.auto.conflict"));
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(20f);
            GUILayout.Label(string.Join(" · ", flags.ToArray()), wrapMini);
            EditorGUILayout.EndHorizontal();
        }

        void DrawSkips()
        {
            var shown = session.skips.Take(20).ToList();
            if (shown.Count == 0) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(Strings.Get("ui.auto.skipped"), EditorStyles.boldLabel);
            foreach (var skip in shown)
                EditorGUILayout.LabelField(skip.target + " — " + Strings.Get(skip.reasonKey), wrapMini);
            if (session.skips.Count > shown.Count)
                EditorGUILayout.LabelField("… +" + (session.skips.Count - shown.Count), wrapMini);
        }

        static string GainText(AutoOp op)
        {
            if (op.prepOnly) return Strings.Get("ui.auto.prepOnly");
            return GainText(op.gainMB, op.gainDrawCalls, op.gainTris, op.gainApprox);
        }

        static string GainText(double mb, long drawCalls, long tris, bool approx)
        {
            if (mb < 0.05 && drawCalls <= 0 && tris <= 0) return Strings.Get("ui.auto.gain.none");
            var text = Strings.Format("ui.auto.gain",
                AuditorWindow.FormatNumber(Math.Round(mb, 1)),
                AuditorWindow.FormatNumber(drawCalls),
                AuditorWindow.FormatNumber(tris));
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
