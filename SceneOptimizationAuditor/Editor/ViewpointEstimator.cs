using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace UnityTools.SceneOptimization
{
    // A group of what one view sees, by source prefab or model: "What is heavy here".
    public sealed class HeavyEntry
    {
        public string key = "";
        public string label = "";
        public int copies;
        public long tris;
        public int drawCalls;
        // Approximate shadow-pass draw calls of these sources (directional lights), not in drawCalls above.
        public int shadowDrawCalls;
        public float transparentPercent;
        // Keys of the marks: "far", "nolod", "shadow", "transparent".
        public readonly List<string> marks = new List<string>();
        public readonly List<GameObject> objects = new List<GameObject>();
    }

    // Upper estimate of what the player sees from a viewpoint: renderers in the view frustum at the LOD level Unity would
    // pick, their triangles and draw calls (with extra pixel light and shadow passes) and the share of the screen under
    // transparent objects. No batching, no occlusion culling, no shader cost.
    // What one direction counts and excludes, and why (3.1.0 diagnostics of a viewpoint estimate).
    public sealed class DirectionDiagnostics
    {
        public List<HeavyEntry> counted = new List<HeavyEntry>();
        public int countedItems;
        public int exclFrustum;
        public int exclLod;
        public int exclLayer;
        public int exclWalls;
        public int exclInactive;
        public bool wallsApprox;
        // Excluded objects by reason key: frustum, lod, layer, walls, inactive.
        public readonly Dictionary<string, List<GameObject>> excluded = new Dictionary<string, List<GameObject>>();
        public readonly List<Bounds> countedBounds = new List<Bounds>();
        public readonly Dictionary<string, List<Bounds>> excludedBounds = new Dictionary<string, List<Bounds>>();

        public int ExcludedTotal { get { return exclFrustum + exclLod + exclLayer + exclWalls + exclInactive; } }

        public List<GameObject> Of(string reason)
        {
            List<GameObject> list;
            return excluded.TryGetValue(reason, out list) ? list : new List<GameObject>();
        }

        public List<Bounds> BoundsOf(string reason)
        {
            List<Bounds> list;
            return excludedBounds.TryGetValue(reason, out list) ? list : new List<Bounds>();
        }
    }

    // The three metric leaders of a viewpoint set (3.1.0 load map): each names its own viewpoint.
    public sealed class ViewpointLeaders
    {
        public Viewpoint byTris;
        public Viewpoint byDrawCalls;
        public Viewpoint byTransparent;
    }

    // Previous maxima over a set of viewpoints, for the before/after comparison (fixes F4).
    public sealed class PrevMaxima
    {
        public bool has;
        public long tris;
        public int drawCalls;
        public float transparentPercent;
    }

    // Signed change of the set maxima between the previous and current estimates, over one comparable
    // subset of viewpoints (fixes the 4.5 remainder): only points that kept a previous snapshot count,
    // on both sides, so the delta never compares different points or shows a false zero.
    public sealed class MaximaDelta
    {
        public bool has;
        public long prevTris;
        public long nowTris;
        public long deltaTris;
        public int prevDrawCalls;
        public int nowDrawCalls;
        public int deltaDrawCalls;
        public float prevTransparent;
        public float nowTransparent;
        public float deltaTransparent;
    }

    // One ranked culprit across all viewpoints (3.1.0): a source, how many viewpoints and copies, its total
    // contribution and the approximate saving of the obvious remedy.
    public sealed class CulpritEntry
    {
        public string key = "";
        public string label = "";
        public int viewpoints;
        public int copies;
        public long tris;
        public int drawCalls;
        public int shadowDrawCalls;
        public float transparentPercent;
        public readonly List<string> marks = new List<string>();
        public readonly List<GameObject> objects = new List<GameObject>();
        public long savingTris;
        public int savingDrawCalls;
        public string remedy = "";

        // Bigger effect first: triangles in thousands plus draw calls.
        public double Effect { get { return savingTris / 1000.0 + savingDrawCalls; } }
    }

    public static class ViewpointEstimator
    {
        public sealed class Item
        {
            public Renderer renderer;
            public Transform root;
            public Bounds bounds;
            public long tris;
            public int slots;
            public bool casts;
            public bool transparent;
            public int layer;
            public int group = -1;
            // LOD levels of the group the renderer belongs to, a bit per level.
            public int lodMask;
            public int pixelLights;
            public string sourceKey;
            public string sourceLabel;
        }

        public sealed class Group
        {
            public Vector3 reference;
            public float size;
            public float[] transitions;
        }

        public sealed class ShadowLight
        {
            public Bounds range;
            public int passes;
            public int casterSlots;
        }

        // Data of the loaded scenes collected once and shared by every viewpoint of an estimate.
        public sealed class ViewCache
        {
            public readonly List<Item> items = new List<Item>();
            public readonly List<Group> groups = new List<Group>();
            public readonly List<ShadowLight> localShadows = new List<ShadowLight>();
            public int directionalShadowLights;
            public int cascades = 1;
            public float shadowDistance;
            public bool doublesDrawCalls;
            public int cullingMask = ~0;
            public float[] layerCull;
            public float far = VRBudgets.ViewFar;
            public float lodBias = 1f;
            public int maximumLodLevel;
            // Which camera the estimate sees through (3.1.0): name, the no-camera fallback, the quality level read.
            public string cameraName = "";
            public bool fallback = true;
            public string qualityName = "";
            public string headsetId = "";
            public float fov;
            public float aspect;
            public int inactiveCount;
            // Identity of the collection: which scenes, which camera was asked for, and the estimate it
            // belongs to. CacheMatches compares all of it before the collection may be shared (fixes F1).
            public string sceneKey = "";
            public string scenesStamp = "";
            // The exact scenes this collection was gathered from (null: every loaded scene).
            // Scoped collections never mix another loaded scene's objects into the numbers.
            public HashSet<UnityEngine.SceneManagement.Scene> scopeScenes;
            public string requestedCamera = "";
            public string estimatedAtKey = "";
            public readonly List<InactiveItem> inactiveItems = new List<InactiveItem>();
            // A wall raycast overflowed its buffer during the current point: walls were approximate there.
            public bool wallOverflow;
        }

        public sealed class InactiveItem
        {
            public Bounds bounds;
            public GameObject obj;
        }

        // The collection of the last successful estimate, reused by Heavy and the diagnostics of the same run
        // instead of collecting the scenes again (3.1.0).
        static ViewCache lastCache;

        public static ViewCache LastCache { get { return lastCache; } }

        public static bool CacheMatches(ViewpointSet set)
        {
            return CacheMatches(set, null);
        }

        public static bool CacheMatches(ViewpointSet set, IList<UnityEngine.SceneManagement.Scene> onlyScenes)
        {
            if (lastCache == null || set == null || set.estimatedAt.Length == 0) return false;
            var page = set.estimateVersion ?? "";
            if (page.Length > 0 && !page.StartsWith(ToolVersion.Version + ".") && page != ToolVersion.Version) return false;
            // Reuse is a decision point: the stamp is recomputed fresh (no TTL window), and the
            // collection must belong to exactly the scenes being measured — never to a wider set
            // that happens to be loaded (an additive audit next to a dirty scene must not reuse
            // numbers gathered from every loaded scene, or vice versa).
            string[] scopedPaths = onlyScenes != null
                ? onlyScenes.Where(s => s.IsValid()).Select(s => s.path).ToArray()
                : (set.scenes != null && set.scenes.Length > 0 ? set.scenes : ViewpointSet.LoadedScenePaths());
            string stampNow = ViewpointSet.ScenesStampFresh(scopedPaths);
            if (lastCache.scenesStamp != stampNow) return false;
            if (set.estimateScenesStamp.Length > 0 && lastCache.scenesStamp != set.estimateScenesStamp) return false;
            return lastCache.estimatedAtKey == set.estimatedAt &&
                   lastCache.sceneKey == ViewpointSet.SceneKey(scopedPaths) &&
                   lastCache.sceneKey == ViewpointSet.SceneKey(set.scenes.Length > 0 ? set.scenes : ViewpointSet.LoadedScenePaths()) &&
                   lastCache.cameraName == (set.estimateCamera ?? "") &&
                   lastCache.requestedCamera == (set.estimateCameraName ?? "") &&
                   lastCache.fallback == set.estimateFallback &&
                   lastCache.qualityName == (set.estimateQuality ?? "") &&
                   lastCache.headsetId == (set.estimateHeadsetId ?? "") &&
                   Math.Abs(lastCache.fov - set.estimateFov) < 0.01f &&
                   Math.Abs(lastCache.aspect - set.estimateAspect) < 0.01f;
        }

        // The camera an estimate sees through: the user's explicit choice from the set, else the automatic VR
        // camera, else the fallback (all layers, default far plane), which the caller must warn about.
        public static Camera ResolveCamera(string chosenName, out string usedName, out bool fallback)
        {
            return ResolveCamera(chosenName, out usedName, out fallback, null);
        }

        public static Camera ResolveCamera(string chosenName, out string usedName, out bool fallback,
            IList<UnityEngine.SceneManagement.Scene> onlyScenes)
        {
            Camera camera = null;
            if (!string.IsNullOrEmpty(chosenName))
                camera = ActiveIn<Camera>(onlyScenes).FirstOrDefault(c => c.name == chosenName);
            if (camera == null)
            {
                var stereo = ActiveIn<Camera>(onlyScenes)
                    .Where(c => c.stereoTargetEye != StereoTargetEyeMask.None && c.targetTexture == null).ToList();
                camera = stereo.FirstOrDefault(c => c.CompareTag("MainCamera")) ?? stereo.FirstOrDefault();
            }
            fallback = camera == null;
            usedName = camera != null ? camera.name : "";
            return camera;
        }

        // Active components of a type in exactly the given scenes (null: every loaded scene, the
        // historical behaviour). Used so a scoped audit never collects another scene's objects.
        public static List<T> ActiveIn<T>(IList<UnityEngine.SceneManagement.Scene> onlyScenes) where T : Component
        {
            if (onlyScenes == null) return ViewpointPlacer.AllActive<T>();
            var list = new List<T>();
            foreach (var scene in onlyScenes)
            {
                if (!scene.IsValid() || !scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var c in root.GetComponentsInChildren<T>(true))
                        if (AuditContext.IsActive(c)) list.Add(c);
            }
            return list;
        }

        static List<T> EverywhereIn<T>(IList<UnityEngine.SceneManagement.Scene> onlyScenes) where T : Component
        {
            if (onlyScenes == null) return ViewpointPlacer.AllEverywhere<T>();
            var list = new List<T>();
            foreach (var scene in onlyScenes)
            {
                if (!scene.IsValid() || !scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    list.AddRange(root.GetComponentsInChildren<T>(true));
            }
            return list;
        }

        static bool InScope(ViewCache c, GameObject go)
        {
            return c == null || c.scopeScenes == null || go == null || c.scopeScenes.Contains(go.scene);
        }

        sealed class CancelState
        {
            public Func<bool> shouldCancel;
            public bool cancelled;
            int checks;

            public bool Check()
            {
                if (cancelled) return true;
                if (shouldCancel != null && ++checks % 32 == 0 && shouldCancel()) cancelled = true;
                return cancelled;
            }
        }

        // The field of view of the target headset, set by Estimate and Heavy.
        public static float FieldOfView = 110f;
        public static float Aspect = 0.9f;

        public static void UseHeadset(HeadsetPreset headset)
        {
            FieldOfView = headset.fieldOfView;
            Aspect = headset.aspect;
        }

        // Estimates the viewpoints in the frustum of the headset of the budgets (the saved ones when none are given). The
        // callback gets the viewpoint name and the share done and returns true to stop; then the set keeps its previous
        // estimate and false comes back.
        public static bool Estimate(ViewpointSet set, IList<Viewpoint> which, bool walls, Func<string, float, bool> cancelled, VRBudgets budgets = null, int runMode = -1, IList<UnityEngine.SceneManagement.Scene> onlyScenes = null)
        {
            var usedBudgets = budgets ?? VRBudgets.Load();
            UseHeadset(usedBudgets.Headset);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var cancel = new CancelState
            {
                shouldCancel = cancelled == null ? (Func<bool>)null : () => cancelled("Collecting scene data", 0f)
            };
            var cache = Collect(set != null ? set.estimateCameraName : "", cancel, onlyScenes);
            if (cancel.cancelled) return false;
            if (walls) Physics.SyncTransforms();
            var results = new List<KeyValuePair<Viewpoint, List<ViewDirection>>>();
            for (int i = 0; i < which.Count; i++)
            {
                var point = which[i];
                float share = (float)i / Math.Max(1, which.Count);
                if (cancelled != null && cancelled(point.Name, share)) return false;
                var pointCancel = new CancelState { shouldCancel = cancelled == null ? (Func<bool>)null : () => cancelled(point.Name, share) };
                var dirs = EstimatePoint(cache, point, walls, runMode, pointCancel);
                if (pointCancel.cancelled) return false;
                results.Add(new KeyValuePair<Viewpoint, List<ViewDirection>>(point, dirs));
            }
            // Commit only on success: a cancel anywhere above keeps the previous estimate untouched.
            // The previous snapshot is kept only under the same model (walls + run mode) as the estimate it
            // replaces; a different model clears it instead of comparing unlike numbers (fixes F4).
            bool hadGlobal = set.estimatedAt.Length > 0;
            foreach (var pair in results)
            {
                var point = pair.Key;
                // The model this viewpoint was last estimated under: the partial run's if it was covered by
                // it, else the last full estimate's.
                bool coveredByPartial = set.partialIds != null && set.partialIds.Contains(point.id);
                bool sameModel = coveredByPartial
                    ? walls == set.partialWalls && runMode == set.partialRunMode
                    : !hadGlobal || (walls == set.estimateWalls && runMode == set.estimateRunMode);
                if (point.Estimated)
                {
                    if (sameModel)
                    {
                        var prev = point.Worst;
                        point.hasPrev = true;
                        point.prevYaw = prev.yaw;
                        point.prevPitch = Viewpoint.NormalizePitch(prev.pitch);
                        point.prevTris = prev.tris;
                        point.prevDrawCalls = prev.drawCalls;
                        point.prevTransparentPercent = prev.transparentPercent;
                        // Per-metric maxima over the outgoing directions, captured before they are replaced.
                        point.prevMaxTris = MaxTris(point);
                        point.prevMaxDrawCalls = MaxDrawCalls(point);
                        point.prevMaxTransparentPercent = MaxTransparent(point);
                    }
                    else
                    {
                        point.hasPrev = false;
                        point.prevTris = 0;
                        point.prevDrawCalls = 0;
                        point.prevTransparentPercent = 0f;
                        point.prevMaxTris = 0;
                        point.prevMaxDrawCalls = 0;
                        point.prevMaxTransparentPercent = 0f;
                    }
                }
                point.directions = pair.Value;
                point.worst = WorstOf(pair.Value);
            }
            cache.headsetId = usedBudgets.Headset.id;
            lastCache = cache;
            bool partial = set.points.Count > 0 && which.Count < set.points.Count;
            if (partial)
            {
                // A selected-only run has its own provenance; the global one (and its time) stays as it was.
                set.partialAt = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
                set.partialIds = which.Select(p => p.id).ToList();
                set.partialWalls = walls;
                set.partialFallback = cache.fallback;
                set.partialRunMode = runMode;
                cache.estimatedAtKey = set.partialAt;
            }
            else
            {
                set.estimatedAt = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
                set.estimateVersion = ToolVersion.Full;
                set.estimateSeconds = (float)Math.Round(watch.Elapsed.TotalSeconds, 1);
                set.estimateWalls = walls;
                set.estimateHeadsetId = usedBudgets.Headset.id;
                set.estimateFov = FieldOfView;
                set.estimateAspect = Aspect;
                set.estimateCamera = cache.cameraName;
                set.estimateFallback = cache.fallback;
                set.estimateQuality = cache.qualityName;
                set.estimateScenes = ViewpointSet.SceneKey(set.scenes);
                set.estimateRunMode = runMode;
                set.estimateScenesStamp = ViewpointSet.ScenesStamp(set.scenes);
                set.partialAt = "";
                set.partialIds = new List<string>();
                set.partialRunMode = -1;
                cache.estimatedAtKey = set.estimatedAt;
                if (cache.fallback)
                    Debug.LogWarning("[SceneAudit] Viewpoint estimate without a VR camera: all layers and the default far plane (" +
                                     VRBudgets.ViewFar.ToString("0", CultureInfo.InvariantCulture) + " m) are assumed.");
            }
            Debug.Log("[SceneAudit] Viewpoints: " + which.Count + " estimated" + (partial ? " (selected only)" : "") + ", " +
                      Math.Round(watch.Elapsed.TotalSeconds, 1).ToString("F1", CultureInfo.InvariantCulture) + " s.");
            return true;
        }

        // Worst direction: most draw calls, then most triangles.
        public static int WorstOf(List<ViewDirection> directions)
        {
            int worst = -1;
            for (int i = 0; i < directions.Count; i++)
            {
                if (worst < 0) { worst = i; continue; }
                var d = directions[i];
                var w = directions[worst];
                if (d.drawCalls > w.drawCalls || (d.drawCalls == w.drawCalls && d.tris > w.tris)) worst = i;
            }
            return worst;
        }

        // Worst severity of a direction against the frame thresholds; null within the budgets.
        public static Severity? LevelOf(ViewDirection d, VRBudgets b)
        {
            if (d == null) return null;
            if (d.tris > b.sceneTrisCritical || d.drawCalls > b.drawCallsCritical || d.transparentPercent > b.transparentCriticalPercent) return Severity.Critical;
            if (d.tris > b.sceneTrisWarning || d.drawCalls > b.drawCallsWarning || d.transparentPercent > b.transparentWarningPercent) return Severity.Warning;
            return null;
        }

        // Severity of a whole viewpoint: the worst over every direction and metric, not only over the
        // worst-by-draw-calls direction (3.1.0).
        public static Severity? LevelOfPoint(Viewpoint p, VRBudgets b)
        {
            if (p == null || !p.Estimated) return null;
            Severity? level = null;
            foreach (var d in p.directions)
            {
                var one = LevelOf(d, b);
                if (one.HasValue && (!level.HasValue || (int)one.Value < (int)level.Value)) level = one;
                if (level == Severity.Critical) break;
            }
            return level;
        }

        public static long MaxTris(Viewpoint p) { return p != null && p.Estimated ? p.directions.Max(d => d.tris) : 0; }

        public static int MaxDrawCalls(Viewpoint p) { return p != null && p.Estimated ? p.directions.Max(d => d.drawCalls) : 0; }

        public static float MaxTransparent(Viewpoint p) { return p != null && p.Estimated ? p.directions.Max(d => d.transparentPercent) : 0f; }

        public static int ArgMaxTris(Viewpoint p) { return ArgMax(p, d => d.tris); }

        public static int ArgMaxDrawCalls(Viewpoint p) { return ArgMax(p, d => d.drawCalls); }

        public static int ArgMaxTransparent(Viewpoint p) { return ArgMax(p, d => d.transparentPercent); }

        static int ArgMax<T>(Viewpoint p, Func<ViewDirection, T> value) where T : IComparable<T>
        {
            if (p == null || !p.Estimated) return -1;
            int best = -1;
            for (int i = 0; i < p.directions.Count; i++)
                if (best < 0 || value(p.directions[i]).CompareTo(value(p.directions[best])) > 0) best = i;
            return best;
        }

        // The viewpoint with the most triangles, the most draw calls and the most transparent share, separately.
        public static ViewpointLeaders Leaders(IEnumerable<Viewpoint> points)
        {
            var estimated = (points ?? new List<Viewpoint>()).Where(p => p != null && p.Estimated).ToList();
            var leaders = new ViewpointLeaders();
            if (estimated.Count == 0) return leaders;
            leaders.byTris = estimated.OrderByDescending(p => MaxTris(p)).First();
            leaders.byDrawCalls = estimated.OrderByDescending(p => MaxDrawCalls(p)).First();
            leaders.byTransparent = estimated.OrderByDescending(p => MaxTransparent(p)).First();
            return leaders;
        }

        // The mode that applies to a viewpoint in this run: the run's choice wins, a viewpoint made by the tool
        // (no own direction) always measures the 360° directions at zero pitch.
        public static ViewDirectionMode EffectiveMode(Viewpoint p, int runMode)
        {
            if (p == null || !p.hasYaw) return ViewDirectionMode.Around;
            var mode = runMode >= (int)ViewDirectionMode.Both && runMode <= (int)ViewDirectionMode.Around
                ? (ViewDirectionMode)runMode
                : p.dirMode;
            return mode;
        }

        // Directions to measure for a viewpoint under a mode (runMode -1: the viewpoint's own choice).
        public static List<DirectionSpec> DirectionsOf(Viewpoint p, int runMode = -1)
        {
            var specs = new List<DirectionSpec>();
            var mode = EffectiveMode(p, runMode);
            if (mode != ViewDirectionMode.Own)
                for (int i = 0; i < VRBudgets.ViewDirections; i++)
                    specs.Add(new DirectionSpec(i * 360f / VRBudgets.ViewDirections, 0f, false));
            if (mode != ViewDirectionMode.Around && p.hasYaw)
            {
                float ownYaw = Mathf.Repeat(p.yaw, 360f);
                bool duplicate = Mathf.Abs(Viewpoint.NormalizePitch(p.pitch)) < 0.5f &&
                                 specs.Any(s => Mathf.Abs(Mathf.DeltaAngle(s.yaw, ownYaw)) < 0.5f);
                if (!duplicate) specs.Add(new DirectionSpec(ownYaw, p.pitch, true));
            }
            if (specs.Count == 0 && p.hasYaw) specs.Add(new DirectionSpec(Mathf.Repeat(p.yaw, 360f), p.pitch, true));
            return specs;
        }

        // Previous maxima over a set: the largest previous triangles / draw calls / transparent share among
        // viewpoints that kept a comparable previous estimate (fixes F4).
        public static PrevMaxima PrevMaximaOf(IEnumerable<Viewpoint> points)
        {
            var maxima = new PrevMaxima();
            if (points == null) return maxima;
            foreach (var p in points)
            {
                if (p == null || !p.hasPrev) continue;
                maxima.has = true;
                maxima.tris = Math.Max(maxima.tris, p.prevMaxTris > 0 ? p.prevMaxTris : p.prevTris);
                maxima.drawCalls = Math.Max(maxima.drawCalls, p.prevMaxDrawCalls > 0 ? p.prevMaxDrawCalls : p.prevDrawCalls);
                maxima.transparentPercent = Math.Max(maxima.transparentPercent, p.prevMaxTransparentPercent > 0 ? p.prevMaxTransparentPercent : p.prevTransparentPercent);
            }
            return maxima;
        }

        // Set-maxima delta over the comparable subset: viewpoints with a kept previous snapshot (same
        // estimate model, inside the caller's zone filter). No comparable point — has=false, no zeros.
        public static MaximaDelta SetMaximaDelta(IEnumerable<Viewpoint> points)
        {
            var delta = new MaximaDelta();
            if (points == null) return delta;
            foreach (var p in points)
            {
                if (p == null || !p.hasPrev || !p.Estimated) continue;
                delta.has = true;
                // Previous side: per-metric maxima over the previous directions (fallback: the previous
                // worst direction's values in files from before prevMax* existed).
                delta.prevTris = Math.Max(delta.prevTris, p.prevMaxTris > 0 ? p.prevMaxTris : p.prevTris);
                delta.nowTris = Math.Max(delta.nowTris, MaxTris(p));
                delta.prevDrawCalls = Math.Max(delta.prevDrawCalls, p.prevMaxDrawCalls > 0 ? p.prevMaxDrawCalls : p.prevDrawCalls);
                delta.nowDrawCalls = Math.Max(delta.nowDrawCalls, MaxDrawCalls(p));
                delta.prevTransparent = Math.Max(delta.prevTransparent, p.prevMaxTransparentPercent > 0 ? p.prevMaxTransparentPercent : p.prevTransparentPercent);
                delta.nowTransparent = Math.Max(delta.nowTransparent, MaxTransparent(p));
            }
            if (delta.has)
            {
                delta.deltaTris = delta.nowTris - delta.prevTris;
                delta.deltaDrawCalls = delta.nowDrawCalls - delta.prevDrawCalls;
                delta.deltaTransparent = delta.nowTransparent - delta.prevTransparent;
            }
            return delta;
        }

        // Directions of a viewpoint: every 45 degrees, plus its own one for manual viewpoints and cameras.
        public static List<float> Yaws(Viewpoint p)
        {
            return DirectionsOf(p).Select(s => s.yaw).ToList();
        }

        static List<ViewDirection> EstimatePoint(ViewCache c, Viewpoint p, bool walls, int runMode, CancelState cancel)
        {
            var eye = p.position;
            var levels = LevelsFor(c, eye);
            c.wallOverflow = false;
            var hidden = walls ? WallTest(c, eye, cancel) : null;
            int directionalSlots = DirectionalCasterSlots(c, eye);
            var result = new List<ViewDirection>();
            foreach (var spec in DirectionsOf(p, runMode))
            {
                if (cancel != null && cancel.Check()) break;
                result.Add(Evaluate(c, eye, spec, levels, hidden, directionalSlots, null, cancel));
            }
            return result;
        }

        // ---- one view ----

        enum Excl { None, Layer, Lod, Frustum }

        static ViewDirection Evaluate(ViewCache c, Vector3 eye, DirectionSpec spec, int[] levels, Func<int, bool> hidden, int directionalSlots, List<int> seen, CancelState cancel = null)
        {
            return Evaluate(c, eye, spec.yaw, spec.pitch, levels, hidden, directionalSlots, seen, cancel);
        }

        static ViewDirection Evaluate(ViewCache c, Vector3 eye, float yaw, float pitch, int[] levels, Func<int, bool> hidden, int directionalSlots, List<int> seen, CancelState cancel = null)
        {
            var viewProj = ViewProjection(eye, yaw, pitch, c.far);
            var planes = GeometryUtility.CalculateFrustumPlanes(viewProj);
            long tris = 0;
            long calls = 0;
            double cover = 0;
            var dir = new ViewDirection { yaw = yaw, pitch = pitch, hasDiag = true, exclInactive = c.inactiveCount };
            for (int i = 0; i < c.items.Count; i++)
            {
                if (cancel != null && cancel.Check()) break;
                var it = c.items[i];
                var reason = Reason(c, it, eye, levels, planes);
                if (reason == Excl.Layer) { dir.exclLayer++; continue; }
                if (reason == Excl.Lod) { dir.exclLod++; continue; }
                if (reason == Excl.Frustum) { dir.exclFrustum++; continue; }
                if (hidden != null && hidden(i)) { dir.exclWalls++; continue; }
                tris += it.tris;
                calls += it.slots * (1 + it.pixelLights);
                if (it.transparent) cover += Coverage(viewProj, eye, it.bounds);
                if (seen != null) seen.Add(i);
                dir.countedItems++;
            }
            dir.wallsApprox = c.wallOverflow;
            calls += (long)directionalSlots * c.cascades * c.directionalShadowLights;
            foreach (var light in c.localShadows)
                if (GeometryUtility.TestPlanesAABB(planes, light.range)) calls += (long)light.casterSlots * light.passes;
            if (c.doublesDrawCalls) calls *= 2;
            dir.tris = tris;
            dir.drawCalls = (int)Math.Min(int.MaxValue, calls);
            dir.transparentPercent = (float)Math.Round(cover * 100.0, 1);
            return dir;
        }

        // Why a renderer is not counted in this view, in the order the estimate checks: estimate camera layer
        // and cull distance, LOD level, frustum. Walls are checked by the caller afterwards.
        static Excl Reason(ViewCache c, Item it, Vector3 eye, int[] levels, Plane[] planes)
        {
            if (((1 << it.layer) & c.cullingMask) == 0) return Excl.Layer;
            if (c.layerCull != null && it.layer < c.layerCull.Length && c.layerCull[it.layer] > 0f &&
                it.bounds.SqrDistance(eye) > c.layerCull[it.layer] * c.layerCull[it.layer]) return Excl.Layer;
            if (it.group >= 0)
            {
                int level = levels[it.group];
                if (level < 0 || (it.lodMask & (1 << level)) == 0) return Excl.Lod;
            }
            return GeometryUtility.TestPlanesAABB(planes, it.bounds) ? Excl.None : Excl.Frustum;
        }

        static bool Visible(ViewCache c, Item it, Vector3 eye, int[] levels, Plane[] planes)
        {
            return Reason(c, it, eye, levels, planes) == Excl.None;
        }

        // Camera at the eye looking along the yaw with zero pitch; one frustum for both eyes.
        public static Matrix4x4 ViewProjection(Vector3 eye, float yaw, float far)
        {
            return ViewProjection(eye, yaw, 0f, far);
        }

        public static Matrix4x4 ViewProjection(Vector3 eye, float yaw, float pitch, float far)
        {
            var view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(eye, Quaternion.Euler(pitch, yaw, 0f), Vector3.one).inverse;
            var projection = Matrix4x4.Perspective(FieldOfView, Aspect, VRBudgets.ViewNear, far);
            return projection * view;
        }

        // Share of the screen the bounds cover, 0 to 1. Bounds that reach behind the eye count as the whole screen.
        static double Coverage(Matrix4x4 viewProj, Vector3 eye, Bounds b)
        {
            if (b.Contains(eye)) return 1;
            float minX = 1f, maxX = -1f, minY = 1f, maxY = -1f;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                var v = viewProj * new Vector4(corner.x, corner.y, corner.z, 1f);
                if (v.w <= VRBudgets.ViewNear) return 1;
                float x = v.x / v.w, y = v.y / v.w;
                minX = Mathf.Min(minX, x);
                maxX = Mathf.Max(maxX, x);
                minY = Mathf.Min(minY, y);
                maxY = Mathf.Max(maxY, y);
            }
            minX = Mathf.Max(-1f, minX);
            maxX = Mathf.Min(1f, maxX);
            minY = Mathf.Max(-1f, minY);
            maxY = Mathf.Min(1f, maxY);
            if (maxX <= minX || maxY <= minY) return 0;
            return (maxX - minX) * (maxY - minY) / 4.0;
        }

        // ---- LOD ----

        // Screen height share of an object of the given world size at the distance, as Unity measures it for LOD.
        public static float RelativeHeight(float worldSize, float distance, float fieldOfView)
        {
            if (distance <= 0.0001f) return float.MaxValue;
            return worldSize / (2f * distance * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad));
        }

        // Level Unity would draw: the first whose transition height the (biased) screen height reaches, never above the
        // maximum LOD level; -1 below the last transition, the group is culled then.
        public static int LodLevel(float relativeHeight, float[] transitions, float lodBias, int maximumLevel)
        {
            float height = relativeHeight * lodBias;
            for (int i = 0; i < transitions.Length; i++)
                if (height >= transitions[i]) return Mathf.Min(Mathf.Max(i, maximumLevel), transitions.Length - 1);
            return -1;
        }

        static int[] LevelsFor(ViewCache c, Vector3 eye)
        {
            var levels = new int[c.groups.Count];
            for (int g = 0; g < c.groups.Count; g++)
            {
                var group = c.groups[g];
                float height = RelativeHeight(group.size, Vector3.Distance(eye, group.reference), FieldOfView);
                levels[g] = LodLevel(height, group.transitions, c.lodBias, c.maximumLodLevel);
            }
            return levels;
        }

        // ---- shadows and walls ----

        // Material slots of shadow casters within the shadow distance: each is drawn once per cascade of every
        // directional light with shadows, wherever the player looks.
        static int DirectionalCasterSlots(ViewCache c, Vector3 eye)
        {
            if (c.directionalShadowLights == 0) return 0;
            float max = c.shadowDistance * c.shadowDistance;
            int slots = 0;
            foreach (var it in c.items)
                if (it.casts && it.bounds.SqrDistance(eye) <= max) slots += it.slots;
            return slots;
        }

        // An object is behind a wall when rays from the eye to its centre and top corners all hit colliders of other
        // objects first. Without colliders on walls nothing is hidden.
        static Func<int, bool> WallTest(ViewCache c, Vector3 eye, CancelState cancel = null)
        {
            var known = new Dictionary<int, bool>();
            var hits = new RaycastHit[128];
            return i =>
            {
                bool hidden;
                if (known.TryGetValue(i, out hidden)) return hidden;
                if (cancel != null && cancel.Check()) return false;
                hidden = Behind(c, c.items[i], eye, hits);
                known[i] = hidden;
                return hidden;
            };
        }

        // A collider on the renderer itself, on a parent (a prefab root carries it, the renderer sits on a
        // child) or anywhere inside the same prefab instance does not hide its own renderer.
        public static bool OwnCollider(Collider collider, Transform root)
        {
            if (collider == null || root == null) return false;
            var t = collider.transform;
            if (t == root || t.IsChildOf(root) || root.IsChildOf(t)) return true;
            var mine = PrefabUtility.GetNearestPrefabInstanceRoot(root.gameObject);
            var theirs = PrefabUtility.GetNearestPrefabInstanceRoot(t.gameObject);
            return mine != null && theirs != null && mine == theirs;
        }

        static bool Behind(ViewCache c, Item it, Vector3 eye, RaycastHit[] hits)
        {
            var b = it.bounds;
            var targets = new[]
            {
                b.center,
                new Vector3(b.min.x, b.max.y, b.min.z), new Vector3(b.max.x, b.max.y, b.min.z),
                new Vector3(b.min.x, b.max.y, b.max.z), new Vector3(b.max.x, b.max.y, b.max.z)
            };
            foreach (var target in targets)
            {
                var direction = target - eye;
                float distance = direction.magnitude;
                if (distance < 0.05f) return false;
                int n = Physics.RaycastNonAlloc(eye, direction / distance, hits, distance - 0.02f, ~0, QueryTriggerInteraction.Ignore);
                if (n >= hits.Length) c.wallOverflow = true;
                bool blocked = false;
                for (int k = 0; k < n && !blocked; k++)
                    // Only colliders of the measured scenes count as walls: an unrelated loaded
                    // scene (e.g. the dirty scene an additive audit runs next to) occludes nothing.
                    if (!OwnCollider(hits[k].collider, it.root) && InScope(c, hits[k].collider != null ? hits[k].collider.gameObject : null)) blocked = true;
                if (!blocked) return false;
            }
            return true;
        }

        // ---- what is heavy here ----

        // What the direction of the viewpoint sees, grouped by source prefab or model, heaviest first.
        // A shared collection (the estimate's own) avoids collecting the scenes again.
        public static List<HeavyEntry> Heavy(Viewpoint p, int directionIndex, VRBudgets budgets, bool walls, bool byDrawCalls, ViewCache shared = null)
        {
            var list = HeavyAll(p, directionIndex, budgets, walls, shared);
            return (byDrawCalls
                    ? list.OrderByDescending(e => e.drawCalls).ThenByDescending(e => e.tris)
                    : list.OrderByDescending(e => e.tris).ThenByDescending(e => e.drawCalls))
                .Take(VRBudgets.HeavyTop).ToList();
        }

        // Every counted source of a direction, uncapped (fixes F5): the global culprits ranking sums these,
        // the panel's "What is heavy here" is the capped Heavy above.
        public static List<HeavyEntry> HeavyAll(Viewpoint p, int directionIndex, VRBudgets budgets, bool walls, ViewCache shared = null)
        {
            return Diagnostics(p, directionIndex, budgets, walls, shared).counted;
        }

        // Counted and excluded of one direction, with reasons: the diagnostics breakdown of the same pass
        // that "What is heavy here" is built from, so the two always agree.
        public static DirectionDiagnostics Diagnostics(Viewpoint p, int directionIndex, VRBudgets budgets, bool walls, ViewCache shared = null)
        {
            UseHeadset(budgets.Headset);
            var diag = new DirectionDiagnostics();
            if (p == null || !p.Estimated || directionIndex < 0 || directionIndex >= p.directions.Count) return diag;
            // No shared collection means collect now (with the caller's camera choice passed via shared
            // callers): never fall back to another run's cache, which may be a different scene (fixes F1).
            var c = shared ?? Collect("", null);
            if (walls) Physics.SyncTransforms();
            var eye = p.position;
            var levels = LevelsFor(c, eye);
            var dir = p.directions[directionIndex];
            var viewProj = ViewProjection(eye, dir.yaw, dir.pitch, c.far);
            var standard = ViewProjection(eye, dir.yaw, dir.pitch, c.far);
            var planes = GeometryUtility.CalculateFrustumPlanes(standard);
            var hidden = walls ? WallTest(c, eye) : null;
            var list = new List<HeavyEntry>();
            var byKey = new Dictionary<string, HeavyEntry>();
            diag.exclInactive = c.inactiveItems.Count;
            foreach (var inactive in c.inactiveItems)
            {
                List<GameObject> objects;
                if (!diag.excluded.TryGetValue("inactive", out objects)) diag.excluded["inactive"] = objects = new List<GameObject>();
                if (inactive.obj != null && !objects.Contains(inactive.obj)) objects.Add(inactive.obj);
                List<Bounds> bounds;
                if (!diag.excludedBounds.TryGetValue("inactive", out bounds)) diag.excludedBounds["inactive"] = bounds = new List<Bounds>();
                bounds.Add(inactive.bounds);
            }
            for (int i = 0; i < c.items.Count; i++)
            {
                var it = c.items[i];
                var reason = Reason(c, it, eye, levels, planes);
                string key = reason == Excl.Layer ? "layer" : reason == Excl.Lod ? "lod" : reason == Excl.Frustum ? "frustum" : null;
                if (key == null && hidden != null && hidden(i)) key = "walls";
                if (key != null)
                {
                    if (key == "layer") diag.exclLayer++;
                    else if (key == "lod") diag.exclLod++;
                    else if (key == "frustum") diag.exclFrustum++;
                    else diag.exclWalls++;
                    AddExcluded(diag, key, it);
                    continue;
                }
                diag.countedItems++;
                diag.countedBounds.Add(it.bounds);
                HeavyEntry entry;
                if (!byKey.TryGetValue(it.sourceKey, out entry))
                {
                    entry = new HeavyEntry { key = it.sourceKey, label = it.sourceLabel };
                    byKey[it.sourceKey] = entry;
                    list.Add(entry);
                }
                if (!entry.objects.Contains(it.renderer.gameObject))
                {
                    entry.objects.Add(it.renderer.gameObject);
                    entry.copies++;
                }
                entry.tris += it.tris;
                entry.drawCalls += it.slots * (1 + it.pixelLights);
                if (it.casts) entry.shadowDrawCalls += it.slots * c.cascades * c.directionalShadowLights;
                double share = it.transparent ? Coverage(viewProj, eye, it.bounds) : 0;
                entry.transparentPercent += (float)Math.Round(share * 100.0, 1);
                float size = Mathf.Max(it.bounds.size.x, Mathf.Max(it.bounds.size.y, it.bounds.size.z));
                bool lod0 = it.group < 0 || levels[it.group] == 0;
                if (lod0 && it.tris > VRBudgets.FarLod0MinTris &&
                    RelativeHeight(size, Vector3.Distance(eye, it.bounds.center), FieldOfView) < VRBudgets.FarLod0ScreenShare)
                    Mark(entry, "far");
                if (it.group < 0 && it.tris > budgets.objectTrisWarning) Mark(entry, "nolod");
                if (it.casts && size < VRBudgets.SmallShadowMeters) Mark(entry, "shadow");
                if (it.transparent && share > VRBudgets.LargeTransparentShare) Mark(entry, "transparent");
            }
            diag.counted = list;
            diag.wallsApprox = c.wallOverflow;
            return diag;
        }

        static void AddExcluded(DirectionDiagnostics diag, string reason, Item it)
        {
            List<GameObject> objects;
            if (!diag.excluded.TryGetValue(reason, out objects)) diag.excluded[reason] = objects = new List<GameObject>();
            if (it.renderer != null && !objects.Contains(it.renderer.gameObject)) objects.Add(it.renderer.gameObject);
            List<Bounds> bounds;
            if (!diag.excludedBounds.TryGetValue(reason, out bounds)) diag.excludedBounds[reason] = bounds = new List<Bounds>();
            bounds.Add(it.bounds);
        }

        // Sources ranked by their total contribution over the worst directions of every estimated viewpoint:
        // one row per source with its viewpoint and copy counts, heaviest total first.
        public static List<CulpritEntry> GlobalCulprits(ViewpointSet set, VRBudgets budgets, bool walls, ViewCache shared = null)
        {
            var ranked = new List<CulpritEntry>();
            if (set == null) return ranked;
            var c = shared ?? (CacheMatches(set) ? lastCache : Collect(set.estimateCameraName));
            var byKey = new Dictionary<string, CulpritEntry>();
            foreach (var p in set.points.Where(x => x.Estimated && !set.OutsideZone(x)))
            {
                // Uncapped: a source ranked below HeavyTop in every viewpoint still counts here (fixes F5).
                var entries = HeavyAll(p, p.worst, budgets, walls, c);
                foreach (var e in entries)
                {
                    CulpritEntry culprit;
                    if (!byKey.TryGetValue(e.key, out culprit))
                    {
                        culprit = new CulpritEntry { key = e.key, label = e.label };
                        byKey[e.key] = culprit;
                        ranked.Add(culprit);
                    }
                    culprit.viewpoints++;
                    culprit.copies += e.copies;
                    culprit.tris += e.tris;
                    culprit.drawCalls += e.drawCalls;
                    culprit.shadowDrawCalls += e.shadowDrawCalls;
                    culprit.transparentPercent += e.transparentPercent;
                    foreach (var mark in e.marks) if (!culprit.marks.Contains(mark)) culprit.marks.Add(mark);
                    foreach (var o in e.objects) if (o != null && !culprit.objects.Contains(o)) culprit.objects.Add(o);
                }
            }
            foreach (var culprit in ranked) SavingOf(culprit);
            return ranked.OrderByDescending(x => x.tris).ThenByDescending(x => x.drawCalls).ToList();
        }

        // Approximate saving of the obvious remedy for a culprit's marks, marked ≈ by the caller: LOD for a
        // no-LOD or far-but-LOD0 source, no shadow casting for a small caster, opaque for a large transparent.
        public static void SavingOf(CulpritEntry culprit)
        {
            culprit.savingTris = 0;
            culprit.savingDrawCalls = 0;
            culprit.remedy = "";
            // Every applicable remedy contributes (fixes F5): the shadow saving is the estimated shadow
            // passes themselves, not a share of the shadow-free draw calls; the remedy named is the
            // largest component.
            double best = -1;
            if (culprit.marks.Contains("nolod") || culprit.marks.Contains("far"))
            {
                culprit.savingTris += culprit.tris * 6 / 10;
                culprit.savingDrawCalls += culprit.drawCalls * 3 / 10;
                double effect = culprit.savingTris / 1000.0 + culprit.drawCalls * 3 / 10;
                if (effect > best) { best = effect; culprit.remedy = culprit.marks.Contains("nolod") ? "nolod" : "far"; }
            }
            if (culprit.marks.Contains("shadow") && culprit.shadowDrawCalls > 0)
            {
                culprit.savingDrawCalls += culprit.shadowDrawCalls;
                if (culprit.shadowDrawCalls > best) { best = culprit.shadowDrawCalls; culprit.remedy = "shadow"; }
            }
            if (culprit.marks.Contains("transparent"))
            {
                int saving = culprit.drawCalls / 3;
                culprit.savingDrawCalls += saving;
                if (saving > best) { best = saving; culprit.remedy = "transparent"; }
            }
        }

        // Recommendations sorted by the larger effect first.
        public static List<CulpritEntry> Recommendations(IEnumerable<CulpritEntry> culprits)
        {
            return (culprits ?? new List<CulpritEntry>()).Where(c => c.Effect > 0).OrderByDescending(c => c.Effect).ToList();
        }

        static void Mark(HeavyEntry entry, string mark)
        {
            if (!entry.marks.Contains(mark)) entry.marks.Add(mark);
        }

        // ---- data of the scenes ----

        public static ViewCache Collect()
        {
            return Collect("", null);
        }

        public static ViewCache Collect(string chosenCamera)
        {
            return Collect(chosenCamera ?? "", null);
        }

        public static ViewCache CollectScoped(string chosenCamera, IList<UnityEngine.SceneManagement.Scene> onlyScenes)
        {
            return Collect(chosenCamera ?? "", null, onlyScenes);
        }

        static ViewCache Collect(string chosenCamera, CancelState cancel)
        {
            return Collect(chosenCamera, cancel, null);
        }

        static ViewCache Collect(string chosenCamera, CancelState cancel, IList<UnityEngine.SceneManagement.Scene> onlyScenes)
        {
            var c = new ViewCache();
            var quality = QualitySnapshot.Capture();
            c.qualityName = quality.name;
            c.lodBias = quality.lodBias;
            c.maximumLodLevel = quality.maximumLODLevel;
            c.shadowDistance = quality.shadowDistance;
            c.cascades = Mathf.Max(1, quality.shadowCascades);
            c.doublesDrawCalls = XrInfo.Detect().DoublesDrawCalls;
            c.headsetId = "";
            string usedName;
            bool fallback;
            var vr = ResolveCamera(chosenCamera, out usedName, out fallback, onlyScenes);
            c.scopeScenes = onlyScenes == null ? null : new HashSet<UnityEngine.SceneManagement.Scene>(onlyScenes.Where(s => s.IsValid()));
            c.cameraName = usedName;
            c.fallback = fallback;
            c.fov = FieldOfView;
            c.aspect = Aspect;
            var scopedPaths = onlyScenes != null
                ? onlyScenes.Where(s => s.IsValid()).Select(s => s.path).ToArray()
                : ViewpointSet.LoadedScenePaths();
            c.sceneKey = ViewpointSet.SceneKey(scopedPaths);
            c.scenesStamp = ViewpointSet.ScenesStamp(scopedPaths);
            c.requestedCamera = chosenCamera ?? "";
            if (vr != null)
            {
                c.far = vr.farClipPlane;
                c.cullingMask = vr.cullingMask;
                c.layerCull = vr.layerCullDistances;
            }
            c.inactiveItems.AddRange(InactiveItems(onlyScenes));
            c.inactiveCount = c.inactiveItems.Count;

            var index = new Dictionary<Renderer, Item>();
            int seenItems = 0;
            foreach (var r in ActiveIn<Renderer>(onlyScenes))
            {
                if (cancel != null && ++seenItems % 64 == 0 && cancel.Check()) return c;
                int slots = SceneAuditor.SlotCount(r);
                if (slots == 0) continue;
                var mesh = AuditContext.MeshOf(r);
                var item = new Item
                {
                    renderer = r,
                    root = r.transform,
                    bounds = r.bounds,
                    tris = AuditContext.Tris(mesh),
                    slots = slots,
                    casts = r.shadowCastingMode != ShadowCastingMode.Off,
                    transparent = r is ParticleSystemRenderer || r.sharedMaterials.Any(m => m != null && m.renderQueue >= VRBudgets.TransparentQueue),
                    layer = r.gameObject.layer
                };
                Source(r, mesh, out item.sourceKey, out item.sourceLabel);
                index[r] = item;
                c.items.Add(item);
            }

            foreach (var lodGroup in ActiveIn<LODGroup>(onlyScenes))
            {
                if (cancel != null && cancel.Check()) return c;
                var lods = lodGroup.GetLODs();
                if (lods.Length == 0) continue;
                var scale = lodGroup.transform.lossyScale;
                var group = new Group
                {
                    reference = lodGroup.transform.TransformPoint(lodGroup.localReferencePoint),
                    size = lodGroup.size * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z))),
                    transitions = lods.Select(l => l.screenRelativeTransitionHeight).ToArray()
                };
                int g = c.groups.Count;
                c.groups.Add(group);
                for (int level = 0; level < lods.Length && level < 31; level++)
                    foreach (var r in lods[level].renderers)
                    {
                        Item item;
                        if (r == null || !index.TryGetValue(r, out item)) continue;
                        item.group = g;
                        item.lodMask |= 1 << level;
                    }
            }

            var pixelLights = new List<Light>();
            bool shadowsOn = quality.shadows != ShadowQuality.Disable;
            foreach (var light in ActiveIn<Light>(onlyScenes))
            {
                if (cancel != null && cancel.Check()) return c;
                if (light.lightmapBakeType == LightmapBakeType.Baked) continue;
                bool local = light.type == LightType.Point || light.type == LightType.Spot;
                if (local && light.renderMode != LightRenderMode.ForceVertex) pixelLights.Add(light);
                if (!shadowsOn || light.shadows == LightShadows.None) continue;
                if (light.type == LightType.Directional) c.directionalShadowLights++;
                else if (local)
                {
                    var range = new Bounds(light.transform.position, Vector3.one * light.range * 2f);
                    var shadow = new ShadowLight { range = range, passes = light.type == LightType.Point ? 6 : 1 };
                    foreach (var it in c.items)
                        if (it.casts && it.bounds.SqrDistance(light.transform.position) <= light.range * light.range) shadow.casterSlots += it.slots;
                    c.localShadows.Add(shadow);
                }
            }
            if (pixelLights.Count > 0)
                foreach (var it in c.items)
                {
                    int n = 0;
                    foreach (var light in pixelLights)
                        if (it.bounds.SqrDistance(light.transform.position) <= light.range * light.range) n++;
                    it.pixelLights = Mathf.Min(n, quality.pixelLightCount);
                }
            return c;
        }

        // Renderers the collection skips because they are inactive or disabled, kept for the diagnostics
        // (counts, names and highlight bounds — fixes F8). Collection stays the standard active filter
        // (3.1.1, task 5.1): an explicitly disabled renderer — also inside a LOD group — is excluded and
        // diagnosed inactive, while an active renderer the SceneView does not show (isVisible false in
        // Edit Mode) is collected; the collection never filters by isVisible.
        static List<InactiveItem> InactiveItems(IList<UnityEngine.SceneManagement.Scene> onlyScenes = null)
        {
            var list = new List<InactiveItem>();
            foreach (var r in EverywhereIn<Renderer>(onlyScenes))
                if (!AuditContext.IsActive(r)) list.Add(new InactiveItem { bounds = r.bounds, obj = r.gameObject });
            return list;
        }

        // Source of a renderer for grouping: its prefab or model asset, else its mesh asset, else the object name.
        static void Source(Renderer r, Mesh mesh, out string key, out string label)
        {
            var source = HeavyReport.Identify(r, mesh);
            key = source.key;
            label = source.label;
        }
    }
}
