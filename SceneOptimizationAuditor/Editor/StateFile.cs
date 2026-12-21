using System;
using System.IO;
using UnityEngine;

namespace UnityTools.SceneOptimization
{
    // One write pattern for every state file (budgets, accepted problems, history): a temporary file
    // next to the target, then replace. An interrupted write leaves the previous complete file.
    // A file that could not be read on load is kept as a .broken-<date> copy before the first save
    // overwrites it, so broken JSON is never silently lost (3.3.0, design D2).
    static class StateFile
    {
        public static string BrokenBackupPath(string path)
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            var backup = path + ".broken-" + stamp;
            int n = 1;
            while (File.Exists(backup)) backup = path + ".broken-" + stamp + "-" + (++n);
            return backup;
        }

        // Backs up an unreadable original once. Returns the backup path, "" when there is nothing
        // to back up, or null when the backup FAILED — callers must then abort the save instead of
        // overwriting the unreadable original (loadBroken stays set for the next attempt).
        public static string BackupBroken(string path, ref bool loadBroken)
        {
            if (!loadBroken || !File.Exists(path)) { loadBroken = false; return ""; }
            try
            {
                var backup = BrokenBackupPath(path);
                File.Copy(path, backup, false);
                Debug.LogWarning("[SceneAudit] The unreadable file " + path + " was kept as " + backup + " before saving.");
                loadBroken = false;
                return backup;
            }
            catch (Exception e)
            {
                Debug.LogError("[SceneAudit] Could not keep a .broken copy of " + path + ": " + e.Message + " The save was aborted; the unreadable file was kept.");
                return null;
            }
        }

        public static bool WriteAtomic(string path, string content)
        {
            var tmp = path + ".tmp";
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(tmp, content);
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[SceneAudit] Could not save " + path + ": " + e.Message + " The previous file was kept.");
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
                return false;
            }
        }
    }
}
