using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace UnityTools.SceneOptimization
{
    public enum ViewpointKind { Manual = 0, NavMesh = 1, Teleport = 2, Camera = 3, Ray = 4 }

    // Which directions an estimate measures for a viewpoint. Both is 0 on purpose: a viewpoint file from before
    // directions existed has no dirMode field and JsonUtility reads it as 0, and the old behaviour was both.
    public enum ViewDirectionMode { Both = 0, Own = 1, Around = 2 }

    // What one direction of a viewpoint sees.
    [Serializable]
    public sealed class ViewDirection
    {
        public float yaw;
        public float pitch;
        public bool own;
        public long tris;
        public int drawCalls;
        public float transparentPercent;
        // Why renderers were not counted in this direction (3.1.0 diagnostics); -1 in old files is impossible,
        // missing fields read as 0, so hasDiagnostics on the viewpoint says whether they were recorded at all.
        public int exclFrustum;
        public int exclLod;
        public int exclLayer;
        public int exclWalls;
        public int exclInactive;
        public bool wallsApprox;
        public bool hasDiag;
        public int countedItems;
    }

    // One direction to measure: azimuth, tilt and whether it is the viewpoint's own.
    public struct DirectionSpec
    {
        public float yaw;
        public float pitch;
        public bool own;

        public DirectionSpec(float yaw, float pitch, bool own)
        {
            this.yaw = yaw;
            this.pitch = pitch;
            this.own = own;
        }
    }

    // A place where the player stands: eye position and, for manual viewpoints and cameras, their own direction.
    [Serializable]
    public sealed class Viewpoint
    {
        public string id = "";
        public ViewpointKind kind;
        // Running number among viewpoints of the same kind; teleports and cameras keep the object name instead.
        public int number;
        public string objectName = "";
        public Vector3 position;
        public bool hasYaw;
        public float yaw;
        // Tilt of the own direction, degrees; 0 in files from before 3.1.0.
        public float pitch;
        public ViewDirectionMode dirMode = ViewDirectionMode.Both;
        public List<ViewDirection> directions = new List<ViewDirection>();
        public int worst = -1;
        // Previous estimate's worst values, kept on re-estimate for the before/after comparison (3.1.0).
        public bool hasPrev;
        public float prevYaw;
        public float prevPitch;
        public long prevTris;
        public int prevDrawCalls;
        public float prevTransparentPercent;
        // Per-metric maxima over all previous directions (per-metric, not the worst direction's values),
        // so set-maxima deltas compare like with like. Zero in files from before this field: the worst
        // direction's values above are the fallback then.
        public long prevMaxTris;
        public int prevMaxDrawCalls;
        public float prevMaxTransparentPercent;

        // Diagnostics counters were recorded for the directions (3.1.0): estimated with the current tool.
        public bool HasDiagnostics { get { return Estimated && directions.Any(d => d.hasDiag); } }

        public bool Estimated { get { return worst >= 0 && worst < directions.Count; } }

        public ViewDirection Worst { get { return Estimated ? directions[worst] : null; } }

        public bool IsAuto { get { return kind != ViewpointKind.Manual; } }

        public string Name
        {
            get
            {
                switch (kind)
                {
                    case ViewpointKind.NavMesh: return "NavMesh " + number;
                    case ViewpointKind.Ray: return Strings.Format("ui.vp.rayName", number);
                    case ViewpointKind.Manual: return Strings.Format("ui.vp.manualName", number);
                    default: return objectName;
                }
            }
        }

        public void ClearEstimate()
        {
            directions.Clear();
            worst = -1;
            // A cleared estimate has nothing to compare with: the previous snapshot goes with it (3.1.0 fixes).
            hasPrev = false;
            prevYaw = 0f;
            prevPitch = 0f;
            prevTris = 0;
            prevDrawCalls = 0;
            prevTransparentPercent = 0f;
            prevMaxTris = 0;
            prevMaxDrawCalls = 0;
            prevMaxTransparentPercent = 0f;
        }

        // Tilt as signed degrees in (-180, 180]: looking up 10 degrees is -10, not 350 (3.1.0 fixes).
        public static float NormalizePitch(float pitch)
        {
            return Mathf.DeltaAngle(0f, pitch);
        }
    }

    [Serializable]
    public sealed class PlacementSettings
    {
        public bool navMesh = true;
        public bool teleports = true;
        public bool cameras;
        public bool rays;
        public float step = VRBudgets.GridStep;
        public float eyeHeight = VRBudgets.EyeHeight;
        // Only inside the player zone, when the set has one (3.0.0).
        public bool onlyZone = true;
    }

    // A rectangle of the player zone (3.0.0, owner, 29.10.2026: "the zone of the play field for the player, from which the
    // script measures and where it puts the viewpoints"): the middle of its floor, width (X) and length (Z), the turn around
    // the vertical and the height of the box above the floor, which says what floors belong to it.
    [Serializable]
    public sealed class ZoneRect
    {
        public const float DefaultSize = 10f;
        public const float DefaultHeight = 3f;
        public const float MinSize = 0.5f;

        public Vector3 center;
        public Vector2 size = new Vector2(DefaultSize, DefaultSize);
        public float yaw;
        public float height = DefaultHeight;

        public Quaternion Rotation { get { return Quaternion.Euler(0f, yaw, 0f); } }

        public float Area { get { return size.x * size.y; } }

        // A rectangle at the world origin with the default size, height and no turn (3.2.1), no raycast, no camera.
        public static ZoneRect AtOrigin()
        {
            return new ZoneRect { center = Vector3.zero };
        }

        // The height range by absolute Y: a valid range applies as typed; when it is too small, the bound the
        // user edited wins and the other one shifts so the height is the minimum (3.2.1).
        public void SetHeightRange(float from, float to, bool editedFrom)
        {
            if (to - from >= MinSize)
            {
                center.y = from;
                height = to - from;
            }
            else if (editedFrom)
            {
                center.y = to - MinSize;
                height = MinSize;
            }
            else
            {
                center.y = from;
                height = MinSize;
            }
        }

        // A viewpoint (the eye) inside the box: within the rectangle seen from above and between the floor and the top.
        public bool Contains(Vector3 point)
        {
            var local = Quaternion.Euler(0f, -yaw, 0f) * (point - center);
            return Mathf.Abs(local.x) <= size.x * 0.5f + 1e-3f && Mathf.Abs(local.z) <= size.y * 0.5f + 1e-3f &&
                   local.y >= -1e-3f && local.y <= height + 1e-3f;
        }

        // Corners of the floor, around the rectangle.
        public Vector3[] Corners(float up)
        {
            var r = Rotation;
            float x = size.x * 0.5f, z = size.y * 0.5f;
            var c = center + Vector3.up * up;
            return new[] { c + r * new Vector3(-x, 0f, -z), c + r * new Vector3(-x, 0f, z), c + r * new Vector3(x, 0f, z), c + r * new Vector3(x, 0f, -z) };
        }

        public Bounds Bounds
        {
            get
            {
                var b = new Bounds(center, Vector3.zero);
                foreach (var corner in Corners(0f)) b.Encapsulate(corner);
                b.Encapsulate(center + Vector3.up * height);
                return b;
            }
        }
    }

    // Viewpoints of one scene set in SceneAuditPoints/<scene>-<hash>.json next to Assets/, named like the audit history:
    // outside the import, can be committed. In memory it is a ScriptableObject that is never saved as an asset, so Undo
    // covers adding, moving and removing viewpoints; the scenes themselves are never changed.
    public sealed class ViewpointSet : ScriptableObject
    {
        public const string FolderName = "SceneAuditPoints";

        public string[] scenes = new string[0];
        public PlacementSettings placement = new PlacementSettings();
        // Grid step the last placement really used: it grows when a grid would give more than MaxViewpoints.
        public float placedStep;
        public List<Viewpoint> points = new List<Viewpoint>();
        // Last estimate: time (ISO 8601), tool version, how long it took and whether walls were counted.
        public string estimatedAt = "";
        public string estimateVersion = "";
        public float estimateSeconds;
        public bool estimateWalls;
        // Provenance of the last full estimate (3.1.0): what produced the stored numbers, so other runs can
        // tell whether they may reuse them. The scene set is stored sorted, '/'-separated, joined with '|'.
        public string estimateHeadsetId = "";
        public float estimateFov;
        public float estimateAspect;
        public string estimateCamera = "";
        public bool estimateFallback;
        public string estimateQuality = "";
        public string estimateScenes = "";
        // Run-wide directions override the estimate was made with (-1: per-viewpoint modes), and the scene
        // files' last-write stamps at estimate time, so a saved scene edit makes the stored estimate stale
        // even though the scene is no longer dirty (fixes F3).
        public int estimateRunMode = -1;
        public string estimateScenesStamp = "";
        // The "Account for walls" toggle as the user left it: the single walls mode for table, Heavy, audit,
        // history and report (3.1.0). estimateWalls above is what the stored estimate was actually made with.
        public bool walls;
        // Explicit estimate camera by object name; "" — automatic (stereo camera, else fallback with a warning).
        public string estimateCameraName = "";
        // Last partial estimate (3.1.0): only its own time and covered viewpoint ids, the global provenance above
        // is not refreshed by a selected-only run.
        public string partialAt = "";
        public List<string> partialIds = new List<string>();
        public bool partialWalls;
        public bool partialFallback;
        public int partialRunMode = -1;

        // "path=ticks:length:hash;..." over the scene files as they are now, for the provenance
        // stamp above. Ticks alone are the same stale class fixed for scripts in 9.2 (a file
        // restored from version control can keep its mtime): length and a content hash join in.
        // The hash is recomputed per file but cached for two seconds per path, so per-frame stamp
        // checks stay cheap while a same-stat content rewrite is still caught within the TTL.
        static readonly Dictionary<string, KeyValuePair<string, DateTime>> stampCache = new Dictionary<string, KeyValuePair<string, DateTime>>();

        public static string ScenesStamp(string[] scenePaths)
        {
            return ScenesStampInternal(scenePaths, false);
        }

        // The stamp with no TTL window: a same-stat rewrite of one file is hashed now. Reuse
        // decisions (CacheMatches, Reusable) must use this — a 2 s blind window there would
        // happily reuse numbers measured before the rewrite. Per-frame key building keeps the
        // cached ScenesStamp above.
        public static string ScenesStampFresh(string[] scenePaths)
        {
            return ScenesStampInternal(scenePaths, true);
        }

        static string ScenesStampInternal(string[] scenePaths, bool fresh)
        {
            if (scenePaths == null) return "";
            var parts = new List<string>();
            foreach (var path in scenePaths)
            {
                string p = string.IsNullOrEmpty(path) ? "untitled" : path.Replace('\\', '/');
                long ticks = 0;
                long length = 0;
                try
                {
                    if (!string.IsNullOrEmpty(path) && File.Exists(p))
                    {
                        ticks = File.GetLastWriteTimeUtc(p).Ticks;
                        length = new FileInfo(p).Length;
                    }
                }
                catch (Exception) { }
                var cacheKey = p + "|" + ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                               "|" + length.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var now = DateTime.UtcNow;
                KeyValuePair<string, DateTime> cached;
                string part;
                if (!fresh && stampCache.TryGetValue(p, out cached) && cached.Key.StartsWith(cacheKey + ":", StringComparison.Ordinal) && now < cached.Value)
                    part = cached.Key;
                else
                {
                    part = cacheKey + ":" + SceneFileHash(p, length);
                    stampCache[p] = new KeyValuePair<string, DateTime>(part, now.AddSeconds(2));
                }
                parts.Add(part);
            }
            parts.Sort(StringComparer.Ordinal);
            return string.Join(";", parts.ToArray());
        }

        static string SceneFileHash(string path, long length)
        {
            if (length == 0) return "empty";
            try
            {
                unchecked
                {
                    uint h = 2166136261u;
                    using (var stream = File.OpenRead(path))
                    {
                        var buffer = new byte[8192];
                        int read;
                        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                            for (int i = 0; i < read; i++)
                                h = (h ^ buffer[i]) * 16777619u;
                    }
                    return h.ToString("x8");
                }
            }
            catch (Exception) { return "unreadable"; }
        }
        // Last tour in Play Mode (ViewpointTour).
        public TourMeasure tour = new TourMeasure();
        // The point and the radius of "Shadows" on the Lighting tab (2.6.0).
        public ShadowZone shadows = new ShadowZone();
        // Where the player can be (3.0.0); empty — the whole level.
        public List<ZoneRect> zone = new List<ZoneRect>();
        // Index of the zone rectangle selected for editing (3.2.1): kept on the set so that Undo of adding a
        // rectangle restores the previous selection and Redo the new one; saved to the file with the set.
        public int zoneSelected = -1;

        [NonSerialized] public string filePath = "";
        [NonSerialized] public string brokenBackup = "";
        // The file on disk could not be read: the next Save backs it up as .broken-<date> instead of overwriting it silently.
        [NonSerialized] public bool loadBroken;

        // The scene set as one stable string, for provenance comparisons.
        public static string SceneKey(string[] scenePaths)
        {
            if (scenePaths == null) return "";
            return string.Join("|", scenePaths.Select(p => string.IsNullOrEmpty(p) ? "untitled" : p.Replace('\\', '/')).OrderBy(p => p, StringComparer.Ordinal).ToArray());
        }

        public static string Folder
        {
            get { return Path.Combine(Path.GetDirectoryName(Application.dataPath), FolderName); }
        }

        public static string FileFor(string[] scenePaths)
        {
            return Path.Combine(Folder, AuditHistory.FileNameFor(scenePaths));
        }

        public static string[] LoadedScenePaths()
        {
            var paths = new List<string>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) paths.Add(scene.path);
            }
            return paths.ToArray();
        }

        public static ViewpointSet Load(string[] scenePaths)
        {
            var set = CreateInstance<ViewpointSet>();
            set.hideFlags = HideFlags.DontSave;
            set.filePath = FileFor(scenePaths);
            if (File.Exists(set.filePath))
            {
                try
                {
                    var text = File.ReadAllText(set.filePath);
                    JsonUtility.FromJsonOverwrite(text, set);
                    // A file from before the walls toggle lived in the set: its estimate mode is the toggle.
                    if (!text.Contains("\"walls\"")) set.walls = set.estimateWalls;
                }
                catch (Exception e)
                {
                    set.loadBroken = true;
                    Debug.LogWarning("[SceneAudit] Could not read viewpoints from " + set.filePath + ": " + e.Message +
                                     " The unreadable file will be kept as a .broken-<date> copy on the next save.");
                }
            }
            set.scenes = scenePaths;
            return set;
        }

        // Atomic: write a temporary file next to the target, then replace. A failed or interrupted write
        // leaves the previous complete file in place and logs an English error. A file that could not be
        // read on load is backed up first, so broken JSON is never silently overwritten.
        public void Save()
        {
            TrySave();
        }

        // The atomic save with an honest result: false keeps the previous file (and a broken
        // original is backed up first — a failed backup aborts instead of overwriting it).
        public bool TrySave()
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            var tmp = filePath + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                File.WriteAllText(tmp, JsonUtility.ToJson(this, true));
                if (loadBroken && File.Exists(filePath))
                {
                    var backup = BrokenBackupPath(filePath);
                    File.Copy(filePath, backup, false);
                    brokenBackup = backup;
                    Debug.LogWarning("[SceneAudit] The unreadable viewpoint file was kept as " + backup + " before saving.");
                    loadBroken = false;
                }
                if (File.Exists(filePath)) File.Replace(tmp, filePath, null);
                else File.Move(tmp, filePath);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[SceneAudit] Could not save viewpoints to " + filePath + ": " + e.Message + " The previous file was kept.");
                if (loadBroken) { /* backup failed above, or copy threw: stay broken-marked */ }
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
                return false;
            }
        }

        static string BrokenBackupPath(string path)
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            var backup = path + ".broken-" + stamp;
            int n = 1;
            while (File.Exists(backup)) backup = path + ".broken-" + stamp + "-" + (++n);
            return backup;
        }

        public bool HasEstimate { get { return estimatedAt.Length > 0 && points.Any(p => p.Estimated); } }

        public bool HasTour { get { return tour != null && tour.Exists; } }

        // Measured viewpoints of the last tour that are still in the set, in the order they were measured.
        public List<PointMeasure> MeasuredPoints()
        {
            if (tour == null) return new List<PointMeasure>();
            return tour.points.Where(m => m.Worst != null && Find(m.id) != null).ToList();
        }

        public int NextNumber(ViewpointKind kind)
        {
            int max = 0;
            foreach (var p in points) if (p.kind == kind) max = Math.Max(max, p.number);
            return max + 1;
        }

        public Viewpoint AddManual(Vector3 position, float yaw)
        {
            return AddManual(position, yaw, 0f);
        }

        // A manual viewpoint keeps the full direction of the camera it was taken from (yaw and pitch, 3.1.0).
        public Viewpoint AddManual(Vector3 position, float yaw, float pitch)
        {
            var point = new Viewpoint
            {
                id = Guid.NewGuid().ToString("N"),
                kind = ViewpointKind.Manual,
                number = NextNumber(ViewpointKind.Manual),
                position = position,
                hasYaw = true,
                yaw = yaw,
                pitch = Viewpoint.NormalizePitch(pitch)
            };
            points.Add(point);
            return point;
        }

        // A moved automatic viewpoint is the user's from now on: placing again keeps it.
        public void MakeManual(Viewpoint point)
        {
            if (!point.IsAuto) return;
            point.number = NextNumber(ViewpointKind.Manual);
            point.kind = ViewpointKind.Manual;
            point.objectName = "";
        }

        // New automatic viewpoints replace the old ones; manual ones stay. Every estimate and the tour are cleared.
        public void ReplaceAuto(List<Viewpoint> auto, float step)
        {
            points.RemoveAll(p => p.IsAuto);
            points.AddRange(auto);
            placedStep = step;
            foreach (var p in points) p.ClearEstimate();
            estimatedAt = "";
            tour = new TourMeasure();
        }

        public Viewpoint Find(string id)
        {
            return points.FirstOrDefault(p => p.id == id);
        }

        // The zone placing uses: the rectangles when the placement keeps to them, otherwise none.
        public List<ZoneRect> ActiveZone { get { return placement.onlyZone && zone.Count > 0 ? zone : null; } }

        public float ZoneArea { get { return zone.Sum(r => r.Area); } }

        // A viewpoint outside the active zone: a manual one, or an automatic one placed before the zone was drawn.
        public bool OutsideZone(Viewpoint point)
        {
            var active = ActiveZone;
            return active != null && !ViewpointPlacer.InZone(point.position, active);
        }
    }

    // CSV of the viewpoints tab: one row per viewpoint with its worst direction (UTF-8 with BOM, RFC 4180).
    public static class ViewpointCsv
    {
        public const string Header = "Point,Kind,X,Y,Z,Yaw,Tris,DrawCalls,TransparentPercent,OverBudget";

        public static string ToCsv(ViewpointSet set, VRBudgets budgets)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.Append(Header).Append("\r\n");
            foreach (var p in set.points)
            {
                var w = p.Worst;
                sb.Append(ReportExporter.Csv(p.Name)).Append(',').Append(p.kind).Append(',')
                  .Append(p.position.x.ToString("0.##", c)).Append(',').Append(p.position.y.ToString("0.##", c)).Append(',')
                  .Append(p.position.z.ToString("0.##", c)).Append(',');
                if (w != null)
                    sb.Append(w.yaw.ToString("0.#", c)).Append(',').Append(w.tris.ToString(c)).Append(',').Append(w.drawCalls.ToString(c)).Append(',')
                      .Append(w.transparentPercent.ToString("0.#", c)).Append(',').Append(ViewpointEstimator.LevelOf(w, budgets) != null ? "true" : "false");
                else sb.Append(",,,,");
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        public static void Save(ViewpointSet set, VRBudgets budgets, string path)
        {
            File.WriteAllText(path, ToCsv(set, budgets), new System.Text.UTF8Encoding(true));
            Debug.Log("[SceneAudit] Viewpoints CSV saved: " + path);
        }
    }

    // Automatic viewpoints from the baked NavMesh, SteamVR teleports, scene cameras or rays down on the level.
    public static class ViewpointPlacer
    {
        public const string TeleportPointType = "Valve.VR.InteractionSystem.TeleportPoint";
        public const string TeleportAreaType = "Valve.VR.InteractionSystem.TeleportArea";

        // What the loaded scenes offer as sources, for the placement panel. Taken once when the panel opens
        // and reused by every preview count (3.1.0): the NavMesh triangulation, teleport spots and areas,
        // scene cameras and the overall renderer bounds, so a slider move needs no raycasts.
        public sealed class Survey
        {
            public bool navMesh;
            public int teleportPoints;
            public int teleportAreas;
            public int cameras;
            public Vector3[] triVertices;
            public int[] triIndices;
            public Bounds rendererBounds;
            public bool hasRendererBounds;
            public readonly List<Vector3> teleportSpots = new List<Vector3>();
            public readonly List<string> teleportNames = new List<string>();
            public readonly List<Component> teleportAreaComponents = new List<Component>();
            public readonly List<Camera> sceneCameras = new List<Camera>();
            // Downward-ray results by 0.5 m cell, filled once per cell while the panel is open (F10):
            // preview counts then reuse them instead of raycasting the whole level per slider move.
            public readonly Dictionary<long, Vector3?> rayCache = new Dictionary<long, Vector3?>();
            public readonly Dictionary<long, Vector3?> areaCache = new Dictionary<long, Vector3?>();

            public bool HasTeleports { get { return teleportPoints + teleportAreas > 0; } }
        }

        public static Survey Look()
        {
            var tri = NavMesh.CalculateTriangulation();
            var survey = new Survey
            {
                navMesh = tri.vertices != null && tri.vertices.Length > 0,
                triVertices = tri.vertices,
                triIndices = tri.indices
            };
            foreach (var c in Components(TeleportPointType))
            {
                survey.teleportSpots.Add(c.transform.position);
                survey.teleportNames.Add(c.name);
            }
            survey.teleportPoints = survey.teleportSpots.Count;
            survey.teleportAreaComponents.AddRange(Components(TeleportAreaType));
            survey.teleportAreas = survey.teleportAreaComponents.Count;
            survey.sceneCameras.AddRange(SceneCameras());
            survey.cameras = survey.sceneCameras.Count;
            var renderers = AllActive<MeshRenderer>();
            if (renderers.Count > 0)
            {
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                survey.rendererBounds = b;
                survey.hasRendererBounds = true;
            }
            return survey;
        }

        public static List<Viewpoint> Place(PlacementSettings settings, out float step)
        {
            return Place(settings, null, out step);
        }

        // Places automatic viewpoints; the grid step grows until there are at most MaxViewpoints of them. With a zone (3.0.0)
        // every source keeps only the viewpoints inside it and the rays cover the zone instead of the whole level.
        // With a survey taken at panel open and preview on, the count comes from the cached triangulation and
        // bounds: no downward raycasts run for a slider move (3.1.0).
        public static List<Viewpoint> Place(PlacementSettings settings, List<ZoneRect> zone, out float step, Survey survey = null, bool preview = false)
        {
            step = Mathf.Clamp(settings.step, VRBudgets.GridStepMin, VRBudgets.GridStepMax);
            Physics.SyncTransforms();
            if (survey == null) survey = Look();
            if (zone != null && zone.Count == 0) zone = null;
            var fixedPoints = new List<Viewpoint>();
            if (settings.teleports)
            {
                if (survey.teleportSpots.Count > 0 || survey.teleportPoints > 0)
                    for (int i = 0; i < survey.teleportSpots.Count; i++)
                        fixedPoints.Add(Auto(ViewpointKind.Teleport, survey.teleportSpots[i] + Vector3.up * settings.eyeHeight, survey.teleportNames[i]));
                else
                    foreach (var c in Components(TeleportPointType))
                        fixedPoints.Add(Auto(ViewpointKind.Teleport, c.transform.position + Vector3.up * settings.eyeHeight, c.name));
            }
            if (settings.cameras)
                foreach (var camera in survey.sceneCameras.Count > 0 ? survey.sceneCameras : SceneCameras())
                {
                    var p = Auto(ViewpointKind.Camera, camera.transform.position, camera.name);
                    p.hasYaw = true;
                    p.yaw = camera.transform.eulerAngles.y;
                    p.pitch = Viewpoint.NormalizePitch(camera.transform.eulerAngles.x);
                    fixedPoints.Add(p);
                }
            if (zone != null) fixedPoints.RemoveAll(p => !InZone(p.position, zone));
            bool rays = settings.rays && !survey.navMesh && !survey.HasTeleports;

            List<Viewpoint> grid;
            while (true)
            {
                grid = new List<Viewpoint>();
                if (settings.navMesh && survey.navMesh) grid.AddRange(NavMeshGrid(step, settings.eyeHeight, survey.triVertices, survey.triIndices));
                if (settings.teleports)
                    foreach (var c in survey.teleportAreaComponents.Count > 0 ? survey.teleportAreaComponents : Components(TeleportAreaType))
                        grid.AddRange(preview ? AreaPreview(survey, c, step, settings.eyeHeight) : AreaGrid(c, step, settings.eyeHeight));
                if (rays && zone != null)
                {
                    if (preview) foreach (var r in zone) grid.AddRange(BoundsPreview(survey, r.Bounds, step, settings.eyeHeight, "", r.center.y));
                    else foreach (var r in zone) grid.AddRange(ZoneRayGrid(r, step, settings.eyeHeight));
                }
                else if (rays)
                {
                    if (preview)
                    {
                        if (survey.hasRendererBounds) grid.AddRange(BoundsPreview(survey, survey.rendererBounds, step, settings.eyeHeight));
                    }
                    else grid.AddRange(RayGrid(step, settings.eyeHeight));
                }
                if (zone != null) grid.RemoveAll(p => !InZone(p.position, zone));
                if (grid.Count + fixedPoints.Count <= VRBudgets.MaxViewpoints || step >= VRBudgets.GridStepMax * 10f) break;
                step *= VRBudgets.GridStepGrowth;
            }

            var all = fixedPoints.Concat(Dedupe(grid, step * 0.5f)).Take(VRBudgets.MaxViewpoints).ToList();
            // Numbers follow the position, so a new placement of the same level gives the same names.
            foreach (var group in all.GroupBy(p => p.kind))
            {
                int n = 0;
                foreach (var p in group.OrderBy(p => Mathf.Round(p.position.x)).ThenBy(p => Mathf.Round(p.position.z)).ThenBy(p => p.position.y))
                    p.number = ++n;
            }
            return all;
        }

        static Viewpoint Auto(ViewpointKind kind, Vector3 position, string objectName)
        {
            return new Viewpoint { id = Guid.NewGuid().ToString("N"), kind = kind, position = position, objectName = objectName ?? "" };
        }

        // Grid nodes that fall on NavMesh triangles, one per node and floor.
        static IEnumerable<Viewpoint> NavMeshGrid(float step, float eye)
        {
            var tri = NavMesh.CalculateTriangulation();
            return NavMeshGrid(step, eye, tri.vertices, tri.indices);
        }

        static IEnumerable<Viewpoint> NavMeshGrid(float step, float eye, Vector3[] v, int[] idx)
        {
            if (v == null || idx == null) yield break;
            var seen = new HashSet<long>();
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                Vector3 a = v[idx[t]], b = v[idx[t + 1]], c = v[idx[t + 2]];
                int x0 = Mathf.CeilToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / step), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / step);
                int z0 = Mathf.CeilToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / step), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / step);
                for (int gx = x0; gx <= x1; gx++)
                    for (int gz = z0; gz <= z1; gz++)
                    {
                        float y;
                        if (!HeightOn(a, b, c, gx * step, gz * step, out y)) continue;
                        long key = ((long)(gx & 0xFFFFF) << 40) | ((long)(gz & 0xFFFFF) << 20) | (long)(Mathf.RoundToInt(y / 1.5f) & 0xFFFFF);
                        if (!seen.Add(key)) continue;
                        yield return Auto(ViewpointKind.NavMesh, new Vector3(gx * step, y + eye, gz * step), "");
                    }
            }
        }

        // Height of the triangle at (x, z), when the point lies inside it seen from above.
        static bool HeightOn(Vector3 a, Vector3 b, Vector3 c, float x, float z, out float y)
        {
            y = 0f;
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(d) < 1e-6f) return false;
            float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
            float w = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
            float s = 1f - u - w;
            const float eps = -1e-4f;
            if (u < eps || w < eps || s < eps) return false;
            y = u * a.y + w * b.y + s * c.y;
            return true;
        }

        // Grid over a teleport area: a ray down hits its own collider.
        static IEnumerable<Viewpoint> AreaGrid(Component area, float step, float eye)
        {
            var collider = area.GetComponent<Collider>();
            if (collider == null) yield break;
            var b = collider.bounds;
            for (int gx = Mathf.CeilToInt(b.min.x / step); gx <= Mathf.FloorToInt(b.max.x / step); gx++)
                for (int gz = Mathf.CeilToInt(b.min.z / step); gz <= Mathf.FloorToInt(b.max.z / step); gz++)
                {
                    RaycastHit hit;
                    var ray = new Ray(new Vector3(gx * step, b.max.y + 1f, gz * step), Vector3.down);
                    if (collider.Raycast(ray, out hit, b.size.y + 2f))
                        yield return Auto(ViewpointKind.Teleport, hit.point + Vector3.up * eye, area.name);
                }
        }

        // Without a NavMesh and teleports: rays down over the level, surfaces that a player can stand on.
        static IEnumerable<Viewpoint> RayGrid(float step, float eye)
        {
            var renderers = AllActive<MeshRenderer>();
            if (renderers.Count == 0) yield break;
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            float minUp = Mathf.Cos(VRBudgets.RayMaxSlope * Mathf.Deg2Rad);
            for (int gx = Mathf.CeilToInt(b.min.x / step); gx <= Mathf.FloorToInt(b.max.x / step); gx++)
                for (int gz = Mathf.CeilToInt(b.min.z / step); gz <= Mathf.FloorToInt(b.max.z / step); gz++)
                {
                    RaycastHit hit;
                    var origin = new Vector3(gx * step, b.max.y + 1f, gz * step);
                    if (!Physics.Raycast(origin, Vector3.down, out hit, b.size.y + 2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.normal.y < minUp) continue;
                    yield return Auto(ViewpointKind.Ray, hit.point + Vector3.up * eye, "");
                }
        }

        // Preview grids from raycast results cached per 0.5 m cell in the survey (F10): each cell is raycast
        // once per panel session instead of the whole level on every slider move, and flat floors count
        // exactly like the real placement on the same step.
        static long CellKey(float x, float z)
        {
            return ((long)Mathf.RoundToInt(x * 2f) << 32) | (uint)Mathf.RoundToInt(z * 2f);
        }

        static bool RayHitCached(Survey survey, float x, float z, Bounds b, float minY, out Vector3 point)
        {
            point = Vector3.zero;
            bool ok = false;
            Vector3 hitPoint;
            if (survey == null)
            {
                ok = RayDown(new Vector3(x, b.max.y + 1f, z), b, out hitPoint);
            }
            else
            {
                var key = CellKey(x, z);
                Vector3? cached;
                if (!survey.rayCache.TryGetValue(key, out cached))
                {
                    Vector3 hp;
                    bool found = RayDown(new Vector3(Mathf.Round(x * 2f) / 2f, b.max.y + 1f, Mathf.Round(z * 2f) / 2f), b, out hp);
                    cached = found ? (Vector3?)hp : null;
                    survey.rayCache[key] = cached;
                }
                ok = cached.HasValue;
                hitPoint = ok ? cached.Value : Vector3.zero;
            }
            if (!ok || hitPoint.y < minY - 0.01f) return false;
            point = hitPoint;
            return true;
        }

        static bool RayDown(Vector3 origin, Bounds b, out Vector3 point)
        {
            point = Vector3.zero;
            RaycastHit hit;
            if (!Physics.Raycast(origin, Vector3.down, out hit, b.size.y + 2f, ~0, QueryTriggerInteraction.Ignore)) return false;
            float minUp = Mathf.Cos(VRBudgets.RayMaxSlope * Mathf.Deg2Rad);
            if (hit.normal.y < minUp) return false;
            point = hit.point;
            return true;
        }

        static IEnumerable<Viewpoint> AreaPreview(Survey survey, Component area, float step, float eye)
        {
            var collider = area.GetComponent<Collider>();
            if (collider == null) yield break;
            var b = collider.bounds;
            for (int gx = Mathf.CeilToInt(b.min.x / step); gx <= Mathf.FloorToInt(b.max.x / step); gx++)
                for (int gz = Mathf.CeilToInt(b.min.z / step); gz <= Mathf.FloorToInt(b.max.z / step); gz++)
                {
                    float x = gx * step, z = gz * step;
                    Vector3 hitPoint;
                    bool ok;
                    if (survey == null)
                    {
                        RaycastHit hit;
                        var ray = new Ray(new Vector3(x, b.max.y + 1f, z), Vector3.down);
                        ok = collider.Raycast(ray, out hit, b.size.y + 2f);
                        hitPoint = ok ? hit.point : Vector3.zero;
                    }
                    else
                    {
                        var key = CellKey(x, z);
                        Vector3? cached;
                        if (!survey.areaCache.TryGetValue(key, out cached))
                        {
                            RaycastHit hit;
                            var ray = new Ray(new Vector3(Mathf.Round(x * 2f) / 2f, b.max.y + 1f, Mathf.Round(z * 2f) / 2f), Vector3.down);
                            cached = collider.Raycast(ray, out hit, b.size.y + 2f) ? (Vector3?)hit.point : null;
                            survey.areaCache[key] = cached;
                        }
                        ok = cached.HasValue;
                        hitPoint = ok ? cached.Value : Vector3.zero;
                    }
                    if (ok) yield return Auto(ViewpointKind.Teleport, hitPoint + Vector3.up * eye, area.name);
                }
        }

        static IEnumerable<Viewpoint> BoundsPreview(Survey survey, Bounds b, float step, float eye, string name = "", float minY = float.NegativeInfinity)
        {
            for (int gx = Mathf.CeilToInt(b.min.x / step); gx <= Mathf.FloorToInt(b.max.x / step); gx++)
                for (int gz = Mathf.CeilToInt(b.min.z / step); gz <= Mathf.FloorToInt(b.max.z / step); gz++)
                {
                    Vector3 hitPoint;
                    if (RayHitCached(survey, gx * step, gz * step, b, minY, out hitPoint))
                        yield return Auto(ViewpointKind.Ray, hitPoint + Vector3.up * eye, name);
                }
        }

        public static bool InZone(Vector3 point, List<ZoneRect> zone)
        {
            foreach (var r in zone) if (r.Contains(point)) return true;
            return false;
        }

        // Rays down over one rectangle of the zone, from the top of its box: the first floor they meet below it.
        static IEnumerable<Viewpoint> ZoneRayGrid(ZoneRect zone, float step, float eye)
        {
            var b = zone.Bounds;
            float minUp = Mathf.Cos(VRBudgets.RayMaxSlope * Mathf.Deg2Rad);
            float top = zone.center.y + zone.height;
            for (int gx = Mathf.CeilToInt(b.min.x / step); gx <= Mathf.FloorToInt(b.max.x / step); gx++)
                for (int gz = Mathf.CeilToInt(b.min.z / step); gz <= Mathf.FloorToInt(b.max.z / step); gz++)
                {
                    RaycastHit hit;
                    var origin = new Vector3(gx * step, top, gz * step);
                    if (!Physics.Raycast(origin, Vector3.down, out hit, zone.height + eye, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.normal.y < minUp) continue;
                    yield return Auto(ViewpointKind.Ray, hit.point + Vector3.up * eye, "");
                }
        }

        // Grid points from different sources (two teleport areas side by side) closer than the distance merge into one.
        static IEnumerable<Viewpoint> Dedupe(List<Viewpoint> points, float distance)
        {
            var cells = new Dictionary<Vector3Int, List<Vector3>>();
            float size = Mathf.Max(0.01f, distance);
            foreach (var p in points)
            {
                var cell = Vector3Int.FloorToInt(p.position / size);
                bool near = false;
                for (int x = -1; x <= 1 && !near; x++)
                    for (int y = -1; y <= 1 && !near; y++)
                        for (int z = -1; z <= 1 && !near; z++)
                        {
                            List<Vector3> list;
                            if (!cells.TryGetValue(cell + new Vector3Int(x, y, z), out list)) continue;
                            foreach (var q in list)
                                if ((q - p.position).sqrMagnitude < distance * distance) { near = true; break; }
                        }
                if (near) continue;
                List<Vector3> own;
                if (!cells.TryGetValue(cell, out own)) cells[cell] = own = new List<Vector3>();
                own.Add(p.position);
                yield return p;
            }
        }

        // Enabled cameras of the scenes except the one the player looks through and cameras that render to a texture.
        public static List<Camera> SceneCameras()
        {
            var vr = VrCamera();
            return AllActive<Camera>().Where(c => c != vr && c.targetTexture == null).ToList();
        }

        // The camera the player looks through: a stereo camera that renders to the screen, MainCamera first.
        public static Camera VrCamera()
        {
            var stereo = AllActive<Camera>().Where(c => c.stereoTargetEye != StereoTargetEyeMask.None && c.targetTexture == null).ToList();
            return stereo.FirstOrDefault(c => c.CompareTag("MainCamera")) ?? stereo.FirstOrDefault();
        }

        // Every component of the type in the loaded scenes, active or not (the diagnostics count the inactive).
        public static List<T> AllEverywhere<T>() where T : Component
        {
            var list = new List<T>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    list.AddRange(root.GetComponentsInChildren<T>(true));
            }
            return list;
        }

        public static List<T> AllActive<T>() where T : Component
        {
            var list = new List<T>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var c in root.GetComponentsInChildren<T>(true))
                        if (AuditContext.IsActive(c)) list.Add(c);
            }
            return list;
        }

        // Components of a type found by name (SteamVR Plugin is optional), active ones only.
        static List<Component> Components(string typeName)
        {
            var type = ReflectionUtil.FindType(typeName);
            var list = new List<Component>();
            if (type == null) return list;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var c in root.GetComponentsInChildren(type, true))
                        if (AuditContext.IsActive(c)) list.Add(c);
            }
            return list;
        }
    }
}
