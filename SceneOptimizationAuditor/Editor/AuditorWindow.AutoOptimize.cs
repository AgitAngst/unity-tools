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
        [NonSerialized] Vector2 autoPanelScroll;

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
                // 3.3.0: analysis writes nothing — no viewpoints file, no history point, no result
                // replacement. The preview works from this in-memory snapshot; Apply saves it.

                var r = SceneAuditor.RunFullAudit(budgets, true);
                if (r == null)
                {
                    ShowNotification(new GUIContent(Strings.Get("ui.cancelled.run")));
                    return;
                }
                r.seconds = 0;

                var profile = StoredAutoProfile;
                var session = AutoOptimizer.Build(budgets, profile, loaded, set, AutoOptimizer.ProbeOcclusionBake());
                session.hotspots.AddRange(AutoOptimizer.Hotspots(set, budgets));
                session.pointsFile = set.filePath;
                session.pointsSnapshot = JsonUtility.ToJson(set, true);
                session.fingerprint = AutoOptimizer.SnapshotFingerprint(session);
                session.before = MaximaOf(r, set);
                autoSession = session;
                autoSelectedOp = session.ops.FirstOrDefault();
                session.selectedOpId = autoSelectedOp != null ? autoSelectedOp.id : "";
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
            string panelPref = "UnityTools.SceneAudit.AutoPanel." + PlayerSettings.productGUID;
            bool panelOpen = EditorPrefs.GetInt(panelPref, 1) != 0;
            EditorGUILayout.BeginHorizontal();
            bool nowPanelOpen = EditorGUILayout.Foldout(panelOpen, Strings.Get("ui.auto.panel.title"), true, EditorStyles.boldLabel);
            if (nowPanelOpen != panelOpen) EditorPrefs.SetInt(panelPref, nowPanelOpen ? 1 : 0);
            panelOpen = nowPanelOpen;
            GUILayout.Label("· " + Strings.Get(AutoOptimizer.ProfileKey(session.profile)), EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            var selected = session.Find(session.selectedOpId) ?? autoSelectedOp;
            if (GUILayout.Button(Strings.Get("ui.auto.panel.jump"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                JumpToWorst(session, selected);
            if (GUILayout.Button(Strings.Get("ui.auto.panel.isolate"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                IsolateAutoOp(session, selected);
            if (AutoOptimizeApply.IsolationOpen &&
                GUILayout.Button(Strings.Get("ui.auto.panel.back"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                AutoOptimizeApply.CloseCopy();
                Repaint();
            }
            EditorGUILayout.EndHorizontal();
            if (!panelOpen)
            {
                EditorGUILayout.EndVertical();
                GUILayout.Space(8f);
                EditorGUILayout.EndHorizontal();
                return;
            }

            if (session.failed)
            {
                string failedText = AutoOptimizer.FailText(session);
                GUILayout.Label(Strings.Format("ui.auto.panel.failed", failedText), wrapMini);
            }
            if (session.failedFolder.Length > 0)
            {
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(Strings.Format("ui.auto.failedFolder", session.failedFolder), wrapMini, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(Strings.Get("ui.auto.deleteFailedFolder"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                {
                    string folder = session.failedFolder;
                    EditorApplication.delayCall += () =>
                    {
                        if (EditorUtility.DisplayDialog(Strings.Get("ui.auto.title"),
                                Strings.Format("ui.auto.deleteFailed.ask", folder),
                                Strings.Get("ui.auto.deleteFailedFolder"), Strings.Get("ui.fix.cancel")))
                        {
                            if (AutoOptimizeApply.DeleteFailedFolder(session))
                                ShowNotification(new GUIContent(Strings.Format("ui.auto.failedDeleted", folder)));
                            else
                                EditorUtility.DisplayDialog(Strings.Get("ui.auto.title"), AutoOptimizer.FailText(session), Strings.Get("ui.fix.ok"));
                        }
                        Repaint();
                    };
                }
                EditorGUILayout.EndHorizontal();
            }
            if (session.copyFolder.Length > 0)
                GUILayout.Label(Strings.Format("ui.auto.panel.copy", session.copyFolder), wrapMini);
            if (session.keptOldCopyPath.Length > 0)
                GUILayout.Label(Strings.Format("ui.auto.panel.keptOld", session.keptOldCopyPath, session.keptOldCopyReason), wrapMini);
            if (session.appliedIds.Count > 0)
            {
                GUILayout.Label(Strings.Format("ui.auto.panel.applied", session.appliedIds.Count, session.ops.Count), wrapMini);
                if (session.hasAfter)
                {
                    var before = session.before;
                    var after = session.after;
                    // One metric family on both sides: frame maxima only when both sides have them.
                    bool frame = before.hasFrame && after.hasFrame;
                    long bTris = frame ? before.frameTris : before.sceneTris;
                    long aTris = frame ? after.frameTris : after.sceneTris;
                    int bDc = frame ? before.frameDrawCalls : (int)before.drawCalls;
                    int aDc = frame ? after.frameDrawCalls : (int)after.drawCalls;
                    GUILayout.Label(Strings.Format("ui.auto.panel.beforeAfter",
                        FormatNumber(bTris), FormatNumber(aTris), FormatNumber(bDc), FormatNumber(aDc)), wrapMini);
                }
                autoPanelScroll = EditorGUILayout.BeginScrollView(autoPanelScroll, GUILayout.Height(150f));
                foreach (var id in session.appliedIds)
                {
                    var op = session.Find(id);
                    if (op == null) continue;
                    EditorGUILayout.BeginHorizontal();
                    string line = Strings.Format(op.titleKey, op.titleArgs);
                    if (op.realizedMB >= 0 || op.realizedDrawCalls >= 0 || op.realizedTris >= 0)
                        line += " · " + Strings.Format("ui.auto.realized",
                            AutoOptimizeWindowGain(op));
                    if (GUILayout.Button(line, session.selectedOpId == id ? EditorStyles.boldLabel : EditorStyles.label, GUILayout.ExpandWidth(true)))
                    {
                        session.selectedOpId = id;
                        autoSelectedOp = op;
                        Repaint();
                    }
                    if (GUILayout.Button(Strings.Get("ui.auto.panel.rollbackOne"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        string rollbackId = id;
                        EditorApplication.delayCall += () =>
                        {
                            if (AutoOptimizeApply.RollbackOne(session, rollbackId))
                                ShowNotification(new GUIContent(Strings.Format("ui.auto.rollbackNote", 1)));
                            else if (session.failError.Length > 0)
                                EditorUtility.DisplayDialog(Strings.Get("ui.auto.title"), AutoOptimizer.FailText(session), Strings.Get("ui.fix.ok"));
                            Repaint();
                        };
                    }
                    EditorGUILayout.EndHorizontal();
                }
                EditorGUILayout.EndScrollView();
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

        // Worst counted viewpoint for the selected operation: the point whose worst direction
        // counts the most of this operation's objects (diagnostics of 3.1.x); fallback: top hot spot.
        void JumpToWorst(AutoOptimizeSession session, AutoOp op)
        {
            var set = ViewpointSet.Load(session.originalScenes);
            try
            {
                if (op != null && set.points.Any(p => p.Estimated))
                {
                    var wanted = new HashSet<string>(op.objectKeys.Select(k =>
                    {
                        var parts = k.Split(new[] { '|' }, 2);
                        return parts.Length == 2 ? parts[1] : k;
                    }));
                    Viewpoint best = null;
                    double bestScore = -1;
                    foreach (var p in set.points.Where(p => p.Estimated && !set.OutsideZone(p)))
                    {
                        var diag = ViewpointEstimator.Diagnostics(p, p.worst, budgets, set.walls);
                        // Normalized by the user's budgets (shares), never a raw DC-weighted sum.
                        double score = 0;
                        foreach (var entry in diag.counted)
                            foreach (var go in entry.objects)
                                if (wanted.Contains(AuditContext.PathOf(go.transform)))
                                    score += (double)entry.tris / Math.Max(1, budgets.sceneTrisWarning) +
                                             (double)entry.drawCalls / Math.Max(1, budgets.drawCallsWarning);
                        if (score > bestScore) { bestScore = score; best = p; }
                    }
                    if (best != null && bestScore > 0)
                    {
                        var worst = best.Worst;
                        LookFrom(best.position, worst != null ? worst.yaw : best.yaw, worst != null ? worst.pitch : best.pitch);
                        return;
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(set);
            }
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
                if (!AutoOptimizeApply.OpenCopy(session))
                {
                    EditorUtility.DisplayDialog(Strings.Get("ui.auto.title"), AutoOptimizer.FailText(session), Strings.Get("ui.fix.ok"));
                    return;
                }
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
