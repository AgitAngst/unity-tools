using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;

namespace UnityTools.SceneOptimization
{
    // Scripts of the project that set the frame rate themselves: in VR the headset runtime paces the frames.
    public static class FrameRateScripts
    {
        public const string TargetFrameRate = "Application.targetFrameRate";
        public const string VSyncCount = "QualitySettings.vSyncCount";

        static readonly Regex Comments = new Regex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline);
        static readonly Regex SetsTarget = new Regex(@"\bApplication\s*\.\s*targetFrameRate\s*=(?!=)");
        static readonly Regex SetsVSync = new Regex(@"\bQualitySettings\s*\.\s*vSyncCount\s*=(?!=)");

        // What each script assigns, by path and a hash of its text: write time alone is not enough —
        // a file restored from version control can keep its old mtime with new contents (9.2).
        static readonly Dictionary<string, KeyValuePair<string, string[]>> cache = new Dictionary<string, KeyValuePair<string, string[]>>();

        // What the source assigns: TargetFrameRate, VSyncCount or nothing; comments and string or
        // char literals do not count (an assignment text inside a literal is data, not code).
        public static string[] Assigned(string source)
        {
            var code = StripNonCode(source ?? "");
            var found = new List<string>();
            if (SetsTarget.IsMatch(code)) found.Add(TargetFrameRate);
            if (SetsVSync.IsMatch(code)) found.Add(VSyncCount);
            return found.ToArray();
        }

        // The files that assign either, with what they assign.
        public static List<KeyValuePair<string, string[]>> Find(IEnumerable<string> files)
        {
            var result = new List<KeyValuePair<string, string[]>>();
            foreach (var file in files)
            {
                if (!File.Exists(file)) continue;
                string text;
                try { text = File.ReadAllText(file); }
                catch (IOException) { continue; }
                var hash = HashOf(text);
                KeyValuePair<string, string[]> known;
                string[] assigned;
                if (cache.TryGetValue(file, out known) && known.Key == hash) assigned = known.Value;
                else
                {
                    assigned = Assigned(text);
                    cache[file] = new KeyValuePair<string, string[]>(hash, assigned);
                }
                if (assigned.Length > 0) result.Add(new KeyValuePair<string, string[]>(file, assigned));
            }
            return result;
        }

        // One pass replacing comments and literals with spaces, so a pattern inside a comment, a
        // regular or verbatim string, an interpolated string or a char literal never matches.
        // Interpolated holes { ... } keep their code: they are real code again in C#.
        static string StripNonCode(string source)
        {
            var sb = new System.Text.StringBuilder(source.Length);
            int i = 0;
            while (i < source.Length)
            {
                char c = source[i];
                if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
                {
                    while (i < source.Length && source[i] != '\n') { sb.Append(' '); i++; }
                }
                else if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
                {
                    sb.Append("  "); i += 2;
                    while (i < source.Length && !(source[i] == '*' && i + 1 < source.Length && source[i + 1] == '/')) { sb.Append(source[i] == '\n' ? '\n' : ' '); i++; }
                    if (i < source.Length) { sb.Append("  "); i += 2; }
                }
                else if (c == '@' && i + 1 < source.Length && source[i + 1] == '"')
                {
                    sb.Append("  "); i += 2;
                    while (i < source.Length)
                    {
                        if (source[i] == '"')
                        {
                            if (i + 1 < source.Length && source[i + 1] == '"') { sb.Append("  "); i += 2; continue; }
                            sb.Append(' '); i++; break;
                        }
                        sb.Append(source[i] == '\n' ? '\n' : ' '); i++;
                    }
                }
                else if (c == '"' || (c == '$' && i + 1 < source.Length && source[i + 1] == '"'))
                {
                    if (c == '$') { sb.Append(' '); i++; }
                    sb.Append(' '); i++;
                    while (i < source.Length)
                    {
                        if (source[i] == '\\' && i + 1 < source.Length) { sb.Append("  "); i += 2; continue; }
                        if (source[i] == '"') { sb.Append(' '); i++; break; }
                        sb.Append(source[i] == '\n' ? '\n' : ' '); i++;
                    }
                }
                else if (c == '\'')
                {
                    sb.Append(' '); i++;
                    while (i < source.Length && source[i] != '\'')
                    {
                        if (source[i] == '\\' && i + 1 < source.Length) { sb.Append("  "); i += 2; continue; }
                        sb.Append(' '); i++;
                    }
                    if (i < source.Length) { sb.Append(' '); i++; }
                }
                else { sb.Append(c); i++; }
            }
            return sb.ToString();
        }

        static string HashOf(string text)
        {
            unchecked
            {
                uint h = 2166136261u;
                foreach (var c in text ?? "")
                {
                    h = (h ^ (uint)c) * 16777619u;
                    h = (h ^ (uint)(c >> 8)) * 16777619u;
                }
                return h.ToString("x8") + ":" + (text != null ? text.Length : 0);
            }
        }

        // C# scripts of the project in Assets/.
        public static IEnumerable<string> ProjectScripts()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) yield return path;
            }
        }
    }
}
