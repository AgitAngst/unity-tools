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

            // Same-stat rewrite through the FRESH stamp (reuse decisions bypass the TTL window):
            // one file, same length, same mtime, one byte changed — immediately different.
            {
                var file = Path.Combine(Application.temporaryCachePath, "safety330-samestat.bin");
                try
                {
                    var bytes = new byte[4096];
                    for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i % 251);
                    File.WriteAllBytes(file, bytes);
                    var when = new DateTime(2026, 2, 2, 2, 2, 2, DateTimeKind.Utc);
                    File.SetLastWriteTimeUtc(file, when);
                    string before = ViewpointSet.ScenesStampFresh(new[] { file });
                    bytes[2000] = (byte)(bytes[2000] ^ 0xFF);
                    File.WriteAllBytes(file, bytes);
                    File.SetLastWriteTimeUtc(file, when);
                    string after = ViewpointSet.ScenesStampFresh(new[] { file });
                    Check(before != after, "same-stat one-file rewrite changes the fresh stamp immediately");
                }
                finally
                {
                    if (File.Exists(file)) File.Delete(file);
                }
            }

            // Backup failure: an exclusively locked broken budgets file aborts Save (false) and
            // keeps the broken original byte-identical — never overwritten without its copy.
            {
                var budgetsPath = VRBudgets.FilePath;
                string budgetsOrig = File.Exists(budgetsPath) ? File.ReadAllText(budgetsPath) : null;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(budgetsPath));
                    File.WriteAllText(budgetsPath, "{ locked broken budgets");
                    var corrupt = VRBudgets.Load();
                    bool saved;
                    using (var locked = new FileStream(budgetsPath, FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        saved = corrupt.Save();
                    }
                    Check(!saved, "backup failure makes budgets Save return false");
                    Check(File.ReadAllText(budgetsPath).Contains("locked broken budgets"),
                        "aborted save kept the broken budgets file intact");
                }
                finally
                {
                    if (budgetsOrig == null) { if (File.Exists(budgetsPath)) File.Delete(budgetsPath); }
                    else File.WriteAllText(budgetsPath, budgetsOrig);
                }
            }

            // Rebuild after a profile switch keeps the snapshot fingerprint (never stale-by-construction).
            {
                var autoPath = AutoScene();
                var autoBudgets = new VRBudgets();
                var autoSet = AutoSet(autoPath);
                var window = EditorWindow.CreateInstance<AutoOptimizeWindow>();
                try
                {
                    var session = AutoOptimizer.Build(autoBudgets, AutoProfile.Balanced, OriginalScenes(autoPath),
                        autoSet, AutoOptimizer.ProbeOcclusionBake());
                    session.pointsSnapshot = JsonUtility.ToJson(autoSet, true);
                    session.pointsFile = autoSet.filePath;
                    session.fingerprint = AutoOptimizer.SnapshotFingerprint(session);
                    session.profile = AutoProfile.Performance;
                    var type = typeof(AutoOptimizeWindow);
                    const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;
                    type.GetField("session", F).SetValue(window, session);
                    type.GetField("budgets", F).SetValue(window, autoBudgets);
                    type.GetMethod("Rebuild", F).Invoke(window, null);
                    Check(session.ops.Count > 0 && !AutoOptimizer.IsStale(session) &&
                          session.fingerprint == AutoOptimizer.SnapshotFingerprint(session),
                        "profile Rebuild keeps the snapshot fingerprint fresh (ops=" + session.ops.Count + ")");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(window);
                    UnityEngine.Object.DestroyImmediate(autoSet);
                }
            }

            // OpenCopy refusal: a dirty loaded scene blocks isolation by name, nothing opens.
            {
                AuditTestScene.Build("base");
                var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                string closedPath = null;
                foreach (var candidate in Directory.GetFiles("Assets/AuditGenerated/Scenes", "*.unity"))
                {
                    var assetPath = candidate.Replace('\\', '/');
                    if (!UnityEngine.SceneManagement.SceneManager.GetSceneByPath(assetPath).isLoaded) { closedPath = assetPath; break; }
                }
                if (closedPath != null)
                {
                    EditorSceneManager.MarkSceneDirty(activeScene);
                    var iso = new AutoOptimizeSession
                    {
                        budgets = new VRBudgets(),
                        originalScenes = new[] { activeScene.path },
                        copyScenes = new[] { closedPath }
                    };
                    Check(AutoOptimizeApply.FirstDirtyLoadedSceneName() == activeScene.path,
                        "dirty loaded scene is named by the shared guard");
                    Check(!AutoOptimizeApply.OpenCopy(iso) && iso.failKey == "ui.auto.fail.dirtyScene" && iso.failArg == activeScene.path,
                        "OpenCopy refuses a dirty loaded scene by name");
                    Check(!UnityEngine.SceneManagement.SceneManager.GetSceneByPath(closedPath).isLoaded,
                        "OpenCopy refusal opened nothing");
                    EditorSceneManager.SaveScene(activeScene);
                }
            }

            // Isolation, exact numbers: scene B (grid meshes, a wall collider, a point light, a
            // stereo camera, one saved viewpoint with walls on) audited alone vs additively next
            // to a dirty scene A whose in-memory-only marker objects sit in the same frustum and
            // wall path. Every number of B must match B alone; A stays loaded and dirty.
            {
                var budgets2 = new VRBudgets();
                string pathB = NewScene("SafetyIso-B");
                MeshObject("BGrid1", AuditTestAssets.Grid12k, new Vector3(0f, 1.7f, 5f), AuditTestAssets.Plain);
                MeshObject("BGrid2", AuditTestAssets.Grid12k, new Vector3(2f, 1.7f, 6f), AuditTestAssets.Plain);
                MeshObject("BGrid3", AuditTestAssets.Grid30k, new Vector3(-2f, 1.7f, 7f), AuditTestAssets.Plain);
                Box("BWall", new Vector3(0f, 1.7f, 2.5f), new Vector3(6f, 4f, 0.3f), AuditTestAssets.Plain, true);
                var bCam = new GameObject("Main Camera");
                var cam = bCam.AddComponent<Camera>();
                cam.stereoTargetEye = StereoTargetEyeMask.Both;
                bCam.AddComponent<AudioListener>();
                var bLight = new GameObject("BLight");
                bLight.AddComponent<Light>().type = LightType.Point;
                bLight.transform.position = new Vector3(0f, 2f, 3f);
                EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
                var setB = ViewpointSet.Load(new[] { pathB });
                try
                {
                    setB.points.Clear();
                    setB.walls = true;
                    var eye = setB.AddManual(new Vector3(0f, 1.7f, 0f), 0f);
                    eye.pitch = 0f;
                    setB.Save();
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(setB);
                }

                EditorSceneManager.OpenScene(pathB, OpenSceneMode.Single);
                var alone = SceneAuditor.RunFullAudit(budgets2, false);
                long aloneTris = alone.sceneTris;
                long aloneDc = alone.drawCallEstimate;
                double aloneTex = alone.textureMemoryMB;
                long aloneFrameDc = alone.frame != null ? alone.frame.drawCalls : -1;
                long aloneFrameTris = alone.frame != null ? alone.frame.tris : -1;
                double aloneLightMB = alone.lighting != null ? alone.lighting.MB : -1;
                Check(aloneTris > 0 && aloneFrameDc > 0,
                    "isolation fixture is discriminating (alone tris=" + aloneTris + ", frame dc=" + aloneFrameDc + ")");

                string pathA = NewScene("SafetyIso-A");
                MeshObject("ASeed", AuditTestAssets.Grid12k, new Vector3(9f, 9f, 9f), AuditTestAssets.Plain);
                EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
                var sceneA = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                // In-memory-only markers in A, exactly where B's frustum and wall rays look:
                // unscoped collection would count them, scoped collection must not.
                MeshObject("AMarker1", AuditTestAssets.Grid30k, new Vector3(0f, 1.7f, 5f), AuditTestAssets.Plain);
                MeshObject("AMarker2", AuditTestAssets.Grid30k, new Vector3(1f, 1.7f, 6f), AuditTestAssets.Plain);
                Box("AMarkerWall", new Vector3(0f, 1.7f, 1f), new Vector3(6f, 4f, 0.3f), AuditTestAssets.Plain, true);
                var aLight = new GameObject("ALightMarker");
                aLight.AddComponent<Light>().type = LightType.Point;
                aLight.transform.position = new Vector3(0f, 2f, 4f);
                EditorSceneManager.MarkSceneDirty(sceneA);
                Check(UnityEngine.SceneManagement.SceneManager.GetSceneByPath(pathA).isDirty, "isolation fixture: A is dirty from its in-memory markers");

                AuditResult captured = null;
                var mergedRun = AuditScope.RunScenes(new List<string> { pathB }, budgets2, true, ScopeKind.Scenes,
                    part => captured = part);
                Check(mergedRun != null && captured != null, "isolation additive run returns B's part");
                if (captured != null)
                {
                    long capFrameDc = captured.frame != null ? captured.frame.drawCalls : -1;
                    long capFrameTris = captured.frame != null ? captured.frame.tris : -1;
                    double capLightMB = captured.lighting != null ? captured.lighting.MB : -1;
                    Check(captured.sceneTris == aloneTris && captured.drawCallEstimate == aloneDc,
                        "isolation: B tris/draw calls match B alone (" + captured.sceneTris + "/" + aloneTris + ", " + captured.drawCallEstimate + "/" + aloneDc + ")");
                    Check(Math.Abs(captured.textureMemoryMB - aloneTex) < 0.01,
                        "isolation: B texture memory matches B alone (" + captured.textureMemoryMB.ToString("F2") + " vs " + aloneTex.ToString("F2") + ")");
                    Check(capFrameDc == aloneFrameDc && capFrameTris == aloneFrameTris && capFrameDc > 0,
                        "isolation: B frame numbers match B alone (" + capFrameDc + "/" + aloneFrameDc + " dc, " + capFrameTris + "/" + aloneFrameTris + " tris)");
                    Check(Math.Abs(capLightMB - aloneLightMB) < 0.01,
                        "isolation: B lightmap memory matches B alone (" + capLightMB.ToString("F2") + " vs " + aloneLightMB.ToString("F2") + ")");
                }
                var sceneAAfter = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(pathA);
                Check(sceneAAfter.isLoaded && sceneAAfter.isDirty, "isolation: dirty A untouched by the additive run");
                EditorSceneManager.SaveScene(sceneA);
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

        public static void RunPolish340()
        {
            Run("polish340", PolishChecks);
        }

        static double ContrastLum(Color c)
        {
            Func<float, float> f = v => v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
            return 0.2126 * f(c.r) + 0.7152 * f(c.g) + 0.0722 * f(c.b);
        }

        static double ContrastOf(Color text, Color bg)
        {
            double a = ContrastLum(text), b = ContrastLum(bg);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }

        static void PolishChecks()
        {
            // 1.x: text contrast >= 4.5:1 in both skins. Backgrounds are the editor's own window
            // colours sampled from the 3.4.0 before/after screenshots (dark #3C3C3C, light #CBCBCB);
            // the text colours are the production per-skin values.
            var bgs = new[] { new Color32(0x3C, 0x3C, 0x3C, 0xFF), new Color32(0xCB, 0xCB, 0xCB, 0xFF) };
            for (int skin = 0; skin < 2; skin++)
            {
                bool pro = skin == 0;
                var pairs = new Dictionary<string, Color>
                {
                    { "TextCritical", AuditorWindow.TextCriticalFor(pro) },
                    { "TextWarning", AuditorWindow.TextWarningFor(pro) },
                    { "TextOk", AuditorWindow.TextOkFor(pro) },
                    { "Link", AuditorWindow.LinkColorFor(pro) }
                };
                foreach (var pair in pairs)
                {
                    double ratio = ContrastOf(pair.Value, bgs[skin]);
                    log.AppendLine("info: contrast " + (pro ? "dark" : "light") + " " + pair.Key + " = " + ratio.ToString("F2") + ":1");
                    Check(ratio >= 4.5, "contrast " + (pro ? "dark" : "light") + " " + pair.Key + " >= 4.5:1 (" + ratio.ToString("F2") + ")");
                }
            }
            // Secondary text (miniLabel): EditorStyles is empty in the batch editor, so the
            // colours are the text-core pixels sampled from the 3.4.0 before screenshots
            // (dark #D2D2D2, light #474747) against the same sampled backgrounds.
            {
                var secondary = new[] { new Color32(0xD2, 0xD2, 0xD2, 0xFF), new Color32(0x47, 0x47, 0x47, 0xFF) };
                for (int skin = 0; skin < 2; skin++)
                {
                    double ratio = ContrastOf(secondary[skin], bgs[skin]);
                    log.AppendLine("info: contrast secondary miniLabel (" + (skin == 0 ? "dark" : "light") + ") = " + ratio.ToString("F2") + ":1");
                    Check(ratio >= 4.5, "contrast secondary text " + (skin == 0 ? "dark" : "light") + " >= 4.5:1 (" + ratio.ToString("F2") + ")");
                }
            }

            // 2.x: one budget label column — min(LabelColumn, 35% of the width).
            {
                var budgetColumn = typeof(AuditorWindow).GetMethod("BudgetColumn", BindingFlags.NonPublic | BindingFlags.Static);
                Check(budgetColumn != null, "BudgetColumn exists");
                if (budgetColumn != null)
                {
                    float wide = (float)budgetColumn.Invoke(null, new object[] { 1000f });
                    float narrow = (float)budgetColumn.Invoke(null, new object[] { 560f });
                    Check(Mathf.Approximately(wide, 210f) && Mathf.Approximately(narrow, 196f),
                        "budget label column is min(210, 35%) (" + wide + "/" + narrow + ")");
                }
            }

            // 3.x: preview effect names only nonzero parts; approx is an inline prefix.
            {
                var gainText = typeof(AutoOptimizeWindow).GetMethod("GainText", BindingFlags.NonPublic | BindingFlags.Static,
                    null, new[] { typeof(double), typeof(long), typeof(long), typeof(bool) }, null);
                Check(gainText != null, "preview GainText(double,long,long,bool) exists");
                if (gainText != null)
                {
                    var was = Strings.Current;
                    Strings.Current = Lang.En;
                    string mbOnly = (string)gainText.Invoke(null, new object[] { 40.0, 0L, 0L, false });
                    string none = (string)gainText.Invoke(null, new object[] { 0.0, 0L, 0L, false });
                    string approx = (string)gainText.Invoke(null, new object[] { 0.0, 5L, 0L, true });
                    Strings.Current = was;
                    Check(mbOnly.Contains("40") && !mbOnly.Contains("draw calls") && !mbOnly.Contains("tris"),
                        "effect names only the nonzero part (" + mbOnly + ")");
                    Check(none == "-" || none == "—", "empty effect is a dash (" + none + ")");
                    Check(approx.StartsWith("≈") && approx.Contains("5"), "approx is an inline prefix (" + approx + ")");
                }
            }

            // 4.x: short symmetric tab name, full name kept; new polish keys present in both languages.
            {
                var was = Strings.Current;
                Strings.Current = Lang.Ru;
                string ru = Strings.Get("ui.tab.lightmap");
                string ruFull = Strings.Get("ui.tab.lightmap.full");
                Strings.Current = Lang.En;
                string en = Strings.Get("ui.tab.lightmap");
                string enFull = Strings.Get("ui.tab.lightmap.full");
                Strings.Current = was;
                Check(ru == "Развёртка" && en == "Lightmap UVs" && ruFull.Length > ru.Length && enFull.Length > en.Length,
                    "lightmap tab is short in both languages with the full name kept (" + ru + "/" + en + ")");
                var keys = new[]
                {
                    "ui.info.more", "ui.start.scope.here", "ui.start.run.here", "ui.problems.header.tip",
                    "ui.problems.filters.tip", "ui.problems.summary.noFrame", "ui.budgets.tip", "ui.lm.onlyProblems.tip",
                    "ui.lt.onlyMarked.tip", "ui.lt.seg.info", "ui.hv.onlyNoLod.tip", "ui.hv.seg.info",
                    "ui.prof.frames.tip", "ui.prof.warmup.tip", "ui.prof.compare.tip", "ui.vp.filters.tip",
                    "ui.sh.info", "ui.h.point2", "ui.h.better", "ui.h.worse", "ui.auto.gain.mb", "ui.auto.gain.dc",
                    "ui.auto.gain.tris", "ui.auto.group.count", "ui.auto.hotspots.tip", "ui.auto.hotspots.also",
                    "ui.auto.profile.tip", "ui.fix.groupScene.tip", "ui.fix.groupAssets.tip",
                    "ui.auto.conflictShort", "ui.auto.prepShort"
                };
                bool all = true;
                foreach (var k in keys) all &= Strings.Has(k);
                Check(all, "all polish string keys exist (RU+EN table)");
            }

            // 6.x: card keyboard handling — stable control names and Enter/Return toggling only
            // on the focused card (Space remains the Toggle's own keyboard path). The helpers are
            // internal to the utility assembly, so drive them by reflection like other checks.
            {
                var cardName = typeof(AuditorWindow).GetMethod("CardControlName", BindingFlags.NonPublic | BindingFlags.Static);
                var enterPressed = typeof(AuditorWindow).GetMethod("CardEnterPressed", BindingFlags.NonPublic | BindingFlags.Static);
                Check(cardName != null && enterPressed != null, "card keyboard helpers exist");
                if (cardName != null && enterPressed != null)
                {
                    Check((string)cardName.Invoke(null, new object[] { Severity.Critical }) == "card.Critical" &&
                          (string)cardName.Invoke(null, new object[] { Severity.Warning }) == "card.Warning" &&
                          (string)cardName.Invoke(null, new object[] { Severity.Info }) == "card.Info",
                        "severity cards carry stable control names card.<Severity>");
                    Func<string, Event, bool> pressed = (name, e) =>
                        (bool)enterPressed.Invoke(null, new object[] { name, e });
                    var enter = new Event { type = EventType.KeyDown, keyCode = KeyCode.Return };
                    var keypad = new Event { type = EventType.KeyDown, keyCode = KeyCode.KeypadEnter };
                    var space = new Event { type = EventType.KeyDown, keyCode = KeyCode.Space };
                    Check(pressed("card.Warning", enter), "Enter toggles the focused card");
                    Check(pressed("card.Info", keypad), "KeypadEnter toggles the focused card");
                    Check(!pressed("card.Warning", space), "Space is left to the Toggle itself");
                    Check(!pressed("problems.search", enter), "Enter outside a card does nothing");
                    Check(!pressed(null, enter), "Enter with no focus does nothing");
                }
            }

            // 5.x: the Problems header preference stays keyed per project (default flipped to
            // folded in 3.4.0; a stored choice is still respected).
            {
                var pref = (string)typeof(AuditorWindow).GetProperty("ProblemsHeaderPref",
                    BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                Check(pref.Contains(PlayerSettings.productGUID.ToString()), "problems header pref is keyed per project");
            }
        }
    }
}
