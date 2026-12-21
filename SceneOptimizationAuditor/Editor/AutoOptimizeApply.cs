using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace UnityTools.SceneOptimization
{
    // Applies a queue only inside an isolated copy under Assets/SceneAuditOptimized (task 3.x):
    // originals, shared assets, prefab sources and project settings are never edited. Rollback
    // recreates the copy from the originals; the replacement is built fully before the old copy
    // goes away, and only a folder carrying this session's marker is ever deleted.
    public static class AutoOptimizeApply
    {
        public static bool Apply(AutoOptimizeSession session, IList<AutoOp> ops)
        {
            session.failed = false;
            session.failError = "";
            session.failKey = "";
            session.failArg = "";
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                session.failError = "Play Mode: optimization applies in Edit Mode only.";
                session.failKey = "ui.auto.fail.play";
                return false;
            }
            if (AutoOptimizer.IsStale(session))
            {
                session.failError = "Stale plan: the saved scenes, budgets or viewpoints changed since the analysis.";
                session.failKey = "ui.auto.fail.stale";
                session.failKey = "ui.auto.fail.stale";
                return false;
            }
            // Only the session's own scenes block (3.3.0): originals and an already-applied copy.
            var affected = new List<string>(session.originalScenes ?? new string[0]);
            if (session.copyScenes != null) affected.AddRange(session.copyScenes);
            string dirtyName = AutoOptimizer.DirtyAffectedSceneName(affected);
            if (dirtyName.Length > 0)
            {
                session.failError = "Unsaved changes in an affected scene: " + dirtyName;
                session.failKey = "ui.auto.fail.dirtyScene";
                session.failArg = dirtyName;
                return false;
            }
            if (ops == null || ops.Count == 0) return false;
            // Lighting is enforced here, not only in the preview UI (review P2.11) — and before
            // anything is written: a lighting refusal must not save the viewpoints file either.
            if (ops.Any(o => o.Lighting) && !session.lightingConfirmed)
            {
                session.failError = "Lighting changes require their own confirmation in the preview.";
                session.failKey = "ui.auto.fail.lighting";
                return false;
            }
            // The analysed viewpoints are saved only now, by this explicit Apply (3.3.0 D1);
            // before this line a stale plan has created no copy and written no points file.
            if (!AutoOptimizer.SavePointsSnapshot(session))
            {
                session.failed = true;
                session.failError = "Could not save the analysed viewpoints file.";
                session.failKey = "ui.auto.fail.savePoints";
                session.failArg = session.pointsFile;
                return false;
            }

            foreach (var op in ops)
            {
                op.realizedMB = -1;
                op.realizedDrawCalls = -1;
                op.realizedTris = -1;
                op.applyNote = "";
            }

            string folder;
            string[] copyScenes;
            var assetCopies = new Dictionary<string, string>();
            if (!CreateCopy(session, ops, out folder, out copyScenes, assetCopies))
                return false;

            session.copyFolder = folder;
            session.failedFolder = "";
            session.failedManifest.Clear();
            session.failKey = "";
            session.copyScenes = copyScenes;
            session.assetCopies.Clear();
            foreach (var pair in assetCopies) session.assetCopies[pair.Key] = pair.Value;
            session.appliedIds.Clear();
            foreach (var op in ops) session.appliedIds.Add(op.id);
            WriteMarker(folder, session, "ok", "");
            Rescan(session);
            RefreshManifest(session);
            Debug.Log("[SceneAudit] Optimization applied to copy " + folder + " (" + ops.Count + " operations). Originals untouched.");
            return true;
        }

        // Unsaved changes in any scene this session touches (originals or the copy) block rollback
        // before anything is rebuilt or deleted; state and data stay exactly as they are.
        public static bool HasDirtyAffectedScene(AutoOptimizeSession session)
        {
            foreach (var scene in LoadedScenes())
            {
                if (!scene.isDirty) continue;
                if (session.originalScenes != null && session.originalScenes.Contains(scene.path)) return true;
                if (session.copyScenes != null && session.copyScenes.Contains(scene.path)) return true;
                if (!string.IsNullOrEmpty(session.copyFolder) &&
                    scene.path.StartsWith(session.copyFolder + "/", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        static bool RefuseDirtyRollback(AutoOptimizeSession session)
        {
            if (!HasDirtyAffectedScene(session)) return false;
            session.failError = "Unsaved changes in an affected scene (original or copy): save or discard them before rolling back.";
            session.failKey = "ui.auto.fail.rollbackDirty";
            Debug.LogError("[SceneAudit] " + session.failError);
            return true;
        }

        // Roll back one applied operation: rebuild the copy with the remaining ones first.
        public static bool RollbackOne(AutoOptimizeSession session, string opId)
        {
            if (RefuseDirtyRollback(session)) return false;
            if (AutoOptimizer.IsStale(session))
            {
                session.failError = "Stale plan: the saved scenes, budgets or viewpoints changed since the analysis.";
                session.failKey = "ui.auto.fail.stale";
                return false;
            }
            var remaining = session.appliedIds
                .Where(id => id != opId)
                .Select(id => session.Find(id))
                .Where(o => o != null)
                .ToList();
            return Recreate(session, remaining);
        }

        public static bool RollbackAll(AutoOptimizeSession session)
        {
            if (AutoOptimizer.IsStale(session))
            {
                session.failError = "Stale plan: the saved scenes, budgets or viewpoints changed since the analysis.";
                session.failKey = "ui.auto.fail.stale";
                return false;
            }
            if (RefuseDirtyRollback(session)) return false;
            string folder = session.copyFolder;
            if (!string.IsNullOrEmpty(folder))
            {
                // Nothing is deleted (and the session state stays intact) unless the folder still
                // carries this session's marker AND its whole contents match the apply-time manifest:
                // files the user added or edited inside the copy are never silently destroyed (P1.2).
                string problem;
                if (!CanDeleteCopy(folder, session, out problem))
                {
                    session.failError = problem;
                    session.failKey = "ui.auto.fail.deleteRefused";
                    session.failArg = folder;
                    Debug.LogError("[SceneAudit] " + problem);
                    return false;
                }
                if (!DeleteCopyFolder(folder))
                {
                    session.failError = "Could not delete the optimization copy " + folder + "; delete it manually under Assets/SceneAuditOptimized.";
                    session.failKey = "ui.auto.fail.deleteCopy";
                    session.failArg = folder;
                    Debug.LogError("[SceneAudit] " + session.failError);
                    return false;
                }
            }
            session.appliedIds.Clear();
            session.copyFolder = "";
            session.copyScenes = new string[0];
            session.assetCopies.Clear();
            session.copyManifest.Clear();
            session.hasAfter = false;
            return true;
        }

        // ---- copy contents manifest (review P1.2): relPath -> SHA-256 over every file incl. .meta ----

        public static void RefreshManifest(AutoOptimizeSession session)
        {
            // Import everything first (synchronously) so every .meta exists before hashing: a
            // manifest taken before import would miss .meta files the editor creates right after.
            if (!string.IsNullOrEmpty(session.copyFolder))
            {
                try { AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); }
                catch (Exception) { }
            }
            session.copyManifest.Clear();
            if (string.IsNullOrEmpty(session.copyFolder)) return;
            var manifest = ManifestOf(session.copyFolder);
            foreach (var pair in manifest) session.copyManifest[pair.Key] = pair.Value;
        }

        static Dictionary<string, string> ManifestOf(string folder)
        {
            var result = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return result;
            foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(folder.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Replace('\\', '/');
                result[rel] = HashFileBytes(file);
            }
            return result;
        }

        static string HashFileBytes(string path)
        {
            try
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (var stream = File.OpenRead(path))
                    return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            }
            catch (Exception) { return "unreadable"; }
        }

        // True only when the folder is ours by marker and its contents (every file, imported or not,
        // including .meta) are byte-identical to the apply-time manifest.
        public static bool CanDeleteCopy(string folder, AutoOptimizeSession session, out string problem)
        {
            problem = "";
            if (!FolderIsOurs(folder, session))
            {
                problem = "Refusing to delete " + folder + ": it does not carry this session's marker.";
                return false;
            }
            if (session.copyManifest.Count == 0)
            {
                problem = "Refusing to delete " + folder + ": no apply-time contents record for this session.";
                return false;
            }
            var now = ManifestOf(folder);
            foreach (var pair in now)
            {
                string expected;
                if (!session.copyManifest.TryGetValue(pair.Key, out expected))
                {
                    problem = "Refusing to delete " + folder + ": it contains a file that is not part of the applied copy (" + pair.Key + "). Your edits in the copy are kept; delete the folder manually if you mean to discard them.";
                    return false;
                }
                if (!string.Equals(expected, pair.Value, StringComparison.Ordinal))
                {
                    problem = "Refusing to delete " + folder + ": " + pair.Key + " changed since the operations were applied. Your edits in the copy are kept; delete the folder manually if you mean to discard them.";
                    return false;
                }
            }
            foreach (var pair in session.copyManifest)
            {
                if (!now.ContainsKey(pair.Key))
                {
                    problem = "Refusing to delete " + folder + ": " + pair.Key + " is missing from the copy. Delete the folder manually if you mean to discard it.";
                    return false;
                }
            }
            return true;
        }

        static bool DeleteCopyFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder) || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(folder)))
            {
                if (!AssetDatabase.DeleteAsset(folder)) return false;
                AssetDatabase.Refresh();
            }
            // Anything left on disk was verified byte-identical to the manifest above: remove it too
            // (unimported files AssetDatabase does not know about).
            if (Directory.Exists(folder))
            {
                try { Directory.Delete(folder, true); }
                catch (Exception e)
                {
                    Debug.LogError("[SceneAudit] Could not remove the rest of " + folder + ": " + e.Message);
                    return false;
                }
                AssetDatabase.Refresh();
            }
            return !Directory.Exists(folder);
        }

        // Deletes exactly the failed copy folder — only with this session's marker AND while its
        // contents still match the failure-time manifest exactly. Anything added or changed since
        // the failure (the user's own files) refuses the delete; remove those by hand instead.
        public static bool DeleteFailedFolder(AutoOptimizeSession session)
        {
            string folder = session != null ? session.failedFolder : "";
            if (string.IsNullOrEmpty(folder)) return false;
            if (!Directory.Exists(folder))
            {
                session.failedFolder = "";
                session.failedManifest.Clear();
                session.failed = false;
                session.failKey = "";
                return true;
            }
            string problem = "";
            if (!FolderIsOurs(folder, session))
                problem = "it does not carry this session's marker";
            else if (session.failedManifest.Count == 0)
                problem = "there is no failure-time contents record for this session";
            else
            {
                var now = ManifestOf(folder);
                foreach (var pair in now)
                {
                    string expected;
                    if (!session.failedManifest.TryGetValue(pair.Key, out expected))
                    {
                        problem = "it contains a file that is not part of the failed copy (" + pair.Key + ")";
                        break;
                    }
                    if (!string.Equals(expected, pair.Value, StringComparison.Ordinal))
                    {
                        problem = pair.Key + " changed since the creation failed";
                        break;
                    }
                }
                if (problem.Length == 0 && now.Count != session.failedManifest.Count)
                    problem = "files of the failed copy were removed";
            }
            if (problem.Length > 0)
            {
                session.failError = "Refusing to delete " + folder + ": " + problem + ".";
                session.failKey = "ui.auto.fail.deleteRefused";
                session.failArg = folder;
                Debug.LogError("[SceneAudit] " + session.failError);
                return false;
            }
            if (!DeleteCopyFolder(folder))
            {
                session.failError = "Could not delete the failed copy " + folder + "; delete it manually.";
                session.failKey = "ui.auto.fail.deleteCopy";
                session.failArg = folder;
                return false;
            }
            session.failedFolder = "";
            session.failedManifest.Clear();
            session.failed = false;
            session.failKey = "";
            return true;
        }

        static bool Recreate(AutoOptimizeSession session, List<AutoOp> remaining)
        {
            if (remaining.Count == 0) return RollbackAll(session);
            string oldFolder = session.copyFolder;
            string folder;
            string[] copyScenes;
            var assetCopies = new Dictionary<string, string>();
            // The replacement copy is built whole first; on failure the old copy stays the session's.
            if (!CreateCopy(session, remaining, out folder, out copyScenes, assetCopies))
                return false;
            session.copyFolder = folder;
            session.copyScenes = copyScenes;
            session.assetCopies.Clear();
            foreach (var pair in assetCopies) session.assetCopies[pair.Key] = pair.Value;
            session.appliedIds.Clear();
            foreach (var op in remaining) session.appliedIds.Add(op.id);
            WriteMarker(folder, session, "ok", "");
            string oldProblem = "";
            // A loaded old copy scene (e.g. opened for isolation) must be closed before its folder
            // goes away, or scene-manager setup restores point at a deleted scene (7.3 follow-up).
            if (!string.IsNullOrEmpty(oldFolder) && oldFolder != folder) CloseLoadedScenesOf(oldFolder, session);
            if (!string.IsNullOrEmpty(oldFolder) && oldFolder != folder &&
                CanDeleteCopy(oldFolder, session, out oldProblem) && DeleteCopyFolder(oldFolder))
            {
                // Old copy removed only when verified unchanged (handled above).
            }
            else if (!string.IsNullOrEmpty(oldFolder) && oldFolder != folder)
            {
                session.keptOldCopyPath = oldFolder;
                session.keptOldCopyReason = oldProblem.Length > 0 ? oldProblem : "it could not be deleted";
                Debug.LogWarning("[SceneAudit] The previous optimization copy " + oldFolder + " was kept: " +
                                 session.keptOldCopyReason +
                                 " Remove it manually if you mean to discard it.");
            }
            else
            {
                session.keptOldCopyPath = "";
                session.keptOldCopyReason = "";
            }
            Rescan(session);
            RefreshManifest(session);
            return true;
        }

        // ---- copy creation ----

        static bool CreateCopy(AutoOptimizeSession session, IList<AutoOp> ops, out string folder,
            out string[] copyScenes, Dictionary<string, string> assetCopies)
        {
            folder = FreeFolder(session);
            copyScenes = new string[0];
            var previousScenes = session.copyScenes;
            try
            {
                EnsureFolder(AutoOptimizer.CopyRoot);
                string leaf = folder.Substring(AutoOptimizer.CopyRoot.Length + 1);
                if (AssetDatabase.CreateFolder(AutoOptimizer.CopyRoot, leaf) == "" && !AssetDatabase.IsValidFolder(folder))
                    throw new InvalidOperationException("Could not create the copy folder " + folder + " (it may already exist on disk).");
                if (Directory.Exists(folder) && !File.Exists(folder + "/" + AutoOptimizer.MarkerFile) &&
                    Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length > 0)
                    throw new InvalidOperationException("The copy folder " + folder + " already contains files that are not ours; refusing to use it.");

                var scenes = new List<string>();
                foreach (var original in session.originalScenes)
                {
                    string dest = folder + "/" + Path.GetFileName(original);
                    if (!AssetDatabase.CopyAsset(original, dest))
                        throw new InvalidOperationException("CopyAsset failed for scene " + original + " -> " + dest);
                    scenes.Add(dest);
                }
                // The marker lands only after the scene copies succeeded, so a foreign folder is
                // never claimed by an early marker write (review P2.7).
                WriteMarker(folder, session, "building", "");
                copyScenes = scenes.ToArray();
                // Targets resolve against the copy being built right now, not the previous one.
                session.copyScenes = copyScenes;

                foreach (var op in ops)
                    foreach (var assetPath in op.assetPaths)
                        CopyAssetOnce(session, folder, assetPath, assetCopies);

                var setup = EditorSceneManager.GetSceneManagerSetup();
                try
                {
                    OpenCopies(copyScenes);
                    foreach (var path in copyScenes)
                    {
                        var scene = SceneManager.GetSceneByPath(path);
                        RemapSceneAssets(scene, assetCopies);
                    }
                    foreach (var op in ops.OrderBy(o => o.tier))
                        ApplyOp(session, op, folder, assetCopies);
                    foreach (var path in copyScenes)
                    {
                        var scene = SceneManager.GetSceneByPath(path);
                        EditorSceneManager.MarkSceneDirty(scene);
                        if (!EditorSceneManager.SaveScene(scene))
                            throw new InvalidOperationException("Saving the copy scene failed: " + path);
                    }
                    AssetDatabase.SaveAssets();
                }
                finally
                {
                    SafeRestoreSetup(setup, session);
                }
                return true;
            }
            catch (Exception e)
            {
                session.copyScenes = previousScenes;
                session.failed = true;
                session.failedFolder = folder;
                session.failError = e.Message;
                session.failKey = "ui.auto.fail.createCopy";
                session.failArg = e.Message;
                try { WriteMarker(folder, session, "failed", e.Message); } catch (Exception) { }
                // Failure-time manifest: DeleteFailedFolder may delete only this exact content.
                session.failedManifest.Clear();
                try { AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); } catch (Exception) { }
                if (Directory.Exists(folder))
                    foreach (var pair in ManifestOf(folder)) session.failedManifest[pair.Key] = pair.Value;
                Debug.LogError("[SceneAudit] Optimization copy failed: " + e.Message + " The copy folder " + folder + " is marked failed; originals are untouched.");
                return false;
            }
        }

        // Closes any loaded scenes of the given copy folder and reopens the originals instead.
        static void CloseLoadedScenesOf(string folder, AutoOptimizeSession session)
        {
            bool any = LoadedScenes().Any(s => !string.IsNullOrEmpty(s.path) &&
                                               s.path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));
            if (!any) return;
            if (isolationSetup != null && isolationSetup.Any(s => !string.IsNullOrEmpty(s.path) &&
                                             s.path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase)))
                isolationSetup = null;
            OpenCopies(session.originalScenes);
        }

        // Restores a scene-manager setup, falling back to the originals when a scene in it is gone.
        static void SafeRestoreSetup(SceneSetup[] setup, AutoOptimizeSession session)
        {
            try { EditorSceneManager.RestoreSceneManagerSetup(setup); }
            catch (Exception e)
            {
                Debug.LogWarning("[SceneAudit] Could not restore the previous scene setup (" + e.Message + "); reopening the original scenes.");
                if (session != null && session.originalScenes.Length > 0) OpenCopies(session.originalScenes);
            }
        }

        static SceneSetup[] isolationSetup;

        // Opens the session copy for isolation (task 6.2); CloseCopy restores the user's setup.
        // The first loaded dirty or untitled scene by name/path, or "" — such a scene must never
        // be closed by a Single-mode open without an explicit refusal first.
        public static string FirstDirtyLoadedSceneName()
        {
            foreach (var scene in LoadedScenes())
                if (scene.isDirty || string.IsNullOrEmpty(scene.path))
                    return string.IsNullOrEmpty(scene.path) ? scene.name : scene.path;
            return "";
        }

        public static bool OpenCopy(AutoOptimizeSession session)
        {
            if (session == null || session.copyScenes.Length == 0) return false;
            if (LoadedScenes().Any(s => session.copyScenes.Contains(s.path))) return true;
            // Isolation opens the copy Single-mode, closing everything loaded: a dirty or untitled
            // scene anywhere would be closed — refuse by name before touching the setup.
            string dirty = FirstDirtyLoadedSceneName();
            if (dirty.Length > 0)
            {
                session.failed = true;
                session.failError = "Unsaved changes in an affected scene: " + dirty;
                session.failKey = "ui.auto.fail.dirtyScene";
                session.failArg = dirty;
                return false;
            }
            isolationSetup = EditorSceneManager.GetSceneManagerSetup();
            OpenCopies(session.copyScenes);
            return true;
        }

        public static bool CopyOpen(AutoOptimizeSession session)
        {
            return session != null && LoadedScenes().Any(s => session.copyScenes.Contains(s.path));
        }

        public static void CloseCopy()
        {
            if (isolationSetup == null) return;
            EditorSceneManager.RestoreSceneManagerSetup(isolationSetup);
            isolationSetup = null;
        }

        public static bool IsolationOpen { get { return isolationSetup != null; } }

        static void OpenCopies(string[] copyScenes)
        {
            for (int i = 0; i < copyScenes.Length; i++)
            {
                EditorSceneManager.OpenScene(copyScenes[i],
                    i == 0 ? OpenSceneMode.Single : OpenSceneMode.Additive);
                if (i == 0)
                {
                    var first = SceneManager.GetSceneByPath(copyScenes[i]);
                    EditorSceneManager.SetActiveScene(first);
                }
            }
        }

        static List<Scene> LoadedScenes()
        {
            var list = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) list.Add(scene);
            }
            return list;
        }

        static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            AssetDatabase.CreateFolder("Assets", "SceneAuditOptimized");
        }

        // A folder that already exists (ours or the user's) is never taken over: the next suffix wins.
        static string FreeFolder(AutoOptimizeSession session)
        {
            string first = session.originalScenes.Length > 0 ? Path.GetFileNameWithoutExtension(session.originalScenes[0]) : "scene";
            string tag = session.fingerprint.Length >= 8 ? session.fingerprint.Substring(0, 8) : "new";
            string basePath = AutoOptimizer.CopyRoot + "/" + Sanitize(first) + "-" + tag;
            string candidate = basePath;
            int n = 2;
            // Disk existence counts too: a folder Unity has not imported yet is still the user's.
            while (AssetDatabase.IsValidFolder(candidate) || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(candidate)) ||
                   Directory.Exists(candidate) || File.Exists(candidate))
                candidate = basePath + "-" + (n++);
            return candidate;
        }

        static string Sanitize(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
            return string.IsNullOrEmpty(name) ? "scene" : name;
        }

        static void CopyAssetOnce(AutoOptimizeSession session, string folder, string assetPath,
            Dictionary<string, string> assetCopies)
        {
            if (string.IsNullOrEmpty(assetPath) || assetCopies.ContainsKey(assetPath)) return;
            if (!File.Exists(assetPath)) return;
            string sub = "Other";
            var type = AssetDatabase.GetMainAssetTypeAtPath(assetPath);
            if (type == typeof(Material)) sub = "Materials";
            else if (type != null && typeof(Texture).IsAssignableFrom(type)) sub = "Textures";
            else if (type == typeof(Mesh)) sub = "Meshes";
            string dir = folder + "/" + sub;
            if (!AssetDatabase.IsValidFolder(dir))
                AssetDatabase.CreateFolder(folder, sub);
            string stem = Path.GetFileNameWithoutExtension(assetPath);
            string ext = Path.GetExtension(assetPath);
            string dest = dir + "/" + Sanitize(stem) + "-" + ShortHash(assetPath) + ext;
            int n = 2;
            while (File.Exists(dest) || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(dest)))
                dest = dir + "/" + Sanitize(stem) + "-" + ShortHash(assetPath) + "-" + (n++) + ext;
            if (!AssetDatabase.CopyAsset(assetPath, dest))
                throw new InvalidOperationException("CopyAsset failed for " + assetPath + " -> " + dest);
            assetCopies[assetPath] = dest;
        }

        static string ShortHash(string text)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text));
                return BitConverter.ToString(bytes).Replace("-", "").Substring(0, 6).ToLowerInvariant();
            }
        }

        // ---- marker: only a folder carrying this session's marker may be deleted by a rollback ----

        static void WriteMarker(string folder, AutoOptimizeSession session, string status, string error)
        {
            string path = folder + "/" + AutoOptimizer.MarkerFile;
            string json = "{\"fingerprint\":\"" + session.fingerprint + "\",\"sessionId\":\"" + session.sessionId +
                          "\",\"status\":\"" + status + "\",\"error\":\"" + Escape(error) + "\"}";
            File.WriteAllText(path, json);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        static string Escape(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Replace("\\", "\\\\").Replace("\"", "\\'").Replace("\n", " ").Replace("\r", " ");
        }

        public static bool FolderIsOurs(string folder, AutoOptimizeSession session)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            string normalized = folder.Replace('\\', '/');
            if (!normalized.StartsWith(AutoOptimizer.CopyRoot + "/", StringComparison.OrdinalIgnoreCase)) return false;
            string marker = folder + "/" + AutoOptimizer.MarkerFile;
            if (!File.Exists(marker)) return false;
            try
            {
                var text = File.ReadAllText(marker);
                return text.IndexOf("\"sessionId\":\"" + session.sessionId + "\"", StringComparison.Ordinal) >= 0 &&
                       text.IndexOf("\"fingerprint\":\"" + session.fingerprint + "\"", StringComparison.Ordinal) >= 0;
            }
            catch (Exception) { return false; }
        }

        // ---- remapping copy scene references to the copied assets ----

        static void RemapSceneAssets(Scene scene, Dictionary<string, string> assetCopies)
        {
            if (assetCopies.Count == 0 || !scene.IsValid()) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (materials[i] == null) continue;
                        string copy;
                        if (assetCopies.TryGetValue(AssetDatabase.GetAssetPath(materials[i]), out copy))
                        {
                            var loaded = AssetDatabase.LoadAssetAtPath<Material>(copy);
                            if (loaded != null) { materials[i] = loaded; changed = true; }
                        }
                    }
                    if (changed)
                    {
                        renderer.sharedMaterials = materials;
                        if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    }
                }
            // Copied materials point at copied textures.
            foreach (var pair in assetCopies)
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(pair.Value);
                if (material == null || material.shader == null) continue;
                int count = ShaderUtil.GetPropertyCount(material.shader);
                for (int i = 0; i < count; i++)
                {
                    if (ShaderUtil.GetPropertyType(material.shader, i) != ShaderUtil.ShaderPropertyType.TexEnv) continue;
                    var name = ShaderUtil.GetPropertyName(material.shader, i);
                    var texture = material.GetTexture(name);
                    if (texture == null) continue;
                    string copy;
                    if (assetCopies.TryGetValue(AssetDatabase.GetAssetPath(texture), out copy))
                    {
                        var loadedTex = AssetDatabase.LoadAssetAtPath<Texture>(copy);
                        if (loadedTex != null) material.SetTexture(name, loadedTex);
                    }
                }
                EditorUtility.SetDirty(material);
            }
        }

        // ---- applying one operation inside the copy ----

        static Scene CopySceneFor(AutoOptimizeSession session, string objectKey, out string objectPath)
        {
            var parts = objectKey.Split(new[] { '|' }, 2);
            objectPath = parts.Length == 2 ? parts[1] : objectKey;
            string original = parts.Length == 2 ? parts[0] : "";
            int index = Array.IndexOf(session.originalScenes, original);
            if (index < 0 || index >= session.copyScenes.Length) return default(Scene);
            return SceneManager.GetSceneByPath(session.copyScenes[index]);
        }

        static GameObject[] Targets(AutoOptimizeSession session, AutoOp op)
        {
            var list = new List<GameObject>();
            foreach (var key in op.objectKeys)
            {
                string path;
                var scene = CopySceneFor(session, key, out path);
                if (!scene.IsValid()) continue;
                var go = AutoOptimizer.FindByPath(scene, path);
                if (go != null && !list.Contains(go)) list.Add(go);
            }
            return list.ToArray();
        }

        static void RecordOverride(UnityEngine.Object target)
        {
            var go = target as GameObject;
            if (go == null)
            {
                var component = target as Component;
                go = component != null ? component.gameObject : null;
            }
            if (go != null && PrefabUtility.IsPartOfPrefabInstance(go))
                PrefabUtility.RecordPrefabInstancePropertyModifications(go);
        }

        static void ApplyOp(AutoOptimizeSession session, AutoOp op, string folder, Dictionary<string, string> assetCopies)
        {
            switch (op.kind)
            {
                case AutoOpKind.Shadows: ApplyShadows(session, op); break;
                case AutoOpKind.LodDistances: ApplyLodDistances(session, op); break;
                case AutoOpKind.Instancing: ApplyInstancing(session, op, assetCopies); break;
                case AutoOpKind.DuplicateMaterials: ApplyDuplicateMaterials(session, op, assetCopies); break;
                case AutoOpKind.Textures: ApplyTexture(session, op, assetCopies); break;
                case AutoOpKind.StaticBatching: ApplyStatic(session, op); break;
                case AutoOpKind.Occlusion: ApplyOcclusion(session, op, folder); break;
                case AutoOpKind.Lighting: ApplyLighting(session, op); break;
                case AutoOpKind.LodGeneration: ApplyLodGeneration(session, op, folder); break;
                case AutoOpKind.MeshMerge: ApplyMeshMerge(session, op, folder, assetCopies); break;
            }
        }

        static void ApplyShadows(AutoOptimizeSession session, AutoOp op)
        {
            foreach (var go in Targets(session, op))
            {
                foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (op.offCast && renderer.shadowCastingMode != ShadowCastingMode.Off)
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    if (op.offReceive && renderer.receiveShadows) renderer.receiveShadows = false;
                    RecordOverride(renderer);
                }
                if (op.offGi)
                {
                    var flags = GameObjectUtility.GetStaticEditorFlags(go);
                    GameObjectUtility.SetStaticEditorFlags(go, flags & ~StaticEditorFlags.ContributeGI);
                    RecordOverride(go);
                }
            }
        }

        static void ApplyLodDistances(AutoOptimizeSession session, AutoOp op)
        {
            foreach (var go in Targets(session, op))
            {
                var group = go.GetComponent<LODGroup>();
                if (group == null && PrefabUtility.IsPartOfPrefabInstance(go))
                {
                    PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    group = go.GetComponent<LODGroup>();
                }
                if (group == null) continue;
                var lods = group.GetLODs();
                if (lods == null || op.newTransitions == null || op.newTransitions.Length != lods.Length)
                {
                    op.applyNote = "transition count changed in the copy - skipped";
                    continue;
                }
                for (int i = 0; i < lods.Length; i++)
                    lods[i] = new LOD(op.newTransitions[i], lods[i].renderers);
                group.SetLODs(lods);
                RecordOverride(group);
            }
        }

        // The copy-scene operations take the session to resolve targets inside the copy.
        static void ApplyInstancing(AutoOptimizeSession session, AutoOp op, Dictionary<string, string> assetCopies)
        {
            string copy;
            if (op.assetPaths.Count == 0 || !assetCopies.TryGetValue(op.assetPaths[0], out copy))
            {
                op.applyNote = "copied material missing - skipped";
                return;
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(copy);
            if (material == null) { op.applyNote = "copied material unloadable - skipped"; return; }
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
        }

        static void ApplyDuplicateMaterials(AutoOptimizeSession session, AutoOp op, Dictionary<string, string> assetCopies)
        {
            Material keep = null;
            string keepCopy;
            if (assetCopies.TryGetValue(op.keepAssetPath, out keepCopy))
                keep = AssetDatabase.LoadAssetAtPath<Material>(keepCopy);
            if (keep == null) { op.applyNote = "kept material copy missing - skipped"; return; }
            // RemapSceneAssets already pointed the copy scene at the copied drop materials, so the
            // comparison has to run against the copies' paths, not the originals' (review P1.1).
            var drops = new HashSet<string>();
            foreach (var drop in op.dropAssetPaths)
            {
                drops.Add(drop);
                string dropCopy;
                if (assetCopies.TryGetValue(drop, out dropCopy)) drops.Add(dropCopy);
            }
            int replaced = 0;
            foreach (var go in Targets(session, op))
            {
                foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (materials[i] == null) continue;
                        if (drops.Contains(AssetDatabase.GetAssetPath(materials[i]))) { materials[i] = keep; changed = true; replaced++; }
                    }
                    if (changed)
                    {
                        renderer.sharedMaterials = materials;
                        RecordOverride(renderer);
                    }
                }
            }
            op.applyNote = replaced + " material slots now use the kept copy";
        }

        static void ApplyTexture(AutoOptimizeSession session, AutoOp op, Dictionary<string, string> assetCopies)
        {
            string copy;
            if (op.assetPaths.Count == 0 || !assetCopies.TryGetValue(op.assetPaths[0], out copy))
            {
                op.applyNote = "copied texture missing - skipped";
                return;
            }
            var before = AssetDatabase.LoadAssetAtPath<Texture>(copy);
            double beforeMB = before != null ? FixGain.TextureMB(before) : 0;
            var importer = AssetImporter.GetAtPath(copy) as TextureImporter;
            if (importer == null) { op.applyNote = "no texture importer on the copy - skipped"; return; }
            var settings = importer.GetPlatformTextureSettings("Standalone");
            settings.overridden = true;
            if (op.newMaxSize > 0) settings.maxTextureSize = op.newMaxSize;
            if (op.newFormat >= 0) settings.format = (TextureImporterFormat)op.newFormat;
            importer.SetPlatformTextureSettings(settings);
            importer.SaveAndReimport();
            var after = AssetDatabase.LoadAssetAtPath<Texture>(copy);
            double afterMB = after != null ? FixGain.TextureMB(after) : beforeMB;
            op.realizedMB = Math.Max(0, beforeMB - afterMB);
        }

        static void ApplyStatic(AutoOptimizeSession session, AutoOp op)
        {
            foreach (var go in Targets(session, op))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(go);
                GameObjectUtility.SetStaticEditorFlags(go, flags | StaticEditorFlags.BatchingStatic);
                RecordOverride(go);
            }
        }

        static void ApplyOcclusion(AutoOptimizeSession session, AutoOp op, string folder)
        {
            foreach (var go in Targets(session, op))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(go);
                GameObjectUtility.SetStaticEditorFlags(go, flags | (StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic));
                RecordOverride(go);
            }
            if (!AutoOptimizer.BakeAvailable(session.occlusionProbe))
            {
                op.applyNote = "preparation only - manual Bake in the Occlusion Culling window required";
                return;
            }
            try
            {
                // Compute() bakes every loaded scene: only ever call it when exclusively the copy
                // scenes built for this session are loaded (originals are closed by CreateCopy).
                var loaded = LoadedScenes();
                bool onlyCopies = loaded.Count > 0 && loaded.All(s =>
                    !string.IsNullOrEmpty(folder) &&
                    s.path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));
                if (!onlyCopies)
                {
                    op.prepOnly = true;
                    op.applyNote = "bake skipped - original scenes are loaded; preparation only in the copy";
                    return;
                }
                long umbra = AutoOptimizer.BakeOcclusionInCopy(session.occlusionProbe, folder);
                if (umbra > 0)
                {
                    op.prepOnly = false;
                    op.applyNote = "occlusion baked in the copy (umbra " + umbra + " bytes)";
                }
                else
                {
                    op.prepOnly = true;
                    op.applyNote = "bake produced no data in the copy - preparation only, manual Bake required";
                }
            }
            catch (Exception e)
            {
                op.prepOnly = true;
                op.applyNote = "bake failed (" + e.GetBaseException().Message + ") - preparation only, manual Bake required";
            }
        }

        static void ApplyLighting(AutoOptimizeSession session, AutoOp op)
        {
            foreach (var go in Targets(session, op))
            {
                if (op.lightAction == "softToHard")
                {
                    var light = go.GetComponent<Light>();
                    if (light != null) { light.shadows = LightShadows.Hard; RecordOverride(light); }
                }
                else if (op.lightAction == "receiveGiProbes")
                {
                    var renderer = go.GetComponent<MeshRenderer>();
                    if (renderer != null) { renderer.receiveGI = ReceiveGI.LightProbes; RecordOverride(renderer); }
                }
                else if (op.lightAction == "probeBox")
                {
                    var probe = go.GetComponent<ReflectionProbe>();
                    if (probe != null && !probe.boxProjection) { probe.boxProjection = true; RecordOverride(probe); }
                }
            }
        }

        static void ApplyLodGeneration(AutoOptimizeSession session, AutoOp op, string folder)
        {
            foreach (var go in Targets(session, op))
            {
                var renderer = go.GetComponent<MeshRenderer>();
                if (renderer == null) continue;
                var mesh = AuditContext.MeshOf(renderer);
                if (mesh == null) continue;
                if (PrefabUtility.IsPartOfPrefabInstance(go))
                    PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var decimated = MeshDecimator.Decimate(mesh, op.factor, mesh.name + "-LODgen");
                if (decimated == null)
                {
                    op.applyNote = "decimation produced nothing - skipped";
                    continue;
                }
                string meshDir = folder + "/Meshes";
                if (!AssetDatabase.IsValidFolder(meshDir)) AssetDatabase.CreateFolder(folder, "Meshes");
                string dest = meshDir + "/" + Sanitize(mesh.name) + "-" + op.id + ".asset";
                int n = 2;
                while (File.Exists(dest)) dest = meshDir + "/" + Sanitize(mesh.name) + "-" + op.id + "-" + (n++) + ".asset";
                AssetDatabase.CreateAsset(decimated, dest);
                long after = MeshDecimator.Triangles(decimated);
                op.trisAfter = after;
                op.realizedTris = Math.Max(0, op.trisBefore - after);

                var group = go.GetComponentInParent<LODGroup>();
                var newRenderer = AddLodRenderer(go, renderer, decimated);
                InsertLodLevel(go, group, renderer, newRenderer);
            }
        }

        static MeshRenderer AddLodRenderer(GameObject source, MeshRenderer sourceRenderer, Mesh mesh)
        {
            var clone = new GameObject(source.name + "-LODgen");
            clone.transform.parent = source.transform.parent;
            clone.transform.position = source.transform.position;
            clone.transform.rotation = source.transform.rotation;
            clone.transform.localScale = source.transform.localScale;
            var filter = clone.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = clone.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = sourceRenderer.sharedMaterials;
            renderer.shadowCastingMode = sourceRenderer.shadowCastingMode;
            renderer.receiveShadows = sourceRenderer.receiveShadows;
            return renderer;
        }

        static void InsertLodLevel(GameObject go, LODGroup group, MeshRenderer original, MeshRenderer generated)
        {
            if (group == null)
            {
                group = go.GetComponent<LODGroup>();
                if (group == null) group = go.AddComponent<LODGroup>();
                group.SetLODs(new[]
                {
                    new LOD(0.6f, new[] { original }),
                    new LOD(0.3f, new[] { generated })
                });
                return;
            }
            var lods = group.GetLODs().ToList();
            float at = 0.3f;
            if (lods.Count >= 2)
            {
                float first = lods[1].screenRelativeTransitionHeight;
                float top = lods[0].screenRelativeTransitionHeight > 0f ? lods[0].screenRelativeTransitionHeight : 1f;
                at = (top + first) * 0.5f;
                if (at <= first) at = first * 0.5f;
            }
            else if (lods.Count == 1)
            {
                at = (lods[0].screenRelativeTransitionHeight > 0f ? lods[0].screenRelativeTransitionHeight : 1f) * 0.5f;
            }
            lods.Insert(1, new LOD(at, new[] { generated }));
            // Strictly decreasing transitions, whatever the source group held.
            for (int i = 1; i < lods.Count; i++)
            {
                float prev = i == 1 ? 1f : lods[i - 1].screenRelativeTransitionHeight;
                if (lods[i].screenRelativeTransitionHeight >= prev)
                    lods[i] = new LOD(prev * 0.5f, lods[i].renderers);
            }
            group.SetLODs(lods.ToArray());
        }

        static void ApplyMeshMerge(AutoOptimizeSession session, AutoOp op, string folder, Dictionary<string, string> assetCopies)
        {
            var renderers = new List<MeshRenderer>();
            foreach (var go in Targets(session, op))
            {
                var renderer = go.GetComponent<MeshRenderer>();
                if (renderer != null) renderers.Add(renderer);
            }
            long realized = 0;
            var byScene = renderers.GroupBy(r => r.gameObject.scene.path);
            foreach (var sceneGroup in byScene)
            {
                var list = sceneGroup.ToList();
                if (list.Count < 2) continue;
                long groupSlots = 0;
                foreach (var r in list) groupSlots += SceneAuditor.SlotCount(r);
                var first = list[0];
                var parent = first.transform.parent;
                // No merged object is created until at least two instances are really merged (3.3.0).
                var inverseParent = parent != null ? parent.worldToLocalMatrix : Matrix4x4.identity;
                var instances = new List<CombineInstance>();
                var materials = new List<Material>();
                foreach (var renderer in list)
                {
                    var go = renderer.gameObject;
                    if (PrefabUtility.IsPartOfPrefabInstance(go))
                        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    var mesh = AuditContext.MeshOf(renderer);
                    if (mesh == null) continue;
                    instances.Add(new CombineInstance
                    {
                        mesh = mesh,
                        transform = inverseParent * renderer.transform.localToWorldMatrix
                    });
                    foreach (var m in renderer.sharedMaterials) if (m != null && !materials.Contains(m)) materials.Add(m);
                }
                if (instances.Count < 2) continue;
                var merged = new GameObject("Merged-" + Sanitize(first.sharedMaterials[0].name));
                if (parent != null) merged.transform.parent = parent;
                merged.transform.localPosition = Vector3.zero;
                merged.transform.localRotation = Quaternion.identity;
                merged.transform.localScale = Vector3.one;
                var combined = new Mesh { name = "MergedMesh-" + op.id };
                combined.CombineMeshes(instances.ToArray(), true, true);
                string meshDir = folder + "/Meshes";
                if (!AssetDatabase.IsValidFolder(meshDir)) AssetDatabase.CreateFolder(folder, "Meshes");
                string dest = meshDir + "/Merged-" + op.id + ".asset";
                int suffix = 2;
                while (File.Exists(dest)) dest = meshDir + "/Merged-" + op.id + "-" + (suffix++) + ".asset";
                AssetDatabase.CreateAsset(combined, dest);

                var filter = merged.AddComponent<MeshFilter>();
                filter.sharedMesh = combined;
                var mergedRenderer = merged.AddComponent<MeshRenderer>();
                Material chosen = materials.Count > 0 ? materials[0] : null;
                string chosenPath = chosen != null ? AssetDatabase.GetAssetPath(chosen) : "";
                string copy;
                if (assetCopies.TryGetValue(chosenPath, out copy))
                {
                    var loaded = AssetDatabase.LoadAssetAtPath<Material>(copy);
                    if (loaded != null) chosen = loaded;
                }
                mergedRenderer.sharedMaterial = chosen;
                realized += Math.Max(0, groupSlots - 1);
                foreach (var renderer in list) UnityEngine.Object.DestroyImmediate(renderer.gameObject);
            }
            op.realizedDrawCalls = realized;
            op.applyNote = "merged in the copy; triangles unchanged";
        }

        // ---- rescan of the copy under the same conditions (task 3.5) ----

        public static bool Rescan(AutoOptimizeSession session)
        {
            if (string.IsNullOrEmpty(session.copyFolder) || session.copyScenes.Length == 0) return false;
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                OpenCopies(session.copyScenes);
                var scenes = LoadedScenes()
                    .Where(s => session.copyScenes.Contains(s.path))
                    .ToList();
                var audit = SceneAuditor.RunFullAudit(session.budgets, false, scenes, null);
                var after = new AutoMaxima();
                if (audit != null)
                {
                    after.sceneTris = audit.sceneTris;
                    after.drawCalls = audit.drawCallEstimate;
                    after.textureMB = audit.textureMemoryMB;
                }
                // Viewpoint maxima on the copy with the same points and directions as the analysis.
                var set = ViewpointSet.Load(session.copyScenes);
                // Same points as the analysis: same kinds, yaw/pitch and direction modes; the
                // maxima below use the same subset as "before" (was estimated, inside the zone).
                var clones = session.points.Select(p => new Viewpoint
                {
                    id = Guid.NewGuid().ToString("N"),
                    kind = p.kind,
                    number = 1,
                    objectName = p.objectName ?? "",
                    position = p.position,
                    hasYaw = p.hasYaw,
                    yaw = p.yaw,
                    pitch = p.pitch,
                    dirMode = p.dirMode
                }).ToList();
                set.points = clones;
                foreach (var point in set.points) point.ClearEstimate();
                if (set.points.Count > 0)
                {
                    ViewpointEstimator.Estimate(set, set.points, session.walls, null, session.budgets);
                    long maxTris = 0;
                    int maxDc = 0;
                    bool any = false;
                    for (int i = 0; i < clones.Count; i++)
                    {
                        var point = clones[i];
                        var snapshot = session.points[i];
                        if (!point.Estimated || !snapshot.wasEstimated || snapshot.outsideZone) continue;
                        any = true;
                        maxTris = Math.Max(maxTris, ViewpointEstimator.MaxTris(point));
                        maxDc = Math.Max(maxDc, ViewpointEstimator.MaxDrawCalls(point));
                    }
                    after.hasFrame = any;
                    after.frameTris = maxTris;
                    after.frameDrawCalls = maxDc;
                }
                session.after = after;
                session.hasAfter = true;
                UnityEngine.Object.DestroyImmediate(set);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SceneAudit] Rescan of the optimization copy failed: " + e.Message);
                return false;
            }
            finally
            {
                SafeRestoreSetup(setup, session);
            }
        }
    }
}
