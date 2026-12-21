using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityTools.SceneOptimization;

namespace AuditTestsEditor
{
    // 3.3.0 safety-and-UX: hypothesis reproductions (9.1-9.5), corrupt state files, budget
    // validation, scoped dirty-scene refusal and the CLI argument conflict.
    public static partial class AuditTestViewpoints
    {
        public static void RunSafety330()
        {
            Run("safety330", SafetyChecks);
        }

        static AuditIssue SafetyIssue(string checkId, string objectPath)
        {
            return new AuditIssue { checkId = checkId, objectPath = objectPath, scenePath = "Assets/S.unity" };
        }

        static void SafetyChecks()
        {
            // 9.1: two rows of one check on one object (one key) are counted as rows, not keys.
            var o1 = SafetyIssue("X", "Obj"); o1.inScenes = 3;
            var o2 = SafetyIssue("X", "Obj"); o2.inScenes = 5;
            var f1 = SafetyIssue("X", "Obj");
            var f2 = SafetyIssue("X", "Obj");
            var f3 = SafetyIssue("X", "Other");
            int went, left, added;
            Recheck.MatchCounts(new List<AuditIssue> { o1, o2 }, new List<AuditIssue> { f1, f2, f3 }, out went, out left, out added);
            Check(went == 0 && left == 2 && added == 1, "9.1 two rows of one key match as a queue, got went=" + went + " left=" + left + " added=" + added);
            Check(f1.inScenes == 3 && f2.inScenes == 5, "9.1 inScenes provenance follows the queue");

            // 9.2: same mtime, different contents — the frame-rate cache must notice.
            var scriptPath = Path.Combine(Application.temporaryCachePath, "frs-safety330.cs");
            Directory.CreateDirectory(Path.GetDirectoryName(scriptPath));
            File.WriteAllText(scriptPath, "class C { void M() { Application.targetFrameRate = 60; } }");
            var stamp = File.GetLastWriteTimeUtc(scriptPath);
            var first = FrameRateScripts.Find(new[] { scriptPath });
            File.WriteAllText(scriptPath, "class C { void M() { } } // different content, restored below");
            File.SetLastWriteTimeUtc(scriptPath, stamp);
            var second = FrameRateScripts.Find(new[] { scriptPath });
            Check(first.Count == 1 && second.Count == 0, "9.2 same-mtime content change is re-read (first=" + first.Count + ", second=" + second.Count + ")");
            File.Delete(scriptPath);

            // 9.2b: an assignment text inside a string literal or a comment is not an assignment;
            // a real assignment in code still is (the 17 full-run failures were this false positive).
            string literalSample = "class C{ string s = \"" + "Application.targetFrameRate = 60;" + "\"; }";
            Check(FrameRateScripts.Assigned(literalSample).Length == 0,
                "9.2b assignment inside a string literal is not detected");
            Check(FrameRateScripts.Assigned("// Application.targetFrameRate = 60\nclass C{}").Length == 0,
                "9.2b assignment inside a comment is not detected");
            Check(FrameRateScripts.Assigned("void M(){ Application.targetFrameRate = 60; }").SequenceEqual(new[] { FrameRateScripts.TargetFrameRate }),
                "9.2b a real assignment in code is still detected");

            // 2.2: hand-edited budgets are validated on load, with named corrections.
            var budgets = new VRBudgets();
            budgets.drawCallsWarning = 0;
            budgets.drawCallsCritical = -5;
            budgets.renderScale = 9999;
            budgets.transparentWarningPercent = 0;
            budgets.transparentCriticalPercent = 0;
            var notes = budgets.Validate();
            Check(budgets.drawCallsWarning > 0 && budgets.drawCallsCritical >= budgets.drawCallsWarning &&
                  budgets.renderScale == VRBudgets.RenderScaleMax && budgets.transparentWarningPercent > 0,
                "2.2 zero/negative thresholds and out-of-range render scale are corrected");
            Check(notes.Count >= 3, "2.2 corrections are named for the window (" + notes.Count + ")");

            // 2.1: a corrupt accepted file survives the next save as a .broken- copy.
            var acceptedPath = AcceptedList.FilePath;
            string acceptedBefore = File.Exists(acceptedPath) ? File.ReadAllText(acceptedPath) : null;
            var backupsBefore = Directory.Exists(Path.GetDirectoryName(acceptedPath))
                ? Directory.GetFiles(Path.GetDirectoryName(acceptedPath), "SceneOptimizationAuditorAccepted.json.broken-*").ToList()
                : new List<string>();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(acceptedPath));
                File.WriteAllText(acceptedPath, "{ this is not json");
                var loaded = AcceptedList.Load();
                Check(loaded.loadBroken, "2.1 corrupt accepted file is marked broken on load");
                loaded.entries.Add(new AcceptedList.Entry { checkId = "X", key = "k", date = "2026-12-21" });
                loaded.Save();
                var backupsAfter = Directory.GetFiles(Path.GetDirectoryName(acceptedPath), "SceneOptimizationAuditorAccepted.json.broken-*");
                Check(backupsAfter.Length > backupsBefore.Count, "2.1 a .broken- copy exists after the next save");
                Check(backupsAfter.Any(b => File.ReadAllText(b).Contains("not json")), "2.1 the .broken- copy holds the unreadable original");
                foreach (var b in backupsAfter) if (!backupsBefore.Contains(b)) File.Delete(b);
            }
            finally
            {
                if (acceptedBefore == null) { if (File.Exists(acceptedPath)) File.Delete(acceptedPath); }
                else File.WriteAllText(acceptedPath, acceptedBefore);
            }

            // 2.1 (budgets + history): a corrupt budgets/history file also survives its next save.
            {
                var budgetsPath = VRBudgets.FilePath;
                string budgetsBefore = File.Exists(budgetsPath) ? File.ReadAllText(budgetsPath) : null;
                var budgetsBackups = Directory.Exists(Path.GetDirectoryName(budgetsPath))
                    ? Directory.GetFiles(Path.GetDirectoryName(budgetsPath), "SceneOptimizationAuditor.json.broken-*").ToList()
                    : new List<string>();
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(budgetsPath));
                    File.WriteAllText(budgetsPath, "{ broken budgets");
                    var corrupt = VRBudgets.Load();
                    Check(corrupt.loadBroken, "2.1 corrupt budgets file is marked broken on load");
                    Check(corrupt.Save(), "2.1 budgets save after a broken load succeeds");
                    var afterBackups = Directory.GetFiles(Path.GetDirectoryName(budgetsPath), "SceneOptimizationAuditor.json.broken-*");
                    Check(afterBackups.Length > budgetsBackups.Count && afterBackups.Any(b => File.ReadAllText(b).Contains("broken budgets")),
                        "2.1 corrupt budgets original kept as a .broken- copy");
                    foreach (var b in afterBackups) if (!budgetsBackups.Contains(b)) File.Delete(b);
                }
                finally
                {
                    if (budgetsBefore == null) { if (File.Exists(budgetsPath)) File.Delete(budgetsPath); }
                    else File.WriteAllText(budgetsPath, budgetsBefore);
                }

                var historyPath = Path.Combine(Application.temporaryCachePath, "safety330-history.json");
                var historyBackup = historyPath + ".broken-*";
                foreach (var stale in Directory.GetFiles(Application.temporaryCachePath, "safety330-history.json.broken-*")) File.Delete(stale);
                try
                {
                    File.WriteAllText(historyPath, "{ broken history");
                    var corruptHistory = AuditHistory.Load(historyPath);
                    Check(corruptHistory.loadBroken, "2.1 corrupt history file is marked broken on load");
                    corruptHistory.Save(historyPath);
                    Check(Directory.GetFiles(Application.temporaryCachePath, "safety330-history.json.broken-*").Length == 1,
                        "2.1 corrupt history original kept as a .broken- copy");
                }
                finally
                {
                    if (File.Exists(historyPath)) File.Delete(historyPath);
                    foreach (var b in Directory.GetFiles(Application.temporaryCachePath, "safety330-history.json.broken-*")) File.Delete(b);
                }
            }

            // 4.4: a bad format template never reaches the window with placeholders.
            var formatted = Strings.Format("ui.apply.done", "only-one");
            Check(!formatted.Contains("{1}"), "4.4 missing format argument leaves no placeholder in the window text");

            // 3.1: the dirty-scene refusal is scoped to the affected scenes and names the scene.
            AuditTestScene.Build("base");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            Check(AutoOptimizer.DirtyAffectedSceneName(new[] { scene.path }).Length > 0,
                "3.1 a dirty affected scene is named");
            Check(AutoOptimizer.DirtyAffectedSceneName(new[] { "Assets/Elsewhere.unity" }).Length == 0,
                "3.1 an unrelated dirty scene does not block");
            EditorSceneManager.SaveScene(scene);

            // 9.3: a viewpoint name holding the strip needle text must not corrupt the JSON.
            var auditBudgets = new VRBudgets();
            var result = SceneAuditor.RunFullAudit(auditBudgets, false);
            var set = ViewpointSet.Load(result.scenePaths);
            try
            {
                var point = set.AddManual(Vector3.zero, 0f);
                point.kind = ViewpointKind.Teleport; // Name falls back to objectName for this kind.
                point.objectName = "evil \"diagnostics\": { \"hasDiagnostics\": false}";
                point.directions.Add(new ViewDirection());
                point.worst = 0;
                set.estimatedAt = "safety330";
                var json = ReportExporter.ToJson(result, null, set);
                var dto = JsonUtility.FromJson<ReportExporter.ReportDto>(json);
                Check(dto.viewpoints.points.Any(p => p.name != null && p.name.Contains("evil")),
                    "9.3 hostile viewpoint name survives ToJson and parses back");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(set);
            }

            // 9.4: conflicting CLI scopes fail with no report; a missing scene fails too.
            var reportPath = Path.Combine(Application.temporaryCachePath, "safety330-cli.json");
            if (File.Exists(reportPath)) File.Delete(reportPath);
            int conflictCode = ReportExporter.RunWithArgs(new[]
            {
                "-auditFolder", "Assets", "-auditScene", "Assets/X.unity", "-auditReport", reportPath
            });
            Check(conflictCode != 0 && !File.Exists(reportPath), "9.4 -auditFolder + -auditScene exits non-zero and writes no report");

            // 1.1/1.2: a snapshot session refuses stale and lighting applies before writing the
            // points file, and a failed snapshot save keeps snapshot and fingerprint for a retry.
            {
                var autoPath = AutoScene();
                var autoBudgets = new VRBudgets();
                var autoSet = AutoSet(autoPath);
                try
                {
                    var session = AutoOptimizer.Build(autoBudgets, AutoProfile.Balanced, OriginalScenes(autoPath),
                        autoSet, AutoOptimizer.ProbeOcclusionBake());
                    session.pointsSnapshot = JsonUtility.ToJson(autoSet, true);
                    session.pointsFile = autoSet.filePath;
                    session.fingerprint = AutoOptimizer.SnapshotFingerprint(session);
                    Directory.CreateDirectory(Path.GetDirectoryName(session.pointsFile));
                    string pointsBefore = File.Exists(session.pointsFile) ? File.ReadAllText(session.pointsFile) : null;
                    var anyOp = session.ops.FirstOrDefault(o => !o.prepOnly) ?? session.ops.FirstOrDefault();
                    Check(anyOp != null && !AutoOptimizer.IsStale(session), "1.2 fresh snapshot session is not stale");
                    var lightOp = session.ops.FirstOrDefault(o => o.Lighting);
                    if (lightOp != null)
                    {
                        session.lightingConfirmed = false;
                        Check(!AutoOptimizeApply.Apply(session, new List<AutoOp> { lightOp }),
                            "1.2 lighting refusal applies nothing");
                        string pointsAfterLight = File.Exists(session.pointsFile) ? File.ReadAllText(session.pointsFile) : null;
                        Check(pointsAfterLight == pointsBefore && session.pointsSnapshot.Length > 0,
                            "1.2 lighting refusal wrote no points file and kept the snapshot");
                    }
                    var sceneBytes = File.ReadAllBytes(autoPath);
                    File.AppendAllText(autoPath, "\n# safety330 stale\n");
                    Check(AutoOptimizer.IsStale(session), "1.2 a scene file change makes the snapshot stale");
                    Check(!AutoOptimizeApply.Apply(session, new List<AutoOp> { anyOp }), "1.2 stale Apply refuses");
                    string pointsAfterStale = File.Exists(session.pointsFile) ? File.ReadAllText(session.pointsFile) : null;
                    Check(pointsAfterStale == pointsBefore, "1.2 stale Apply wrote no points file");
                    File.WriteAllBytes(autoPath, sceneBytes);
                    string fingerprintBefore = session.fingerprint;
                    string snapshotBefore = session.pointsSnapshot;
                    string goodPoints = session.pointsFile;
                    session.pointsFile = Path.Combine(Path.GetDirectoryName(goodPoints), "safety330-points-dir");
                    Directory.CreateDirectory(session.pointsFile);
                    Check(!AutoOptimizer.SavePointsSnapshot(session), "1.2 a failed points save reports failure");
                    Check(session.pointsSnapshot == snapshotBefore && session.fingerprint == fingerprintBefore,
                        "1.2 a failed save keeps the snapshot and the fingerprint");
                    Directory.Delete(session.pointsFile);
                    session.pointsFile = goodPoints;
                    Check(AutoOptimizer.SavePointsSnapshot(session) && session.pointsSnapshot.Length == 0 && File.Exists(goodPoints),
                        "1.2 snapshot saves on retry and clears");
                    if (pointsBefore == null && File.Exists(goodPoints)) File.Delete(goodPoints);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(autoSet);
                }
            }

            // 3.2: a failed copy folder is deletable only while it matches the failure-time manifest.
            {
                var failSession = new AutoOptimizeSession
                {
                    budgets = new VRBudgets(),
                    originalScenes = new[] { "Assets/DoesNotExistSafety330.unity" }
                };
                failSession.fingerprint = AutoOptimizer.SessionFingerprint(failSession);
                string failedFolder = null;
                try
                {
                    var dummy = new AutoOp { id = "safety330-fail", kind = AutoOpKind.Textures, selected = true };
                    Check(!AutoOptimizeApply.Apply(failSession, new List<AutoOp> { dummy }) && failSession.failedFolder.Length > 0,
                        "3.2 a failed apply records the failed folder");
                    failedFolder = failSession.failedFolder;
                    Check(Directory.Exists(failedFolder) && failSession.failedManifest.Count > 0,
                        "3.2 the failure-time manifest was captured");
                    File.WriteAllText(Path.Combine(failedFolder, "user-note.txt"), "mine");
                    Check(!AutoOptimizeApply.DeleteFailedFolder(failSession) && File.Exists(Path.Combine(failedFolder, "user-note.txt")),
                        "3.2 delete refuses after a user file appears (manifest mismatch)");
                    File.Delete(Path.Combine(failedFolder, "user-note.txt"));
                    Check(AutoOptimizeApply.DeleteFailedFolder(failSession) && !Directory.Exists(failedFolder),
                        "3.2 the verified failed folder deletes");
                    failedFolder = null;
                }
                finally
                {
                    if (failedFolder != null && Directory.Exists(failedFolder))
                    {
                        Directory.Delete(failedFolder, true);
                        AssetDatabase.Refresh();
                    }
                }
            }

            // 4.1/4.2: visible scope through the real window predicate, and the apply outcome.
            {
                AuditTestScene.Build("base");
                var wb = new VRBudgets();
                var wr = SceneAuditor.RunFullAudit(wb, false);
                var win = EditorWindow.CreateInstance<AuditorWindow>();
                try
                {
                    var type = typeof(AuditorWindow);
                    const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;
                    type.GetField("result", F).SetValue(win, wr);
                    var wgroups = IssueGroup.Build(wr.issues);
                    type.GetField("groups", F).SetValue(win, wgroups);
                    var showArr = (bool[])type.GetField("show", F).GetValue(win);
                    for (int i = 0; i < showArr.Length; i++) showArr[i] = true;
                    showArr[(int)Severity.Critical] = false;
                    var safe = (List<AuditIssue>)type.GetMethod("SafeFixes", F).Invoke(win, null);
                    int expected = wgroups.Where(g => g.severity != Severity.Critical)
                        .SelectMany(g => g.issues.Where(i => !i.accepted && i.fixKind == FixKind.Safe && i.AutoFixable)).Count();
                    Check(!safe.Any(i => i.severity == Severity.Critical) && safe.Count == expected,
                        "4.1 SafeFixes excludes hidden critical issues and counts only the visible set (" + safe.Count + " vs " + expected + ")");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(win);
                }

                var go = new GameObject("SafetyFixTarget");
                try
                {
                    var okIssue = new AuditIssue { checkId = "SAFE_OK", objectPath = "SafetyFixTarget" };
                    okIssue.SetFix(FixKind.Safe, go, false, () => { });
                    var badIssue = new AuditIssue { checkId = "SAFE_BAD", objectPath = "SafetyFixTarget" };
                    badIssue.SetFix(FixKind.Safe, go, false, () => { throw new InvalidOperationException("boom"); });
                    var outcome = AutoFixer.ApplyWithOutcome(new List<AuditIssue> { okIssue, badIssue });
                    Check(outcome.applied == 1 && outcome.requested == 2 && outcome.failures.Count == 1 && outcome.failures[0].Contains("boom"),
                        "4.2 outcome reports applied 1 of 2 and names the failure reason");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }

            // 5.x: cancelling an estimate reports not-done and keeps the set's estimate stamp.
            {
                var eset = ViewpointSet.Load(new[] { UnityEngine.SceneManagement.SceneManager.GetActiveScene().path });
                try
                {
                    eset.AddManual(Vector3.zero, 0f);
                    bool done = ViewpointEstimator.Estimate(eset, eset.points, false, (name, share) => true, new VRBudgets());
                    Check(!done, "5.x cancelled estimate returns not-done");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(eset);
                }
            }

            // 7.1: the scene stamp carries a content hash, so a same-stat rewrite still differs.
            {
                var seedBytes = File.ReadAllBytes(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
                var dir = Application.temporaryCachePath;
                var fileA = Path.Combine(dir, "safety330-stamp-a.unity");
                var fileB = Path.Combine(dir, "safety330-stamp-b.unity");
                try
                {
                    File.WriteAllBytes(fileA, seedBytes);
                    var altered = (byte[])seedBytes.Clone();
                    if (altered.Length > 100) altered[100] = (byte)(altered[100] ^ 0xFF);
                    File.WriteAllBytes(fileB, altered);
                    var stampTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                    File.SetLastWriteTimeUtc(fileA, stampTime);
                    File.SetLastWriteTimeUtc(fileB, stampTime);
                    string hashA = ViewpointSet.ScenesStamp(new[] { fileA });
                    string hashB = ViewpointSet.ScenesStamp(new[] { fileB });
                    string tailA = hashA.Substring(hashA.LastIndexOf(':') + 1);
                    string tailB = hashB.Substring(hashB.LastIndexOf(':') + 1);
                    Check(new FileInfo(fileA).Length == new FileInfo(fileB).Length && tailA != tailB && tailA != "empty",
                        "7.1 same ticks+length with different bytes gives different stamp hashes");
                }
                finally
                {
                    if (File.Exists(fileA)) File.Delete(fileA);
                    if (File.Exists(fileB)) File.Delete(fileB);
                }
            }

            // 8.x: per-project filter prefs key and the two-row run bar threshold, via reflection.
            {
                var win2 = EditorWindow.CreateInstance<AuditorWindow>();
                try
                {
                    var pref = (string)typeof(AuditorWindow).GetProperty("ShowPref",
                        BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                    Check(pref.Contains(PlayerSettings.productGUID.ToString()), "8.4 severity prefs are keyed per project");
                    win2.position = new Rect(0f, 0f, 560f, 460f);
                    float h560 = (float)typeof(AuditorWindow).GetProperty("RunBarActualHeight",
                        BindingFlags.NonPublic | BindingFlags.Instance).GetValue(win2);
                    win2.position = new Rect(0f, 0f, 900f, 600f);
                    float h900 = (float)typeof(AuditorWindow).GetProperty("RunBarActualHeight",
                        BindingFlags.NonPublic | BindingFlags.Instance).GetValue(win2);
                    Check(h560 == 56f && h900 == 36f, "8.1 run bar is two-row at 560 px and one-row wide (" + h560 + "/" + h900 + ")");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(win2);
                }
            }

            // 9.4 (partial): one good scene + one missing scene in CLI mode — no complete report.
            {
                AuditTestScene.Build("base");
                var seed = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
                var partialReport = Path.Combine(Application.temporaryCachePath, "safety330-partial.json");
                if (File.Exists(partialReport)) File.Delete(partialReport);
                int partialCode = ReportExporter.RunWithArgs(new[]
                {
                    "-auditScene", seed + ",Assets/DoesNotExistSafety330.unity", "-auditReport", partialReport
                });
                Check(partialCode != 0 && !File.Exists(partialReport),
                    "9.4 one bad scene of two exits non-zero and writes no partial-as-complete report");
            }

            // 3.3: an interactive multi-scene run with an unrelated dirty scene loaded audits the
            // closed scene additively and leaves the dirty scene loaded and untouched.
            {
                AuditTestScene.Build("base");
                var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                string closedPath = null;
                foreach (var candidate in Directory.GetFiles("Assets/AuditGenerated/Scenes", "*.unity"))
                {
                    var assetPath = candidate.Replace('\\', '/');
                    if (!UnityEngine.SceneManagement.SceneManager.GetSceneByPath(assetPath).isLoaded)
                    {
                        closedPath = assetPath;
                        break;
                    }
                }
                if (closedPath != null)
                {
                    EditorSceneManager.MarkSceneDirty(active);
                    var run = AuditScope.RunScenes(new List<string> { closedPath }, new VRBudgets(), true, ScopeKind.Scenes, null);
                    Check(run != null, "3.3 closed scene audits while a dirty scene is loaded");
                    Check(active.isLoaded && active.isDirty,
                        "3.3 the unrelated dirty scene is still loaded and untouched after the run");
                    EditorSceneManager.SaveScene(active);
                }
                else
                {
                    log.AppendLine("info: 3.3 skipped, every generated scene is loaded");
                }
            }

            // 9.5: price of one fresh scene collection (the shared-cache miss path).
            var watch = Stopwatch.StartNew();
            var cache = ViewpointEstimator.Collect("");
            watch.Stop();
            log.AppendLine("info: 9.5 Collect took " + watch.ElapsedMilliseconds + " ms, items=" + cache.items.Count +
                           " (shared cache hits during one estimate reuse it; only a stamp mismatch re-collects)");
            Check(cache.items.Count > 0 && watch.ElapsedMilliseconds < 5000,
                "9.5 seed collection is non-empty and fast (" + cache.items.Count + " items, " + watch.ElapsedMilliseconds + " ms)");
        }
    }
}
