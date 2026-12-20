using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityTools.SceneOptimization
{
    public sealed partial class AuditorWindow
    {
        // ---- one-button scene optimization (3.2.0) ----

        [NonSerialized] AutoOptimizeSession autoSession;
        [NonSerialized] AutoOp autoSelectedOp;

        static string AutoProfilePref
        {
            get { return "UnityTools.SceneAudit.AutoProfile." + PlayerSettings.productGUID; }
        }

        AutoProfile StoredAutoProfile
        {
            get
            {
                int v = EditorPrefs.GetInt(AutoProfilePref, (int)AutoProfile.Balanced);
                return Enum.IsDefined(typeof(AutoProfile), v) ? (AutoProfile)v : AutoProfile.Balanced;
            }
        }

        void RefuseAutoOptimize(string key)
        {
            EditorUtility.DisplayDialog(Strings.Get("ui.title"), Strings.Get(key), Strings.Get("ui.fix.ok"));
        }

        // Edit Mode only, saved scenes only: analysis places automatic viewpoints in the active zone
        // (manual ones keep their directions and modes), estimates them, runs the audit and queues
        // operations for an isolated copy. Nothing in the originals is changed here.
        void RunOptimizeAnalysis()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                RefuseAutoOptimize("ui.auto.playRefuse");
                return;
            }
            var loaded = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && !AutoOptimizer.IsCopyScene(scene.path)) loaded.Add(scene);
            }
            string refusal = AutoOptimizer.RefusalKey(loaded);
            if (refusal.Length > 0)
            {
                RefuseAutoOptimize(refusal);
                return;
            }

            var scenePaths = loaded.Select(s => s.path).ToArray();
            var set = ViewpointSet.Load(scenePaths);
            try
            {
                var settings = JsonUtility.FromJson<PlacementSettings>(JsonUtility.ToJson(set.placement));
                var survey = ViewpointPlacer.Look();
                if (!survey.navMesh && !survey.HasTeleports) settings.rays = true;
                float step;
                var placed = ViewpointPlacer.Place(settings, set.ActiveZone, out step);
                // Manual viewpoints (with their yaw/pitch and modes) survive ReplaceAuto untouched.
                set.ReplaceAuto(placed, step);
                ViewpointEstimator.Estimate(set, set.points, set.walls, null, budgets);
                set.Save();

                var r = SceneAuditor.RunFullAudit(budgets, true);
                if (r == null) return;
                r.seconds = 0;
                Show(r, false);

                var profile = StoredAutoProfile;
                var session = AutoOptimizer.Build(budgets, profile, loaded, set, AutoOptimizer.ProbeOcclusionBake());
                session.hotspots.AddRange(AutoOptimizer.Hotspots(set, budgets));
                session.pointsFile = set.filePath;
                session.fingerprint = AutoOptimizer.ComputeFingerprint(budgets, scenePaths, set.filePath);
                session.before = MaximaOf(r, set);
                autoSession = session;
                autoSelectedOp = session.ops.FirstOrDefault();
                Debug.Log("[SceneAudit] Optimization queue: " + session.ops.Count + " operations, " +
                          session.skips.Count + " skipped (" + profile + ").");
                AutoOptimizeWindow.Show(session, budgets, () => Repaint());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(set);
            }
        }

        static AutoMaxima MaximaOf(AuditResult r, ViewpointSet set)
        {
            var maxima = new AutoMaxima
            {
                sceneTris = r.sceneTris,
                drawCalls = r.drawCallEstimate,
                textureMB = r.textureMemoryMB
            };
            if (set != null)
            {
                long tris = 0;
                int calls = 0;
                bool any = false;
                foreach (var p in set.points.Where(p => p.Estimated && !set.OutsideZone(p)))
                {
                    any = true;
                    tris = Math.Max(tris, ViewpointEstimator.MaxTris(p));
                    calls = Math.Max(calls, ViewpointEstimator.MaxDrawCalls(p));
                }
                maxima.hasFrame = any;
                maxima.frameTris = tris;
                maxima.frameDrawCalls = calls;
            }
            return maxima;
        }

        // Session panel on the Problems tab: copy state, before/after, rollback and isolation.
        void DrawAutoOptimizePanel()
        {
            if (autoSession == null) return;
            var session = autoSession;
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(Strings.Get("ui.auto.panel.title"), EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
            GUILayout.Label("· " + Strings.Get(AutoOptimizer.ProfileKey(session.profile)), EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Strings.Get("ui.auto.panel.jump"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                JumpToWorst(session);
            if (GUILayout.Button(Strings.Get("ui.auto.panel.isolate"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                IsolateAutoOp(session, autoSelectedOp);
            if (AutoOptimizeApply.IsolationOpen &&
                GUILayout.Button(Strings.Get("ui.auto.panel.back"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                AutoOptimizeApply.CloseCopy();
                Repaint();
            }
            EditorGUILayout.EndHorizontal();

            if (session.failed)
            {
                GUILayout.Label(Strings.Format("ui.auto.panel.failed", session.failError), wrapMini);
            }
            if (session.copyFolder.Length > 0)
                GUILayout.Label(Strings.Format("ui.auto.panel.copy", session.copyFolder), wrapMini);
            if (session.appliedIds.Count > 0)
            {
                GUILayout.Label(Strings.Format("ui.auto.panel.applied", session.appliedIds.Count, session.ops.Count), wrapMini);
                if (session.hasAfter)
                {
                    var before = session.before;
                    var after = session.after;
                    long bTris = before.hasFrame ? before.frameTris : before.sceneTris;
                    long aTris = after.hasFrame ? after.frameTris : after.sceneTris;
                    int bDc = before.hasFrame ? before.frameDrawCalls : (int)before.drawCalls;
                    int aDc = after.hasFrame ? after.frameDrawCalls : (int)after.drawCalls;
                    GUILayout.Label(Strings.Format("ui.auto.panel.beforeAfter",
                        FormatNumber(bTris), FormatNumber(aTris), FormatNumber(bDc), FormatNumber(aDc)), wrapMini);
                }
                foreach (var id in session.appliedIds.Take(10))
                {
                    var op = session.Find(id);
                    if (op == null) continue;
                    EditorGUILayout.BeginHorizontal();
                    string line = Strings.Format(op.titleKey, op.titleArgs);
                    if (op.realizedMB >= 0 || op.realizedDrawCalls >= 0 || op.realizedTris >= 0)
                        line += " · " + Strings.Format("ui.auto.realized",
                            AutoOptimizeWindowGain(op));
                    GUILayout.Label(line, wrapMini, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(Strings.Get("ui.auto.panel.rollbackOne"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        string rollbackId = id;
                        EditorApplication.delayCall += () =>
                        {
                            if (AutoOptimizeApply.RollbackOne(session, rollbackId))
                                ShowNotification(new GUIContent(Strings.Format("ui.auto.rollbackNote", 1)));
                            else if (session.failError.Length > 0)
                                EditorUtility.DisplayDialog(Strings.Get("ui.auto.title"), session.failError, Strings.Get("ui.fix.ok"));
                            Repaint();
                        };
                    }
                    EditorGUILayout.EndHorizontal();
                }
                if (GUILayout.Button(Strings.Get("ui.auto.panel.rollbackAll"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                {
                    EditorApplication.delayCall += () =>
                    {
                        if (AutoOptimizeApply.RollbackAll(session))
                            ShowNotification(new GUIContent(Strings.Get("ui.auto.panel.rollbackAll")));
                        else if (session.failError.Length > 0)
                            EditorUtility.DisplayDialog(Strings.Get("ui.auto.title"), session.failError, Strings.Get("ui.fix.ok"));
                        Repaint();
                    };
                }
            }
            EditorGUILayout.EndVertical();
            GUILayout.Space(8f);
            EditorGUILayout.EndHorizontal();
        }

        static string AutoOptimizeWindowGain(AutoOp op)
        {
            double mb = Math.Max(0, op.realizedMB);
            long dc = Math.Max(0, op.realizedDrawCalls);
            long tris = Math.Max(0, op.realizedTris);
            return Strings.Format("ui.auto.gain", FormatNumber(Math.Round(mb, 1)), FormatNumber(dc), FormatNumber(tris));
        }

        void JumpToWorst(AutoOptimizeSession session)
        {
            var hot = session.hotspots.FirstOrDefault();
            if (hot == null) return;
            LookFrom(hot.position, hot.yaw, hot.pitch);
        }

        // Isolation: exactly the operation's objects — in the copy once applied, else in the originals.
        void IsolateAutoOp(AutoOptimizeSession session, AutoOp op)
        {
            if (op == null) { op = session.ops.FirstOrDefault(); autoSelectedOp = op; }
            if (op == null) return;
            var found = new List<GameObject>();
            bool applied = session.appliedIds.Contains(op.id) && session.copyScenes.Length > 0;
            if (applied)
            {
                AutoOptimizeApply.OpenCopy(session);
                foreach (var key in op.objectKeys)
                {
                    var parts = key.Split(new[] { '|' }, 2);
                    if (parts.Length != 2) continue;
                    int index = Array.IndexOf(session.originalScenes, parts[0]);
                    if (index < 0 || index >= session.copyScenes.Length) continue;
                    var scene = SceneManager.GetSceneByPath(session.copyScenes[index]);
                    var go = scene.IsValid() ? AutoOptimizer.FindByPath(scene, parts[1]) : null;
                    if (go != null && !found.Contains(go)) found.Add(go);
                }
            }
            else
            {
                foreach (var group in op.objectKeys.Select(k => k.Split(new[] { '|' }, 2)).Where(p => p.Length == 2).GroupBy(p => p[0]))
                {
                    var scene = SceneManager.GetSceneByPath(group.Key);
                    if (!scene.IsValid() || !scene.isLoaded) continue;
                    found.AddRange(AutoOptimizer.FindByKeys(scene, group.Select(p => group.Key + "|" + p[1])));
                }
            }
            if (found.Count > 0) Selection.objects = found.ToArray();
            SceneView.RepaintAll();
            Repaint();
        }
    }
}
