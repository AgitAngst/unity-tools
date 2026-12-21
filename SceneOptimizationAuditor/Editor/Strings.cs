using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace UnityTools.SceneOptimization
{
    public enum Lang { En = 0, Ru = 1 }

    // Every window text in English and Russian. Console and log output stays English and is not here.
    public static partial class Strings
    {
        const string LangPref = "UnityTools.SceneAudit.Lang";

        static readonly Dictionary<string, string[]> table = new Dictionary<string, string[]>();
        static bool langLoaded;
        static Lang lang;

        public static Lang Current
        {
            get
            {
                if (!langLoaded)
                {
                    var fallback = Application.systemLanguage == SystemLanguage.Russian ? Lang.Ru : Lang.En;
                    lang = (Lang)EditorPrefs.GetInt(LangPref, (int)fallback);
                    langLoaded = true;
                }
                return lang;
            }
            set
            {
                lang = value;
                langLoaded = true;
                EditorPrefs.SetInt(LangPref, (int)value);
            }
        }

        public static bool Has(string key) { return table.ContainsKey(key); }

        public static IEnumerable<string> Keys { get { return table.Keys; } }

        public static string Get(string key)
        {
            string[] texts;
            if (key != null && table.TryGetValue(key, out texts)) return texts[(int)Current];
            return key ?? "";
        }

        public static string Format(string key, params object[] args)
        {
            var text = Get(key);
            if (args == null || args.Length == 0) return text;
            try
            {
                return string.Format(CultureInfo.InvariantCulture, text, args);
            }
            catch (FormatException e)
            {
                Debug.LogError("[SceneAudit] Bad string format for key '" + key + "': " + e.Message);
                return StripPlaceholders(text);
            }
        }

        public static string CategoryName(Category category) { return Get("cat." + category); }

        public static string SeverityName(Severity severity) { return Get("sev." + severity); }

        static void Add(string key, string en, string ru) { table[key] = new[] { en, ru }; }

        // Any "{digits}" left after a failed format goes, whatever the index (4.4).
        static string StripPlaceholders(string text)
        {
            var sb = new System.Text.StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '{')
                {
                    int j = i + 1;
                    while (j < text.Length && char.IsDigit(text[j])) j++;
                    if (j > i + 1 && j < text.Length && text[j] == '}') { i = j; continue; }
                }
                sb.Append(text[i]);
            }
            return sb.ToString();
        }

        static Strings()
        {
            AddUi();
            AddDrawCalls();
            AddMeshes();
            AddTextures();
            AddLighting();
            AddPhysics();
            AddAnimators();
            AddAudio();
            AddVr();
            AddGeneral();
            AddAssets();
            AddTitles();
            AddViewpoints();
            AddLight();
            AddHeavy();
            AddParticles();
            AddShaders();
            AddReflections();
            AddScope();
            AddGain();
            AddHelp();
            AddCheckHelp();
            AddHeadset();
            AddTerrain();
            AddShadows();
            AddRecheck();
            AddZone();
            AddAutoOptimize();
            AddSafety();
            AddPolish();
        }

        // A number with its noun: "{0} row|{0} rows" in English, three forms in Russian (1 · 2–4 · 5–20).
        public static string Count(string key, long n)
        {
            var forms = Get(key).Split('|');
            int form;
            if (Current == Lang.Ru && forms.Length >= 3)
            {
                long ones = Math.Abs(n) % 10, tens = Math.Abs(n) % 100;
                form = ones == 1 && tens != 11 ? 0 : ones >= 2 && ones <= 4 && (tens < 12 || tens > 14) ? 1 : 2;
            }
            else form = n == 1 ? 0 : forms.Length - 1;
            var formText = forms[Math.Min(form, forms.Length - 1)];
            try { return string.Format(CultureInfo.InvariantCulture, formText, n); }
            catch (FormatException e)
            {
                Debug.LogError("[SceneAudit] Bad string format for key '" + key + "': " + e.Message);
                return StripPlaceholders(formText);
            }
        }
    }
}
