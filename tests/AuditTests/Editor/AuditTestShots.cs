using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityTools.SceneOptimization;

namespace AuditTestsEditor
{
    // Opens the auditor window in the normal (not batch) editor for a screenshot taken from outside by
    // scripts\window-shot.ps1 (PrintWindow). The window stays open until <out>.done appears; then it closes:
    // an editor started for one shot quits, the test server stays open for the next command.
    //   Unity.exe -projectPath <test project> -executeMethod AuditTestsEditor.AuditTestShots.Shot
    //     -shotOut E:/.../window.png [-shotLang ru|en] [-shotTab <tab index>] [-shotEmpty] [-shotSkin light|dark] [-shotExpand critical|all]
    //     [-shotWidth <px>] [-shotViewpoints [-shotTour headset|noheadset] | -shotViewpointsEmpty]
    //     [-shotLight atlases|objects|lights|probes|reflections|shadows] [-shotScope build|folder|selection] [-shotGain on|off] [-shotCopies] [-shotHeavy tris|dc|tex]
    //     [-shotHelp <checkId>] [-shotStart] [-shotBars] [-shotRecheck] [-shotDropped] [-shotPoint] [-shotAdvice [shader]] [-shotZone] [-shotZonePanel]
    public static class AuditTestShots
    {
        static AuditorWindow window;
        static int frames;
        static string output;
        static double started;
        static int originalSkin = -1;

        public static void Shot()
        {
            output = Arg("-shotOut") ?? @"E:\dev_personal\unity-tools-scratch\reports\shots\window.png";
            originalSkin = -1;
            File.Delete(output + ".ready");
            File.Delete(output + ".done");
            AuditTestAssets.Prepare();
            AuditTestSettings.ApplyBaseline();
            AuditTestScene.Build("base");
            Strings.Current = Arg("-shotLang") == "en" ? Lang.En : Lang.Ru;

            // The skin is a per-user editor preference: switch only for the shot and restore before exit.
            var skin = Arg("-shotSkin");
            if (skin != null && (skin == "light") == EditorGUIUtility.isProSkin)
            {
                originalSkin = EditorGUIUtility.isProSkin ? 1 : 0;
                SwitchSkin();
            }

            // The run kept by the window of the previous shot would show up in this one.
            typeof(AuditorWindow).GetField("kept", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null);
            window = ScriptableObject.CreateInstance<AuditorWindow>();
            window.titleContent = new GUIContent(Strings.Get("ui.title"));
            window.ShowUtility();
            var width = Arg("-shotWidth");
            var height = Arg("-shotHeight");
            window.position = new Rect(80, 80, width != null ? int.Parse(width) : 760, height != null ? int.Parse(height) : 860);
            if (HasArg("-shotHistory")) SeedHistory();
            if (HasArg("-shotCopies")) AuditTestViewpoints.BuildCopiesScene();
            if (HasArg("-shotScope")) SetScope(Arg("-shotScope"));
            if (HasArg("-shotGain"))
            {
                AuditTestViewpoints.BuildGainScene();
                originalByGain = GetByGain();
                SetByGain(Arg("-shotGain") != "off");
            }
            // Low thresholds for the gain scene: triangles yellow, draw calls green, texture memory red.
            if (HasArg("-shotBars"))
                SetField("budgets", new VRBudgets { sceneTrisWarning = 20000, sceneTrisCritical = 60000, drawCallsWarning = 30, drawCallsCritical = 60,
                    textureMemoryWarningMB = 5, textureMemoryCriticalMB = 8 });
            // One viewpoint in the middle of the scenes of the shot: the frame bars have a worst viewpoint (2.8.0).
            if (HasArg("-shotPoint"))
            {
                var set = ViewpointSet.Load(ViewpointSet.LoadedScenePaths());
                set.points.Clear();
                set.AddManual(new Vector3(0f, 1.7f, 0f), 0f).hasYaw = false;
                set.Save();
                UnityEngine.Object.DestroyImmediate(set);
            }
            // Specific rows (2.9.0): simple Standard materials, textures without trilinear filtering and a shader of many
            // variants; only the Info rows are shown.
            if (HasArg("-shotAdvice"))
            {
                AuditTestViewpoints.BuildAdviceScene();
                var show = (bool[])typeof(AuditorWindow).GetField("show", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);
                show[(int)Severity.Critical] = false;
                show[(int)Severity.Warning] = false;
                show[(int)Severity.Info] = true;
            }
            if (!HasArg("-shotEmpty")) Invoke("Run");
            if (HasArg("-shotAutoOptimize"))
            {
                Invoke("RunOptimizeAnalysis");
                var preview = Resources.FindObjectsOfTypeAll<AutoOptimizeWindow>().FirstOrDefault();
                if (preview != null) preview.position = new Rect(100, 100, 560, 720);
            }
            if (HasArg("-shotAdvice"))
            {
                // Only the groups of the specific rows are open; "-shotAdvice shader" opens the shader one alone, last in the list.
                bool shader = Arg("-shotAdvice") == "shader";
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var open = (System.Collections.Generic.Dictionary<string, bool>)typeof(AuditorWindow).GetField("expanded", flags).GetValue(window);
                var groups = (System.Collections.Generic.List<IssueGroup>)typeof(AuditorWindow).GetField("groups", flags).GetValue(window);
                foreach (var g in groups)
                    open[g.key] = g.checkId == "SHADER_VARIANTS" || !shader && (g.checkId == "MAT_SIMPLE_STANDARD" || g.checkId == "TEX_NOT_TRILINEAR");
            }
            if (HasArg("-shotCopies")) Invoke("CopiesForShot", "ANIM_ALWAYS_ANIMATE");
            if (HasArg("-shotHeavy"))
            {
                AuditTestViewpoints.BuildHousesScene();
                Invoke("HeavyForShot", Arg("-shotHeavy") ?? "tris");
            }
            if (HasArg("-shotViewpointsEmpty"))
            {
                var file = ViewpointSet.FileFor(ViewpointSet.LoadedScenePaths());
                if (File.Exists(file)) File.Delete(file);
            }
            if (HasArg("-shotViewpoints")) Invoke("ViewpointsForShot");
            if (HasArg("-shotAutoHeat"))
            {
                Invoke("ViewpointsForShot");
                SetField("tab", 1);
                window.position = new Rect(1050, 80, 560, 860);
            }
            if (HasArg("-shotZone")) Invoke("ZoneForShot");
            if (HasArg("-shotZonePanel")) { Invoke("ZoneForShot"); SetField("tab", 1); }
            if (HasArg("-shotTour")) Invoke("TourForShot", Arg("-shotTour") != "noheadset");
            if (HasArg("-shotLight"))
            {
                if (Arg("-shotLight") == "reflections") AuditTestViewpoints.BuildReflectionsScene();
                else AuditTestViewpoints.BuildLightScene();
                Invoke("LightForShot", Arg("-shotLight") ?? "atlases");
            }
            var expand = Arg("-shotExpand");
            if (!string.IsNullOrEmpty(expand)) Invoke("ExpandForShot", expand);
            var tab = Arg("-shotTab");
            if (tab != null) SetField("tab", int.Parse(tab));
            if (HasArg("-shotScan"))
            {
                SetField("lmOnlyProblems", false);
                Invoke("ScanLightmapUvs");
            }
            if (HasArg("-shotPick")) Invoke("PickForShot");
            if (HasArg("-shotRecheck")) Invoke("RecheckForShot");
            if (HasArg("-shotDropped"))
            {
                SetField("hadRun", true);
                SetField("keptScope", ScopeKind.BuildScenes);
                SetField("keptScenes", 6);
                SetField("keptTime", "14:32");
                SetField("dropped", true);
            }
            if (HasArg("-shotFixConfirm"))
            {
                var res = typeof(AuditorWindow).GetField("result", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window) as AuditResult;
                if (res != null)
                {
                    var items = res.issues.FindAll(i => i.AutoFixable && !i.accepted);
                    if (items.Count > 14) items = items.GetRange(0, 14);
                    FixConfirmWindow.Show(items, null);
                    var fc = Resources.FindObjectsOfTypeAll<FixConfirmWindow>().FirstOrDefault();
                    if (fc != null) fc.position = new Rect(100, 100, 560, 460);
                }
            }
            if (HasArg("-shotHelp")) Invoke("HelpForShot", Arg("-shotHelp"));
            if (HasArg("-shotStart")) Invoke("ShowStart");
            if (HasArg("-shotHistory")) SetField("histFixedOpen", true);
            if (HasArg("-shotTrendsOpen"))
            {
                SetField("histTrendsTouched", true);
                SetField("histTrendsOpen", true);
                // Slight scroll so the last trend (texture memory) is fully in frame at 460 px;
                // the list continuing below is normal scrolling, not a defect.
                SetField("pageScroll", new Vector2(0f, 80f));
            }
            frames = 0;
            started = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
        }

        // Made-up weeks of work before today's run, so the History tab has a trend to show.
        static void SeedHistory()
        {
            var result = SceneAuditor.RunFullAudit(new VRBudgets(), false);
            var history = new AuditHistory { scenes = result.scenePaths };
            var notes = new[] { "", "LOD on houses", "Texture atlas for props", "Baked lights, fewer shadow casters" };
            var start = DateTime.Now.Date.AddDays(-28).AddHours(11);
            for (int week = 0; week < notes.Length; week++)
            {
                var time = start.AddDays(7 * week);
                var p = AuditHistory.PointOf(result, null, null, notes[week], time);
                int extra = (notes.Length - week) * 3;
                p.critical += extra / 2;
                p.warning += extra * 2;
                p.sceneTris += (long)(extra * 90000);
                p.drawCalls += extra * 40;
                p.textureMemoryMB += extra * 35;
                for (int i = 0; i < extra; i++) p.problems.Add("W|MESH_NO_LOD|Demo: Town/House_" + (i + 1).ToString("00"));
                var noLod = p.checks.FirstOrDefault(c => c.checkId == "MESH_NO_LOD");
                if (noLod == null) p.checks.Add(noLod = new CheckCount { checkId = "MESH_NO_LOD" });
                noLod.count += extra;
                history.Add(p);
            }
            history.Save(AuditHistory.FileFor(result.scenePaths));
        }

        static void Tick()
        {
            frames++;
            window.Repaint();
            var previewWindow = HasArg("-shotAutoOptimize")
                ? Resources.FindObjectsOfTypeAll<AutoOptimizeWindow>().FirstOrDefault() : null;
            if (previewWindow != null) previewWindow.Repaint();
            var fixWindow = HasArg("-shotFixConfirm")
                ? Resources.FindObjectsOfTypeAll<FixConfirmWindow>().FirstOrDefault() : null;
            if (fixWindow != null) fixWindow.Repaint();
            if (frames == 12 && HasArg("-shotAutoHeat"))
            {
                // Park the Scene view over the placed viewpoints so the heat spheres are in frame.
                var look = typeof(AuditorWindow).GetMethod("LookFrom", BindingFlags.Static | BindingFlags.NonPublic, null,
                    new[] { typeof(Vector3), typeof(float), typeof(float) }, null);
                if (look != null) look.Invoke(null, new object[] { new Vector3(34f, 24f, -34f), -45f, 28f });
                SceneView.RepaintAll();
            }
            if (frames == 12 && HasArg("-shotZonePanel"))
            {
                // Turn the shot zone by 45° (its width/length are its own axes), open zone editing and frame it:
                // the panel in the Scene view corner is what the shot captures, through the main editor window.
                var setField = typeof(AuditorWindow).GetField("vpSet", BindingFlags.Instance | BindingFlags.NonPublic);
                var set = setField != null ? setField.GetValue(window) as ViewpointSet : null;
                if (set != null && set.zone.Count > 0)
                {
                    set.zone[0].yaw = 45f;
                    set.Save();
                    SetField("tab", 1);
                    Invoke("EditZone", true, null);
                    var view = SceneView.lastActiveSceneView;
                    if (view != null)
                    {
                        view.pivot = set.zone[0].center + Vector3.up * 1f;
                        view.rotation = Quaternion.Euler(50f, -45f, 0f);
                        view.size = 30f;
                        view.Repaint();
                    }
                }
                SceneView.RepaintAll();
            }
            if (frames == 40) File.WriteAllText(output + ".ready",
                HasArg("-shotAutoHeat") || HasArg("-shotZonePanel") ? "TestProject2019" :
                fixWindow != null ? Strings.Get("ui.fix.title") :
                previewWindow != null ? Strings.Get("ui.auto.title") : Strings.Get("ui.title"));
            bool done = File.Exists(output + ".done");
            if (frames < 40 || (!done && EditorApplication.timeSinceStartup - started < 120)) return;
            EditorApplication.update -= Tick;
            if (originalSkin >= 0 && (originalSkin == 1) != EditorGUIUtility.isProSkin) SwitchSkin();
            // "By gain" and the scope are per-user editor preferences too.
            if (originalByGain.HasValue)
            {
                SetByGain(originalByGain.Value);
                originalByGain = null;
            }
            if (originalScope >= 0)
            {
                AuditScope.Kind = (ScopeKind)originalScope;
                AuditScope.Folder = originalFolder;
                originalScope = -1;
            }
            if (fixWindow != null) fixWindow.Close();
            if (previewWindow != null) previewWindow.Close();
            // The test server keeps the editor open for the next shot.
            if (window != null) window.Close();
            AuditTestServer.Exit(0);
        }

        static bool? originalByGain;

        static bool GetByGain()
        {
            var p = typeof(AuditorWindow).GetProperty("ByGain", BindingFlags.Static | BindingFlags.NonPublic);
            return p != null && (bool)p.GetValue(null, null);
        }

        static void SetByGain(bool on)
        {
            var p = typeof(AuditorWindow).GetProperty("ByGain", BindingFlags.Static | BindingFlags.NonPublic);
            if (p != null) p.SetValue(null, on, null);
        }

        static int originalScope = -1;
        static string originalFolder = "";

        // The data of a scope and the scope itself, for the shot only.
        static void SetScope(string scope)
        {
            originalScope = (int)AuditScope.Kind;
            originalFolder = AuditScope.Folder;
            switch (scope)
            {
                case "build":
                    var paths = AuditTestViewpoints.BuildScopeScenes();
                    EditorSceneManager.OpenScene(paths[0], OpenSceneMode.Single);
                    AuditScope.Kind = ScopeKind.BuildScenes;
                    break;
                case "folder":
                    AuditTestViewpoints.BuildScopeFolder();
                    AuditScope.Folder = AuditTestViewpoints.ScopeFolder;
                    AuditScope.Kind = ScopeKind.Folder;
                    break;
                default:
                    Selection.activeGameObject = AuditTestViewpoints.BuildSelectionScene();
                    AuditScope.Kind = ScopeKind.Selection;
                    break;
            }
        }

        // Skin presets for the light shots (3.2.1): switch in a separate command first and let the editor
        // settle (the switch reloads), then shoot in the already-switched editor without a mid-shot switch.
        public static void SetDarkSkin()
        {
            if (!EditorGUIUtility.isProSkin) SwitchSkin();
        }

        public static void SetLightSkin()
        {
            if (EditorGUIUtility.isProSkin) SwitchSkin();
        }

        // Not public in 2019.4: called by reflection. The method is SwitchSkinAndRepaintAllViews there
        // (SwitchSkinAndRepaintAll is the newer name); the shot restores the original skin before exit.
        static void SwitchSkin()
        {
            var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var m = typeof(InternalEditorUtility).GetMethod("SwitchSkinAndRepaintAllViews", flags)
                    ?? typeof(InternalEditorUtility).GetMethod("SwitchSkinAndRepaintAll", flags);
            if (m != null) m.Invoke(null, null);
            else Debug.LogWarning("[AuditTests] cannot switch the editor skin");
        }

        static void Invoke(string method, params object[] args)
        {
            var m = typeof(AuditorWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null)
            {
                Debug.LogWarning("[AuditTests] AuditorWindow has no " + method);
                return;
            }
            m.Invoke(window, args);
        }

        static void SetField(string name, object value)
        {
            var f = typeof(AuditorWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (f != null) f.SetValue(window, value);
        }

        static bool HasArg(string name)
        {
            return Array.IndexOf(AuditTestServer.Args, name) >= 0;
        }

        static string Arg(string name)
        {
            var a = AuditTestServer.Args;
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }
    }
}
