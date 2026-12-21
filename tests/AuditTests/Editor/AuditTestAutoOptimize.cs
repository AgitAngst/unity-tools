using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityTools.SceneOptimization;

namespace AuditTestsEditor
{
    // Automatic scene optimization (3.2.0): profiles, queue totals, the ten operations and the
    // isolated copy with rollback, stale-plan and collision protection.
    public static partial class AuditTestViewpoints
    {
        public static void RunAutoOptimize()
        {
            Run("auto-optimize", AutoOptimizeAll);
        }

        static string FileHash(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static AutoOp OpOf(AutoOptimizeSession s, AutoOpKind kind, string titleContains)
        {
            return s.ops.FirstOrDefault(o => o.kind == kind &&
                (titleContains == null || string.Join(" ", o.titleArgs.Select(a => a.ToString()).ToArray()).IndexOf(titleContains, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        static bool OpTargets(AutoOp op, string path)
        {
            return op != null && op.objectKeys.Any(k => k.EndsWith("|" + path));
        }

        static void AutoOptimizeAll()
        {
            // Dirty/untitled refusal (review P2.6/P3.14).
            var untitled = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Check(AutoOptimizer.RefusalKey(new List<Scene> { untitled }) == "ui.auto.dirty", "untitled scene refused");
            EditorSceneManager.MarkSceneDirty(untitled);
            Check(AutoOptimizer.RefusalKey(new List<Scene> { untitled }) == "ui.auto.dirty", "dirty scene refused");
            PureAuto();
            var scenePath = AutoScene();
            var budgets = new VRBudgets();
            string budgetsBefore = JsonUtility.ToJson(budgets, true);

            var set = AutoSet(scenePath);
            var scenes = new List<Scene> { SceneManager.GetActiveScene() };
            var sessions = new Dictionary<AutoProfile, AutoOptimizeSession>();
            foreach (var profile in new[] { AutoProfile.Conservative, AutoProfile.Balanced, AutoProfile.Performance, AutoProfile.Custom })
            {
                var session = AutoOptimizer.Build(budgets, profile, scenes, set, AutoOptimizer.ProbeOcclusionBake());
                session.budgets = budgets;
                session.pointsFile = set.filePath;
                session.fingerprint = AutoOptimizer.SessionFingerprint(session);
                session.hotspots.AddRange(AutoOptimizer.Hotspots(set, budgets));
                sessions[profile] = session;
            }
            // Staleness by budgets file and by points file (review P2.6): the in-memory budgets
            // object is untouched, only the files on disk change.
            {
                var probeSession = sessions[AutoProfile.Balanced];
                string budgetsPath = VRBudgets.FilePath;
                bool budgetsExisted = File.Exists(budgetsPath);
                byte[] budgetsBytes = budgetsExisted ? File.ReadAllBytes(budgetsPath) : null;
                File.WriteAllText(budgetsPath, (budgetsExisted ? Encoding.UTF8.GetString(budgetsBytes) : "{}") + "\n");
                Check(AutoOptimizer.IsStale(probeSession), "budgets file edit on disk makes the plan stale");
                if (budgetsExisted) File.WriteAllBytes(budgetsPath, budgetsBytes);
                else File.Delete(budgetsPath);
                Check(!AutoOptimizer.IsStale(probeSession), "restored budgets file makes the plan fresh again");

                string pointsPath = probeSession.pointsFile;
                bool pointsExisted = File.Exists(pointsPath);
                byte[] pointsBytes = pointsExisted ? File.ReadAllBytes(pointsPath) : null;
                Directory.CreateDirectory(Path.GetDirectoryName(pointsPath));
                File.WriteAllText(pointsPath, "{}");
                Check(AutoOptimizer.IsStale(probeSession), "points file appearing/changing makes the plan stale");
                if (pointsExisted) File.WriteAllBytes(pointsPath, pointsBytes);
                else File.Delete(pointsPath);
                Check(!AutoOptimizer.IsStale(probeSession), "restored points file makes the plan fresh again");

                // Unsaved in-memory budget edits count, and a first equivalent save does not (7.3 follow-up 3).
                var plainBudgets = new VRBudgets();
                string budgetsPath2 = VRBudgets.FilePath;
                bool existed2 = File.Exists(budgetsPath2);
                byte[] savedBytes2 = existed2 ? File.ReadAllBytes(budgetsPath2) : null;
                if (existed2) File.Delete(budgetsPath2);
                string printNoFile = AutoOptimizer.ComputeFingerprint(plainBudgets, new string[0], null);
                File.WriteAllText(budgetsPath2, JsonUtility.ToJson(plainBudgets, true));
                string printAfterSave = AutoOptimizer.ComputeFingerprint(plainBudgets, new string[0], null);
                Check(printNoFile == printAfterSave, "first equivalent budgets save is not stale");
                var editedBudgets = new VRBudgets { drawCallsWarning = plainBudgets.drawCallsWarning + 777 };
                string printUnsavedEdit = AutoOptimizer.ComputeFingerprint(editedBudgets, new string[0], null);
                Check(printUnsavedEdit != printAfterSave, "unsaved in-memory budget edit is stale");
                if (existed2) File.WriteAllBytes(budgetsPath2, savedBytes2);
                else File.Delete(budgetsPath2);

                // Profile rebuild gate (7.3 follow-up 2): a stale snapshot cannot rebuild.
                Check(AutoOptimizer.CanRebuild(probeSession), "fresh snapshot may rebuild on profile change");
                byte[] sceneOrigBytes = File.ReadAllBytes(probeSession.originalScenes[0]);
                File.AppendAllText(probeSession.originalScenes[0], "\n# rebuild-gate\n");
                Check(!AutoOptimizer.CanRebuild(probeSession), "changed scene file blocks profile rebuild (new analysis required)");
                File.WriteAllBytes(probeSession.originalScenes[0], sceneOrigBytes);
                Check(AutoOptimizer.CanRebuild(probeSession), "restored scene file allows rebuild again");
            }
            log.AppendLine("info: occlusion probe = " + sessions[AutoProfile.Balanced].occlusionProbe);
            Check(JsonUtility.ToJson(budgets, true) == budgetsBefore, "no profile writes the saved budgets");

            var cons = sessions[AutoProfile.Conservative];
            var bal = sessions[AutoProfile.Balanced];
            var perf = sessions[AutoProfile.Performance];
            var custom = sessions[AutoProfile.Custom];
            Check(cons.ops.Count <= bal.ops.Count && bal.ops.Count <= perf.ops.Count,
                "queue grows conservative <= balanced <= performance (" + cons.ops.Count + "/" + bal.ops.Count + "/" + perf.ops.Count + ")");
            Check(AutoProfileSettings.Of(AutoProfile.Custom, budgets, set.shadows).textureCap == budgets.textureSizeWarning,
                "custom profile takes the saved thresholds as they are");
            Check(bal.hotspots.Count > 0 && bal.hotspots[0].causeKey == "ui.auto.cause.walls",
                "hot spot names the walls cause of the worst direction");

            // 4.1 shadows by distance, baked kept.
            Check(bal.ops.Any(o => o.kind == AutoOpKind.Shadows && OpTargets(o, "FarCaster")), "far caster proposed for shadow-off");
            Check(!bal.ops.Any(o => o.kind == AutoOpKind.Shadows && OpTargets(o, "NearCaster")), "near caster not proposed");
            Check(!bal.ops.Any(o => o.kind == AutoOpKind.Shadows && OpTargets(o, "FarBaked")), "baked far caster kept under keepBaked");

            // 4.2 LOD distances strictly decreasing.
            var lodDist = OpOf(bal, AutoOpKind.LodDistances, "LodFar");
            Check(lodDist != null && lodDist.newTransitions != null && lodDist.newTransitions.Length >= 2 &&
                  lodDist.newTransitions.Zip(lodDist.newTransitions.Skip(1), (a, b) => a > b).All(x => x),
                "LOD transitions proposed strictly decreasing");

            // 4.3 instancing + shader without support.
            Check(bal.ops.Any(o => o.kind == AutoOpKind.Instancing && o.assetPaths.Any(p => p.EndsWith("M_NoInst.mat"))),
                "instancing proposed for M_NoInst");
            Check(bal.skips.Any(s => s.kind == AutoOpKind.Instancing && s.reasonKey == "ui.auto.skip.shaderNoInstancing"),
                "shader without instancing skipped with reason");

            // 4.4 duplicate materials exact only.
            var dup = OpOf(bal, AutoOpKind.DuplicateMaterials, null);
            Check(dup != null && dup.dropAssetPaths.Any(p => p.EndsWith("M_DupB.mat")) && dup.keepAssetPath.EndsWith("M_DupA.mat"),
                "exact duplicate materials proposed");
            Check(dup != null && !dup.dropAssetPaths.Any(p => p.Contains("M_AutoNear")) && !dup.keepAssetPath.Contains("M_AutoNear"),
                "near-duplicate material not merged");

            // 4.5 textures: proposed, original importer untouched by the analysis.
            var texOp = bal.ops.FirstOrDefault(o => o.kind == AutoOpKind.Textures && o.newFormat < 0 && o.assetPaths.Any(p => p.Contains("T_4096")));
            Check(bal.ops.Any(o => o.kind == AutoOpKind.Textures && o.newFormat >= 0 && o.assetPaths.Any(p => p.Contains("T_Raw") || p.Contains("T_Rgba32"))),
                "texture recompression is its own visible row next to the resize row");
            var origImporter = (TextureImporter)AssetImporter.GetAtPath(AuditTestAssets.Big4096.mainTexture != null ? AssetDatabase.GetAssetPath(AuditTestAssets.Big4096.mainTexture) : "");
            Check(texOp != null && texOp.gainMB > 0, "oversized texture proposed with MB freed");
            Check(texOp != null && origImporter != null && origImporter.GetPlatformTextureSettings("Standalone").overridden == false,
                "analysis leaves the original texture importer alone");

            // 4.6 static batching predicate.
            Check(bal.ops.Any(o => o.kind == AutoOpKind.StaticBatching && OpTargets(o, "StaticClean")), "static candidate proposed");
            Check(!bal.ops.Any(o => o.kind == AutoOpKind.StaticBatching && OpTargets(o, "StaticScripted")), "script-driven object not proposed for static");
            Check(bal.skips.Any(s => s.kind == AutoOpKind.StaticBatching && s.target == "StaticScripted"), "script-driven skip recorded");

            // 5.2 occlusion: the 2019.4 probe finds Compute() (review P1.3) — bake runs in the copy.
            var occ = OpOf(bal, AutoOpKind.Occlusion, null);
            bool bake = AutoOptimizer.BakeAvailable(bal.occlusionProbe);
            Check(bake && bal.occlusionProbe.IndexOf("Compute", StringComparison.Ordinal) >= 0,
                "occlusion probe finds StaticOcclusionCulling.Compute (" + bal.occlusionProbe + ")");
            Check(occ != null && occ.prepOnly == !bake, "occlusion queued for a real bake in the copy (probe: " + bal.occlusionProbe + ")");
            Check(bal.ops.Zip(bal.ops.Skip(1), (a, b) => AutoOptimizer.Share(a, budgets) + 1e-12 >= AutoOptimizer.Share(b, budgets)).All(x => x),
                "queue ordered by share of the user budgets, descending");

            // 5.3 lighting separate and unselected by default.
            var lighting = bal.ops.Where(o => o.kind == AutoOpKind.Lighting).ToList();
            Check(lighting.Count > 0 && lighting.All(o => !o.selected), "lighting queued behind its own confirmation");

            // 5.4 LOD generation candidates and skips.
            var lodGen = OpOf(bal, AutoOpKind.LodGeneration, "HeavyGen");
            Check(lodGen != null && lodGen.trisAfter < lodGen.trisBefore, "LOD generation proposed with smaller tris");
            Check(bal.skips.Any(s => s.kind == AutoOpKind.LodGeneration && s.reasonKey == "ui.auto.skip.skinned"), "skinned mesh skipped with reason");

            // 5.5 merge preview counts.
            var merge = bal.ops.FirstOrDefault(o => o.kind == AutoOpKind.MeshMerge);
            Check(merge != null && merge.countBefore >= 10 && merge.countAfter == 1 && merge.gainTris <= 0,
                "merge proposes draw calls 10+ -> 1 with no tris claimed");
            Check(bal.skips.Any(s => s.kind == AutoOpKind.MeshMerge && s.target == "MergePhys" && s.reasonKey == "ui.auto.skip.physics") &&
                  !merge.objectKeys.Any(k => k.EndsWith("|MergePhys")),
                "physics object excluded from merge with a recorded reason");
            Check(bal.skips.Any(s => s.kind == AutoOpKind.MeshMerge && s.target == "MergeChildLight" && s.reasonKey == "ui.auto.skip.mergeChildren") &&
                  merge != null && !merge.objectKeys.Any(k => k.EndsWith("|MergeChildLight")),
                "3.3.0 merge candidate with a child light is skipped with a reason, not destroyed");

            // Isolation of the queue maths: copy scenes never enter the build.
            Check(bal.originalScenes.All(p => !AutoOptimizer.IsCopyScene(p)), "queue built from originals only");

            var plainPath = AssetDatabase.GetAssetPath(AuditTestAssets.Plain);
            var noInstPath = AssetDatabase.GetAssetPath(AuditTestAssets.NoInst);
            var prefabPath = AuditTestAssets.Root + "/Prefabs/AutoPrefab.prefab";
            var hashes = new Dictionary<string, string>
            {
                { scenePath, FileHash(scenePath) },
                { plainPath, FileHash(plainPath) },
                { noInstPath, FileHash(noInstPath) },
                { prefabPath, FileHash(prefabPath) },
                { AssetDatabase.GetAssetPath(AuditTestAssets.MatDupB), FileHash(AssetDatabase.GetAssetPath(AuditTestAssets.MatDupB)) },
                { AssetDatabase.GetAssetPath(AuditTestAssets.Grid30k), FileHash(AssetDatabase.GetAssetPath(AuditTestAssets.Grid30k)) }
            };

            // Collision: a foreign folder at the expected name is never taken over.
            string expectedBase = "Assets/SceneAuditOptimized/AutoOptimize-" + bal.fingerprint.Substring(0, 8);
            if (!AssetDatabase.IsValidFolder("Assets/SceneAuditOptimized")) AssetDatabase.CreateFolder("Assets", "SceneAuditOptimized");
            if (!AssetDatabase.IsValidFolder(expectedBase)) AssetDatabase.CreateFolder("Assets/SceneAuditOptimized", Path.GetFileName(expectedBase));
            var userFile = expectedBase + "/user.txt";
            File.WriteAllText(userFile, "mine");
            AssetDatabase.ImportAsset(userFile);

            var textureOp = texOp;
            var instOp = bal.ops.First(o => o.kind == AutoOpKind.Instancing);
            var staticOp = bal.ops.First(o => o.kind == AutoOpKind.StaticBatching && OpTargets(o, "StaticClean"));
            Check(AutoOptimizeApply.Apply(bal, new List<AutoOp> { textureOp, instOp, staticOp }), "apply of three operations to the copy");
            Check(bal.copyFolder != expectedBase && File.Exists(userFile), "foreign copy folder untouched, next suffix used");
            CheckHashes(hashes, "originals after apply");
            Check(bal.hasAfter && bal.appliedIds.Count == 3, "rescan maxima stored after apply");

            // Copied texture capped, original not; copied material instancing on, original off.
            var copyTexPath = bal.assetCopies[textureOp.assetPaths[0]];
            var copyImporter = (TextureImporter)AssetImporter.GetAtPath(copyTexPath);
            Check(copyImporter.GetPlatformTextureSettings("Standalone").maxTextureSize <= 2048, "copied texture capped");
            Check(!AuditTestAssets.NoInst.enableInstancing, "original material instancing still off");
            var copyMat = AssetDatabase.LoadAssetAtPath<Material>(bal.assetCopies[instOp.assetPaths[0]]);
            Check(copyMat != null && copyMat.enableInstancing, "copied material instancing on");

            // Stale plan: change the saved scene file, apply refuses, restore bytes.
            string sceneBytes = File.ReadAllText(scenePath);
            File.AppendAllText(scenePath, "\n# stale\n");
            string folderBefore = bal.copyFolder;
            Check(!AutoOptimizeApply.Apply(bal, new List<AutoOp> { textureOp }) && bal.copyFolder == folderBefore,
                "stale plan refused without touching the copy");
            File.WriteAllText(scenePath, sceneBytes);
            AssetDatabase.ImportAsset(scenePath, ImportAssetOptions.ForceUpdate);

            // Failed apply: missing original scene -> marked failed, originals intact.
            var broken = CloneSession(bal, new[] { "Assets/AuditGenerated/Scenes/DoesNotExist.unity" });
            Check(!AutoOptimizeApply.Apply(broken, new List<AutoOp> { textureOp }) && broken.failed && broken.failError.Length > 0,
                "failed apply marked with the English error");
            CheckHashes(hashes, "originals after failed apply");

            // Rollback one of three equals the state of the other two.
            Check(AutoOptimizeApply.RollbackOne(bal, textureOp.id), "rollback of the texture operation");
            var copyTex2 = bal.assetCopies.ContainsKey(textureOp.assetPaths[0]) ? bal.assetCopies[textureOp.assetPaths[0]] : null;
            Check(copyTex2 == null || ((TextureImporter)AssetImporter.GetAtPath(copyTex2)).GetPlatformTextureSettings("Standalone").maxTextureSize == origImporter.GetPlatformTextureSettings("Standalone").maxTextureSize,
                "rolled-back texture is uncapped in the new copy");
            var copyMat2 = AssetDatabase.LoadAssetAtPath<Material>(bal.assetCopies[instOp.assetPaths[0]]);
            Check(copyMat2 != null && copyMat2.enableInstancing, "remaining instancing still applied after rollback");

            // A file the user added inside the copy (even unimported) blocks the rollback delete:
            // state and data are preserved until the folder matches the apply-time manifest again.
            string balFolderNow = bal.copyFolder;
            string userEdit = balFolderNow + "/user-edit.txt";
            File.WriteAllText(userEdit, "keep me");
            string balFolderKept = bal.copyFolder;
            Check(!AutoOptimizeApply.RollbackAll(bal) && bal.copyFolder == balFolderKept && File.Exists(userEdit),
                "rollback refuses to delete a copy with user files; session state kept");
            File.Delete(userEdit);
            if (File.Exists(userEdit + ".meta")) File.Delete(userEdit + ".meta");
            Check(AutoOptimizeApply.RollbackAll(bal) && bal.copyFolder.Length == 0, "rollback all deletes the copy once it matches the manifest again");
            CheckHashes(hashes, "originals after rollback all");
            AssetDatabase.DeleteAsset(expectedBase);

            // Lighting without its confirmation stays untouched in the copy.
            var bal2 = sessions[AutoProfile.Balanced];
            var fresh = AutoOptimizer.Build(budgets, AutoProfile.Balanced, OriginalScenes(scenePath), set, bal2.occlusionProbe);
            FreshSession(fresh, budgets, set);
            var lightOps = fresh.ops.Where(o => o.kind == AutoOpKind.Lighting).ToList();
            var texOnly = fresh.ops.First(o => o.kind == AutoOpKind.Textures);
            Check(AutoOptimizeApply.Apply(fresh, new List<AutoOp> { texOnly }), "apply without lighting");
            Check(CopyLightShadows(fresh) == LightShadows.Soft, "lighting unchanged without confirmation");
            Check(!AutoOptimizeApply.Apply(fresh, lightOps), "Apply itself refuses lighting without confirmation");
            fresh.lightingConfirmed = true;
            Check(AutoOptimizeApply.Apply(fresh, lightOps), "apply lighting with confirmation");
            Check(CopyLightShadows(fresh) == LightShadows.Hard, "soft shadows became hard in the copy only");
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Check(GameObject.Find("AutoSun").GetComponent<Light>().shadows == LightShadows.Soft, "original light untouched");
            AutoOptimizeApply.RollbackAll(fresh);

            // Merge in the copy: ten cubes become one object.
            var mergeSession = AutoOptimizer.Build(budgets, AutoProfile.Balanced, OriginalScenes(scenePath), set, bal2.occlusionProbe);
            FreshSession(mergeSession, budgets, set);
            var mergeOp = mergeSession.ops.First(o => o.kind == AutoOpKind.MeshMerge);
            long mergeTrisBefore = 0;
            foreach (var key in mergeOp.objectKeys)
            {
                var parts = key.Split(new[] { '|' }, 2);
                var go = AutoOptimizer.FindByPath(SceneManager.GetActiveScene(), parts[1]);
                if (go != null) mergeTrisBefore += AuditContext.Tris(AuditContext.MeshOf(go.GetComponent<Renderer>()));
            }
            Check(AutoOptimizeApply.Apply(mergeSession, new List<AutoOp> { mergeOp }), "apply mesh merge");
            EditorSceneManager.OpenScene(mergeSession.copyScenes[0], OpenSceneMode.Single);
            var merged = UnityEngine.Object.FindObjectsOfType<GameObject>().FirstOrDefault(g => g.name.StartsWith("Merged-"));
            long mergedTris = merged != null ? AuditContext.Tris(merged.GetComponent<MeshFilter>().sharedMesh) : -1;
            Check(merged != null && mergedTris == mergeTrisBefore, "merged mesh keeps the triangles (" + mergedTris + " vs " + mergeTrisBefore + ")");
            Check(mergeOp.realizedDrawCalls > 0, "merged draw calls realized: " + mergeOp.realizedDrawCalls);
            Check(GameObject.Find("MergePhys") != null, "physics object survives the merge in the copy");
            var mergeChildCopy = GameObject.Find("MergeChildLight");
            Check(mergeChildCopy != null && mergeChildCopy.transform.childCount == 1 && mergeChildCopy.transform.GetChild(0).name == "ChildLight",
                "3.3.0 object with a child light survives the merge in the copy, light included");
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            CheckHashes(hashes, "originals after merge");
            AutoOptimizeApply.RollbackAll(mergeSession);

            // LOD generation in the copy.
            var lodSession = AutoOptimizer.Build(budgets, AutoProfile.Balanced, OriginalScenes(scenePath), set, bal2.occlusionProbe);
            FreshSession(lodSession, budgets, set);
            var lodOp = lodSession.ops.First(o => o.kind == AutoOpKind.LodGeneration && o.titleArgs[0].ToString() == "HeavyGen");
            Check(AutoOptimizeApply.Apply(lodSession, new List<AutoOp> { lodOp }), "apply LOD generation");
            EditorSceneManager.OpenScene(lodSession.copyScenes[0], OpenSceneMode.Single);
            var heavyCopy = GameObject.Find("HeavyGen-LODgen");
            var groupCopy = GameObject.Find("HeavyGen") != null ? GameObject.Find("HeavyGen").GetComponentInParent<LODGroup>() : null;
            Check(heavyCopy != null && groupCopy != null && groupCopy.GetLODs().Length >= 2,
                "generated LOD level with a LOD group in the copy");
            var generatedMesh = heavyCopy != null ? heavyCopy.GetComponent<MeshFilter>().sharedMesh : null;
            Check(generatedMesh != null && MeshDecimator.BoundsFinite(generatedMesh) &&
                  MeshDecimator.Triangles(generatedMesh) < lodOp.trisBefore,
                "generated mesh smaller with finite bounds");
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            CheckHashes(hashes, "originals after LOD generation");
            AutoOptimizeApply.RollbackAll(lodSession);

            // Prefab instance: static flag lands in the copy, prefab asset untouched.
            var prefabSession = AutoOptimizer.Build(budgets, AutoProfile.Balanced, OriginalScenes(scenePath), set, bal2.occlusionProbe);
            FreshSession(prefabSession, budgets, set);
            var prefabStatic = prefabSession.ops.FirstOrDefault(o => o.kind == AutoOpKind.StaticBatching && OpTargets(o, "PrefabInst"));
            Check(prefabStatic != null, "static proposed for the prefab instance");
            if (prefabStatic != null)
            {
                Check(AutoOptimizeApply.Apply(prefabSession, new List<AutoOp> { prefabStatic }), "apply prefab instance static");
                EditorSceneManager.OpenScene(prefabSession.copyScenes[0], OpenSceneMode.Single);
                var inst = GameObject.Find("PrefabInst");
                bool flagged = inst != null && (GameObjectUtility.GetStaticEditorFlags(inst) & StaticEditorFlags.BatchingStatic) != 0;
                Check(flagged, "batching static set on the copy instance");
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                CheckHashes(hashes, "prefab asset after instance apply");
                AutoOptimizeApply.RollbackAll(prefabSession);
            }

            // Cancelling the preview (applying nothing) creates no copy folder (review P3.14).
            string copiesRoot = Path.Combine(Application.dataPath, "SceneAuditOptimized");
            int foldersBefore = Directory.Exists(copiesRoot) ? Directory.GetDirectories(copiesRoot).Length : 0;
            Check(!AutoOptimizeApply.Apply(bal, new List<AutoOp>()) &&
                  (Directory.Exists(copiesRoot) ? Directory.GetDirectories(copiesRoot).Length : 0) == foldersBefore,
                "applying nothing creates no copy");

            // Duplicate materials actually applied in the copy (review P1.1).
            var dupSession = AutoOptimizer.Build(budgets, AutoProfile.Balanced, OriginalScenes(scenePath), set, bal2.occlusionProbe);
            FreshSession(dupSession, budgets, set);
            var dupOp = dupSession.ops.First(o => o.kind == AutoOpKind.DuplicateMaterials);
            Check(AutoOptimizeApply.Apply(dupSession, new List<AutoOp> { dupOp }), "apply duplicate materials");
            EditorSceneManager.OpenScene(dupSession.copyScenes[0], OpenSceneMode.Single);
            var dupBRenderer = GameObject.Find("DupBObj").GetComponent<Renderer>();
            string dupBMaterialPath = AssetDatabase.GetAssetPath(dupBRenderer.sharedMaterial);
            Check(dupBMaterialPath.StartsWith("Assets/SceneAuditOptimized/") && dupBRenderer.sharedMaterial.name.StartsWith("M_DupA"),
                "copy renderer now uses the kept material copy (" + dupBRenderer.sharedMaterial.name + ")");
            int isolated = 0;
            string isolatedName = "";
            foreach (var key in dupOp.objectKeys)
            {
                var parts = key.Split(new[] { '|' }, 2);
                var foundGo = AutoOptimizer.FindByPath(SceneManager.GetActiveScene(), parts[1]);
                if (foundGo != null) { isolated++; isolatedName = foundGo.name; }
            }
            Check(isolated == 1 && isolatedName == "DupBObj", "isolation selects exactly the operation's objects in the copy");
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Check(GameObject.Find("DupBObj").GetComponent<Renderer>().sharedMaterial == AuditTestAssets.MatDupB,
                "original renderer still uses M_DupB");
            CheckHashes(hashes, "originals after duplicate merge");
            AutoOptimizeApply.RollbackAll(dupSession);

            // Modified copy scene file blocks rollback until restored byte for byte (review P1.2).
            var modSession = AutoOptimizer.Build(budgets, AutoProfile.Balanced, OriginalScenes(scenePath), set, bal2.occlusionProbe);
            FreshSession(modSession, budgets, set);
            var modTex = modSession.ops.First(o => o.kind == AutoOpKind.Textures && o.newFormat < 0);
            Check(AutoOptimizeApply.Apply(modSession, new List<AutoOp> { modTex }), "apply for modified-copy test");
            string copySceneFile = modSession.copyScenes[0];
            byte[] copyBytes = File.ReadAllBytes(copySceneFile);
            File.AppendAllText(copySceneFile, "\n# user edit\n");
            string modFolder = modSession.copyFolder;
            Check(!AutoOptimizeApply.RollbackAll(modSession) && modSession.copyFolder == modFolder && Directory.Exists(modFolder),
                "rollback refuses a copy whose scene file changed");
            File.WriteAllBytes(copySceneFile, copyBytes);
            Check(AutoOptimizeApply.RollbackAll(modSession), "rollback succeeds after the copy matches the manifest again");

            // Failed rollback recreation keeps the working copy (review P3.14).
            var failSession = AutoOptimizer.Build(budgets, AutoProfile.Balanced, OriginalScenes(scenePath), set, bal2.occlusionProbe);
            FreshSession(failSession, budgets, set);
            var failTex = failSession.ops.First(o => o.kind == AutoOpKind.Textures && o.newFormat < 0);
            var failInst = failSession.ops.First(o => o.kind == AutoOpKind.Instancing);
            Check(AutoOptimizeApply.Apply(failSession, new List<AutoOp> { failTex, failInst }), "apply for failed-rollback test");
            string workingFolder = failSession.copyFolder;
            string movedScene = scenePath + ".bak-auto";
            File.Move(scenePath, movedScene);
            bool rolledBack = AutoOptimizeApply.RollbackOne(failSession, failTex.id);
            File.Move(movedScene, scenePath);
            AssetDatabase.ImportAsset(scenePath, ImportAssetOptions.ForceUpdate);
            Check(!rolledBack && failSession.copyFolder == workingFolder && Directory.Exists(workingFolder),
                "failed rollback recreation keeps the working copy");
            Check(AutoOptimizeApply.RollbackAll(failSession), "rollback all after restoring the original scene file");

            // Dirty affected scenes block RollbackOne before any recreation (7.3 follow-up 1):
            // two applied operations, dirty copy scene, then dirty original scene.
            var dirtySession = AutoOptimizer.Build(budgets, AutoProfile.Balanced, OriginalScenes(scenePath), set, bal2.occlusionProbe);
            FreshSession(dirtySession, budgets, set);
            var dirtyTex = dirtySession.ops.First(o => o.kind == AutoOpKind.Textures && o.newFormat < 0);
            var dirtyInst = dirtySession.ops.First(o => o.kind == AutoOpKind.Instancing);
            Check(AutoOptimizeApply.Apply(dirtySession, new List<AutoOp> { dirtyTex, dirtyInst }), "apply two ops for dirty-rollback test");
            string dirtyFolder = dirtySession.copyFolder;
            int dirtyApplied = dirtySession.appliedIds.Count;
            EditorSceneManager.OpenScene(dirtySession.copyScenes[0], OpenSceneMode.Single);
            GameObject.Find("TexObj").transform.position += Vector3.right * 3f;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Check(EditorSceneManager.GetActiveScene().isDirty, "copy scene is dirty after the unsaved move");
            Check(!AutoOptimizeApply.RollbackOne(dirtySession, dirtyTex.id) &&
                  dirtySession.copyFolder == dirtyFolder && dirtySession.appliedIds.Count == dirtyApplied &&
                  Directory.Exists(dirtyFolder),
                "RollbackOne refuses a dirty copy scene and keeps state and data");
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Check(!AutoOptimizeApply.RollbackOne(dirtySession, dirtyTex.id) &&
                  dirtySession.copyFolder == dirtyFolder && dirtySession.appliedIds.Count == dirtyApplied,
                "RollbackOne refuses a dirty original scene and keeps state");
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Check(AutoOptimizeApply.RollbackAll(dirtySession), "rollback all works again once scenes are clean");

            // Occlusion bake through Compute() inside the copy only (review P1.3).
            long umbraBefore = UmbraSize();
            var occSession = AutoOptimizer.Build(budgets, AutoProfile.Balanced, OriginalScenes(scenePath), set, bal2.occlusionProbe);
            FreshSession(occSession, budgets, set);
            var occOp = occSession.ops.First(o => o.kind == AutoOpKind.Occlusion);
            Check(AutoOptimizeApply.Apply(occSession, new List<AutoOp> { occOp }), "apply occlusion preparation+bake");
            log.AppendLine("info: occlusion applyNote = " + occOp.applyNote);
            Check(!occOp.prepOnly, "occlusion baked in the copy, not prep-only");
            EditorSceneManager.OpenScene(occSession.copyScenes[0], OpenSceneMode.Single);
            long umbraCopy = UmbraSize();
            string occDisk = Path.Combine(Application.dataPath, occSession.copyFolder.Substring("Assets/".Length));
            var occFiles = Directory.Exists(occDisk)
                ? Directory.GetFiles(occDisk, "OcclusionCullingData.asset", SearchOption.AllDirectories) : new string[0];
            long occFileBytes = occFiles.Length > 0 ? new FileInfo(occFiles[0]).Length : 0;
            log.AppendLine("info: umbra property=" + umbraCopy + " data asset=" + occFileBytes + "B at " + (occFiles.Length > 0 ? occFiles[0] : "(none)"));
            Check(umbraCopy > 0 || occFileBytes > 300, "copy carries umbra data (property " + umbraCopy + " B, asset " + occFileBytes + " B)");
            var occObj = GameObject.Find("Occ_0");
            bool occFlagged = occObj != null &&
                (GameObjectUtility.GetStaticEditorFlags(occObj) & (StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic)) != 0;
            Check(occFlagged, "occlusion flags set in the copy");
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Check(UmbraSize() == umbraBefore, "original occlusion data unchanged (" + umbraBefore + ")");
            CheckHashes(hashes, "originals after occlusion bake");
            AutoOptimizeApply.RollbackAll(occSession);

            // Unimported foreign folder on disk: never claimed, marker never planted inside it (P2.7).
            var diskSession = AutoOptimizer.Build(budgets, AutoProfile.Balanced, OriginalScenes(scenePath), set, bal2.occlusionProbe);
            FreshSession(diskSession, budgets, set);
            string diskBase = "Assets/SceneAuditOptimized/AutoOptimize-" + diskSession.fingerprint.Substring(0, 8);
            Directory.CreateDirectory(diskBase);
            string diskUser = diskBase + "/not-imported.txt";
            File.WriteAllText(diskUser, "mine");
            var diskTex = diskSession.ops.First(o => o.kind == AutoOpKind.Textures && o.newFormat < 0);
            Check(AutoOptimizeApply.Apply(diskSession, new List<AutoOp> { diskTex }), "apply beside an unimported foreign folder");
            Check(diskSession.copyFolder != diskBase && File.Exists(diskUser) && !File.Exists(diskBase + "/session.json"),
                "unimported foreign folder untouched, no marker planted");
            AutoOptimizeApply.RollbackAll(diskSession);
            Directory.Delete(diskBase, true);

            // Export: optimization block only with a session; CSV unchanged.
            var result = SceneAuditor.RunFullAudit(budgets, false);
            string withSession = ReportExporter.ToJson(result, null, null, bal);
            string without = ReportExporter.ToJson(result, null, null, null);
            Check(withSession.IndexOf("\"optimization\"") >= 0 && withSession.IndexOf("\"copyPath\"") >= 0,
                "JSON carries the optimization block with a session");
            Check(without.IndexOf("\"optimization\"") < 0, "JSON has no optimization block without a session");
            var dto = JsonUtility.FromJson<ReportExporter.ReportDto>(withSession);
            Check(dto.optimization != null && dto.optimization.before.tris == dto.optimization.before.sceneTris &&
                  dto.optimization.after.tris == dto.optimization.after.sceneTris &&
                  withSession.IndexOf("\"sceneTris\"") >= 0,
                "export maxima keep scene and frame families separate (tris is always scene)");
            Check(ReportExporter.ToCsv(result).Split('\n')[0].IndexOf("Optimization") < 0, "CSV header unchanged");

            // Session used for export above was rolled back; applied state is in the DTO from the object graph.
            log.AppendLine("info: sessions built cons=" + cons.ops.Count + " bal=" + bal.ops.Count + " perf=" + perf.ops.Count + " custom=" + custom.ops.Count);
            UnityEngine.Object.DestroyImmediate(set);
        }

        static void CheckHashes(Dictionary<string, string> hashes, string what)
        {
            foreach (var pair in hashes)
                Check(File.Exists(pair.Key) && FileHash(pair.Key) == pair.Value, what + ": unchanged " + Path.GetFileName(pair.Key));
        }

        static AutoOptimizeSession CloneSession(AutoOptimizeSession from, string[] scenes)
        {
            var clone = new AutoOptimizeSession
            {
                profile = from.profile,
                budgets = from.budgets,
                originalScenes = scenes,
            };
            clone.ops.AddRange(from.ops);
            clone.fingerprint = AutoOptimizer.SessionFingerprint(clone);
            return clone;
        }

        static void FreshSession(AutoOptimizeSession session, VRBudgets budgets, ViewpointSet set)
        {
            session.budgets = budgets;
            session.pointsFile = set.filePath;
            // Ops are already built: the print covers the touched assets too. The points snapshot
            // in the session was populated by Build from the same set.
            session.fingerprint = AutoOptimizer.SessionFingerprint(session);
        }

        static List<Scene> OriginalScenes(string scenePath)
        {
            if (!SceneManager.GetSceneByPath(scenePath).isLoaded)
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var list = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && !AutoOptimizer.IsCopyScene(scene.path)) list.Add(scene);
            }
            return list;
        }

        static long UmbraSize()
        {
            var type = Type.GetType("UnityEditor.StaticOcclusionCulling, UnityEditor");
            if (type == null) return -1;
            var prop = type.GetProperty("umbraDataSize", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (prop == null) return -1;
            var value = prop.GetValue(null, null);
            return value != null ? Convert.ToInt64(value) : -1;
        }

        static LightShadows CopyLightShadows(AutoOptimizeSession session)
        {
            EditorSceneManager.OpenScene(session.copyScenes[0], OpenSceneMode.Single);
            var go = GameObject.Find("AutoSun");
            var shadows = go != null ? go.GetComponent<Light>().shadows : LightShadows.None;
            return shadows;
        }

        static ViewpointSet AutoSet(string scenePath)
        {
            var set = ViewpointSet.Load(new[] { scenePath });
            set.points.Clear();
            var p = set.AddManual(new Vector3(0f, 1.7f, 0f), 0f, -5f);
            p.directions.Add(new ViewDirection { yaw = 0f, pitch = -5f, tris = 5000, drawCalls = 300, countedItems = 10, exclWalls = 4, exclFrustum = 2, exclLod = 1, hasDiag = true });
            p.worst = 0;
            set.estimateFov = 110f;
            set.zone.Clear();
            set.zone.Add(new ZoneRect { center = new Vector3(0f, 0f, 0f), size = new Vector2(30f, 30f), yaw = 0f, height = 12f });
            set.placement.onlyZone = true;
            return set;
        }

        static string AutoScene()
        {
            var path = NewScene("AutoOptimize");
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(40f, 0.2f, 40f), AuditTestAssets.Plain, true);

            // Manual viewpoint survives automatic placement; autos stay inside the zone (task 1.2).
            var zoneSet = ViewpointSet.Load(new[] { path });
            zoneSet.zone.Add(new ZoneRect { center = Vector3.zero, size = new Vector2(20f, 20f), yaw = 0f, height = 10f });
            var manual = zoneSet.AddManual(new Vector3(1f, 1.7f, 1f), 30f, -15f);
            float step;
            var autos = ViewpointPlacer.Place(new PlacementSettings { rays = true, navMesh = false, teleports = false, step = 4f }, zoneSet.zone, out step);
            zoneSet.ReplaceAuto(autos, step);
            Check(zoneSet.points.Any(p => p.id == manual.id && !p.IsAuto && Mathf.Abs(p.pitch + 15f) < 0.01f),
                "manual viewpoint kept with its pitch after auto placement");
            Check(autos.Count > 0 && autos.All(p => ViewpointPlacer.InZone(p.position, zoneSet.zone)),
                "automatic viewpoints only inside the zone (" + autos.Count + ")");
            UnityEngine.Object.DestroyImmediate(zoneSet);

            var far = MeshObject("FarCaster", cube, new Vector3(200f, 1f, 0f), AuditTestAssets.Plain);
            far.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            var near = MeshObject("NearCaster", cube, new Vector3(3f, 1f, 0f), AuditTestAssets.Plain);
            near.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            var baked = MeshObject("FarBaked", cube, new Vector3(220f, 1f, 0f), AuditTestAssets.Plain);
            baked.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            baked.GetComponent<MeshRenderer>().receiveGI = ReceiveGI.Lightmaps;
            GameObjectUtility.SetStaticEditorFlags(baked, StaticEditorFlags.ContributeGI);

            var lodRoot = new GameObject("LodFar");
            lodRoot.transform.position = new Vector3(60f, 1f, 0f);
            var lod0 = MeshObject("LOD0", AuditTestAssets.Grid12k, new Vector3(60f, 1f, 0f), AuditTestAssets.Plain);
            var lod1 = MeshObject("LOD1", cube, new Vector3(60f, 1f, 0f), AuditTestAssets.Plain);
            lod0.transform.parent = lodRoot.transform;
            lod1.transform.parent = lodRoot.transform;
            lod0.transform.localPosition = Vector3.zero;
            lod1.transform.localPosition = Vector3.zero;
            var group = lodRoot.AddComponent<LODGroup>();
            group.SetLODs(new[]
            {
                new LOD(0.5f, new[] { lod0.GetComponent<Renderer>() }),
                new LOD(0.2f, new[] { lod1.GetComponent<Renderer>() })
            });
            var so = new SerializedObject(group);
            so.FindProperty("m_Size").floatValue = 4f;
            so.ApplyModifiedProperties();

            for (int i = 0; i < 5; i++) MeshObject("Rock_" + i, cube, new Vector3(i * 2f, 1f, 10f), AuditTestAssets.NoInst);
            var noInstShader = WriteShader("AutoNoInst", ShaderText("AutoNoInst", "", StereoPass("")));
            var noInstMat = new Material(noInstShader) { name = "M_AutoNoInst" };
            string noInstPath = AuditTestAssets.Root + "/Materials/M_AutoNoInst.mat";
            AssetDatabase.CreateAsset(noInstMat, noInstPath);
            for (int i = 0; i < 4; i++) MeshObject("NoInstRock_" + i, cube, new Vector3(i * 2f, 1f, 14f), noInstMat);

            MeshObject("DupAObj", cube, new Vector3(0f, 1f, 18f), AuditTestAssets.MatDupA);
            MeshObject("DupBObj", cube, new Vector3(2f, 1f, 18f), AuditTestAssets.MatDupB);
            var nearMat = new Material(AuditTestAssets.MatDupA) { name = "M_AutoNear" };
            nearMat.SetColor("_Color", Color.red);
            AssetDatabase.CreateAsset(nearMat, AuditTestAssets.Root + "/Materials/M_AutoNear.mat");
            MeshObject("NearDupObj", cube, new Vector3(4f, 1f, 18f), nearMat);

            MeshObject("TexObj", cube, new Vector3(0f, 1f, 22f), AuditTestAssets.Big4096);
            MeshObject("RawObj", cube, new Vector3(6f, 1f, 22f), AuditTestAssets.Raw);
            MeshObject("StaticClean", cube, new Vector3(0f, 1f, 26f), AuditTestAssets.Plain);
            var scripted = MeshObject("StaticScripted", cube, new Vector3(2f, 1f, 26f), AuditTestAssets.Plain);
            scripted.AddComponent<Mover>();

            for (int i = 0; i < 60; i++) MeshObject("Occ_" + i, cube, new Vector3(i * 3f, 1f, 40f), AuditTestAssets.Plain);
            for (int i = 0; i < 10; i++) MeshObject("Merge_" + i, cube, new Vector3(i * 1.5f, 1f, 60f), AuditTestAssets.Plain);
            Box("MergePhys", new Vector3(30f, 1f, 60f), Vector3.one, AuditTestAssets.Plain, true);
            var mergeChild = MeshObject("MergeChildLight", cube, new Vector3(32f, 1f, 60f), AuditTestAssets.Plain);
            var childLight = new GameObject("ChildLight");
            childLight.transform.parent = mergeChild.transform;
            childLight.AddComponent<Light>().type = LightType.Point;
            var autoProbe = new GameObject("AutoProbe").AddComponent<ReflectionProbe>();
            autoProbe.transform.position = new Vector3(20f, 3f, 20f);
            autoProbe.boxProjection = false;

            MeshObject("HeavyGen", AuditTestAssets.Grid30k, new Vector3(0f, 3f, 80f), AuditTestAssets.Plain);
            var skinnedGo = new GameObject("SkinnedHeavy");
            skinnedGo.transform.position = new Vector3(0f, 3f, 90f);
            skinnedGo.AddComponent<SkinnedMeshRenderer>().sharedMesh = AuditTestAssets.Grid12k;

            var sun = new GameObject("AutoSun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            var small = MeshObject("SmallLm", cube, new Vector3(10f, 1f, 10f), AuditTestAssets.Plain);
            small.transform.localScale = Vector3.one * 0.3f;
            small.GetComponent<MeshRenderer>().receiveGI = ReceiveGI.Lightmaps;

            var prefabSrc = MeshObject("PrefabSrc", cube, new Vector3(50f, 1f, 50f), AuditTestAssets.Plain);
            string prefabPath = AuditTestAssets.Root + "/Prefabs/AutoPrefab.prefab";
            PrefabUtility.SaveAsPrefabAsset(prefabSrc, prefabPath);
            UnityEngine.Object.DestroyImmediate(prefabSrc);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath));
            instance.name = "PrefabInst";
            instance.transform.position = new Vector3(55f, 1f, 50f);

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            return path;
        }

        static void PureAuto()
        {
            var budgets = new VRBudgets();
            var op1 = new AutoOp { id = "t1", kind = AutoOpKind.Textures, conflictKey = "a|T.png", gainMB = 10 };
            var op2 = new AutoOp { id = "t2", kind = AutoOpKind.Textures, conflictKey = "a|T.png", gainMB = 25 };
            var op3 = new AutoOp { id = "t3", kind = AutoOpKind.Textures, conflictKey = "a|U.png", gainMB = 5 };
            Check(Math.Abs(AutoOptimizer.Total(new[] { op1, op2, op3 }).mb - 30) < 0.001,
                "overlapping texture operations count once at the larger value");
            var prep = new AutoOp { id = "occ", kind = AutoOpKind.Occlusion, prepOnly = true, gainMB = 99, conflictKey = "occ" };
            Check(AutoOptimizer.Total(new[] { prep }).mb < 0.001, "prep-only occlusion contributes nothing");

            var cons = AutoProfileSettings.Of(AutoProfile.Conservative, budgets, new ShadowZone());
            var bal = AutoProfileSettings.Of(AutoProfile.Balanced, budgets, new ShadowZone());
            var perf = AutoProfileSettings.Of(AutoProfile.Performance, budgets, new ShadowZone());
            Check(cons.shadowRadius >= bal.shadowRadius && bal.shadowRadius >= perf.shadowRadius &&
                  cons.instancingMinUsers >= bal.instancingMinUsers && bal.instancingMinUsers >= perf.instancingMinUsers &&
                  cons.textureCap >= bal.textureCap && bal.textureCap >= perf.textureCap,
                "profile thresholds widen monotonically conservative -> balanced -> performance");

            var dir = new ViewDirection { exclWalls = 7, exclLod = 0, exclFrustum = 1, countedItems = 10 };
            Check(AutoOptimizer.CauseKeys(dir).Contains("ui.auto.cause.walls"), "walls cause named from the worst direction");

            Check(AutoOptimizer.MaterialsEqual(AuditTestAssets.MatDupA, AuditTestAssets.MatDupB), "exact duplicate materials are equal");
            Check(!AutoOptimizer.MaterialsEqual(AuditTestAssets.MatDupA, AuditTestAssets.Plain), "different materials are not equal");

            var decimated = MeshDecimator.Decimate(AuditTestAssets.Grid30k, 0.5f, "PureLOD");
            Check(decimated != null && MeshDecimator.Triangles(decimated) < MeshDecimator.Triangles(AuditTestAssets.Grid30k) &&
                  MeshDecimator.BoundsFinite(decimated), "decimator reduces triangles with finite bounds");
            if (decimated != null) UnityEngine.Object.DestroyImmediate(decimated);

            var blend = new Mesh { name = "Blend" };
            blend.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up, Vector3.one };
            blend.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            blend.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            blend.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            blend.AddBlendShapeFrame("Bend", 0,
                new[] { Vector3.zero, Vector3.right * 0.1f, Vector3.zero, Vector3.zero },
                new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up },
                new[] { Vector3.right, Vector3.right, Vector3.right, Vector3.right });
            Check(MeshDecimator.SkipReason(blend) == "blendshape", "blendshape mesh skipped with reason");
            UnityEngine.Object.DestroyImmediate(blend);

            var copyMesh = new Mesh { name = "Copy" };
            Check(!MeshDecimator.CanDecimate(null), "null mesh cannot be decimated");
            UnityEngine.Object.DestroyImmediate(copyMesh);

            Check(AutoOptimizer.ProbeOcclusionBake().Length > 0, "occlusion bake probe recorded");
        }
    }
}
