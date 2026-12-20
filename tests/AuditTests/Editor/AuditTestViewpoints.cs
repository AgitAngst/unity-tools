using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityTools.SceneOptimization;

namespace AuditTestsEditor
{
    // Viewpoints and target GPUs: small scenes built for each case, numbers checked against what the estimate must give.
    public static partial class AuditTestViewpoints
    {
        const string ReportDir = @"E:\dev_personal\unity-tools-scratch\reports\audit-tests";
        const string SceneDir = AuditTestAssets.Root + "/Scenes";

        static List<string> failures;
        static StringBuilder log;

        public static void RunViewpoints()
        {
            Run("viewpoints", Viewpoints);
        }

        public static void RunTeleports()
        {
            Run("viewpoints-teleports", Teleports);
        }

        public static void RunGpu()
        {
            Run("gpu", Gpu);
        }

        static void Run(string name, Action body)
        {
            failures = new List<string>();
            log = new StringBuilder();
            int code;
            try
            {
                AuditTestAssets.Prepare();
                AuditTestSettings.ApplyBaseline();
                body();
                code = failures.Count == 0 ? 0 : 1;
            }
            catch (Exception e)
            {
                Debug.LogError("[AuditTests] " + name + " crashed: " + e);
                log.AppendLine("CRASH\n" + e);
                code = 2;
            }
            var text = name + ": " + (code == 0 ? "OK" : code == 2 ? "CRASH" : failures.Count + " FAILED") + "\n" + log;
            Directory.CreateDirectory(ReportDir);
            File.WriteAllText(Path.Combine(ReportDir, name + ".txt"), text, new UTF8Encoding(false));
            Debug.Log("[AuditTests] " + name + ": " + (code == 0 ? "OK" : code == 2 ? "CRASH" : failures.Count + " FAILED"));
            AuditTestServer.Exit(code);
        }

        static void Check(bool ok, string what)
        {
            log.AppendLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures.Add(what);
        }

        // ---- viewpoints ----

        static void Viewpoints()
        {
            Pure();
            NavMeshScene();
            RaysScene();
            CountsScene();
            LodScene();
            TransparentScene();
            WallsScene();
            PrefabScene();
        }

        static void Pure()
        {
            Check(ViewpointEstimator.LodLevel(0.3f, new[] { 0.5f, 0.2f, 0.05f }, 1f, 0) == 1, "screen height 0.3 with transitions 0.5/0.2/0.05 draws LOD1");
            Check(ViewpointEstimator.LodLevel(0.6f, new[] { 0.5f, 0.2f, 0.05f }, 1f, 0) == 0, "screen height 0.6 draws LOD0");
            Check(ViewpointEstimator.LodLevel(0.01f, new[] { 0.5f, 0.2f, 0.05f }, 1f, 0) == -1, "below the last transition the group is culled");
            Check(ViewpointEstimator.LodLevel(0.6f, new[] { 0.5f, 0.2f, 0.05f }, 1f, 1) == 1, "maximum LOD level 1 skips LOD0");
            Check(ViewpointEstimator.LodLevel(0.3f, new[] { 0.5f, 0.2f, 0.05f }, 2f, 0) == 0, "LOD bias 2 doubles the screen height");
            float h = ViewpointEstimator.RelativeHeight(2f, 10f, 90f);
            Check(Mathf.Abs(h - 0.1f) < 0.001f, "2 m at 10 m with 90° field of view is 0.1 of the screen (" + h + ")");
            var b = new VRBudgets();
            Check(ViewpointEstimator.LevelOf(new ViewDirection { drawCalls = 1450 }, b) == Severity.Warning, "1 450 draw calls over the 1 000 threshold is a warning");
            Check(ViewpointEstimator.LevelOf(new ViewDirection { transparentPercent = 250f }, b) == Severity.Critical, "250 % transparent is critical");
            Check(ViewpointEstimator.LevelOf(new ViewDirection { tris = 100, drawCalls = 10 }, b) == null, "small numbers are within budget");
            var dirs = new List<ViewDirection> { new ViewDirection { drawCalls = 5, tris = 10 }, new ViewDirection { drawCalls = 9, tris = 1 }, new ViewDirection { drawCalls = 9, tris = 5 } };
            Check(ViewpointEstimator.WorstOf(dirs) == 2, "worst direction: most draw calls, then most triangles");
        }

        static void NavMeshScene()
        {
            var path = NewScene("Viewpoints-NavMesh");
            var floor = Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(20f, 0.2f, 20f), AuditTestAssets.Plain, false);
            GameObjectUtility.SetStaticEditorFlags(floor, StaticEditorFlags.NavigationStatic);
            UnityEditor.AI.NavMeshBuilder.BuildNavMesh();
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            DeleteViewpointFile(path);

            var survey = ViewpointPlacer.Look();
            Check(survey.navMesh, "the baked NavMesh is found");
            var set = ViewpointSet.Load(new[] { path });
            Check(set.points.Count == 0, "no viewpoint file at first");
            var manual = set.AddManual(new Vector3(3f, 1.7f, 3f), 30f);

            float step;
            var settings = new PlacementSettings { navMesh = true, teleports = false, cameras = false, rays = false, step = 4f };
            var auto = ViewpointPlacer.Place(settings, out step);
            log.AppendLine("info: NavMesh viewpoints " + auto.Count + ", step " + step);
            Check(auto.Count >= 16 && auto.Count <= 36, "a 20 × 20 m floor with a 4 m step gives about 25 viewpoints (" + auto.Count + ")");
            Check(auto.All(p => p.kind == ViewpointKind.NavMesh && Mathf.Abs(p.position.y - 1.7f) < 0.3f), "NavMesh viewpoints stand 1.7 m above the floor");
            set.ReplaceAuto(auto, step);
            Check(set.Find(manual.id) != null && set.points.Count == auto.Count + 1, "placing again keeps the manual viewpoint");
            var moved = set.points.First(p => p.IsAuto);
            set.MakeManual(moved);
            Check(moved.kind == ViewpointKind.Manual && moved.number == 2, "a moved automatic viewpoint becomes manual (Point 2)");
            set.ReplaceAuto(ViewpointPlacer.Place(settings, out step), step);
            Check(set.Find(moved.id) != null && set.Find(manual.id) != null, "placing again keeps both manual viewpoints");

            bool dirtyBefore = EditorSceneManager.GetActiveScene().isDirty;
            Check(!dirtyBefore, "the saved scene is clean before the estimate");
            Check(!ViewpointEstimator.Estimate(set, set.points, false, (n, s) => true) && set.estimatedAt.Length == 0 && !set.points.Any(p => p.Estimated),
                "a cancelled estimate keeps the set as it was");
            Check(ViewpointEstimator.Estimate(set, set.points, false, null) && set.HasEstimate && set.points.All(p => p.Estimated), "every viewpoint is estimated");
            Check(set.points.Where(p => !p.hasYaw).All(p => p.directions.Count == 8) && set.Find(manual.id).directions.Count == 9,
                "8 directions, plus the own one of a manual viewpoint");
            set.Save();
            Check(!EditorSceneManager.GetActiveScene().isDirty, "placing, estimating and saving viewpoints do not change the scene");

            var again = ViewpointSet.Load(new[] { path });
            Check(again.points.Count == set.points.Count && again.points.Zip(set.points, (a, b) => a.id == b.id && a.kind == b.kind && (a.position - b.position).sqrMagnitude < 1e-6f).All(x => x)
                && again.HasEstimate && Math.Abs(again.placedStep - 4f) < 0.001f, "the viewpoint file is read back as written");
            Check(File.Exists(Path.Combine(ViewpointSet.Folder, AuditHistory.FileNameFor(new[] { path }))), "the file is SceneAuditPoints/<scene>-<hash>.json");
            UnityEngine.Object.DestroyImmediate(again);

            int count = set.points.Count;
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(set, "Remove Viewpoints");
            set.points.RemoveAll(p => p.id == manual.id);
            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            Check(set.points.Count == count && set.Find(manual.id) != null, "Undo brings a removed viewpoint back");

            var csv = ViewpointCsv.ToCsv(set, new VRBudgets());
            var lines = csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            Check(lines[0] == ViewpointCsv.Header && lines.Length == set.points.Count + 1, "CSV: header and one row per viewpoint");
            var csvPath = Path.Combine(ReportDir, "viewpoints.csv");
            ViewpointCsv.Save(set, new VRBudgets(), csvPath);
            var bytes = File.ReadAllBytes(csvPath);
            Check(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "CSV is UTF-8 with BOM");

            var result = SceneAuditor.RunFullAudit(new VRBudgets(), false);
            var withPoints = JsonUtility.FromJson<ReportExporter.ReportDto>(ReportExporter.ToJson(result, null, set));
            Check(withPoints.hasViewpoints && withPoints.viewpoints.points.Length == set.points.Count && withPoints.targetGpu == "RTX2070",
                "JSON: hasViewpoints, every viewpoint and targetGpu RTX2070");
            var without = JsonUtility.FromJson<ReportExporter.ReportDto>(ReportExporter.ToJson(result, null, null));
            Check(!without.hasViewpoints, "JSON without an estimate: hasViewpoints false");

            // History: the estimate goes into a new point once.
            var first = AuditHistory.PointOf(result, null, null, "", DateTime.Now);
            Check(first.hasViewpoints && first.vpCount == set.points.Count && first.vpDrawCalls > 0 && first.vpTime == set.estimatedAt, "a history point stores the worst viewpoint");
            var second = AuditHistory.PointOf(result, null, first, "", DateTime.Now);
            Check(!second.hasViewpoints, "the same estimate is not stored twice");
            UnityEngine.Object.DestroyImmediate(set);

            // Command line: -auditViewpoints places viewpoints when there is no file, estimates them, writes report and history.
            DeleteViewpointFile(path);
            var historyFile = AuditHistory.FileFor(new[] { path });
            if (File.Exists(historyFile)) File.Delete(historyFile);
            var report = Path.Combine(ReportDir, "cli-viewpoints.json");
            int code = ReportExporter.RunWithArgs(new[] { "Unity.exe", "-auditScene", path, "-auditReport", report, "-auditViewpoints", "-auditHistory" });
            var cli = JsonUtility.FromJson<ReportExporter.ReportDto>(File.ReadAllText(report));
            Check(code == 0 && cli.hasViewpoints && cli.viewpoints.points.Length >= 16, "-auditViewpoints: placed, estimated and written to the report (" + cli.viewpoints.points.Length + ")");
            var history = AuditHistory.Load(historyFile);
            Check(history.points.Count == 1 && history.points[0].hasViewpoints, "-auditViewpoints with -auditHistory: the point stores the viewpoints");
        }

        static void RaysScene()
        {
            var path = NewScene("Viewpoints-Rays");
            Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(20f, 0.2f, 20f), AuditTestAssets.Plain, true);
            Box("Slope", new Vector3(30f, 5f, 0f), new Vector3(0.2f, 10f, 10f), AuditTestAssets.Plain, true);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var survey = ViewpointPlacer.Look();
            Check(!survey.navMesh && !survey.HasTeleports, "a scene without NavMesh and teleports");
            float step;
            var points = ViewpointPlacer.Place(new PlacementSettings { navMesh = true, teleports = true, rays = true, step = 4f }, out step);
            Check(points.Count >= 16 && points.All(p => p.kind == ViewpointKind.Ray && Mathf.Abs(p.position.y - 1.7f) < 0.05f),
                "rays down put viewpoints on the floor, not on the wall (" + points.Count + ")");
            var none = ViewpointPlacer.Place(new PlacementSettings { navMesh = true, teleports = true, rays = false, step = 4f }, out step);
            Check(none.Count == 0, "without the rays source nothing is placed");

            Box("Big", new Vector3(0f, -0.1f, 200f), new Vector3(100f, 0.2f, 100f), AuditTestAssets.Plain, true);
            var many = ViewpointPlacer.Place(new PlacementSettings { rays = true, step = 1f }, out step);
            Check(many.Count <= VRBudgets.MaxViewpoints && step > 1f, "at most 500 viewpoints: the step grows (" + many.Count + " at " + step.ToString("F2") + " m)");
        }

        // A cube in front, a 12 000-triangle grid behind, one directional light with shadows.
        static void CountsScene()
        {
            NewScene("Viewpoints-Counts");
            var front = Box("Front", new Vector3(0f, 1.7f, 5f), Vector3.one, AuditTestAssets.Plain, false);
            front.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            var back = MeshObject("Back", AuditTestAssets.Grid12k, new Vector3(0f, 1.7f, -5f), AuditTestAssets.Plain);
            back.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.lightmapBakeType = LightmapBakeType.Realtime;
            sun.shadows = LightShadows.Soft;
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());

            var set = Estimated(new Vector3(0f, 1.7f, 0f));
            var p = set.points[0];
            int factor = XrInfo.Detect().DoublesDrawCalls ? 2 : 1;
            int cascades = Mathf.Max(1, QualitySettings.shadowCascades);
            log.AppendLine("info: directions " + string.Join(" | ", p.directions.Select(d => d.yaw + "°: " + d.tris + " tris, " + d.drawCalls + " dc").ToArray()));
            Check(p.directions[0].tris == 12 && p.directions[4].tris == 12000, "the grid behind is not seen looking forward, the cube in front is not seen looking back");
            Check(p.directions[0].drawCalls == (1 + cascades) * factor, "one material and a directional shadow with " + cascades + " cascades: " + (1 + cascades) * factor + " draw calls");
            Check(p.directions[4].drawCalls == (1 + cascades) * factor, "looking back: the grid plus the shadow of the cube");
            UnityEngine.Object.DestroyImmediate(set);
        }

        // A LOD group whose screen height at the viewpoint is 0.3: LOD1 is drawn.
        static void LodScene()
        {
            NewScene("Viewpoints-Lod");
            var root = new GameObject("Lod");
            var l0 = MeshObject("L0", AuditTestAssets.Grid30k, Vector3.zero, AuditTestAssets.Plain);
            var l1 = MeshObject("L1", AuditTestAssets.Grid12k, Vector3.zero, AuditTestAssets.Plain);
            var l2 = Box("L2", Vector3.zero, Vector3.one, AuditTestAssets.Plain, false);
            foreach (var go in new[] { l0, l1, l2 }) go.transform.SetParent(root.transform, false);
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(new[]
            {
                new LOD(0.5f, new Renderer[] { l0.GetComponent<Renderer>() }),
                new LOD(0.2f, new Renderer[] { l1.GetComponent<Renderer>() }),
                new LOD(0.05f, new Renderer[] { l2.GetComponent<Renderer>() })
            });
            group.size = 2f;
            float bias = QualitySnapshot.Capture().lodBias;
            float distance = group.size * bias / (0.3f * 2f * Mathf.Tan(VRBudgets.FindHeadset("VivePro").fieldOfView * 0.5f * Mathf.Deg2Rad));
            root.transform.position = new Vector3(0f, 1.7f, distance) - group.localReferencePoint;
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());

            var set = Estimated(new Vector3(0f, 1.7f, 0f));
            log.AppendLine("info: LOD bias " + bias + ", distance " + distance.ToString("F2") + " m, tris forward " + set.points[0].directions[0].tris);
            Check(set.points[0].directions[0].tris == 12000, "only the LOD1 renderer is counted at screen height 0.3");
            UnityEngine.Object.DestroyImmediate(set);
        }

        static void TransparentScene()
        {
            NewScene("Viewpoints-Transparent");
            Box("Glass", new Vector3(0f, 1.7f, 1.5f), new Vector3(2f, 2f, 0.1f), AuditTestAssets.Fade, false);
            Box("Wall", new Vector3(0f, 1.7f, -1.5f), new Vector3(2f, 2f, 0.1f), AuditTestAssets.Plain, false);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = Estimated(new Vector3(0f, 1.7f, 0f));
            var p = set.points[0];
            log.AppendLine("info: transparent forward " + p.directions[0].transparentPercent + " %, back " + p.directions[4].transparentPercent + " %");
            // 2 × 2 m at 1.45–1.55 m with 110° vertical and 0.9 aspect: about 0.47 of the height × 0.52 of the width.
            Check(p.directions[0].transparentPercent > 22f && p.directions[0].transparentPercent < 30f,
                "a transparent 2 × 2 m pane 1.5 m ahead covers about a quarter of the screen");
            Check(p.directions[4].transparentPercent == 0f, "an opaque pane adds no transparent share");
            UnityEngine.Object.DestroyImmediate(set);
        }

        static void WallsScene()
        {
            NewScene("Viewpoints-Walls");
            Box("Wall", new Vector3(0f, 1.7f, 3f), new Vector3(10f, 6f, 0.3f), AuditTestAssets.Plain, true);
            MeshObject("Hidden", AuditTestAssets.Grid12k, new Vector3(0f, 1.7f, 8f), AuditTestAssets.Plain);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var open = Estimated(new Vector3(0f, 1.7f, 0f));
            var walled = Estimated(new Vector3(0f, 1.7f, 0f), true);
            log.AppendLine("info: forward without walls " + open.points[0].directions[0].tris + ", with walls " + walled.points[0].directions[0].tris);
            Check(open.points[0].directions[0].tris == 12012, "without walls the grid behind the wall is counted");
            Check(walled.points[0].directions[0].tris == 12, "with walls the grid behind the wall collider is hidden");
            UnityEngine.Object.DestroyImmediate(open);
            UnityEngine.Object.DestroyImmediate(walled);
        }

        // 40 copies of one prefab without a LOD group in front of the viewpoint: one row of "What is heavy here".
        static void PrefabScene()
        {
            NewScene("Viewpoints-Prefab");
            var source = MeshObject("Heavy", AuditTestAssets.Grid12k, Vector3.zero, AuditTestAssets.Plain);
            var prefabPath = AuditTestAssets.Root + "/HeavyProp.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(source, prefabPath);
            UnityEngine.Object.DestroyImmediate(source);
            for (int i = 0; i < 40; i++)
            {
                var copy = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                copy.transform.position = new Vector3(-4f + (i % 8) * 1.2f, 1.7f, 10f + (i / 8) * 2f);
                copy.transform.localScale = Vector3.one * 0.5f;
            }
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = Estimated(new Vector3(0f, 1.7f, 0f));
            var heavy = ViewpointEstimator.Heavy(set.points[0], 0, new VRBudgets(), false, false);
            var entry = heavy.FirstOrDefault(e => e.key == prefabPath);
            log.AppendLine("info: heavy " + string.Join(" | ", heavy.Select(e => e.label + " ×" + e.copies + " " + e.tris + " [" + string.Join(",", e.marks.ToArray()) + "]").ToArray()));
            Check(entry != null && entry.copies == 40 && entry.tris == 40 * 12000L && entry.marks.Contains("nolod"),
                "40 copies of the prefab are one row with 40 copies and the mark \"no LOD group\"");
            Check(heavy.Count == 1, "nothing else is seen");
            UnityEngine.Object.DestroyImmediate(set);
        }

        // ---- teleports (SteamVR stub types) ----

        static void Teleports()
        {
            var pointType = FindType(ViewpointPlacer.TeleportPointType);
            var areaType = FindType(ViewpointPlacer.TeleportAreaType);
            Check(pointType != null && areaType != null, "SteamVR teleport stub types are compiled");
            if (pointType == null || areaType == null) return;
            NewScene("Viewpoints-Teleports");
            foreach (var x in new[] { -20f, 20f })
            {
                var go = new GameObject("TP_" + (x < 0 ? "West" : "East"));
                go.transform.position = new Vector3(x, 0f, 0f);
                go.AddComponent(pointType);
            }
            var area = Box("Area", new Vector3(0f, -0.05f, 0f), new Vector3(9f, 0.1f, 9f), AuditTestAssets.Plain, true);
            area.AddComponent(areaType);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var survey = ViewpointPlacer.Look();
            Check(survey.teleportPoints == 2 && survey.teleportAreas == 1, "2 teleport points and 1 teleport area are found");
            float step;
            var points = ViewpointPlacer.Place(new PlacementSettings { navMesh = false, teleports = true, rays = true, step = 4f }, out step);
            log.AppendLine("info: teleport viewpoints " + string.Join(" | ", points.Select(p => p.Name + " " + p.position).ToArray()));
            Check(points.Count(p => p.objectName == "TP_West" || p.objectName == "TP_East") == 2, "a viewpoint at each teleport point, named after it");
            Check(points.Count(p => p.objectName == "Area") == 9, "a 4 m grid over the 9 × 9 m teleport area gives 9 viewpoints");
            Check(points.All(p => p.kind == ViewpointKind.Teleport), "rays are not used when there are teleports");
        }

        // ---- target GPU ----

        static void Gpu()
        {
            var file = VRBudgets.FilePath;
            var saved = File.Exists(file) ? File.ReadAllText(file) : null;
            try
            {
                if (File.Exists(file)) File.Delete(file);
                var b = VRBudgets.Load();
                Check(b.targetGpu == "RTX2070" && b.sceneTrisWarning == 3000000 && b.sceneTrisCritical == 6000000 &&
                      b.textureMemoryWarningMB == 1536 && b.textureMemoryCriticalMB == 2048 && !b.IsCustom, "without a budget file: RTX 2070 and its thresholds");
                Check(b.transparentWarningPercent == 38 && b.transparentCriticalPercent == 77, "transparent in frame of the default headset: 38 / 77 %");
                Check(b.drawCallsWarning == 1000 && b.frameTimeCriticalMs == 11.1f, "other thresholds keep their defaults");

                b.ApplyGpu("RTX2060");
                b.Save();
                var again = VRBudgets.Load();
                Check(again.targetGpu == "RTX2060" && again.textureMemoryWarningMB == 1152 && again.sceneTrisWarning == 2500000 && !again.IsCustom,
                    "RTX 2060 saved: texture memory 1152 MB, triangles 2.5 million");
                Check(File.ReadAllText(file).Contains("\"targetGpu\": \"RTX2060\""), "the budget file stores targetGpu");
                again.textureMemoryWarningMB = 1000;
                Check(again.IsCustom && again.GpuReportName == "Custom", "an edited threshold makes the set custom");
                Check(VRBudgets.DefaultsFor("RTX2060").textureMemoryWarningMB == 1152, "Defaults bring the values of the chosen GPU back");
                foreach (var gpu in VRBudgets.Gpus) log.AppendLine("info: " + gpu.id + " " + gpu.trisWarning + "/" + gpu.trisCritical + " tris, " + gpu.textureMemoryWarningMB + "/" + gpu.textureMemoryCriticalMB + " MB");
                Check(VRBudgets.Gpus.Select(g => g.id).SequenceEqual(new[] { "RTX2060", "RTX2070", "RTX2080", "RTX3060", "RTX4060" }), "GPUs to pick: RTX 2060, 2070, 2080, 3060, 4060");
                var rtx4060 = VRBudgets.DefaultsFor("RTX4060");
                Check(rtx4060.targetGpu == "RTX4060" && rtx4060.sceneTrisWarning == 3500000 && rtx4060.sceneTrisCritical == 7000000 &&
                      rtx4060.textureMemoryWarningMB == 1536 && rtx4060.textureMemoryCriticalMB == 2048 && !rtx4060.IsCustom,
                    "RTX 4060: 3.5 / 7 million triangles, 1536 / 2048 MB of textures");

                File.WriteAllText(file, "{ \"drawCallsWarning\": 1000, \"sceneTrisWarning\": 2000000, \"textureMemoryWarningMB\": 1536, \"textureMemoryCriticalMB\": 2048 }");
                var old = VRBudgets.Load();
                Check(old.textureMemoryWarningMB == 1536 && old.sceneTrisWarning == 2000000 && old.targetGpu == "" && old.IsCustom && old.transparentWarningPercent == 100,
                    "a budget file from an older version keeps its values, shows them as custom, transparent gets its default");
            }
            finally
            {
                if (saved != null) File.WriteAllText(file, saved);
                else if (File.Exists(file)) File.Delete(file);
            }
        }

        // ---- 3.1.0: directions mode, walls, maxima, zone, provenance, diagnostics, CLI ----

        public static void Run31()
        {
            Run("viewpoints-31", ThirtyOne);
        }

        static void ThirtyOne()
        {
            Pure31();
            Scene31();
        }

        static void Pure31()
        {
            var manual = new Viewpoint { kind = ViewpointKind.Manual, hasYaw = true, yaw = 30f, pitch = -40f };
            var own = ViewpointEstimator.DirectionsOf(manual, (int)ViewDirectionMode.Own);
            Check(own.Count == 1 && Mathf.Abs(own[0].yaw - 30f) < 0.01f && Mathf.Abs(own[0].pitch + 40f) < 0.01f && own[0].own,
                "own-only mode: one direction at the stored yaw and pitch -40");
            var around = ViewpointEstimator.DirectionsOf(manual, (int)ViewDirectionMode.Around);
            Check(around.Count == 8 && around.All(s => s.pitch == 0f && !s.own), "360 mode: 8 directions at zero pitch");
            var both = ViewpointEstimator.DirectionsOf(manual, (int)ViewDirectionMode.Both);
            Check(both.Count == 9 && both[8].own && Mathf.Abs(both[8].pitch + 40f) < 0.01f, "both mode: 360 directions plus the own pitched one");
            var auto = new Viewpoint { kind = ViewpointKind.NavMesh, hasYaw = false, yaw = 30f, pitch = -40f, dirMode = ViewDirectionMode.Own };
            var autoDirs = ViewpointEstimator.DirectionsOf(auto);
            Check(autoDirs.Count == 8 && autoDirs.All(s => s.pitch == 0f), "an automatic viewpoint always uses 360 at zero pitch, its own mode ignored");
            // Run mode wins over the viewpoint's own.
            manual.dirMode = ViewDirectionMode.Both;
            Check(ViewpointEstimator.DirectionsOf(manual, (int)ViewDirectionMode.Own).Count == 1, "run mode overrides the viewpoint mode");

            var b = new VRBudgets();
            var point = new Viewpoint { directions = new List<ViewDirection> { new ViewDirection { drawCalls = 10, tris = b.sceneTrisCritical + 1 }, new ViewDirection { drawCalls = b.drawCallsWarning + 1, tris = 10 } }, worst = 1 };
            Check(ViewpointEstimator.LevelOfPoint(point, b) == Severity.Critical, "tris-critical direction that is not worst by draw calls still makes the point Critical");
            Check(ViewpointEstimator.MaxTris(point) == b.sceneTrisCritical + 1 && ViewpointEstimator.MaxDrawCalls(point) == b.drawCallsWarning + 1,
                "separate maxima per metric");

            var a = new Viewpoint { directions = new List<ViewDirection> { new ViewDirection { tris = 900, drawCalls = 1, transparentPercent = 1f } }, worst = 0 };
            var c2 = new Viewpoint { directions = new List<ViewDirection> { new ViewDirection { tris = 1, drawCalls = 900, transparentPercent = 90f } }, worst = 0 };
            var leaders = ViewpointEstimator.Leaders(new[] { a, c2 });
            Check(leaders.byTris == a && leaders.byDrawCalls == c2 && leaders.byTransparent == c2, "load map leaders: tris and draw calls name different viewpoints");

            // Set-maxima delta over the comparable subset only (4.5 remainder): a point without a kept
            // previous snapshot must not move either side, and no comparable point means no delta at all.
            var cmpA = new Viewpoint { hasPrev = true, prevTris = 100, prevDrawCalls = 10, prevTransparentPercent = 5f, prevMaxTris = 130, prevMaxDrawCalls = 15, prevMaxTransparentPercent = 9f, directions = new List<ViewDirection> { new ViewDirection { tris = 150, drawCalls = 12, transparentPercent = 7.5f } }, worst = 0 };
            var cmpB = new Viewpoint { hasPrev = true, prevTris = 50, prevDrawCalls = 40, prevTransparentPercent = 20f, prevMaxTris = 60, prevMaxDrawCalls = 44, prevMaxTransparentPercent = 25f, directions = new List<ViewDirection> { new ViewDirection { tris = 40, drawCalls = 35, transparentPercent = 18f } }, worst = 0 };
            var cmpC = new Viewpoint { directions = new List<ViewDirection> { new ViewDirection { tris = 9999, drawCalls = 9999, transparentPercent = 99f } }, worst = 0 };
            var delta = ViewpointEstimator.SetMaximaDelta(new[] { cmpA, cmpB, cmpC });
            Check(delta.has && delta.prevTris == 130 && delta.nowTris == 150 && delta.deltaTris == 20 &&
                  delta.prevDrawCalls == 44 && delta.nowDrawCalls == 35 && delta.deltaDrawCalls == -9 &&
                  Mathf.Abs(delta.prevTransparent - 25f) < 0.01f && Mathf.Abs(delta.nowTransparent - 18f) < 0.01f && Mathf.Abs(delta.deltaTransparent + 7f) < 0.01f,
                "set maxima delta compares per-metric previous maxima over the same comparable points (dc/tris/transparent signed)");
            Check(!ViewpointEstimator.SetMaximaDelta(new[] { cmpC }).has, "no comparable previous snapshot: no maxima delta, no false zero");

            Check(TourMath.DroppedFromReadings(new[] { 104, 105, 107 }, true) == 3, "cumulative dropped counter: 104 to 107 over the direction is 3");
            Check(TourMath.DroppedFromReadings(new[] { 1, 2, 0 }, false) == 3, "per-frame dropped values sum");
            Check(!TourMath.DroppedVerified, "dropped frames stay unverified until a headset check");
            // 3.1.1 (task 5.4): no XR data is explicit and inert — an unknown (-1) dropped count must not
            // lose to a known 0, must not by itself be slow or set a level, and the tour knows it has none.
            var unknownBusy = new DirectionMeasure { frameMs = 11.1f, cpuMs = 4f, gpuMs = 10.5f, dropped = -1 };
            var knownZero = new DirectionMeasure { frameMs = 11.1f, cpuMs = 4f, gpuMs = 6f, dropped = 0 };
            Check(TourMath.WorstOf(new List<DirectionMeasure> { knownZero, unknownBusy }, true) == 1,
                "unknown dropped (-1, no XR data) does not rank below a known 0: the CPU/GPU cost decides");
            var unknownCalm = new DirectionMeasure { frameMs = 11.1f, cpuMs = 4f, gpuMs = 6f, dropped = -1 };
            Check(!TourMath.IsSlow(unknownCalm, true, b) && TourMath.LevelOf(unknownCalm, true, b) == null,
                "no XR data: unknown dropped is not slow and sets no level on its own");
            var noDataTour = new TourMeasure { headset = false, points = new List<PointMeasure> { new PointMeasure { directions = new List<DirectionMeasure> { unknownCalm } } } };
            var dataTour = new TourMeasure { headset = true, points = new List<PointMeasure> { new PointMeasure { directions = new List<DirectionMeasure> { knownZero } } } };
            Check(!TourMath.DroppedKnown(noDataTour) && TourMath.DroppedKnown(dataTour),
                "a tour knows whether any real dropped reading exists (no XR: none, not a synthesised 0)");

            var cam = new GameObject("Cam31").AddComponent<Camera>().transform;
            TourMath.Place(cam, cam, new Vector3(1f, 2f, 3f), 270f, -40f);
            Check(cam.position == new Vector3(1f, 2f, 3f) && Mathf.Abs(Mathf.DeltaAngle(cam.eulerAngles.x, -40f)) < 0.5f && Mathf.Abs(Mathf.DeltaAngle(cam.eulerAngles.y, 270f)) < 0.5f,
                "tour step of the own direction puts a plain camera at yaw and pitch");
            var rig = new GameObject("Rig31");
            var head = new GameObject("Head31");
            head.transform.SetParent(rig.transform, false);
            head.transform.position = rig.transform.position + new Vector3(0.3f, 1.7f, 0f);
            TourMath.Place(rig.transform, head.transform, new Vector3(0f, 1.7f, 0f), 90f, -30f);
            Check(Vector3.Distance(head.transform.position, new Vector3(0f, 1.7f, 0f)) < 0.01f && Mathf.Abs(Mathf.DeltaAngle(head.transform.eulerAngles.x, -30f)) < 0.5f,
                "tour step of the own direction pitches the rig head");
            // Fixes F2: the next 360 step must not inherit the own step's pitch.
            TourMath.Place(rig.transform, head.transform, new Vector3(0f, 1.7f, 0f), 180f);
            Check(Mathf.Abs(Mathf.DeltaAngle(head.transform.eulerAngles.x, 0f)) < 0.5f && Mathf.Abs(Mathf.DeltaAngle(head.transform.eulerAngles.y, 180f)) < 0.5f,
                "the 360 step after an own pitched step levels the rig head back to pitch 0");
            UnityEngine.Object.DestroyImmediate(cam.gameObject);
            UnityEngine.Object.DestroyImmediate(rig);

            // Fixes F7: pitch is stored signed; 350 degrees up is -10, and a near-zero tilt still dedupes.
            var pitchSet = ScriptableObject.CreateInstance<ViewpointSet>();
            var up = pitchSet.AddManual(Vector3.zero, 0f, 350f);
            Check(Mathf.Abs(up.pitch + 10f) < 0.01f, "a camera looking up 10 degrees stores pitch -10, not 350");
            up.pitch = 359.6f;
            up.dirMode = ViewDirectionMode.Both;
            Check(ViewpointEstimator.DirectionsOf(up).Count == 8, "a stored pitch of 359.6 still dedupes against the 360 set");
            UnityEngine.Object.DestroyImmediate(pitchSet);
        }

        static void Scene31()
        {
            OldFile31();
            Pitch31();
            LodEditor31();
            WallsPrefab31();
            ZoneFrame31();
            PartialAndCancel31();
            Diagnostics31();
            Survey31();
            Atomic31();
            Cli31();
            Near31();
            Clean31();
            Report31();
            AllOutside31();
            Mixed31();
        }

        static void OldFile31()
        {
            var path = NewScene("Viewpoints31-Old");
            var file = ViewpointSet.FileFor(new[] { path });
            File.WriteAllText(file,
                "{\"estimatedAt\":\"2026-01-01T00:00:00\",\"estimateWalls\":true,\"points\":[{\"id\":\"old1\",\"kind\":0,\"number\":1,\"position\":{\"x\":0,\"y\":1.7,\"z\":0},\"hasYaw\":true,\"yaw\":30,\"directions\":[{\"yaw\":0,\"tris\":10,\"drawCalls\":1,\"transparentPercent\":0}],\"worst\":0}]}");
            var set = ViewpointSet.Load(new[] { path });
            Check(set.points.Count == 1 && set.points[0].pitch == 0f && set.points[0].Estimated && set.points[0].Worst.tris == 10,
                "an old viewpoint file loads with pitch 0, points and estimate intact");
            Check(set.walls, "an old file without the walls field takes the estimate mode as its toggle");
            Check(set.points[0].dirMode == ViewDirectionMode.Both, "an old file without dirMode keeps the previous both behaviour");
            UnityEngine.Object.DestroyImmediate(set);
        }

        static void Pitch31()
        {
            NewScene("Viewpoints31-Pitch");
            MeshObject("Down", AuditTestAssets.Grid12k, new Vector3(0f, -2f, 3f), AuditTestAssets.Plain);
            MeshObject("Front", AuditTestAssets.Grid12k, new Vector3(0f, 1.7f, 5f), AuditTestAssets.Plain);
            // Fixes F7 through the real camera path: looking up 10 degrees reads eulerAngles.x = 350.
            var camGo = new GameObject("UpCam");
            camGo.transform.rotation = Quaternion.Euler(-10f, 30f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            float camStep;
            var camPoints = ViewpointPlacer.Place(new PlacementSettings { navMesh = false, teleports = false, cameras = true, rays = false, step = 4f }, out camStep);
            var camPoint = camPoints.FirstOrDefault(q => q.kind == ViewpointKind.Camera);
            Check(camPoint != null && Mathf.Abs(camPoint.pitch + 10f) < 0.01f && Mathf.Abs(Mathf.DeltaAngle(camPoint.yaw, 30f)) < 0.01f,
                "a scene camera looking up 10 degrees stores pitch -10, not 350");
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = ViewpointSet.Load(new[] { EditorSceneManager.GetActiveScene().path });
            // Unity eulerAngles.x positive looks down, which is how the camera's pitch is stored.
            var p = set.AddManual(new Vector3(0f, 1.7f, 0f), 0f, 80f);
            p.dirMode = ViewDirectionMode.Own;
            var budgets = ViveProBudgets();
            Check(ViewpointEstimator.Estimate(set, set.points, false, null, budgets), "own-pitch estimate runs");
            Check(p.directions.Count == 1 && Mathf.Abs(p.directions[0].pitch - 80f) < 0.01f, "own-only estimate measures one pitched direction");
            log.AppendLine("info: own pitch +80 (down) tris " + p.directions[0].tris);
            Check(p.directions[0].tris == 12000, "looking 80 degrees down sees the lowered grid, not the one ahead");
            Check(set.estimateFallback, "a scene without a VR camera records the fallback in the provenance");
            Check(set.estimateHeadsetId == budgets.Headset.id && set.estimateScenes.Contains("Viewpoints31-Pitch"),
                "provenance stores headset and scene set");
            Check(SceneAuditor.Reusable(set, set.scenes, false, budgets), "a fresh estimate's provenance is reusable by an audit run");
            Check(!SceneAuditor.Reusable(set, set.scenes, true, budgets), "a dirty scene makes the stored estimate stale for reuse");
            var other = new VRBudgets();
            other.targetHeadset = "Index";
            Check(!SceneAuditor.Reusable(set, set.scenes, false, other), "another headset budget makes the stored estimate stale for reuse");
            // Fixes F3: run-mode override, estimate version and a saved scene edit all break reuse.
            set.estimateRunMode = (int)ViewDirectionMode.Own;
            Check(!SceneAuditor.Reusable(set, set.scenes, false, budgets), "an estimate made under a run-wide mode override is not reused by an audit run");
            set.estimateRunMode = -1;
            var version = set.estimateVersion;
            set.estimateVersion = "3.0.0.64";
            Check(!SceneAuditor.Reusable(set, set.scenes, false, budgets), "an estimate from another tool version is not reused");
            set.estimateVersion = version;
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            Check(!SceneAuditor.Reusable(set, set.scenes, false, budgets), "a scene saved after the estimate (no longer dirty) is stale for reuse");
            // Fixes F1: the shared collection is bound to this scene set and estimate.
            var pointA = set.points[0];
            NewScene("Viewpoints31-CacheB");
            // Below the pitched own direction of pointA (80 degrees down), so the fresh collection sees it.
            Box("OnlyB", new Vector3(0f, -0.5f, 0.8f), Vector3.one, AuditTestAssets.Plain, false);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            Check(!ViewpointEstimator.CacheMatches(set), "after switching scenes the previous collection no longer matches the set");
            var diagB = ViewpointEstimator.Diagnostics(pointA, 0, budgets, false, null);
            log.AppendLine("info: scene B diagnostics counted " + diagB.countedItems);
            Check(diagB.countedItems == 1, "diagnostics without a shared collection collects the current scene, not the previous run's cache");
            UnityEngine.Object.DestroyImmediate(set);
        }

        // 3.1.1 (task 5.1): the GUI SceneView run proved the editor switches LOD visibility (isVisible),
        // not enabled. Collection therefore keeps the standard active filter and never filters by
        // isVisible: an explicitly disabled renderer inside the chosen LOD level is NOT counted (and is
        // diagnosed inactive), while an active renderer the SceneView does not show IS counted from a
        // viewpoint. No headset, SteamVR or Play Mode involved.
        static void LodEditor31()
        {
            NewScene("Viewpoints31-LodEditor");
            var root = new GameObject("Lod");
            var l0 = MeshObject("L0", AuditTestAssets.Grid30k, Vector3.zero, AuditTestAssets.Plain);
            var l1 = MeshObject("L1", AuditTestAssets.Grid12k, Vector3.zero, AuditTestAssets.Plain);
            var l2 = Box("L2", Vector3.zero, Vector3.one, AuditTestAssets.Plain, false);
            foreach (var go in new[] { l0, l1, l2 }) go.transform.SetParent(root.transform, false);
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(new[]
            {
                new LOD(0.5f, new Renderer[] { l0.GetComponent<Renderer>() }),
                new LOD(0.2f, new Renderer[] { l1.GetComponent<Renderer>() }),
                new LOD(0.05f, new Renderer[] { l2.GetComponent<Renderer>() })
            });
            group.size = 2f;
            float bias = QualitySnapshot.Capture().lodBias;
            float tan = Mathf.Tan(VRBudgets.FindHeadset("VivePro").fieldOfView * 0.5f * Mathf.Deg2Rad);
            float DistanceFor(float height) { return group.size * bias / (height * 2f * tan); }
            float far = DistanceFor(0.3f);
            root.transform.position = new Vector3(0f, 1.7f, far) - group.localReferencePoint;
            // Explicitly disabled by the author: LOD1 (the level the 0.3 point picks) and LOD2, plus a
            // disabled standalone grid in view. LOD0 stays enabled.
            l1.GetComponent<Renderer>().enabled = false;
            l2.GetComponent<Renderer>().enabled = false;
            var solo = MeshObject("SoloDisabled", AuditTestAssets.Grid12k, new Vector3(0f, 1.7f, far), AuditTestAssets.Plain);
            solo.GetComponent<Renderer>().enabled = false;
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());

            var atLod1 = Estimated(new Vector3(0f, 1.7f, 0f));
            var p1 = atLod1.points[0];
            log.AppendLine("info: author-disabled LOD1 at height 0.3: tris " + p1.directions[0].tris);
            Check(p1.directions[0].tris == 0,
                "an explicitly disabled renderer inside the chosen LOD1 level is not counted at screen height 0.3 (no level fallback, no false LOD0)");
            Check(!l1.GetComponent<Renderer>().enabled && !solo.GetComponent<Renderer>().enabled,
                "the estimate does not switch the scene's renderers back on");
            var diag = ViewpointEstimator.Diagnostics(p1, 0, ViveProBudgets(), false, null);
            Check(diag.exclInactive == 3 && diag.countedItems == 0,
                "diagnostics: the disabled LOD1, LOD2 and solo are inactive (3), nothing counted (inactive " + diag.exclInactive + ", counted " + diag.countedItems + ")");

            // The same renderer enabled again: counted at the same viewpoint. Enabled is the filter.
            l1.GetComponent<Renderer>().enabled = true;
            var enabledSet = Estimated(new Vector3(0f, 1.7f, 0f));
            Check(enabledSet.points[0].directions[0].tris == 12000,
                "the same LOD1 renderer enabled is counted at screen height 0.3 (12 000 tris, LOD2 and the solo stay out)");
            UnityEngine.Object.DestroyImmediate(enabledSet);
            UnityEngine.Object.DestroyImmediate(atLod1);

            var atLod0 = Estimated(new Vector3(0f, 1.7f, far - DistanceFor(0.8f)));
            log.AppendLine("info: LOD0 isVisible in batch " + l0.GetComponent<Renderer>().isVisible + ", enabled " + l0.GetComponent<Renderer>().enabled);
            Check(atLod0.points[0].directions[0].tris == 30000,
                "near viewpoint counts the active LOD0 (30 000) although it is not visible to any camera here (isVisible false in batch): visibility never filters the estimate");
            UnityEngine.Object.DestroyImmediate(atLod0);

            var atCull = Estimated(new Vector3(0f, 1.7f, far - DistanceFor(0.02f)));
            Check(atCull.points[0].directions[0].tris == 0,
                "below the last transition the group is culled: nothing counted, no false LOD0");
            UnityEngine.Object.DestroyImmediate(atCull);
        }

        static void WallsPrefab31()
        {
            NewScene("Viewpoints31-WallsPrefab");
            var root = new GameObject("OwnBox");
            root.transform.position = new Vector3(0f, 1.7f, 5f);
            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(3f, 3f, 0.3f);
            var child = MeshObject("Grid", AuditTestAssets.Grid12k, Vector3.zero, AuditTestAssets.Plain);
            child.transform.SetParent(root.transform, false);
            child.transform.position = new Vector3(0f, 1.7f, 5f);
            var wall = Box("Wall", new Vector3(0f, 1.7f, 8f), new Vector3(10f, 6f, 0.3f), AuditTestAssets.Plain, true);
            MeshObject("Hidden", AuditTestAssets.Grid12k, new Vector3(0f, 1.7f, 11f), AuditTestAssets.Plain);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = Estimated(new Vector3(0f, 1.7f, 0f), true);
            var dir = set.points[0].directions[0];
            log.AppendLine("info: prefab walls forward tris " + dir.tris + ", exclWalls " + dir.exclWalls);
            Check(dir.tris >= 12000, "a collider on the prefab root does not hide the prefab's own renderer");
            Check(dir.exclWalls >= 1, "the grid behind a foreign wall is hidden and counted as excluded by walls");
            var diag = ViewpointEstimator.Diagnostics(set.points[0], 0, ViveProBudgets(), true);
            Check(diag.Of("walls").Any(o => o != null && o.name == "Hidden"), "diagnostics name the object hidden by walls");
            Check(diag.countedItems + diag.exclFrustum + diag.exclLod + diag.exclLayer + diag.exclWalls > 0 && diag.exclInactive == dir.exclInactive,
                "diagnostics counters agree with the stored direction");
            var audit = SceneAuditor.RunFullAudit(ViveProBudgets(), false);
            var report = JsonUtility.FromJson<ReportExporter.ReportDto>(ReportExporter.ToJson(audit, null, set));
            Check(report.viewpoints.points.Length == 1 && report.viewpoints.points[0].hasDiagnostics && report.viewpoints.points[0].diagnostics.excludedWalls >= 1,
                "the JSON report carries the walls diagnostics of the worst direction");
            Check(report.viewpoints.fallbackWarning.Length > 0, "the JSON report records the fallback warning");
            UnityEngine.Object.DestroyImmediate(set);
        }

        static void ZoneFrame31()
        {
            var path = NewScene("Viewpoints31-Zone");
            MeshObject("Grid", AuditTestAssets.Grid12k, new Vector3(0f, 1.7f, 15f), AuditTestAssets.Plain);
            Box("Small", new Vector3(0f, 1.7f, -5f), Vector3.one, AuditTestAssets.Plain, false);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = ViewpointSet.Load(new[] { path });
            var inside = set.AddManual(new Vector3(0f, 1.7f, 0f), 180f, 0f);
            inside.dirMode = ViewDirectionMode.Own;
            var outside = set.AddManual(new Vector3(0f, 1.7f, 10f), 0f, 0f);
            outside.dirMode = ViewDirectionMode.Own;
            set.zone.Add(new ZoneRect { center = new Vector3(0f, 0f, 0f), size = new Vector2(4f, 4f), height = 3f });
            set.placement.onlyZone = true;
            Check(ViewpointEstimator.Estimate(set, set.points, false, null, ViveProBudgets()), "zone scene estimates");
            log.AppendLine("info: inside tris " + ViewpointEstimator.MaxTris(inside) + ", outside tris " + ViewpointEstimator.MaxTris(outside));
            Check(ViewpointEstimator.MaxTris(outside) == 12000 && ViewpointEstimator.MaxTris(inside) == 12, "the outside point sees the grid, the inside point looks at the small box");
            set.Save();
            UnityEngine.Object.DestroyImmediate(set);
            var result = SceneAuditor.RunFullAudit(ViveProBudgets(), false);
            Check(result != null && result.frame != null, "audit computes a frame budget");
            if (result != null && result.frame != null)
            {
                log.AppendLine("info: frame tris " + result.frame.tris + " at " + result.frame.trisPoint + ", excluded " + result.frame.excludedZone);
                Check(result.frame.trisPoint == inside.Name && result.frame.excludedZone == 1,
                    "a viewpoint outside the active zone is excluded from the frame maxima and counted");
            }
        }

        static void PartialAndCancel31()
        {
            NewScene("Viewpoints31-Partial");
            MeshObject("Grid", AuditTestAssets.Grid12k, new Vector3(0f, 1.7f, 5f), AuditTestAssets.Plain);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = ViewpointSet.Load(new[] { EditorSceneManager.GetActiveScene().path });
            var p1 = set.AddManual(new Vector3(-2f, 1.7f, 0f), 0f);
            var p2 = set.AddManual(new Vector3(0f, 1.7f, 0f), 0f);
            var p3 = set.AddManual(new Vector3(2f, 1.7f, 0f), 0f);
            Check(ViewpointEstimator.Estimate(set, set.points, false, null, ViveProBudgets()), "full estimate runs");
            var at = set.estimatedAt;
            var p2Tris = p2.Worst.tris;
            var p2Dirs = p2.directions;
            Check(ViewpointEstimator.Estimate(set, new List<Viewpoint> { p1 }, true, null, ViveProBudgets()), "partial estimate runs");
            Check(set.estimatedAt == at && set.partialAt.Length > 0 && set.partialIds.Count == 1 && set.partialIds[0] == p1.id,
                "a partial estimate keeps the global provenance and records its own");
            Check(ReferenceEquals(p2.directions, p2Dirs) && p2.Worst.tris == p2Tris, "a partial estimate does not touch the other viewpoints");
            // Fixes F4: a different walls mode is a different model — no comparison snapshot is kept across it.
            Check(!p1.hasPrev, "re-estimating under another walls mode clears the comparison snapshot instead of comparing unlike numbers");
            // The report carries the partial provenance and marks the covered viewpoint (fixes F6).
            var partialAudit = SceneAuditor.RunFullAudit(ViveProBudgets(), false);
            var partialReport = JsonUtility.FromJson<ReportExporter.ReportDto>(ReportExporter.ToJson(partialAudit, null, set));
            Check(partialReport.viewpoints.hasPartial && partialReport.viewpoints.partialCount == 1 && partialReport.viewpoints.partialWallsCounted,
                "the JSON report carries the partial estimate provenance");
            Check(partialReport.viewpoints.points.Any(q => q.partial), "the JSON report marks the partially estimated viewpoint");
            // A second partial under the same (partial) model keeps a snapshot, and the delta is the real difference.
            var beforeSecond = p1.Worst.tris;
            MeshObject("Grid2", AuditTestAssets.Grid12k, new Vector3(-2f, 1.7f, 5f), AuditTestAssets.Plain);
            Check(ViewpointEstimator.Estimate(set, new List<Viewpoint> { p1 }, true, null, ViveProBudgets()), "second partial estimate runs");
            Check(p1.hasPrev && p1.prevTris == beforeSecond && ViewpointEstimator.MaxTris(p1) == beforeSecond + 12000,
                "re-estimating under the same model keeps the previous worst values; the delta is the added grid");
            var prevMaxima = ViewpointEstimator.PrevMaximaOf(set.points);
            Check(prevMaxima.has && prevMaxima.tris == beforeSecond, "set previous maxima come from the kept snapshots");
            var setDelta = ViewpointEstimator.SetMaximaDelta(set.points);
            Check(setDelta.has && setDelta.deltaTris == 12000 && setDelta.prevTris == beforeSecond && setDelta.nowTris == beforeSecond + 12000,
                "set maxima delta after adding a grid is the added grid's triangles over the comparable point");
            p1.ClearEstimate();
            Check(!p1.hasPrev, "clearing an estimate also clears its comparison snapshot");
            ViewpointEstimator.Estimate(set, new List<Viewpoint> { p1 }, true, null, ViveProBudgets());
            // Cancel with walls on, at the first point: nothing changes.
            var beforeAt = set.estimatedAt;
            var beforeTris = p1.Worst.tris;
            bool ok = ViewpointEstimator.Estimate(set, set.points, true, (n, s) => true, ViveProBudgets());
            Check(!ok && set.estimatedAt == beforeAt && p1.Worst.tris == beforeTris,
                "cancelling an estimate with walls on keeps the previous estimate and writes nothing new");
            UnityEngine.Object.DestroyImmediate(set);
        }

        static void Diagnostics31()
        {
            NewScene("Viewpoints31-Diag");
            var source = MeshObject("Heavy", AuditTestAssets.Grid12k, Vector3.zero, AuditTestAssets.Plain);
            var prefabPath = AuditTestAssets.Root + "/DiagProp.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(source, prefabPath);
            UnityEngine.Object.DestroyImmediate(source);
            for (int i = 0; i < 12; i++)
            {
                var copy = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                copy.name = "Copy" + i;
                copy.transform.position = new Vector3(-3f + i * 0.6f, 1.7f, 10f);
                copy.transform.localScale = Vector3.one * 0.5f;
            }
            // Fixes F5: the competing caster stands inside the viewpoints' frustums, lit by a shadow-casting sun.
            var caster = Box("Caster", new Vector3(2f, 1.7f, 10f), new Vector3(0.2f, 0.2f, 0.2f), AuditTestAssets.Plain, false);
            caster.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.lightmapBakeType = LightmapBakeType.Realtime;
            sun.shadows = LightShadows.Soft;
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = ViewpointSet.Load(new[] { EditorSceneManager.GetActiveScene().path });
            for (int i = 0; i < 12; i++)
            {
                var pt = set.AddManual(new Vector3(-4f + i, 1.7f, 0f), 0f);
                pt.dirMode = ViewDirectionMode.Own;
            }
            Check(ViewpointEstimator.Estimate(set, set.points, false, null, ViveProBudgets()), "culprit scene estimates");
            var culprits = ViewpointEstimator.GlobalCulprits(set, ViveProBudgets(), false);
            var top = culprits.FirstOrDefault();
            log.AppendLine("info: culprits " + string.Join(" | ", culprits.Take(3).Select(z => z.label + " vp=" + z.viewpoints + " copies=" + z.copies + " tris=" + z.tris + " save=" + z.savingTris).ToArray()));
            Check(top != null && top.key == prefabPath && top.viewpoints == 12, "one prefab in 12 viewpoints is one top culprit row with 12 viewpoints");
            var reco = ViewpointEstimator.Recommendations(culprits);
            Check(reco.Count > 0 && reco[0].key == prefabPath && reco[0].savingTris > 0,
                "the no-LOD prefab tops the recommendations with an approximate triangles saving");
            var casterCulprit = culprits.FirstOrDefault(z => z.objects.Contains(caster));
            log.AppendLine("info: caster culprit " + (casterCulprit == null ? "missing" : "shadowDC=" + casterCulprit.shadowDrawCalls + " saveDC=" + casterCulprit.savingDrawCalls + " marks=" + string.Join(",", casterCulprit.marks.ToArray())));
            Check(casterCulprit != null && casterCulprit.savingDrawCalls > 0 && reco.Contains(casterCulprit),
                "the small caster inside the frustums is ranked with a real shadow-pass saving, below the prefab");
            Check(!ReferenceEquals(reco[0], casterCulprit), "recommendations sort the no-LOD prefab above the single caster");
            UnityEngine.Object.DestroyImmediate(set);
        }

        static void Survey31()
        {
            var path = NewScene("Viewpoints31-Survey");
            var floor = Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(20f, 0.2f, 20f), AuditTestAssets.Plain, false);
            GameObjectUtility.SetStaticEditorFlags(floor, StaticEditorFlags.NavigationStatic);
            UnityEditor.AI.NavMeshBuilder.BuildNavMesh();
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var survey = ViewpointPlacer.Look();
            var settings = new PlacementSettings { navMesh = true, teleports = false, cameras = false, rays = false, step = 4f };
            float stepA, stepB, stepC;
            var plain = ViewpointPlacer.Place(settings, out stepA);
            var cached = ViewpointPlacer.Place(settings, null, out stepB, survey, false);
            Check(cached.Count == plain.Count, "placing from a cached survey gives the same viewpoints as a fresh placement");
            var preview4 = ViewpointPlacer.Place(settings, null, out stepC, survey, true);
            settings.step = 10f;
            float stepD;
            var preview10 = ViewpointPlacer.Place(settings, null, out stepD, survey, true);
            Check(preview4.Count >= preview10.Count && preview10.Count > 0, "the preview count follows the step slider from the cached survey");

            // Fixes F10: on a rays-only floor the cached preview counts the same nodes as the real placement.
            NewScene("Viewpoints31-SurveyRays");
            Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(20f, 0.2f, 20f), AuditTestAssets.Plain, true);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var raySurvey = ViewpointPlacer.Look();
            var raySettings = new PlacementSettings { navMesh = false, teleports = false, cameras = false, rays = true, step = 4f };
            float realStep, previewStep;
            var real = ViewpointPlacer.Place(raySettings, null, out realStep, raySurvey, false);
            var preview = ViewpointPlacer.Place(raySettings, null, out previewStep, raySurvey, true);
            Check(preview.Count == real.Count, "rays preview from cached raycasts matches the real placement count (" + preview.Count + " vs " + real.Count + ")");
        }

        static void Atomic31()
        {
            var path = NewScene("Viewpoints31-Atomic");
            var file = ViewpointSet.FileFor(new[] { path });
            var set = ViewpointSet.Load(new[] { path });
            set.AddManual(new Vector3(0f, 1.7f, 0f), 10f);
            set.Save();
            var whole = File.ReadAllText(file);
            Check(whole.Contains("\"points\"") && whole.Contains("old") == false, "an atomic save writes the whole file");
            Directory.CreateDirectory(file + ".tmp");
            set.Save();
            Check(File.ReadAllText(file) == whole, "an interrupted save (tmp blocked) leaves the previous whole file in place");
            Directory.Delete(file + ".tmp");
            File.WriteAllText(file, "{broken json");
            var broken = ViewpointSet.Load(new[] { path });
            Check(broken.loadBroken, "a broken viewpoint file is reported on load");
            broken.Save();
            var folder = Path.GetDirectoryName(file);
            var backups = Directory.GetFiles(folder, Path.GetFileName(file) + ".broken-*");
            Check(backups.Length >= 1 && File.ReadAllText(backups[0]).Contains("broken json"), "the broken file is backed up before the next save overwrites it");
            var reloaded = ViewpointSet.Load(new[] { path });
            Check(!reloaded.loadBroken, "the file written after the backup reads cleanly");
            UnityEngine.Object.DestroyImmediate(set);
            UnityEngine.Object.DestroyImmediate(broken);
            UnityEngine.Object.DestroyImmediate(reloaded);
            foreach (var backup in backups) File.Delete(backup);
        }

        static void Cli31()
        {
            var path = NewScene("Viewpoints31-Cli");
            var floor = Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(20f, 0.2f, 20f), AuditTestAssets.Plain, false);
            GameObjectUtility.SetStaticEditorFlags(floor, StaticEditorFlags.NavigationStatic);
            UnityEditor.AI.NavMeshBuilder.BuildNavMesh();
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            DeleteViewpointFile(path);
            var preset = ViewpointSet.Load(new[] { path });
            preset.placement.step = 7f;
            preset.placement.eyeHeight = 2.2f;
            preset.placement.navMesh = true;
            preset.placement.teleports = false;
            preset.placement.cameras = false;
            preset.placement.rays = false;
            preset.Save();
            UnityEngine.Object.DestroyImmediate(preset);
            var report = Path.Combine(ReportDir, "cli-31.json");
            int code = ReportExporter.RunWithArgs(new[] { "Unity.exe", "-auditScene", path, "-auditReport", report, "-auditViewpoints" });
            var dto = JsonUtility.FromJson<ReportExporter.ReportDto>(File.ReadAllText(report));
            log.AppendLine("info: cli frame " + (dto.hasFrame ? dto.frame.trisViewpoint + "/" + dto.frame.drawCallsViewpoint : "none") + ", viewpoints " + dto.viewpoints.points.Length);
            Check(code == 0 && dto.hasFrame && dto.frame.trisViewpoint.Length > 0 && dto.viewpoints.points.Length > 0,
                "CLI places viewpoints before the audit: the same report's frame names a placed viewpoint");
            var again = ViewpointSet.Load(new[] { path });
            Check(Math.Abs(again.placement.step - 7f) < 0.001f && Math.Abs(again.placement.eyeHeight - 2.2f) < 0.001f && !again.placement.teleports && !again.placement.rays,
                "CLI keeps the saved placement settings (step, eye height, sources)");
            UnityEngine.Object.DestroyImmediate(again);
            var folderReport = Path.Combine(ReportDir, "cli-31-folder.json");
            int folderCode = ReportExporter.RunWithArgs(new[] { "Unity.exe", "-auditFolder", AuditTestAssets.Root, "-auditReport", folderReport, "-auditViewpoints" });
            Check(folderCode == 0, "a folder check with -auditViewpoints warns in English and still reports");
        }

        static void Near31()
        {
            NewScene("Viewpoints31-Near");
            // A transparent pane whose bounds contain the eye touches the near plane: the whole screen counts.
            Box("Glass", new Vector3(0f, 1.7f, 0f), new Vector3(2f, 2f, 0.5f), AuditTestAssets.Fade, false);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = Estimated(new Vector3(0f, 1.7f, 0f));
            var p = set.points[0];
            log.AppendLine("info: near-touching transparent forward " + p.directions[0].transparentPercent + " %");
            Check(p.directions[0].transparentPercent >= 100f, "transparent bounds containing the eye count as the whole screen");
            UnityEngine.Object.DestroyImmediate(set);
        }

        static void Clean31()
        {
            NewScene("Viewpoints31-Clean");
            Box("Seen", new Vector3(0f, 1.7f, 5f), Vector3.one, AuditTestAssets.Plain, false);
            var off = Box("Off", new Vector3(0f, 1.7f, 8f), Vector3.one, AuditTestAssets.Plain, false);
            off.GetComponent<Renderer>().enabled = false;
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = Estimated(new Vector3(0f, 1.7f, 0f));
            var diag = ViewpointEstimator.Diagnostics(set.points[0], 0, ViveProBudgets(), false);
            log.AppendLine("info: clean diag counted=" + diag.countedItems + " frustum=" + diag.exclFrustum + " inactive=" + diag.exclInactive + " inactiveBounds=" + diag.BoundsOf("inactive").Count);
            Check(diag.countedItems == 1 && diag.exclFrustum == 0 && diag.exclLod == 0 && diag.exclLayer == 0 && diag.exclWalls == 0,
                "a direction that excludes nothing (per-direction reasons) is reachable and says so");
            Check(diag.exclInactive == 1 && diag.BoundsOf("inactive").Count == 1 && diag.Of("inactive").Contains(off),
                "the disabled renderer is counted inactive with its bounds, so the highlight has something to draw");
            UnityEngine.Object.DestroyImmediate(set);
        }

        static void Report31()
        {
            NewScene("Viewpoints31-Report");
            Box("Seen", new Vector3(0f, 1.7f, 5f), Vector3.one, AuditTestAssets.Plain, false);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = ViewpointSet.Load(new[] { EditorSceneManager.GetActiveScene().path });
            var p = set.AddManual(new Vector3(0f, 1.7f, 0f), 0f);
            p.directions = new List<ViewDirection> { new ViewDirection { yaw = 0f, tris = 12, drawCalls = 1 } };
            p.worst = 0;
            set.estimatedAt = DateTime.Now.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            var audit = SceneAuditor.RunFullAudit(ViveProBudgets(), false);
            var raw = ReportExporter.ToJson(audit, null, set);
            log.AppendLine("info: report without diagnostics contains diagnostics field: " + raw.Contains("\"diagnostics\""));
            Check(!raw.Contains("\"diagnostics\"") && !raw.Contains("\"previous\""),
                "without diagnostics or a previous estimate the JSON fields are absent, not zero-filled");
            var dto = JsonUtility.FromJson<ReportExporter.ReportDto>(raw);
            Check(dto.viewpoints.points.Length == 1 && !dto.viewpoints.points[0].hasDiagnostics && !dto.viewpoints.points[0].hasPrevious,
                "the report flags stay false while the blocks are absent");
            UnityEngine.Object.DestroyImmediate(set);
        }

        static void AllOutside31()
        {
            var path = NewScene("Viewpoints31-AllOutside");
            MeshObject("Grid", AuditTestAssets.Grid12k, new Vector3(0f, 1.7f, 15f), AuditTestAssets.Plain);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = ViewpointSet.Load(new[] { path });
            set.AddManual(new Vector3(0f, 1.7f, 10f), 0f);
            set.zone.Add(new ZoneRect { center = new Vector3(0f, 0f, 0f), size = new Vector2(4f, 4f), height = 3f });
            set.placement.onlyZone = true;
            Check(ViewpointEstimator.Estimate(set, set.points, false, null, ViveProBudgets()), "all-outside scene estimates");
            set.Save();
            UnityEngine.Object.DestroyImmediate(set);
            var result = SceneAuditor.RunFullAudit(ViveProBudgets(), false);
            Check(result != null && result.frame != null && result.frame.points == 0 && result.frame.excludedZone == 1,
                "with every viewpoint outside the zone the frame keeps the excluded count instead of vanishing");
            Check(result != null && result.issues.Any(i => i.checkId == "FRAME_OUTSIDE_ZONE") && !result.issues.Any(i => i.checkId == "FRAME_NO_VIEWPOINTS"),
                "all-outside reports FRAME_OUTSIDE_ZONE, not the no-viewpoints issue");
        }

        static int CountOccurrences(string text, string needle)
        {
            int n = 0, i = 0;
            while ((i = text.IndexOf(needle, i, StringComparison.Ordinal)) >= 0) { n++; i += needle.Length; }
            return n;
        }

        static void Mixed31()
        {
            NewScene("Viewpoints31-Mixed");
            Box("Seen", new Vector3(0f, 1.7f, 5f), Vector3.one, AuditTestAssets.Plain, false);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            var set = ViewpointSet.Load(new[] { EditorSceneManager.GetActiveScene().path });
            var real = set.AddManual(new Vector3(0f, 1.7f, 0f), 0f);
            Check(ViewpointEstimator.Estimate(set, set.points, false, null, ViveProBudgets()), "mixed scene estimates the real point");
            // Points before and after the estimated one carry hand-set directions without diagnostics (old-file style).
            var before = set.AddManual(new Vector3(1f, 1.7f, 0f), 0f);
            before.directions = new List<ViewDirection> { new ViewDirection { yaw = 0f, tris = 5, drawCalls = 1 } };
            before.worst = 0;
            set.points.Remove(before);
            set.points.Insert(0, before);
            var after = set.AddManual(new Vector3(-1f, 1.7f, 0f), 0f);
            after.directions = new List<ViewDirection> { new ViewDirection { yaw = 90f, tris = 7, drawCalls = 2 } };
            after.worst = 0;
            var audit = SceneAuditor.RunFullAudit(ViveProBudgets(), false);
            var raw = ReportExporter.ToJson(audit, null, set);
            int diagBlocks = CountOccurrences(raw, "\"diagnostics\"");
            int prevBlocks = CountOccurrences(raw, "\"previous\"");
            log.AppendLine("info: mixed report diagnostics blocks=" + diagBlocks + ", previous blocks=" + prevBlocks);
            Check(diagBlocks == 1 && prevBlocks == 0,
                "mixed points: only the estimated point keeps its diagnostics block, neighbours lose theirs (no 240-char heuristic)");
            var dto = JsonUtility.FromJson<ReportExporter.ReportDto>(raw);
            Check(dto.viewpoints.points.Length == 3 && !dto.viewpoints.points[0].hasDiagnostics && dto.viewpoints.points[1].hasDiagnostics && !dto.viewpoints.points[2].hasDiagnostics,
                "mixed points parse back with per-point diagnostics flags in order");
            Check(dto.viewpoints.points[1].diagnostics.counted >= 1, "the kept diagnostics block belongs to the estimated point");
            UnityEngine.Object.DestroyImmediate(set);
        }

        // ---- helpers ----

        static Type FindType(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(fullName);
                if (type != null) return type;
            }
            return null;
        }

        static string NewScene(string name)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var path = SceneDir + "/" + name + ".unity";
            Directory.CreateDirectory(SceneDir);
            EditorSceneManager.SaveScene(scene, path);
            DeleteViewpointFile(path);
            return path;
        }

        static void DeleteViewpointFile(string scenePath)
        {
            var file = ViewpointSet.FileFor(new[] { scenePath });
            if (File.Exists(file)) File.Delete(file);
        }

        static GameObject Box(string name, Vector3 position, Vector3 size, Material material, bool collider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = position;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            if (!collider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static GameObject MeshObject(string name, Mesh mesh, Vector3 position, Material material)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        // One manual viewpoint at the eye looking along +Z, estimated.
        static ViewpointSet Estimated(Vector3 eye, bool walls = false)
        {
            var set = ViewpointSet.Load(new[] { EditorSceneManager.GetActiveScene().path });
            set.points.Clear();
            var p = set.AddManual(eye, 0f);
            p.hasYaw = false;
            // The shares below are measured in the frustum of the Vive Pro.
            ViewpointEstimator.Estimate(set, set.points, walls, null, ViveProBudgets());
            return set;
        }
    }
}
