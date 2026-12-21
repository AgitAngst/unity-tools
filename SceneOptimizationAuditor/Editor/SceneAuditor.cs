using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace UnityTools.SceneOptimization
{
    // Triangles and draw calls per frame at the worst viewpoints of the checked scenes (2.8.0): the viewpoints are estimated
    // in memory by every run, as "Estimate" on the Viewpoints tab does; the viewpoint file is not changed.
    public sealed class FrameEstimate
    {
        public int points;
        public long tris;
        public string trisPoint = "";
        public int drawCalls;
        public string drawCallsPoint = "";
        public double seconds;
        // Viewpoints outside the active player zone, left out of the frame maxima (3.1.0).
        public int excludedZone;
        // The stored estimate was reused because its provenance matched this run (3.1.0).
        public bool reused;
        public bool fallback;
    }

    public sealed class AuditResult
    {
        public List<AuditIssue> issues = new List<AuditIssue>();
        public XrInfo xr;
        public QualitySnapshot quality;
        public VRBudgets budgets;
        public string[] sceneNames = new string[0];
        public string[] scenePaths = new string[0];
        public string activeScenePath = "";
        public DateTime time;
        public long sceneTris;
        public long drawCallEstimate;
        public double textureMemoryMB;
        // Null when the scenes have no viewpoints: the frame budget is not estimated.
        public FrameEstimate frame;
        // Lightmaps, the objects in them, the lights and the probes, as the lighting checks saw them.
        public LightReport lighting;
        // Sources of the active renderers (Heaviest tab), for the report.
        public HeavyReport heavy;

        // What was checked (AuditScope): the open scenes, a selection, scenes one by one or a folder.
        public ScopeKind scope = ScopeKind.Loaded;
        public string folder = "";
        // Scenes checked one by one: a row each, and the runs themselves (history points, refresh after fixes).
        public List<SceneSummary> scenes = new List<SceneSummary>();
        public List<AuditResult> parts;
        // This part is the run of the scenes open in the editor.
        public bool open;
        // Selection: the selected objects (checked again after fixes) and all of them with their children.
        public UnityEngine.GameObject[] selection;
        public int selected;
        public int selectedWithChildren;
        public FolderCounts folderCounts;
        // Scenes one by one, cancelled: how many were to be checked.
        public bool incomplete;
        public int planned;
        // Every issue of the run before the selection filter, so that copies of a prefab count all copies.
        public List<AuditIssue> allIssues;
        // How long the run took (0: not measured), whether it only brought the list back after a script reload, and the
        // last quick re-check: how many objects, assets and settings, and when (2.7.0).
        public double seconds;
        public bool afterReload;
        public int rechecked;
        public bool recheckedObjects;
        public DateTime recheckTime;

        // Counts leave accepted problems out.
        public int Count(Severity severity)
        {
            int n = 0;
            foreach (var issue in issues) if (!issue.accepted && issue.severity == severity) n++;
            return n;
        }

        public int Count(Category category, Severity severity)
        {
            int n = 0;
            foreach (var issue in issues) if (!issue.accepted && issue.category == category && issue.severity == severity) n++;
            return n;
        }

        public int ActiveCount { get { return issues.Count(i => !i.accepted); } }

        public int AcceptedCount { get { return issues.Count(i => i.accepted); } }
    }

    // Entry point of the audit. Each category lives in its own partial file under Checks/.
    public static partial class SceneAuditor
    {
        // Returns null when the user cancels the progress bar.
        public static AuditResult RunFullAudit(VRBudgets budgets, bool showProgress)
        {
            return RunFullAudit(budgets, showProgress, null, null);
        }

        // The steps of a run, a category each, in the order of the progress bar; a quick re-check runs them too.
        internal static KeyValuePair<Category, Action<AuditContext>>[] Steps()
        {
            return new KeyValuePair<Category, Action<AuditContext>>[]
            {
                new KeyValuePair<Category, Action<AuditContext>>(Category.DrawCalls, AuditDrawCalls),
                new KeyValuePair<Category, Action<AuditContext>>(Category.Meshes, AuditMeshes),
                new KeyValuePair<Category, Action<AuditContext>>(Category.Textures, AuditTextures),
                new KeyValuePair<Category, Action<AuditContext>>(Category.Materials, AuditMaterials),
                new KeyValuePair<Category, Action<AuditContext>>(Category.Shaders, AuditShaders),
                new KeyValuePair<Category, Action<AuditContext>>(Category.Lighting, AuditLighting),
                new KeyValuePair<Category, Action<AuditContext>>(Category.Particles, AuditParticles),
                new KeyValuePair<Category, Action<AuditContext>>(Category.Physics, AuditPhysics),
                new KeyValuePair<Category, Action<AuditContext>>(Category.Animators, AuditAnimators),
                new KeyValuePair<Category, Action<AuditContext>>(Category.Audio, AuditAudio),
                new KeyValuePair<Category, Action<AuditContext>>(Category.VRSpecific, AuditVRSpecific),
                new KeyValuePair<Category, Action<AuditContext>>(Category.General, AuditGeneral),
                new KeyValuePair<Category, Action<AuditContext>>(Category.Terrain, AuditTerrain),
            };
        }

        // only: the scenes to check (null: every loaded scene); extraAssets: loose assets to check too.
        public static AuditResult RunFullAudit(VRBudgets budgets, bool showProgress, IList<Scene> only, IList<UnityEngine.Object> extraAssets)
        {
            var steps = Steps();

            try
            {
                if (Progress(showProgress, Strings.Get("ui.progress.collect"), 0f)) return null;
                // Slow steps are named in the log line, so a heavy scene shows where the time goes.
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var slow = new List<string>();
                var ctx = new AuditContext(budgets, only, extraAssets);
                ctx.Collect();
                if (watch.Elapsed.TotalSeconds > 0.5) slow.Add("collect " + watch.Elapsed.TotalSeconds.ToString("F1") + " s");
                for (int i = 0; i < steps.Length; i++)
                {
                    var info = Strings.Format("ui.progress.category", new object[] { Strings.CategoryName(steps[i].Key) });
                    if (Progress(showProgress, info, (i + 1f) / (steps.Length + 2f))) return null;
                    var stepStart = watch.Elapsed.TotalSeconds;
                    steps[i].Value(ctx);
                    var took = watch.Elapsed.TotalSeconds - stepStart;
                    if (took > 0.5) slow.Add(steps[i].Key + " " + took.ToString("F1") + " s");
                }
                if (Progress(showProgress, Strings.Get("ui.progress.frame"), (steps.Length + 1f) / (steps.Length + 2f))) return null;
                var frameStart = watch.Elapsed.TotalSeconds;
                if (!FrameBudget(ctx, showProgress)) return null;
                if (watch.Elapsed.TotalSeconds - frameStart > 0.5) slow.Add("viewpoints " + (watch.Elapsed.TotalSeconds - frameStart).ToString("F1") + " s");
                var result = ToResult(ctx);
                UnityEngine.Debug.Log("[SceneAudit] Audit " + ToolVersion.Full + ": " + result.issues.Count + " issues in " +
                    result.sceneNames.Length + " scene(s), " + watch.Elapsed.TotalSeconds.ToString("F1") + " s" +
                    (slow.Count > 0 ? " (slow: " + string.Join(", ", slow.ToArray()) + ")" : "") + ".");
                return result;
            }
            finally
            {
                if (showProgress) EditorUtility.ClearProgressBar();
            }
        }

        static bool Progress(bool show, string info, float value)
        {
            return show && EditorUtility.DisplayCancelableProgressBar(Strings.Get("ui.title"), info, value);
        }

        static AuditResult ToResult(AuditContext ctx)
        {
            var result = new AuditResult
            {
                issues = ctx.issues.OrderBy(i => (int)i.category).ThenBy(i => (int)i.severity).ToList(),
                xr = ctx.xr,
                quality = ctx.quality,
                budgets = ctx.budgets,
                sceneNames = ctx.scenes.Select(s => s.name).ToArray(),
                scenePaths = ctx.scenes.Select(s => s.path).ToArray(),
                activeScenePath = SceneManager.GetActiveScene().path,
                time = DateTime.Now,
                sceneTris = ctx.sceneTris,
                drawCallEstimate = ctx.drawCallEstimate,
                textureMemoryMB = ctx.textureMemoryMB,
                frame = ctx.frame,
                lighting = ctx.lighting,
                heavy = HeavyReport.Build(ctx.roots, ctx.budgets.objectTrisWarning)
            };
            if (ctx.scenes.Count == 1) AcceptedList.KeepScene(result.issues, ctx.scenes[0].path);
            AcceptedList.Load().Apply(result.issues);
            return result;
        }

        // Triangles and draw calls per frame from the viewpoints of the checked scenes, against the budgets per frame
        // (owner, 28.10.2026: "so it shows everything in the scene, and the limit of 1000 is per frame?"). Without
        // viewpoints an Info row gives the whole scene, which is no frame. A preview scene (a folder check) has none.
        // False when the user cancels during the in-memory estimate. The viewpoint file is never written here:
        // a stored estimate whose provenance matches this run is reused, otherwise viewpoints are estimated
        // in memory with the set's walls mode (3.1.0).
        static bool FrameBudget(AuditContext ctx, bool showProgress)
        {
            if (ctx.scenes.Count == 0 || ctx.scenes.Any(EditorSceneManager.IsPreviewScene)) return true;
            var b = ctx.budgets;
            var paths = ctx.scenes.Select(s => s.path).ToArray();
            bool cancelled = false;
            ViewpointSet set = null;
            try
            {
                if (paths.All(p => !string.IsNullOrEmpty(p)))
                {
                    set = ViewpointSet.Load(paths);
                    if (set.points.Count > 0)
                    {
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        bool reused = Reusable(set, ctx, paths);
                        if (!reused)
                        {
                            // The estimate is scoped to exactly the audited scenes: an additive
                            // audit next to another loaded scene must not count that scene's
                            // renderers, lights, LOD or walls into this scene's frame numbers.
                            bool ok = ViewpointEstimator.Estimate(set, set.points, set.walls,
                                showProgress ? (Func<string, float, bool>)((name, share) =>
                                {
                                    if (Progress(true, Strings.Format("ui.progress.frameViewpoints", name), 0.9f + 0.09f * share)) { cancelled = true; return true; }
                                    return false;
                                }) : null, b, -1, ctx.scenes);
                            if (!ok && cancelled) return false;
                            if (!ok && showProgress) return false;
                        }
                        var estimated = set.points.Where(p => p.Estimated).ToList();
                        var eligible = estimated.Where(p => !set.OutsideZone(p)).ToList();
                        if (eligible.Count > 0)
                        {
                            var byCalls = eligible.OrderByDescending(p => ViewpointEstimator.MaxDrawCalls(p)).First();
                            var byTris = eligible.OrderByDescending(p => ViewpointEstimator.MaxTris(p)).First();
                            ctx.frame = new FrameEstimate
                            {
                                points = eligible.Count,
                                excludedZone = estimated.Count - eligible.Count,
                                reused = reused,
                                fallback = reused ? set.estimateFallback : ViewpointEstimator.LastCache != null && ViewpointEstimator.LastCache.fallback,
                                drawCalls = ViewpointEstimator.MaxDrawCalls(byCalls),
                                drawCallsPoint = byCalls.Name,
                                tris = ViewpointEstimator.MaxTris(byTris),
                                trisPoint = byTris.Name,
                                seconds = reused ? 0 : watch.Elapsed.TotalSeconds
                            };
                        }
                        else if (estimated.Count > 0)
                        {
                            // Every estimated viewpoint is outside the active zone: there is no frame maximum,
                            // but the points exist and the excluded count must survive (fixes F9).
                            ctx.frame = new FrameEstimate
                            {
                                points = 0,
                                excludedZone = estimated.Count,
                                reused = reused,
                                fallback = reused ? set.estimateFallback : ViewpointEstimator.LastCache != null && ViewpointEstimator.LastCache.fallback,
                                seconds = reused ? 0 : watch.Elapsed.TotalSeconds
                            };
                        }
                    }
                }
            }
            finally
            {
                if (set != null) UnityEngine.Object.DestroyImmediate(set);
            }
            var f = ctx.frame;
            if (f == null)
            {
                ctx.Report("FRAME_NO_VIEWPOINTS", Category.DrawCalls, Severity.Info, null, ctx.sceneTris, ctx.drawCallEstimate);
                return true;
            }
            if (f.points == 0)
            {
                ctx.Report("FRAME_OUTSIDE_ZONE", Category.DrawCalls, Severity.Info, null, f.excludedZone);
                return true;
            }
            FrameReport(ctx, "MESH_SCENE_TRIS", Category.Meshes, f.tris, b.sceneTrisWarning, b.sceneTrisCritical, f.trisPoint);
            FrameReport(ctx, "DC_BUDGET", Category.DrawCalls, f.drawCalls, b.drawCallsWarning, b.drawCallsCritical, f.drawCallsPoint);
            return true;
        }

        // A stored estimate may be reused only on a full provenance match: same scene set (and none dirty
        // since), same walls mode, headset and field of view, quality level and estimate camera or fallback.
        public static bool Reusable(ViewpointSet set, string[] paths, bool anyDirty, VRBudgets budgets,
            IList<UnityEngine.SceneManagement.Scene> onlyScenes = null)
        {
            if (set == null || !set.HasEstimate || set.points.Count == 0 || !set.points.All(p => p.Estimated)) return false;
            if (anyDirty) return false;
            if (set.estimateScenes.Length > 0 && set.estimateScenes != ViewpointSet.SceneKey(paths)) return false;
            // A scene saved after the estimate is stale even though it is no longer dirty (fixes F3):
            // the scene files' write stamps are part of the provenance.
            if (set.estimateScenesStamp.Length > 0 && set.estimateScenesStamp != ViewpointSet.ScenesStampFresh(paths)) return false;
            if (set.estimateWalls != set.walls) return false;
            // An audit run always measures per-viewpoint modes; a stored estimate made under a run-wide
            // override describes different directions and is not reused (fixes F3).
            if (set.estimateRunMode != -1) return false;
            if (set.estimateVersion.Length > 0 && !set.estimateVersion.StartsWith(ToolVersion.Version + ".") && set.estimateVersion != ToolVersion.Version) return false;
            if (set.estimateHeadsetId.Length > 0 && set.estimateHeadsetId != budgets.Headset.id) return false;
            if (set.estimateFov > 0f && Math.Abs(set.estimateFov - budgets.Headset.fieldOfView) > 0.01f) return false;
            if (set.estimateQuality.Length > 0 && set.estimateQuality != QualitySnapshot.Capture().name) return false;
            string usedName;
            bool fallback;
            ViewpointEstimator.ResolveCamera(set.estimateCameraName, out usedName, out fallback, onlyScenes);
            if (usedName != (set.estimateCamera ?? "") || fallback != set.estimateFallback) return false;
            return true;
        }

        static bool Reusable(ViewpointSet set, AuditContext ctx, string[] paths)
        {
            return Reusable(set, paths, ctx.scenes.Any(s => s.isDirty), ctx.budgets, ctx.scenes);
        }

        static void FrameReport(AuditContext ctx, string checkId, Category category, long value, double warning, double critical, string point)
        {
            if (value > critical) ctx.Report(checkId, category, Severity.Critical, null, value, critical, point);
            else if (value > warning) ctx.Report(checkId, category, Severity.Warning, null, value, warning, point);
        }

        // Shared helper: Warning or Critical issue for a value over a budget.
        static void Budget(AuditContext ctx, string checkId, Category category, double value, double warning, double critical)
        {
            if (value > critical) ctx.Report(checkId, category, Severity.Critical, null, Round(value), critical);
            else if (value > warning) ctx.Report(checkId, category, Severity.Warning, null, Round(value), warning);
        }

        static object Round(double value)
        {
            return Math.Abs(value - Math.Round(value)) < 0.0001 ? (object)(long)Math.Round(value) : Math.Round(value, 1);
        }
    }
}
