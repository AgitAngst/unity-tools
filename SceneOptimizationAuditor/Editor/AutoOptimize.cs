using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace UnityTools.SceneOptimization
{
    // Balance profiles of the automatic optimization (3.2.0). A profile changes only candidate
    // thresholds; the saved user budgets are never written by choosing or applying one. Custom takes
    // the saved thresholds exactly as they are.
    public enum AutoProfile { Conservative = 0, Balanced = 1, Performance = 2, Custom = 3 }

    public sealed class AutoProfileSettings
    {
        public float shadowRadius;
        public bool offCast = true;
        public bool offReceive;
        public bool offGi;
        public bool keepBaked = true;
        public int instancingMinUsers;
        public int textureCap;
        public int textureCapNormal;
        public float lodGate;
        public float lodFactor;
        public int occlusionMinRenderers;
        public int mergeMinObjects;
        public long lodGenMinTris;
        public float decimateShare = 0.5f;

        public static AutoProfileSettings Of(AutoProfile profile, VRBudgets budgets, ShadowZone savedZone)
        {
            var b = budgets ?? new VRBudgets();
            var zone = savedZone ?? new ShadowZone();
            var s = new AutoProfileSettings();
            switch (profile)
            {
                case AutoProfile.Balanced:
                    s.shadowRadius = 25f; s.offReceive = true;
                    s.instancingMinUsers = 3;
                    s.textureCap = Math.Min(b.textureSizeWarning, 2048);
                    s.textureCapNormal = Math.Max(1024, Math.Min(b.textureSizeWarning, 2048));
                    s.lodGate = 0.75f; s.lodFactor = 0.6f;
                    s.occlusionMinRenderers = 50; s.mergeMinObjects = 3; s.lodGenMinTris = 2000;
                    s.decimateShare = 0.5f;
                    break;
                case AutoProfile.Performance:
                    s.shadowRadius = 15f; s.offReceive = true; s.offGi = true;
                    s.instancingMinUsers = 2;
                    s.textureCap = Math.Min(b.textureSizeWarning, 1024);
                    s.textureCapNormal = 1024;
                    s.lodGate = 0.5f; s.lodFactor = 0.4f;
                    s.occlusionMinRenderers = 20; s.mergeMinObjects = 2; s.lodGenMinTris = 1000;
                    s.decimateShare = 0.35f;
                    break;
                case AutoProfile.Custom:
                    s.shadowRadius = zone.radius;
                    s.offCast = zone.offCast; s.offReceive = zone.offReceive; s.offGi = zone.offGI;
                    s.keepBaked = zone.keepBaked;
                    s.instancingMinUsers = VRBudgets.InstancingMinInstances + 1;
                    s.textureCap = b.textureSizeWarning;
                    s.textureCapNormal = b.textureSizeWarning;
                    s.lodGate = 0.9f; s.lodFactor = 0.8f;
                    s.occlusionMinRenderers = VRBudgets.OcclusionStaticRenderers;
                    s.mergeMinObjects = 4; s.lodGenMinTris = 5000;
                    s.decimateShare = 0.5f;
                    break;
                default: // Conservative: the audit's own thresholds as they are.
                    s.shadowRadius = VRBudgets.ShadowDistanceInfo;
                    s.instancingMinUsers = VRBudgets.InstancingMinInstances + 1;
                    s.textureCap = b.textureSizeWarning;
                    s.textureCapNormal = b.textureSizeWarning;
                    s.lodGate = 0.9f; s.lodFactor = 0.8f;
                    s.occlusionMinRenderers = VRBudgets.OcclusionStaticRenderers;
                    s.mergeMinObjects = 4; s.lodGenMinTris = 5000;
                    s.decimateShare = 0.5f;
                    break;
            }
            return s;
        }
    }

    public enum AutoOpKind
    {
        DuplicateMaterials = 0, Textures = 1, Instancing = 2, StaticBatching = 3,
        Shadows = 4, LodDistances = 5, Lighting = 6, LodGeneration = 7, MeshMerge = 8, Occlusion = 9
    }

    // One proposed operation of the queue. Targets are "scenePath|objectPath" keys of the originals;
    // applying resolves them inside the copy scene with the same path.
    public sealed class AutoOp
    {
        public string id = "";
        public AutoOpKind kind;
        public int tier;
        public string titleKey = "";
        public object[] titleArgs = new object[0];
        public readonly List<string> objectKeys = new List<string>();
        public readonly List<string> assetPaths = new List<string>();
        public string conflictKey = "";
        public double gainMB;
        public long gainDrawCalls;
        public long gainTris;
        public bool gainApprox;
        public bool selected = true;
        public bool prepOnly;
        public bool hasConflict;

        // Operation payloads (only the fields its kind uses).
        public bool offCast;
        public bool offReceive;
        public bool offGi;
        public float[] newTransitions;
        public int newMaxSize;
        public int newFormat = -1; // TextureImporterFormat value, -1 = keep
        public string keepAssetPath = "";
        public readonly List<string> dropAssetPaths = new List<string>();
        public float factor;
        public long trisBefore;
        public long trisAfter;
        public int countBefore;
        public int countAfter;
        public string lightAction = "";

        // Realized effect measured on the copy after applying; -1 = not measured.
        public double realizedMB = -1;
        public long realizedDrawCalls = -1;
        public long realizedTris = -1;
        public string applyNote = "";

        public bool Lighting { get { return kind == AutoOpKind.Lighting; } }
        public string ConflictKey { get { return conflictKey.Length > 0 ? conflictKey : id; } }

        public static string KeyOf(Scene scene, GameObject go)
        {
            return (scene.path ?? "") + "|" + AuditContext.PathOf(go.transform);
        }

        public void AddObject(Scene scene, GameObject go)
        {
            var key = KeyOf(scene, go);
            if (!objectKeys.Contains(key)) objectKeys.Add(key);
        }
    }

    public sealed class AutoSkip
    {
        public AutoOpKind kind;
        public string target = "";
        public string reasonKey = "";
    }

    public sealed class AutoHotspot
    {
        public string pointName = "";
        public Vector3 position;
        public float yaw;
        public float pitch;
        public long tris;
        public int drawCalls;
        public string causeKey = "ui.auto.cause.none";
        public string culpritLabel = "";
    }

    public sealed class AutoMaxima
    {
        public long sceneTris;
        public long drawCalls;
        public double textureMB;
        public long frameTris;
        public int frameDrawCalls;
        public bool hasFrame;
    }

    // A viewpoint snapshot for the copy rescan: same sources and directions as the analysis.
    public sealed class AutoPoint
    {
        public string name = "";
        public Vector3 position;
        public bool hasYaw;
        public float yaw;
        public float pitch;
        public ViewDirectionMode dirMode;
        public ViewpointKind kind;
        public string objectName = "";
        public bool wasEstimated;
        public bool outsideZone;
        public long maxTris;
        public int maxDrawCalls;
        public float worstYaw;
        public float worstPitch;
    }

    // One optimization analysis: the queue, what was skipped, the copy and the before/after maxima.
    public sealed class AutoOptimizeSession
    {
        public string sessionId = Guid.NewGuid().ToString("N");
        public AutoProfile profile;
        public readonly List<AutoOp> ops = new List<AutoOp>();
        public readonly List<AutoSkip> skips = new List<AutoSkip>();
        public readonly List<AutoHotspot> hotspots = new List<AutoHotspot>();
        public string fingerprint = "";
        public string pointsFile = "";
        // Serialized viewpoint set of the analysis (3.3.0): cancelling the preview writes nothing;
        // Apply saves this snapshot, then the ordinary file fingerprint applies.
        public string pointsSnapshot = "";
        public string failKey = "";
        public string failArg = "";
        public string failedFolder = "";
        // Folder contents at the moment creation failed (relPath -> SHA-256): the failed-style
        // folder may be deleted only while it still matches this manifest exactly.
        public readonly Dictionary<string, string> failedManifest = new Dictionary<string, string>();
        public string[] originalScenes = new string[0];
        public VRBudgets budgets;
        public bool failed;
        public string failError = "";
        public string copyFolder = "";
        public string[] copyScenes = new string[0];
        public readonly Dictionary<string, string> assetCopies = new Dictionary<string, string>();
        public readonly List<string> appliedIds = new List<string>();
        public string occlusionProbe = "";
        public AutoMaxima before = new AutoMaxima();
        public AutoMaxima after = new AutoMaxima();
        public bool hasAfter;
        public bool walls;
        public readonly List<AutoPoint> points = new List<AutoPoint>();
        // Rollback safety (review P1.2): relPath -> SHA-256 of the copy folder at apply time,
        // including session.json and every .meta; rollback refuses to delete a changed copy.
        public readonly Dictionary<string, string> copyManifest = new Dictionary<string, string>();
        // Lighting applies only with its own confirmation, enforced by Apply itself (review P2.11).
        public bool lightingConfirmed;
        // Preview selection shared with the auditor panel (review P2.5).
        public string selectedOpId = "";
        // Previous copy folder kept because its contents no longer matched the manifest (UI shows it).
        public string keptOldCopyPath = "";
        public string keptOldCopyReason = "";
        // Snapshot of the analysis-time zone/shadows so a profile rebuild keeps the same conditions.
        public readonly List<ZoneRect> zoneRects = new List<ZoneRect>();
        public ShadowZone savedShadows = new ShadowZone();

        public List<AutoOp> SelectedOps(bool includeLighting)
        {
            return ops.Where(o => o.selected && (!o.Lighting || includeLighting)).ToList();
        }

        public AutoOp Find(string id) { return ops.FirstOrDefault(o => o.id == id); }
    }

    public static class AutoOptimizer
    {
        public const string CopyRoot = "Assets/SceneAuditOptimized";
        public const string MarkerFile = "session.json";

        // ---- profiles ----

        public static string ProfileKey(AutoProfile profile)
        {
            switch (profile)
            {
                case AutoProfile.Balanced: return "ui.auto.profile.balanced";
                case AutoProfile.Performance: return "ui.auto.profile.performance";
                case AutoProfile.Custom: return "ui.auto.profile.custom";
                default: return "ui.auto.profile.conservative";
            }
        }

        // ---- queue totals: per conflict key the largest estimate per unit counts (FixGain.Sum) ----

        public static GainTotal Total(IEnumerable<AutoOp> ops)
        {
            var best = new Dictionary<string, GainTotal>();
            foreach (var op in ops)
            {
                if (op.prepOnly) continue;
                GainTotal one;
                if (!best.TryGetValue(op.ConflictKey, out one))
                {
                    one = new GainTotal();
                    best[op.ConflictKey] = one;
                }
                one.mb = Math.Max(one.mb, op.gainMB);
                one.drawCalls = Math.Max(one.drawCalls, op.gainDrawCalls);
                one.tris = Math.Max(one.tris, op.gainTris);
                one.approx |= op.gainApprox;
            }
            var total = new GainTotal();
            foreach (var one in best.Values)
            {
                total.mb += one.mb;
                total.drawCalls += one.drawCalls;
                total.tris += one.tris;
                total.approx |= one.approx;
            }
            return total;
        }

        // Share of the user's own budgets an operation frees; budgets are never the profile's.
        public static double Share(AutoOp op, VRBudgets b)
        {
            if (op.prepOnly) return 0;
            return op.gainMB / Math.Max(1, b.textureMemoryWarningMB) +
                   (double)op.gainDrawCalls / Math.Max(1, b.drawCallsWarning) +
                   (double)op.gainTris / Math.Max(1, b.sceneTrisWarning);
        }

        // Probe for a programmatic occlusion bake in this editor (spike task 5.1, rechecked after the
        // 7.3 review): Unity 2019.4 has no Bake method, but StaticOcclusionCulling.Compute() exists
        // and bakes the loaded scenes — call it only while exclusively copy scenes are loaded.
        public static string ProbeOcclusionBake()
        {
            foreach (var typeName in new[] { "UnityEditor.StaticOcclusionCulling", "UnityEngine.StaticOcclusionCulling" })
            {
                var type = ReflectionUtil.FindType(typeName);
                if (type == null) continue;
                foreach (var methodName in new[] { "Compute", "Bake", "BakeAllScenes", "GenerateInBackground" })
                {
                    var method = ReflectionUtil.FindStaticMethod(type, methodName, Type.EmptyTypes);
                    if (method != null) return "bake-available:" + typeName + "." + methodName + " (0 args)";
                }
                return "type-found-no-bake:" + typeName;
            }
            return "no-bake-api";
        }

        // Runs the probed bake inside the copy (callers guarantee only copy scenes are loaded):
        // invokes Compute, waits for the data, returns the baked size in bytes (0 = nothing baked).
        // The size is the umbraDataSize property when it reports, else the on-disk
        // OcclusionCullingData asset Compute wrote next to the copy scene (it imports on save).
        public static long BakeOcclusionInCopy(string probe, string folder)
        {
            if (!BakeAvailable(probe)) return 0;
            var typeName = probe.Substring("bake-available:".Length).Split('.')[0] + "." +
                           probe.Substring("bake-available:".Length).Split('.')[1];
            var type = ReflectionUtil.FindType(typeName);
            if (type == null) return 0;
            var methodName = probe.Substring("bake-available:".Length).Split('.')[2].Split(' ')[0];
            var method = ReflectionUtil.FindStaticMethod(type, methodName, Type.EmptyTypes);
            if (method == null) return 0;
            // No SetDefaultOcclusionBakeSettings (it rewrites global bake settings) and no sleeping
            // spin on the main thread: Compute() runs the bake itself; afterwards the data asset it
            // wrote next to the copy scene (or umbraDataSize) is the evidence. If a background bake
            // is still running after Compute returns, this reports 0 and the caller stays prep-only
            // instead of blocking the editor.
            method.Invoke(null, null);
            var running = type.GetProperty("isRunning", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            var size = type.GetProperty("umbraDataSize", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            long onDisk = OcclusionDataBytes(folder);
            if (onDisk > 300) return onDisk;
            long current = UmbraOf(size);
            if (current > 0) return current;
            bool stillRunning = running != null && (bool)running.GetValue(null, null);
            Debug.LogWarning("[SceneAudit] Occlusion Compute returned without data yet (stillRunning=" + stillRunning +
                             ", umbra=" + current + ", dataAsset=" + onDisk + " bytes); staying preparation-only.");
            return 0;
        }

        // Bytes of OcclusionCullingData assets Compute wrote under the copy folder (0 = none).
        static long OcclusionDataBytes(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return 0;
            long total = 0;
            foreach (var file in Directory.GetFiles(folder, "OcclusionCullingData.asset", SearchOption.AllDirectories))
            {
                try { total = Math.Max(total, new FileInfo(file).Length); }
                catch (Exception) { }
            }
            return total;
        }

        static long UmbraOf(PropertyInfo size)
        {
            if (size == null) return 0;
            var value = size.GetValue(null, null);
            return value != null ? Convert.ToInt64(value) : 0;
        }

        public static bool BakeAvailable(string probe)
        {
            return probe != null && probe.StartsWith("bake-available:", StringComparison.Ordinal);
        }

        // ---- fingerprint / stale-plan protection ----

        public static string ComputeFingerprint(VRBudgets budgets, string[] scenePaths, string pointsFile)
        {
            return ComputeFingerprint(budgets, scenePaths, pointsFile, null);
        }

        // Budgets are hashed from the file on disk when there is one (a hand edit in the editor is
        // detected even though the in-memory object did not change); touched assets join the print.
        public static string ComputeFingerprint(VRBudgets budgets, string[] scenePaths, string pointsFile,
            IEnumerable<string> assetPaths)
        {
            return ComputeFingerprint(budgets, scenePaths, pointsFile, assetPaths, null);
        }

        static string ComputeFingerprint(VRBudgets budgets, string[] scenePaths, string pointsFile,
            IEnumerable<string> assetPaths, string pointsHash)
        {
            using (var sha = SHA256.Create())
            {
                var parts = new List<string>();
                if (scenePaths != null)
                    foreach (var path in scenePaths.OrderBy(p => p, StringComparer.Ordinal))
                    {
                        parts.Add("scene:" + path);
                        parts.Add(HashFile(path));
                    }
                // Both the file on disk and the current in-memory budgets count: an unsaved edit in
                // the Budgets tab is stale even though the file did not change, and a file edit made
                // outside the editor is stale even though the object did not change. The effective
                // text (file when present, else the serialized object) makes a first equivalent
                // save — file created with exactly the serialized budgets — NOT stale (7.3 follow-up).
                string budgetsPath = VRBudgets.FilePath;
                string budgetsObject = JsonUtility.ToJson(budgets ?? new VRBudgets(), true);
                string budgetsEffective;
                try { budgetsEffective = File.Exists(budgetsPath) ? File.ReadAllText(budgetsPath) : budgetsObject; }
                catch (Exception) { budgetsEffective = budgetsObject; }
                parts.Add("budgets-effective:" + HashText(budgetsEffective));
                parts.Add("budgets-object:" + HashText(budgetsObject));
                parts.Add("points:" + (pointsHash != null ? pointsHash : HashFile(pointsFile)));
                if (assetPaths != null)
                    foreach (var path in assetPaths.Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal))
                    {
                        parts.Add("asset:" + path);
                        parts.Add(HashFile(path));
                    }
                var bytes = Encoding.UTF8.GetBytes(string.Join("\n", parts.ToArray()));
                return Hex(sha.ComputeHash(bytes));
            }
        }

        public static string SessionFingerprint(AutoOptimizeSession session)
        {
            var assets = session != null ? session.ops.SelectMany(o => o.assetPaths) : null;
            return session == null ? "" : ComputeFingerprint(session.budgets, session.originalScenes, session.pointsFile, assets);
        }

        // Fingerprint of the never-saved analysis snapshot: scene/budget/asset files as now, points
        // from the snapshot text instead of the file. A change anywhere since the analysis is stale.
        public static string SnapshotFingerprint(AutoOptimizeSession session)
        {
            if (session == null || string.IsNullOrEmpty(session.pointsSnapshot)) return SessionFingerprint(session);
            var assets = session.ops.SelectMany(o => o.assetPaths);
            return ComputeFingerprint(session.budgets, session.originalScenes, session.pointsFile, assets, HashText(session.pointsSnapshot));
        }

        public static bool IsStaleSnapshot(AutoOptimizeSession session)
        {
            if (session == null) return true;
            if (string.IsNullOrEmpty(session.pointsSnapshot)) return IsStale(session);
            return !string.Equals(SnapshotFingerprint(session), session.fingerprint, StringComparison.Ordinal);
        }

        static string HashText(string text)
        {
            using (var sha = SHA256.Create())
                return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? "")));
        }

        // A profile switch in the preview may only rebuild against the unchanged analysis snapshot:
        // when the old fingerprint no longer matches, the queue is stale and a new analysis is due.
        public static bool CanRebuild(AutoOptimizeSession session)
        {
            return session != null && !IsStale(session);
        }

        static string HashFile(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "missing";
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(path))
                    return Hex(sha.ComputeHash(stream));
            }
            catch (Exception) { return "unreadable"; }
        }

        static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (var b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        // The plan is stale when the saved scenes, budgets or points changed since the analysis.
        public static bool IsStale(AutoOptimizeSession session)
        {
            if (session == null) return true;
            if (!string.IsNullOrEmpty(session.pointsSnapshot)) return IsStaleSnapshot(session);
            var now = SessionFingerprint(session);
            return !string.Equals(now, session.fingerprint, StringComparison.Ordinal);
        }

        // Saves the analysis snapshot as the viewpoints file (Apply only, 3.3.0) and switches the
        // session to the ordinary file fingerprint. Returns false when the snapshot is broken.
        // The localized refusal text for the window; the English original stays in the log.
        public static string FailText(AutoOptimizeSession session)
        {
            if (session == null) return "";
            return session.failKey.Length > 0 ? Strings.Format(session.failKey, session.failArg) : session.failError;
        }

        public static bool SavePointsSnapshot(AutoOptimizeSession session)
        {
            if (session == null || string.IsNullOrEmpty(session.pointsSnapshot)) return true;
            var set = ViewpointSet.Load(session.originalScenes);
            bool saved;
            try
            {
                JsonUtility.FromJsonOverwrite(session.pointsSnapshot, set);
                set.filePath = session.pointsFile;
                saved = set.TrySave();
            }
            catch (Exception e)
            {
                Debug.LogError("[SceneAudit] Could not save the analysed viewpoints: " + e.Message);
                saved = false;
            }
            finally { UnityEngine.Object.DestroyImmediate(set); }
            // Only a real save clears the snapshot and switches to the file fingerprint; a failed
            // save keeps both, so Apply can be retried and never claims "points saved" falsely.
            if (!saved) return false;
            session.pointsSnapshot = "";
            session.fingerprint = SessionFingerprint(session);
            return true;
        }

        // Scenes an operation really touches (originals, and the copy when it is involved):
        // a dirty/untitled one refuses by name; unrelated open scenes never block (3.3.0 D3).
        public static string DirtyAffectedSceneName(IEnumerable<string> affectedPaths)
        {
            if (affectedPaths == null) return "";
            var affected = new HashSet<string>(affectedPaths, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded) continue;
                // An untitled scene has no path to match: callers pass "" (or the scene name) to
                // include it deliberately; an untitled scene nobody asked about never blocks.
                bool touches = string.IsNullOrEmpty(scene.path)
                    ? affected.Contains("") || affected.Contains(scene.name)
                    : affected.Contains(scene.path);
                if (!touches) continue;
                if (string.IsNullOrEmpty(scene.path) || scene.isDirty)
                    return string.IsNullOrEmpty(scene.path) ? scene.name : scene.path;
            }
            return "";
        }

        // Analysis and apply refuse unsaved or untitled scenes: the copy is made from saved files.
        public static string RefusalKey(IList<Scene> scenes)
        {
            if (scenes == null || scenes.Count == 0) return "ui.auto.noScenes";
            foreach (var scene in scenes)
            {
                if (!scene.IsValid() || !scene.isLoaded) continue;
                if (string.IsNullOrEmpty(scene.path) || scene.isDirty) return "ui.auto.dirty";
            }
            return "";
        }

        public static bool IsCopyScene(string scenePath)
        {
            return !string.IsNullOrEmpty(scenePath) &&
                   scenePath.Replace('\\', '/').StartsWith(CopyRoot + "/", StringComparison.OrdinalIgnoreCase);
        }

        // ---- hot spots (task 1.3): worst points with causes from the 3.1.x diagnostics ----

        public static List<string> CauseKeys(ViewDirection worst)
        {
            var causes = new List<string>();
            if (worst == null) return causes;
            if (worst.exclWalls > 0) causes.Add("ui.auto.cause.walls");
            if (worst.exclLod > 0) causes.Add("ui.auto.cause.lod");
            if (worst.exclFrustum > 0 && worst.exclFrustum >= Math.Max(1, worst.countedItems)) causes.Add("ui.auto.cause.frustum");
            if (worst.exclLayer > 0) causes.Add("ui.auto.cause.layer");
            return causes;
        }

        static string CauseOfMark(string mark)
        {
            switch (mark)
            {
                case "far": return "ui.auto.cause.far";
                case "nolod": return "ui.auto.cause.nolod";
                case "shadow": return "ui.auto.cause.shadow";
                case "transparent": return "ui.auto.cause.transparent";
                default: return "";
            }
        }

        public static List<AutoHotspot> Hotspots(ViewpointSet set, VRBudgets budgets)
        {
            var list = new List<AutoHotspot>();
            if (set == null || budgets == null) return list;
            var counted = set.points.Where(p => p.Estimated && !set.OutsideZone(p)).ToList();
            if (counted.Count == 0) return list;
            // One ranking metric (draw calls, triangles as the tiebreak) — never a sum of unlike units.
            var ranked = counted
                .OrderByDescending(p => ViewpointEstimator.MaxDrawCalls(p))
                .ThenByDescending(p => ViewpointEstimator.MaxTris(p))
                .Take(3)
                .ToList();
            foreach (var p in ranked)
            {
                var hot = new AutoHotspot
                {
                    pointName = p.Name,
                    position = p.position,
                    yaw = p.Worst != null ? p.Worst.yaw : p.yaw,
                    pitch = p.Worst != null ? p.Worst.pitch : p.pitch,
                    tris = ViewpointEstimator.MaxTris(p),
                    drawCalls = ViewpointEstimator.MaxDrawCalls(p)
                };
                var causes = CauseKeys(p.Worst);
                if (causes.Count > 0) hot.causeKey = causes[0];
                // This point's own top counted source (per-point diagnostics, not the set-wide culprit).
                var diag = ViewpointEstimator.Diagnostics(p, p.worst, budgets, set.walls);
                var top = diag.counted.OrderByDescending(e => e.tris + e.drawCalls).FirstOrDefault();
                if (top != null)
                {
                    hot.culpritLabel = top.label;
                    if (causes.Count == 0)
                        foreach (var mark in top.marks)
                        {
                            var cause = CauseOfMark(mark);
                            if (cause.Length > 0) { hot.causeKey = cause; break; }
                        }
                }
                list.Add(hot);
            }
            return list;
        }

        // ---- queue building (tasks 4.x and 5.x) ----

        public static AutoOptimizeSession Build(VRBudgets budgets, AutoProfile profile, IList<Scene> scenes,
            ViewpointSet set, string probe)
        {
            var session = new AutoOptimizeSession
            {
                profile = profile,
                budgets = budgets,
                occlusionProbe = probe ?? ProbeOcclusionBake()
            };
            var kept = (scenes ?? new List<Scene>()).Where(s => s.IsValid() && s.isLoaded && !IsCopyScene(s.path)).ToList();
            session.originalScenes = kept.Select(s => s.path).ToArray();

            session.walls = set != null && set.walls;
            if (set != null)
            {
                session.savedShadows = set.shadows ?? new ShadowZone();
                foreach (var rect in set.zone ?? new List<ZoneRect>())
                    session.zoneRects.Add(new ZoneRect
                    {
                        center = rect.center,
                        size = rect.size,
                        yaw = rect.yaw,
                        height = rect.height
                    });
                foreach (var p in set.points)
                    session.points.Add(new AutoPoint
                    {
                        name = p.Name,
                        position = p.position,
                        hasYaw = p.hasYaw,
                        yaw = p.yaw,
                        pitch = p.pitch,
                        dirMode = p.dirMode,
                        kind = p.kind,
                        objectName = p.objectName,
                        wasEstimated = p.Estimated,
                        outsideZone = set.OutsideZone(p),
                        maxTris = ViewpointEstimator.MaxTris(p),
                        maxDrawCalls = ViewpointEstimator.MaxDrawCalls(p),
                        worstYaw = p.Worst != null ? p.Worst.yaw : p.yaw,
                        worstPitch = p.Worst != null ? p.Worst.pitch : p.pitch
                    });
            }
            var settings = AutoProfileSettings.Of(profile, budgets, set != null ? set.shadows : null);
            var ctx = new AuditContext(budgets, kept);
            ctx.Collect();

            var counted = set != null
                ? set.points.Where(p => p.Estimated && !set.OutsideZone(p)).Select(p => p.position).ToList()
                : new List<Vector3>();

            BuildShadows(ctx, kept, settings, counted, session);
            BuildLodDistances(ctx, kept, settings, counted, set, session);
            BuildInstancing(ctx, kept, settings, session);
            BuildDuplicateMaterials(ctx, kept, session);
            BuildTextures(ctx, settings, session);
            BuildStatic(ctx, kept, session);
            BuildOcclusion(ctx, kept, settings, session);
            BuildLighting(ctx, kept, settings, session);
            BuildLodGeneration(ctx, kept, settings, session);
            BuildMeshMerge(ctx, kept, settings, session);

            // Conflicts: the same key in several operations (shown, and totalled once at the maximum).
            var keys = new Dictionary<string, int>();
            foreach (var op in session.ops)
            {
                int n;
                keys.TryGetValue(op.ConflictKey, out n);
                keys[op.ConflictKey] = n + 1;
            }
            foreach (var op in session.ops) op.hasConflict = keys[op.ConflictKey] > 1;

            session.ops.Sort((a, b) =>
            {
                int byShare = Share(b, budgets).CompareTo(Share(a, budgets));
                if (byShare != 0) return byShare;
                int byTier = a.tier.CompareTo(b.tier);
                return byTier != 0 ? byTier : string.Compare(a.titleKey, b.titleKey, StringComparison.Ordinal);
            });
            return session;
        }

        static string NewId(string prefix, int n) { return prefix + "-" + n; }

        static void BuildShadows(AuditContext ctx, IList<Scene> scenes, AutoProfileSettings s,
            List<Vector3> counted, AutoOptimizeSession session)
        {
            int n = 0;
            foreach (var row in ShadowReport.Collect())
            {
                var go = row.renderer.gameObject;
                if (!scenes.Any(sc => sc == go.scene)) continue;
                var zone = new ShadowZone
                {
                    placed = true,
                    center = Vector3.zero,
                    radius = s.shadowRadius,
                    offCast = s.offCast,
                    offReceive = s.offReceive,
                    offGI = s.offGi,
                    keepBaked = s.keepBaked
                };
                if (!ShadowReport.Changes(row, zone)) continue;
                // Baked-shadow objects stay out of the queue entirely while keepBaked is on (task 4.1).
                if (s.keepBaked && row.Baked) continue;
                if (counted.Count == 0)
                {
                    session.skips.Add(new AutoSkip { kind = AutoOpKind.Shadows, target = row.path, reasonKey = "ui.auto.skip.noViewpoints" });
                    continue;
                }
                float nearest = float.MaxValue;
                foreach (var point in counted)
                {
                    var d = Vector3.Distance(point, row.renderer.bounds.ClosestPoint(point));
                    nearest = Math.Min(nearest, d);
                }
                if (nearest <= s.shadowRadius) continue;
                bool cast = s.offCast && row.Casts && !(s.keepBaked && row.Baked && !(s.offGi && row.ContributesGI));
                bool receive = s.offReceive && row.Receives;
                bool gi = s.offGi && row.ContributesGI;
                if (!cast && !receive && !gi) continue;
                var op = new AutoOp
                {
                    id = NewId("shadows", ++n),
                    kind = AutoOpKind.Shadows,
                    tier = 3,
                    titleKey = "ui.auto.op.shadows",
                    titleArgs = new object[] { FormatFloat(s.shadowRadius), row.path },
                    gainApprox = true,
                    offCast = cast,
                    offReceive = receive,
                    offGi = gi
                };
                op.AddObject(go.scene, go);
                op.conflictKey = "o|" + AutoOp.KeyOf(go.scene, go);
                op.gainDrawCalls = cast ? SceneAuditor.SlotCount(row.renderer) : 0;
                session.ops.Add(op);
            }
        }

        static void BuildLodDistances(AuditContext ctx, IList<Scene> scenes, AutoProfileSettings s,
            List<Vector3> counted, ViewpointSet set, AutoOptimizeSession session)
        {
            if (counted.Count == 0 || set == null) return;
            float fov = set.estimateFov > 0f ? set.estimateFov : budgetsFov(ctx);
            int n = 0;
            foreach (var lodGroup in AllOf<LODGroup>(scenes))
            {
                var lods = lodGroup.GetLODs();
                if (lods == null || lods.Length < 2) continue;
                if (lodGroup.size <= 0f) continue;
                float farthest = 0f;
                foreach (var point in counted)
                    farthest = Math.Max(farthest, Vector3.Distance(point, lodGroup.transform.position));
                if (farthest <= 0f) continue;
                var proposed = new List<float>();
                bool any = false;
                for (int i = 1; i < lods.Length; i++)
                {
                    float computed = ViewpointEstimator.RelativeHeight(lodGroup.size, farthest, fov) * (1f - (i - 1) * 0.15f);
                    float oldT = lods[i].screenRelativeTransitionHeight;
                    float next = computed;
                    // Strictly decreasing and within the preset gate of the old value.
                    float ceiling = i == 1 ? oldT * s.lodGate : proposed[i - 2] * 0.9f;
                    if (ceiling <= 0f) { next = -1f; }
                    else next = Math.Min(computed, ceiling);
                    if (next <= 0f || float.IsNaN(next) || float.IsInfinity(next)) next = -1f;
                    else if (next < oldT) any = true;
                    proposed.Add(next);
                }
                if (!any) continue;
                var transitions = new List<float> { 1f };
                foreach (var t in proposed) transitions.Add(t > 0f ? t : transitions[transitions.Count - 1] * 0.5f);
                // Ensure strictly decreasing even where a level kept its place.
                for (int i = 1; i < transitions.Count; i++)
                    if (transitions[i] >= transitions[i - 1]) transitions[i] = transitions[i - 1] * 0.5f;
                if (transitions.Any(t => t <= 0f || float.IsNaN(t))) continue;

                var path = AuditContext.PathOf(lodGroup.transform);
                var first = lods[0];
                long tris0 = 0, tris1 = 0;
                foreach (var r in first.renderers) if (r != null) tris0 += TrisOf(r);
                if (lods.Length > 1)
                    foreach (var r in lods[1].renderers) if (r != null) tris1 += TrisOf(r);
                var op = new AutoOp
                {
                    id = NewId("loddist", ++n),
                    kind = AutoOpKind.LodDistances,
                    tier = 3,
                    titleKey = "ui.auto.op.loddist",
                    titleArgs = new object[] { path, string.Join(" → ", transitions.Select(t => t.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).ToArray()) },
                    gainApprox = true,
                    newTransitions = transitions.ToArray(),
                    gainTris = Math.Max(0, tris0 - tris1)
                };
                op.AddObject(lodGroup.gameObject.scene, lodGroup.gameObject);
                op.conflictKey = "o|" + AutoOp.KeyOf(lodGroup.gameObject.scene, lodGroup.gameObject);
                session.ops.Add(op);
            }
        }

        static float budgetsFov(AuditContext ctx)
        {
            return ctx.budgets != null && ctx.budgets.Headset != null ? ctx.budgets.Headset.fieldOfView : 110f;
        }

        static long TrisOf(Renderer r) { return AuditContext.Tris(AuditContext.MeshOf(r)); }

        static List<T> AllOf<T>(IList<Scene> scenes) where T : Component
        {
            var list = new List<T>();
            foreach (var scene in scenes)
                foreach (var root in scene.GetRootGameObjects())
                    list.AddRange(root.GetComponentsInChildren<T>(true));
            return list;
        }

        static void BuildInstancing(AuditContext ctx, IList<Scene> scenes, AutoProfileSettings s, AutoOptimizeSession session)
        {
            var groups = new Dictionary<Material, Dictionary<Mesh, int>>();
            var users = new Dictionary<Material, List<Renderer>>();
            foreach (var renderer in AllOf<MeshRenderer>(scenes))
            {
                if (!AuditContext.IsActive(renderer)) continue;
                var mesh = AuditContext.MeshOf(renderer);
                if (mesh == null) continue;
                var go = renderer.gameObject;
                bool isStatic = (GameObjectUtility.GetStaticEditorFlags(go) & StaticEditorFlags.BatchingStatic) != 0;
                if (isStatic) continue;
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null || material.enableInstancing) continue;
                    Dictionary<Mesh, int> perMesh;
                    if (!groups.TryGetValue(material, out perMesh))
                    {
                        perMesh = new Dictionary<Mesh, int>();
                        groups[material] = perMesh;
                        users[material] = new List<Renderer>();
                    }
                    int count;
                    perMesh.TryGetValue(mesh, out count);
                    perMesh[mesh] = count + 1;
                    if (!users[material].Contains(renderer)) users[material].Add(renderer);
                }
            }
            int n = 0;
            foreach (var group in groups)
            {
                int instances = group.Value.Values.DefaultIfEmpty(0).Max();
                if (instances < s.instancingMinUsers) continue;
                var material = group.Key;
                var supported = ShaderSupportsInstancing(material.shader);
                if (supported != true)
                {
                    session.skips.Add(new AutoSkip
                    {
                        kind = AutoOpKind.Instancing,
                        target = material.name,
                        reasonKey = supported == false ? "ui.auto.skip.shaderNoInstancing" : "ui.auto.skip.shaderInstancingUnknown"
                    });
                    continue;
                }
                var path = AssetDatabase.GetAssetPath(material);
                if (string.IsNullOrEmpty(path) || !AuditContext.IsEditableAsset(material))
                {
                    session.skips.Add(new AutoSkip { kind = AutoOpKind.Instancing, target = material.name, reasonKey = "ui.auto.skip.embedded" });
                    continue;
                }
                var op = new AutoOp
                {
                    id = NewId("instancing", ++n),
                    kind = AutoOpKind.Instancing,
                    tier = 2,
                    titleKey = "ui.auto.op.instancing",
                    titleArgs = new object[] { material.name, instances },
                    gainDrawCalls = instances - 1
                };
                op.assetPaths.Add(path);
                op.conflictKey = "a|" + path;
                foreach (var r in users[material]) op.AddObject(r.gameObject.scene, r.gameObject);
                session.ops.Add(op);
            }
        }

        static void BuildDuplicateMaterials(AuditContext ctx, IList<Scene> scenes, AutoOptimizeSession session)
        {
            var users = new Dictionary<Material, List<Renderer>>();
            foreach (var renderer in AllOf<Renderer>(scenes))
            {
                if (!AuditContext.IsActive(renderer)) continue;
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null) continue;
                    List<Renderer> list;
                    if (!users.TryGetValue(material, out list))
                    {
                        list = new List<Renderer>();
                        users[material] = list;
                    }
                    if (!list.Contains(renderer)) list.Add(renderer);
                }
            }
            var groups = new Dictionary<string, List<Material>>();
            foreach (var material in users.Keys)
            {
                if (!AuditContext.IsEditableAsset(material)) continue;
                var signature = MaterialSignature(material);
                List<Material> same;
                if (!groups.TryGetValue(signature, out same))
                {
                    same = new List<Material>();
                    groups[signature] = same;
                }
                same.Add(material);
            }
            int n = 0;
            foreach (var group in groups.Values)
            {
                if (group.Count < 2) continue;
                var same = group.OrderBy(m => AssetDatabase.GetAssetPath(m), StringComparer.Ordinal).ToList();
                var keep = same[0];
                var op = new AutoOp
                {
                    id = NewId("dupmats", ++n),
                    kind = AutoOpKind.DuplicateMaterials,
                    tier = 1,
                    titleKey = "ui.auto.op.dupmats",
                    titleArgs = new object[]
                    {
                        keep.name,
                        string.Join(", ", same.Skip(1).Select(m => m.name).ToArray()),
                        Strings.Count("ui.auto.dupmats.count", same.Count - 1)
                    },
                    gainApprox = true,
                    keepAssetPath = AssetDatabase.GetAssetPath(keep)
                };
                op.assetPaths.Add(op.keepAssetPath);
                foreach (var drop in same.Skip(1))
                {
                    op.dropAssetPaths.Add(AssetDatabase.GetAssetPath(drop));
                    op.assetPaths.Add(AssetDatabase.GetAssetPath(drop));
                    foreach (var r in users[drop]) op.AddObject(r.gameObject.scene, r.gameObject);
                }
                op.conflictKey = "dupmats|" + op.keepAssetPath;
                session.ops.Add(op);
            }
        }

        // Exact material equality: the shader asset itself, render queue, instancing, keywords and
        // every property value at full float precision (no rounding that could merge near-duplicates).
        public static string MaterialSignature(Material material)
        {
            var sb = new StringBuilder();
            var shader = material.shader;
            sb.Append(shader != null ? shader.GetInstanceID().ToString(System.Globalization.CultureInfo.InvariantCulture) : "0");
            sb.Append('|').Append(material.renderQueue).Append('|');
            sb.Append(material.enableInstancing).Append('|');
            sb.Append(string.Join(",", material.shaderKeywords.OrderBy(k => k, StringComparer.Ordinal).ToArray()));
            sb.Append('|');
            if (shader == null) return sb.ToString();
            int count = ShaderUtil.GetPropertyCount(shader);
            for (int i = 0; i < count; i++)
            {
                var name = ShaderUtil.GetPropertyName(shader, i);
                sb.Append(name).Append('=');
                switch (ShaderUtil.GetPropertyType(shader, i))
                {
                    case ShaderUtil.ShaderPropertyType.Color:
                        var color = material.GetColor(name);
                        sb.Append(F(color.r)).Append(',').Append(F(color.g)).Append(',').Append(F(color.b)).Append(',').Append(F(color.a));
                        break;
                    case ShaderUtil.ShaderPropertyType.Vector:
                        var vector = material.GetVector(name);
                        sb.Append(F(vector.x)).Append(',').Append(F(vector.y)).Append(',').Append(F(vector.z)).Append(',').Append(F(vector.w));
                        break;
                    case ShaderUtil.ShaderPropertyType.Float:
                    case ShaderUtil.ShaderPropertyType.Range:
                        sb.Append(F(material.GetFloat(name)));
                        break;
                    case ShaderUtil.ShaderPropertyType.TexEnv:
                        var texture = material.GetTexture(name);
                        sb.Append(texture != null ? AssetDatabase.GetAssetPath(texture) + ":" + texture.name : "-");
                        var scale = material.GetTextureScale(name);
                        var offset = material.GetTextureOffset(name);
                        sb.Append(F(scale.x)).Append(',').Append(F(scale.y)).Append(',');
                        sb.Append(F(offset.x)).Append(',').Append(F(offset.y));
                        break;
                }
                sb.Append(';');
            }
            return sb.ToString();
        }

        static string F(float value)
        {
            return value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }

        public static bool MaterialsEqual(Material a, Material b)
        {
            if (a == null || b == null) return false;
            if (a.shader != b.shader || a.renderQueue != b.renderQueue) return false;
            return string.Equals(MaterialSignature(a), MaterialSignature(b), StringComparison.Ordinal);
        }

        // Standalone cap for a texture role: normal maps keep at least 1024 under every profile.
        public static int TextureCapFor(AutoProfileSettings s, TextureUse use)
        {
            int cap = use != null && use.normalSlot ? s.textureCapNormal : s.textureCap;
            return Math.Max(32, cap);
        }

        static void BuildTextures(AuditContext ctx, AutoProfileSettings s, AutoOptimizeSession session)
        {
            int n = 0;
            foreach (var pair in ctx.textures)
            {
                var texture = pair.Key;
                var path = AssetDatabase.GetAssetPath(texture);
                if (string.IsNullOrEmpty(path))
                {
                    session.skips.Add(new AutoSkip { kind = AutoOpKind.Textures, target = texture.name, reasonKey = "ui.auto.skip.embedded" });
                    continue;
                }
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                if (pair.Value != null && pair.Value.IsBaked) continue;
                var stand = importer.GetPlatformTextureSettings("Standalone");
                int cap = TextureCapFor(s, pair.Value);
                int side = Math.Max(texture.width, texture.height);
                double resizeGain = side > cap ? FixGain.ResizedMB(texture, cap) : 0;
                double reformatGain = 0;
                int format = -1;
                bool normal = pair.Value != null && pair.Value.normalSlot;
                if (!normal)
                {
                    string wanted = TextureMemory.FormatOf(texture).IndexOf("DXT1", StringComparison.OrdinalIgnoreCase) >= 0 ? "DXT5" : "BC7";
                    reformatGain = FixGain.ReformattedMB(texture, wanted);
                    if (reformatGain > 0.05)
                    {
                        try { format = (int)(TextureImporterFormat)Enum.Parse(typeof(TextureImporterFormat), wanted); }
                        catch (Exception) { format = -1; reformatGain = 0; }
                    }
                }
                if (resizeGain <= 0 && reformatGain <= 0) continue;
                // Two visible rows for one asset (resize, recompress); the queue total takes the
                // larger estimate once per conflict key, so nothing is summed twice (tasks 2.2/P2.11).
                if (resizeGain > 0)
                {
                    var resizeOp = new AutoOp
                    {
                        id = NewId("texture-size", ++n),
                        kind = AutoOpKind.Textures,
                        tier = 1,
                        titleKey = "ui.auto.op.texture",
                        titleArgs = new object[] { Path.GetFileName(path), cap, "" },
                        newMaxSize = cap,
                        newFormat = -1,
                        gainMB = resizeGain,
                        gainApprox = false
                    };
                    resizeOp.assetPaths.Add(path);
                    resizeOp.conflictKey = "a|" + path;
                    session.ops.Add(resizeOp);
                }
                if (reformatGain > 0 && format >= 0)
                {
                    var formatOp = new AutoOp
                    {
                        id = NewId("texture-format", ++n),
                        kind = AutoOpKind.Textures,
                        tier = 1,
                        titleKey = "ui.auto.op.texture",
                        titleArgs = new object[] { Path.GetFileName(path), side, Strings.Get("ui.auto.op.textureReformat") },
                        newMaxSize = 0,
                        newFormat = format,
                        gainMB = reformatGain,
                        gainApprox = true
                    };
                    formatOp.assetPaths.Add(path);
                    formatOp.conflictKey = "a|" + path;
                    session.ops.Add(formatOp);
                }
            }
        }

        static void BuildStatic(AuditContext ctx, IList<Scene> scenes, AutoOptimizeSession session)
        {
            int n = 0;
            foreach (var renderer in AllOf<MeshRenderer>(scenes))
            {
                if (!AuditContext.IsActive(renderer)) continue;
                var go = renderer.gameObject;
                bool isStatic = (GameObjectUtility.GetStaticEditorFlags(go) & StaticEditorFlags.BatchingStatic) != 0;
                if (isStatic)
                {
                    session.skips.Add(new AutoSkip { kind = AutoOpKind.StaticBatching, target = AuditContext.PathOf(go.transform), reasonKey = "ui.auto.skip.alreadyStatic" });
                    continue;
                }
                if (HasMovers(go.transform))
                {
                    session.skips.Add(new AutoSkip { kind = AutoOpKind.StaticBatching, target = AuditContext.PathOf(go.transform), reasonKey = "ui.auto.skip.movers" });
                    continue;
                }
                var op = new AutoOp
                {
                    id = NewId("static", ++n),
                    kind = AutoOpKind.StaticBatching,
                    tier = 2,
                    titleKey = "ui.auto.op.static",
                    titleArgs = new object[] { AuditContext.PathOf(go.transform) },
                    gainApprox = true
                };
                op.AddObject(go.scene, go);
                op.conflictKey = "o|" + AutoOp.KeyOf(go.scene, go);
                session.ops.Add(op);
            }
        }

        static void BuildOcclusion(AuditContext ctx, IList<Scene> scenes, AutoProfileSettings s, AutoOptimizeSession session)
        {
            var candidates = new List<GameObject>();
            foreach (var renderer in AllOf<MeshRenderer>(scenes))
            {
                if (!AuditContext.IsActive(renderer)) continue;
                var go = renderer.gameObject;
                if ((GameObjectUtility.GetStaticEditorFlags(go) & (StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic)) != 0) continue;
                if (HasMovers(go.transform)) continue;
                candidates.Add(go);
            }
            if (candidates.Count < s.occlusionMinRenderers)
            {
                session.skips.Add(new AutoSkip { kind = AutoOpKind.Occlusion, target = candidates.Count.ToString(), reasonKey = "ui.auto.skip.nothing" });
                return;
            }
            bool bake = BakeAvailable(session.occlusionProbe);
            var op = new AutoOp
            {
                id = "occlusion-1",
                kind = AutoOpKind.Occlusion,
                tier = 5,
                titleKey = "ui.auto.op.occlusion",
                titleArgs = new object[] { candidates.Count },
                prepOnly = !bake,
                gainApprox = true
            };
            foreach (var go in candidates) op.AddObject(go.scene, go);
            op.conflictKey = "occlusion";
            session.ops.Add(op);
        }

        static void BuildLighting(AuditContext ctx, IList<Scene> scenes, AutoProfileSettings s, AutoOptimizeSession session)
        {
            int n = 0;
            foreach (var light in AllOf<Light>(scenes))
            {
                if (!AuditContext.IsActive(light)) continue;
                if (light.shadows != LightShadows.Soft) continue;
                var op = new AutoOp
                {
                    id = NewId("lighting", ++n),
                    kind = AutoOpKind.Lighting,
                    tier = 6,
                    titleKey = "ui.auto.op.lightingHard",
                    titleArgs = new object[] { AuditContext.PathOf(light.transform) },
                    gainApprox = true,
                    lightAction = "softToHard",
                    selected = false
                };
                op.AddObject(light.gameObject.scene, light.gameObject);
                op.conflictKey = "o|" + AutoOp.KeyOf(light.gameObject.scene, light.gameObject);
                session.ops.Add(op);
            }
            foreach (var renderer in AllOf<MeshRenderer>(scenes))
            {
                if (!AuditContext.IsActive(renderer)) continue;
                var mr = renderer;
                if (mr.receiveGI != ReceiveGI.Lightmaps) continue;
                float size = MaxSize(mr.bounds);
                if (size >= VRBudgets.SmallLightmapMeters) continue;
                var op = new AutoOp
                {
                    id = NewId("lighting", ++n),
                    kind = AutoOpKind.Lighting,
                    tier = 6,
                    titleKey = "ui.auto.op.lightingGi",
                    titleArgs = new object[] { AuditContext.PathOf(mr.transform) },
                    gainApprox = true,
                    lightAction = "receiveGiProbes",
                    selected = false
                };
                op.AddObject(mr.gameObject.scene, mr.gameObject);
                op.conflictKey = "o|" + AutoOp.KeyOf(mr.gameObject.scene, mr.gameObject);
                session.ops.Add(op);
            }
            foreach (var probe in AllOf<ReflectionProbe>(scenes))
            {
                if (!AuditContext.IsActive(probe)) continue;
                if (probe.boxProjection) continue;
                var op = new AutoOp
                {
                    id = NewId("lighting", ++n),
                    kind = AutoOpKind.Lighting,
                    tier = 6,
                    titleKey = "ui.auto.op.lightingProbe",
                    titleArgs = new object[] { AuditContext.PathOf(probe.transform) },
                    gainApprox = true,
                    lightAction = "probeBox",
                    selected = false
                };
                op.AddObject(probe.gameObject.scene, probe.gameObject);
                op.conflictKey = "o|" + AutoOp.KeyOf(probe.gameObject.scene, probe.gameObject);
                session.ops.Add(op);
            }
        }

        static void BuildLodGeneration(AuditContext ctx, IList<Scene> scenes, AutoProfileSettings s, AutoOptimizeSession session)
        {
            var seen = new HashSet<Mesh>();
            int n = 0;
            foreach (var renderer in AllOf<MeshRenderer>(scenes))
            {
                if (!AuditContext.IsActive(renderer)) continue;
                var mesh = AuditContext.MeshOf(renderer);
                if (mesh == null || seen.Contains(mesh)) continue;
                seen.Add(mesh);
                long tris = MeshDecimator.Triangles(mesh);
                if (tris < s.lodGenMinTris) continue;
                string skip = MeshDecimator.SkipReason(mesh);
                if (skip.Length > 0)
                {
                    session.skips.Add(new AutoSkip
                    {
                        kind = AutoOpKind.LodGeneration,
                        target = mesh.name,
                        reasonKey = "ui.auto.skip." + skip
                    });
                    continue;
                }
                // Real preview decimation (destroyed after measuring): the preview shows the actual
                // triangles and bounds the copy will get, not a share formula (review P2.9).
                var preview = MeshDecimator.Decimate(mesh, s.decimateShare, mesh.name + "-preview");
                if (preview == null)
                {
                    session.skips.Add(new AutoSkip { kind = AutoOpKind.LodGeneration, target = mesh.name, reasonKey = "ui.auto.skip.nothing" });
                    continue;
                }
                long estimated = MeshDecimator.Triangles(preview);
                string boundsText = FormatFloat(preview.bounds.size.x) + "×" +
                                    FormatFloat(preview.bounds.size.y) + "×" +
                                    FormatFloat(preview.bounds.size.z);
                UnityEngine.Object.DestroyImmediate(preview);
                var op = new AutoOp
                {
                    id = NewId("lodgen", ++n),
                    kind = AutoOpKind.LodGeneration,
                    tier = 4,
                    titleKey = "ui.auto.op.lodgen",
                    titleArgs = new object[] { AuditContext.PathOf(renderer.transform), tris, estimated, boundsText },
                    gainApprox = true,
                    factor = s.decimateShare,
                    trisBefore = tris,
                    trisAfter = estimated,
                    gainTris = Math.Max(0, tris - estimated)
                };
                var path = AssetDatabase.GetAssetPath(mesh);
                if (!string.IsNullOrEmpty(path)) op.assetPaths.Add(path);
                op.AddObject(renderer.gameObject.scene, renderer.gameObject);
                op.conflictKey = "mesh|" + (string.IsNullOrEmpty(path) ? mesh.name : path);
                session.ops.Add(op);
            }
            // Skinned meshes are named skips, not silent misses.
            foreach (var renderer in AllOf<SkinnedMeshRenderer>(scenes))
            {
                if (!AuditContext.IsActive(renderer)) continue;
                var mesh = renderer.sharedMesh;
                if (mesh == null) continue;
                if (MeshDecimator.Triangles(mesh) < s.lodGenMinTris) continue;
                session.skips.Add(new AutoSkip { kind = AutoOpKind.LodGeneration, target = mesh.name, reasonKey = "ui.auto.skip.skinned" });
            }
        }

        static void BuildMeshMerge(AuditContext ctx, IList<Scene> scenes, AutoProfileSettings s, AutoOptimizeSession session)
        {
            // Grouped per scene as well as per material, so the preview counts match the apply (P2.10).
            var groups = new Dictionary<string, List<MeshRenderer>>();
            var groupMaterial = new Dictionary<string, Material>();
            foreach (var renderer in AllOf<MeshRenderer>(scenes))
            {
                if (!AuditContext.IsActive(renderer)) continue;
                var materials = renderer.sharedMaterials;
                if (materials.Length != 1 || materials[0] == null) continue;
                if (AuditContext.MeshOf(renderer) == null) continue;
                string key = renderer.gameObject.scene.path + "|" + AssetDatabase.GetAssetPath(materials[0]) + "|" + materials[0].name;
                List<MeshRenderer> list;
                if (!groups.TryGetValue(key, out list))
                {
                    list = new List<MeshRenderer>();
                    groups[key] = list;
                    groupMaterial[key] = materials[0];
                }
                list.Add(renderer);
            }
            int n = 0;
            foreach (var group in groups)
            {
                var mergeable = new List<MeshRenderer>();
                Transform mergeParent = null;
                bool parentSet = false;
                foreach (var renderer in group.Value)
                {
                    // Physics keeps its own recorded reason (checked first, as before 3.3.0).
                    if (renderer.GetComponentInChildren<Collider>(true) != null)
                    {
                        session.skips.Add(new AutoSkip { kind = AutoOpKind.MeshMerge, target = AuditContext.PathOf(renderer.transform), reasonKey = "ui.auto.skip.physics" });
                        continue;
                    }
                    // 3.3.0: merging destroys the whole object, so only plain leaves merge:
                    // no children, no components besides Transform/MeshFilter/MeshRenderer,
                    // one shared parent (and scene, by the group key). The rest are skips.
                    if (renderer.transform.childCount > 0)
                    {
                        session.skips.Add(new AutoSkip { kind = AutoOpKind.MeshMerge, target = AuditContext.PathOf(renderer.transform), reasonKey = "ui.auto.skip.mergeChildren" });
                        continue;
                    }
                    bool extraComponent = false;
                    foreach (var component in renderer.gameObject.GetComponents<Component>())
                    {
                        if (component is Transform || component is MeshFilter || component is MeshRenderer) continue;
                        extraComponent = true;
                        break;
                    }
                    if (extraComponent)
                    {
                        session.skips.Add(new AutoSkip { kind = AutoOpKind.MeshMerge, target = AuditContext.PathOf(renderer.transform), reasonKey = "ui.auto.skip.mergeComponent" });
                        continue;
                    }
                    if (!parentSet) { mergeParent = renderer.transform.parent; parentSet = true; }
                    else if (renderer.transform.parent != mergeParent)
                    {
                        session.skips.Add(new AutoSkip { kind = AutoOpKind.MeshMerge, target = AuditContext.PathOf(renderer.transform), reasonKey = "ui.auto.skip.mergeParent" });
                        continue;
                    }
                    if (HasNegativeScale(renderer.transform))
                    {
                        session.skips.Add(new AutoSkip { kind = AutoOpKind.MeshMerge, target = AuditContext.PathOf(renderer.transform), reasonKey = "ui.auto.skip.negativeScale" });
                        continue;
                    }
                    if (HasMovers(renderer.transform))
                    {
                        session.skips.Add(new AutoSkip { kind = AutoOpKind.MeshMerge, target = AuditContext.PathOf(renderer.transform), reasonKey = "ui.auto.skip.movers" });
                        continue;
                    }
                    mergeable.Add(renderer);
                }
                if (mergeable.Count < s.mergeMinObjects) continue;
                var op = new AutoOp
                {
                    id = NewId("merge", ++n),
                    kind = AutoOpKind.MeshMerge,
                    tier = 4,
                    titleKey = "ui.auto.op.merge",
                    titleArgs = new object[] { mergeable.Count, mergeable.Count, 1 },
                    gainApprox = true,
                    countBefore = mergeable.Count,
                    countAfter = 1,
                    gainDrawCalls = mergeable.Count - 1
                };
                var material = groupMaterial[group.Key];
                var matPath = AssetDatabase.GetAssetPath(material);
                if (!string.IsNullOrEmpty(matPath)) op.assetPaths.Add(matPath);
                var scene = mergeable[0].gameObject.scene;
                foreach (var r in mergeable) op.AddObject(r.gameObject.scene, r.gameObject);
                op.conflictKey = "merge|" + scene.path + "|" + (string.IsNullOrEmpty(matPath) ? material.name : matPath);
                session.ops.Add(op);
            }
        }

        // ---- shared predicates (same rules as the audit checks) ----

        public static bool HasMovers(Transform t)
        {
            for (var current = t; current != null; current = current.parent)
            {
                if (current.GetComponent<Animator>() != null || current.GetComponent<Animation>() != null) return true;
                if (current.GetComponent<Rigidbody>() != null || current.GetComponent<UnityEngine.AI.NavMeshAgent>() != null) return true;
                if (current.GetComponents<MonoBehaviour>().Length > 0) return true;
            }
            return false;
        }

        public static bool HasNegativeScale(Transform t)
        {
            for (var current = t; current != null; current = current.parent)
            {
                if (Determinant(current.localToWorldMatrix) < 0f) return true;
            }
            return false;
        }

        static float Determinant(Matrix4x4 m)
        {
            return m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1])
                 - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0])
                 + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
        }

        static MethodInfo hasInstancingMethod;
        static bool hasInstancingLookedUp;

        public static bool? ShaderSupportsInstancing(Shader shader)
        {
            if (shader == null) return false;
            if (!hasInstancingLookedUp)
            {
                hasInstancingLookedUp = true;
                hasInstancingMethod = ReflectionUtil.FindStaticMethod(typeof(ShaderUtil), "HasInstancing", new[] { typeof(Shader) });
            }
            if (hasInstancingMethod == null) return null;
            try { return (bool)hasInstancingMethod.Invoke(null, new object[] { shader }); }
            catch (Exception) { return null; }
        }

        public static float MaxSize(Bounds b)
        {
            return Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        }

        public static string FormatFloat(float v)
        {
            return v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        }

        // Objects of a scene by their "scenePath|objectPath" keys (isolation in the copy, task 6.2).
        public static List<GameObject> FindByKeys(Scene scene, IEnumerable<string> objectKeys)
        {
            var wanted = new HashSet<string>();
            foreach (var key in objectKeys ?? new string[0])
            {
                var parts = key.Split(new[] { '|' }, 2);
                if (parts.Length == 2 && string.Equals(parts[0], scene.path ?? "", StringComparison.OrdinalIgnoreCase))
                    wanted.Add(parts[1]);
            }
            var found = new List<GameObject>();
            if (wanted.Count == 0 || !scene.IsValid()) return found;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (wanted.Contains(AuditContext.PathOf(t))) found.Add(t.gameObject);
            return found;
        }

        public static GameObject FindByPath(Scene scene, string objectPath)
        {
            if (!scene.IsValid()) return null;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (AuditContext.PathOf(t) == objectPath) return t.gameObject;
            return null;
        }
    }
}
