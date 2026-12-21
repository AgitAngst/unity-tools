using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace UnityTools.Atlas
{
    public static class AtlasShots
    {
        static AtlasWindow window;
        static int step;
        static double next;
        static System.Diagnostics.Process capture;
        static readonly string[] Names = { "empty", "objects", "narrow", "atlas", "atlas-en", "tile", "settings", "confirm", "warning", "uv" };
        static Renderer warning, repeated;

        static void Field(string name, object value)
        {
            typeof(AtlasWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(window, value);
        }

        public static void Run()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ATLAS_SHOT_SCRIPT"))) return;
            window = ScriptableObject.CreateInstance<AtlasWindow>();
            window.titleContent = new GUIContent("Texture Atlas Builder");
            window.ShowUtility();
            window.position = new Rect(110, 110, 840, 600);
            Strings.Russian = true;
            next = EditorApplication.timeSinceStartup + 2;
            EditorApplication.update += Capture;
        }

        static void Populate()
        {
            var root = new GameObject("Workshop");
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right, Vector3.one },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.right, Vector2.one }, subMeshCount = 2 };
            mesh.SetTriangles(new[] { 0, 1, 2 }, 0);
            mesh.SetTriangles(new[] { 1, 2, 3 }, 1);
            string[] materials = { "Walnut", "Ceramic", "Copper", "Slate", "Enamel", "Oak", "Granite", "Glass" };
            string[] objects = { "Cabinet", "Handle", "Lamp", "Table top", "Floor" };
            var colors = new[] { Color.gray, Color.white, new Color(.85f,.48f,.26f), new Color(.16f,.29f,.33f),
                new Color(.34f,.64f,.55f), new Color(.86f,.72f,.51f), Color.gray, Color.white };
            for (int i = 0; i < objects.Length; i++)
            {
                var go = new GameObject(objects[i], typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root.transform);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var slots = new Material[2];
                for (int j = 0; j < 2; j++)
                {
                    int k = (2 * i + j) % colors.Length;
                    var m = new Material(Shader.Find(i == 0 ? "Autodesk Interactive" : "Standard"));
                    m.name = materials[k];
                    m.color = colors[k];
                    if (i == 3) m.mainTextureScale = Vector2.one * 2;
                    if (i == 4) m.EnableKeyword("_PARALLAXMAP");
                    int size = k == 2 ? 256 : 128;
                    var texture = new Texture2D(size, size) { name = m.name + "_Albedo" };
                    var pixels = new Color[size * size];
                    for (int p = 0; p < pixels.Length; p++)
                        pixels[p] = Color.white * (.72f + .28f * Mathf.PerlinNoise((p % size) * .06f, p / size * .22f));
                    texture.SetPixels(pixels);
                    texture.Apply();
                    m.mainTexture = texture;
                    slots[j] = m;
                }
                go.GetComponent<MeshRenderer>().sharedMaterials = slots;
                if (i == 4) warning = go.GetComponent<MeshRenderer>();
                if (i == 3) repeated = go.GetComponent<MeshRenderer>();
            }
            window.Add(new[] { root });
        }

        static void Capture()
        {
            if (EditorApplication.timeSinceStartup < next) return;
            try
            {
                string path = Path.GetFullPath("shots/" + Names[step] + ".png");
                var script = Environment.GetEnvironmentVariable("ATLAS_SHOT_SCRIPT");
                var title = step >= 8 ? "Подсказка по атласу" : step == 7 ? "Create copies" : "Texture Atlas Builder";
                var info = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" -Title \"" + title + "\" -Out \"" + path + "\"")
                    { UseShellExecute = false, CreateNoWindow = true };
                if (capture == null) { capture = System.Diagnostics.Process.Start(info); return; }
                if (!capture.HasExited)
                {
                    if (EditorApplication.timeSinceStartup > next + 12) throw new TimeoutException(path);
                    return;
                }
                if (capture.ExitCode != 0) throw new IOException(path);
                capture.Dispose();
                capture = null;
                ++step;
                if (step == Names.Length)
                {
                    Debug.Log("[AtlasTests] PASS Shots");
                    EditorApplication.Exit(0);
                    return;
                }
                if (step == 1) Populate();
                if (step == 2 || step == 4) window.position = new Rect(110, 110, 560, 460);
                if (step == 3)
                {
                    window.position = new Rect(110, 110, 900, 620);
                    var plan = window.Scan();
                    Field("plan", plan);
                    Field("sheet", 1);
                    Field("selected", plan.Sheets[1].Tiles[0]);
                    Field("preview", AtlasBake.Render(plan.Sheets[1], 0));
                    Field("tab", 1);
                }
                if (step == 4) Strings.Russian = false;
                if (step == 5) Field("viewMode", 2);
                if (step == 6) Field("tab", 2);
                if (step == 7)
                {
                    var current = window.Scan();
                    Field("plan", current);
                    AtlasConfirm.ShowFor(window, current);
                }
                if (step >= 8)
                {
                    foreach (var w in Resources.FindObjectsOfTypeAll<AtlasAdvice>()) w.Close();
                    Strings.Russian = true;
                    AtlasAdvice.Open(window, step == 8 ? warning : repeated);
                }
                window.Repaint();
                next = EditorApplication.timeSinceStartup + 1;
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }
    }
}
