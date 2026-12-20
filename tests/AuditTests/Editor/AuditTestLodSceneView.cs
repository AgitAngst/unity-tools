using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityTools.SceneOptimization;

namespace AuditTestsEditor
{
    // Task 5.1 in the real GUI editor (test project only, scripts\run-lod-sceneview.ps1): a SceneView is
    // parked near, then far, with repaints in between, and the LOD renderers' enabled/isVisible states are
    // recorded. Proven here on 2019.4: the SceneView switches isVisible, not enabled. The Edit Mode
    // estimate must therefore count active renderers the SceneView does not show (never filter by
    // isVisible), while an explicitly disabled renderer inside the chosen level stays excluded. Visible
    // editor only. Answers through the test server and never exits a user editor.
    public static class AuditTestLodSceneView
    {
        static readonly StringBuilder log = new StringBuilder();
        static int failures;
        static int stage;
        static int frames;
        static SceneView sceneView;
        static Renderer[] lodRenderers;
        static Vector3 groupAt;
        static Vector3 nearEye;
        static Vector3 farEye;
        static string nearStates = "";
        static string farStates = "";

        public static void Run()
        {
            if (!AuditTestServer.Serving)
            {
                // Outside the test server this entry point must do nothing: AuditTestServer.Exit would quit
                // the (user's) editor there. The GUI script only ever runs it in the test project server.
                Debug.LogError("[AuditTests] lod-sceneview needs the test server (-auditServer) in the test project.");
                return;
            }
            log.Length = 0;
            failures = 0;
            stage = 0;
            frames = 0;
            AuditTestAssets.Prepare();
            AuditTestSettings.ApplyBaseline();
            BuildScene();
            sceneView = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            sceneView.Show();
            EditorApplication.update += Tick;
        }

        static void Check(bool ok, string what)
        {
            log.AppendLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }

        static GameObject MeshObject(string name, Mesh mesh, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = AuditTestAssets.Plain;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static void BuildScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Lod");
            var l0 = MeshObject("L0", AuditTestAssets.Grid30k, Vector3.zero);
            var l1 = MeshObject("L1", AuditTestAssets.Grid12k, Vector3.zero);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "L2";
            cube.GetComponent<Renderer>().sharedMaterial = AuditTestAssets.Plain;
            cube.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            foreach (var go in new[] { l0, l1, cube }) go.transform.SetParent(root.transform, false);
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(new[]
            {
                new LOD(0.5f, new Renderer[] { l0.GetComponent<Renderer>() }),
                new LOD(0.2f, new Renderer[] { l1.GetComponent<Renderer>() }),
                new LOD(0.05f, new Renderer[] { cube.GetComponent<Renderer>() })
            });
            group.size = 2f;
            lodRenderers = group.GetLODs().Select(l => l.renderers[0]).ToArray();
            float bias = QualitySnapshot.Capture().lodBias;
            float tan = Mathf.Tan(VRBudgets.FindHeadset("VivePro").fieldOfView * 0.5f * Mathf.Deg2Rad);
            Func<float, float> distanceFor = height => group.size * bias / (height * 2f * tan);
            groupAt = new Vector3(0f, 1.7f, 14f);
            root.transform.position = groupAt - group.localReferencePoint;
            nearEye = groupAt + new Vector3(0f, 0f, -distanceFor(0.8f));
            farEye = groupAt + new Vector3(0f, 0f, -distanceFor(0.3f));
            var path = AuditTestAssets.Root + "/Scenes/Viewpoints-LodSceneView.unity";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            EditorSceneManager.SaveScene(scene, path);
            log.AppendLine("info: group at " + groupAt + ", near eye z " + nearEye.z.ToString("F2") + ", far eye z " + farEye.z.ToString("F2") + ", lodBias " + bias);
        }

        static void SetSceneCamera(Vector3 eye)
        {
            // The SceneView rebuilds its camera from pivot/rotation/size on every repaint (setting
            // camera.transform alone is overwritten), so park the pivot at the eye with a near-zero size:
            // the scene camera then stands at the eye looking along +Z.
            sceneView.pivot = eye;
            sceneView.rotation = Quaternion.identity;
            sceneView.size = 0.01f;
            var cam = sceneView.camera;
            if (cam != null) cam.transform.SetPositionAndRotation(eye, Quaternion.Euler(0f, 0f, 0f));
            sceneView.Repaint();
            SceneView.RepaintAll();
        }

        static string States()
        {
            var cam = sceneView.camera;
            var camInfo = cam != null ? "sceneCam " + cam.transform.position.ToString("F2") : "sceneCam none";
            return camInfo + " | " + string.Join(" | ", lodRenderers.Select((r, i) => "LOD" + i + " enabled=" + r.enabled + " isVisible=" + r.isVisible).ToArray());
        }

        static void Tick()
        {
            frames++;
            switch (stage)
            {
                case 0:
                    if (frames < 5) return;
                    SetSceneCamera(nearEye);
                    stage = 1;
                    frames = 0;
                    break;
                case 1:
                    if (frames < 40) return;
                    nearStates = States();
                    log.AppendLine("info: SceneView near (LOD0 expected): " + nearStates);
                    SetSceneCamera(farEye);
                    stage = 2;
                    frames = 0;
                    break;
                default:
                    if (frames < 40) return;
                    farStates = States();
                    log.AppendLine("info: SceneView far (LOD1 expected): " + farStates);
                    Finish();
                    break;
            }
        }

        static long TrisAt(Vector3 eye, out string diagSummary)
        {
            var scenePath = EditorSceneManager.GetActiveScene().path;
            var set = ViewpointSet.Load(new[] { scenePath });
            set.points.Clear();
            var p = set.AddManual(eye, 0f);
            p.hasYaw = false;
            var budgets = new VRBudgets();
            budgets.targetHeadset = "VivePro";
            ViewpointEstimator.Estimate(set, set.points, false, null, budgets);
            var diag = ViewpointEstimator.Diagnostics(p, 0, budgets, false, null);
            diagSummary = "inactive " + diag.exclInactive + ", counted " + diag.countedItems;
            long tris = p.directions[0].tris;
            UnityEngine.Object.DestroyImmediate(set);
            return tris;
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            bool switched = nearStates != farStates;
            log.AppendLine("info: SceneView near/far changed the LOD renderer states: " + switched);
            // The estimate is the contract (task 5.1): with the SceneView parked far, a near manual
            // viewpoint still counts LOD0 and a far one LOD1, and no LOD renderer is reported inactive
            // merely because the editor/SceneView switched it off.
            string diag;
            long nearTris = TrisAt(nearEye, out diag);
            log.AppendLine("info: estimate at near eye while SceneView is far: " + nearTris + " tris, diagnostics " + diag);
            Check(nearTris == 30000, "estimate at the near viewpoint counts the active LOD0 (30 000 tris) although the far SceneView does not show it: isVisible never filters");
            Check(diag.Contains("inactive 0"), "active LOD renderers are not diagnosed inactive merely for being invisible in the SceneView (" + diag + ")");
            long farTris = TrisAt(farEye, out diag);
            log.AppendLine("info: estimate at far eye: " + farTris + " tris, diagnostics " + diag);
            Check(farTris == 12000, "estimate at the far viewpoint counts LOD1 (12 000 tris)");
            // The other half of the standard active filter: explicitly disabled inside the chosen level.
            lodRenderers[1].enabled = false;
            long disabledTris = TrisAt(farEye, out diag);
            log.AppendLine("info: estimate at far eye with LOD1 explicitly disabled: " + disabledTris + " tris, diagnostics " + diag);
            Check(disabledTris == 0 && diag.Contains("inactive 1"),
                "an explicitly disabled renderer inside the chosen LOD1 level is not counted and is diagnosed inactive (1)");
            lodRenderers[1].enabled = true;
            Check(switched, "the real SceneView near/far move actually changed the visible/enabled LOD states (see info lines)");
            Check(!EditorApplication.isPlaying, "no Play Mode was involved");
            var text = "lod-sceneview: " + (failures == 0 ? "OK" : failures + " FAILED") + "\n" + log;
            var dir = @"E:\dev_personal\unity-tools-scratch\reports\audit-tests";
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "lod-sceneview.txt"), text, new UTF8Encoding(false));
            Debug.Log("[AuditTests] lod-sceneview: " + (failures == 0 ? "OK" : failures + " FAILED"));
            AuditTestServer.Exit(failures == 0 ? 0 : 1);
        }
    }
}
