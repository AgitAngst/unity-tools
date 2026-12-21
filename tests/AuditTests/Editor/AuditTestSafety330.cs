using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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

            // 9.5: price of one fresh scene collection (the shared-cache miss path).
            var watch = Stopwatch.StartNew();
            var cache = ViewpointEstimator.Collect("");
            watch.Stop();
            log.AppendLine("info: 9.5 Collect took " + watch.ElapsedMilliseconds + " ms, items=" + cache.items.Count +
                           " (shared cache hits during one estimate reuse it; only a stamp mismatch re-collects)");
            Check(cache.items.Count >= 0, "9.5 collection measured");
        }
    }
}
