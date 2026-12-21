using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityTools.Atlas
{
    public static class AtlasTests
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new Exception("[AtlasTests] " + message);
        }

        static void Near(float a, float b, string label)
        {
            Require(Math.Abs(a - b) < .016f, label + ": " + a + " expected " + b);
        }

        static Texture2D Pattern(int size, Color c)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            t.SetPixels(Enumerable.Repeat(c, size * size).ToArray());
            t.Apply(false, true);
            return t;
        }

        static void Repeats(GameObject root, Mesh mesh, MeshRenderer renderer)
        {
            var m = new Material(Shader.Find("Standard"));
            var stripes = new Texture2D(4, 2, TextureFormat.RGBA32, false, true)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            stripes.SetPixels(Enumerable.Range(0, 8).Select(i => new Color(i / 8f, 0, 0, i / 8f)).ToArray());
            stripes.Apply(false, true);
            m.mainTexture = stripes;
            m.SetTexture("_MetallicGlossMap", stripes);
            m.EnableKeyword("_METALLICGLOSSMAP");
            m.mainTextureScale = new Vector2(-2, 1);
            m.mainTextureOffset = new Vector2(.25f, .5f);
            mesh.uv = new[] { new Vector2(-1,0), Vector2.right, Vector2.up, new Vector2(2,1) };
            renderer.sharedMaterials = new[] { m, m };
            var plan = new AtlasPlan(new[] { root }, new HashSet<Renderer>(), 512, 2);
            var tile = plan.Tiles[m];
            var rect = tile.Rect;
            Require(plan.Fits && tile.Transformed && rect.width == 24 && rect.height == 2, "shared UV bounds");
            var color = AtlasBake.Render(tile.Sheet, 0);
            var metal = AtlasBake.Render(tile.Sheet, 2);
            for (int x = 0; x < 24; x++)
            for (int y = 0; y < 2; y++)
            {
                float value = ((24 - x) % 4 + 4 * (1 - y)) / 8f;
                Near(color.GetPixel(rect.x + x, rect.y + y).a, value, "negative tiling and offset");
                Near(metal.GetPixel(rect.x + x, rect.y + y).r, value, "repeated metallic");
            }
            Object.DestroyImmediate(color);
            Object.DestroyImmediate(metal);
            var folder = AtlasExport.Save(plan, () => { });
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/Model_1.prefab");
            var baked = prefab.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            Require(baked.mainTextureScale == Vector2.one && baked.mainTextureOffset == Vector2.zero &&
                m.mainTextureScale.x == -2 && m.mainTextureOffset.y == .5f, "neutral copy, original preserved");
            var copy = prefab.GetComponentInChildren<MeshFilter>().sharedMesh;
            Near(copy.uv.Min(v => v.x) * tile.Sheet.Size, rect.x, "UV min");
            Near(copy.uv.Max(v => v.x) * tile.Sheet.Size, rect.xMax, "UV max");
            Require(copy.uv2.SequenceEqual(mesh.uv2) && mesh.uv[0].x == -1, "secondary UV and original unchanged");
            AssetDatabase.DeleteAsset(folder);
            stripes.wrapMode = TextureWrapMode.Clamp;
            var clamp = AtlasBake.Render(tile.Sheet, 2);
            Near(clamp.GetPixel(rect.x, rect.y).r, 7 / 8f, "clamp high");
            Near(clamp.GetPixel(rect.xMax - 1, rect.y).r, .5f, "clamp low");
            Object.DestroyImmediate(clamp);
            m.mainTextureScale = new Vector2(60, 0);
            var full = new AtlasPlan(new[] { root }, new HashSet<Renderer>(), 512, 2);
            var fit = new AtlasPlan(new[] { root }, new HashSet<Renderer>(), 512, 2, fit: true);
            Require(!full.Fits && fit.Fits && fit.Sheets[0].Scale < 1 && fit.Tiles[m].Rect.width <= 508, "opt-in scaling");
            renderer.sharedMaterials = new[] { m, null };
            var issue = new AtlasPlan(new[] { root }, new HashSet<Renderer>(), 512, 2).Rows.Single();
            Require(issue.ProblemSlot == 1 && issue.Issue == "missing", "warning slot");
            foreach (var code in new[] { "mesh", "missing", "skin", "uv", "transform", "uv0", "detail", "parallax", "layout",
                "standard", "override", "slots", "blend", "triangles", "streams", "specular", "effects", "texture", "tangent" })
                Require(Strings.Reason(code).Length > 0 && AtlasAdvice.ActionFor(code) != AtlasAdvice.ActionFor(""), "help " + code);
        }

        static void Filtering(GameObject root, MeshRenderer renderer)
        {
            var m = new Material(Shader.Find("Standard"));
            m.EnableKeyword("_METALLICGLOSSMAP");
            m.mainTextureScale = new Vector2(2, 1);
            renderer.sharedMaterials = new[] { m, m };
            foreach (int width in new[] { 8, 1024 })
            foreach (bool mip in new[] { false, true })
            {
                var mask = new Texture2D(width, 8, TextureFormat.RGBA32, mip, true);
                mask.SetPixels(Enumerable.Range(0, width * 8).Select(i =>
                    (width == 8 ? i % 8 < 4 : i % 2 == 0) ? Color.black : Color.white).ToArray());
                mask.Apply(true, true);
                m.SetTexture("_MetallicGlossMap", mask);
                var tile = new AtlasPlan(new[] { root }, new HashSet<Renderer>(), 512, 2, fit: true).Tiles[m];
                var r = tile.Rect;
                foreach (var wrap in new[] { TextureWrapMode.Repeat, TextureWrapMode.Clamp })
                {
                    mask.wrapMode = wrap;
                    var result = AtlasBake.Render(tile.Sheet, 2);
                    if (width == 8)
                    {
                        bool repeat = wrap == TextureWrapMode.Repeat;
                        Near(result.GetPixel(r.x - 1, r.y).r, repeat ? 1 : 0, "left padding");
                        Near(result.GetPixel(r.xMax, r.y).r, repeat ? 0 : 1, "right padding");
                    }
                    else if (wrap == TextureWrapMode.Repeat)
                        for (int x = r.x; x < r.xMax; x++)
                            Near(result.GetPixel(x, r.y).r, .5f, "filtered stripes mip=" + mip);
                    Object.DestroyImmediate(result);
                }
                Object.DestroyImmediate(mask);
            }
            Object.DestroyImmediate(m);
        }

        public static void Run()
        {
            var interactive = Shader.Find("Autodesk Interactive");
            Require(interactive, "Autodesk Interactive missing");
            var root = new GameObject("Test");
            var child = new GameObject("Panel", typeof(MeshFilter), typeof(MeshRenderer));
            child.transform.SetParent(root.transform);
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up, Vector3.one },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one }, subMeshCount = 2 };
            mesh.uv2 = mesh.uv;
            mesh.SetTriangles(new[] { 0, 1, 2 }, 0);
            mesh.SetTriangles(new[] { 1, 3, 2 }, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            child.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.GetComponent<MeshRenderer>();
            var a = new Material(Shader.Find("Standard"));
            var b = new Material(a);
            a.mainTexture = Pattern(8, new Color(.5f, .2f, .1f, .6f));
            a.SetTexture("_MetallicGlossMap", Pattern(4, new Color(.7f, 0, 0, .8f)));
            a.SetTexture("_OcclusionMap", Pattern(2, new Color(0, .4f, 0, 1)));
            a.SetTexture("_BumpMap", Pattern(4, new Color(.8f, .5f, .9f, 1)));
            a.EnableKeyword("_NORMALMAP");
            a.SetFloat("_BumpScale", .5f);
            a.SetFloat("_OcclusionStrength", .5f);
            a.EnableKeyword("_METALLICGLOSSMAP");
            a.SetFloat("_GlossMapScale", .5f);
            a.EnableKeyword("_EMISSION");
            a.SetColor("_EmissionColor", new Color(3, 2, 1));
            b.SetFloat("_Metallic", .25f);
            b.SetFloat("_Glossiness", .75f);
            renderer.sharedMaterials = new[] { a, b };
            var excluded = new HashSet<Renderer>();
            Func<AtlasPlan> scan = () => new AtlasPlan(new[] { child, root }, excluded, 512, 2);
            var plan = scan();
            var window = ScriptableObject.CreateInstance<AtlasWindow>();
            var language = Strings.Russian;
            window.ShowUtility();
            window.Add(new[] { root });
            var fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var type = typeof(AtlasWindow);
            type.GetField("plan", fields).SetValue(window, plan);
            type.GetField("preview", fields).SetValue(window, AtlasBake.Render(plan.Sheets[0], 0));
            type.GetField("selected", fields).SetValue(window, plan.Tiles[a]);
            foreach (var ru in new[] { false, true })
            foreach (var width in new[] { 560, 960 })
            foreach (int tab in new[] { 0, 1, 2 })
            {
                Strings.Russian = ru;
                type.GetField("tab", fields).SetValue(window, tab);
                window.position = new Rect(10, 10, width, 460);
                window.SendEvent(new Event { type = EventType.Layout });
                window.SendEvent(new Event { type = EventType.Repaint });
            }
            var sibling = Object.Instantiate(child, root.transform);
            var second = sibling.GetComponent<MeshRenderer>();
            var mixed = new Material(interactive);
            second.sharedMaterials = new[] { a, mixed };
            var grouped = window.Scan();
            Require(grouped.Rows.Count == 2 && grouped.Groups["Standard"].Count == 2 &&
                grouped.Groups["Autodesk Interactive"].Single().Mixed && grouped.Before == 4, "shader grouping");
            type.GetField("plan", fields).SetValue(window, grouped);
            type.GetField("tab", fields).SetValue(window, 0);
            window.position = new Rect(10, 10, 560, 460);
            window.SendEvent(new Event { type = EventType.Layout });
            window.SendEvent(new Event { type = EventType.Repaint });
            window.Remove(renderer);
            var remaining = window.Scan();
            Require(remaining.Rows.Single().Renderer == second && remaining.Rows.Single().Index == 1 &&
                remaining.Before == 2 && renderer.sharedMaterials[0] == a &&
                !((Texture2D)type.GetField("preview", fields).GetValue(window)), "remove and invalidate preview");
            window.Add(new[] { child, child });
            Require(window.Scan().Rows.Count == 2, "restore child without duplicates");
            window.Remove(second);
            Require(window.Scan().Groups.Count == 1 && window.Scan().After == 1, "remove from all groups");
            window.Restore();
            Require(window.Scan().Rows.Count == 2 && window.Scan().Before == 4, "undo removal");
            window.Remove(second);
            window.Remove(renderer);
            Require(window.Scan().Rows.Count == 0, "remove last row");
            window.Add(new[] { root });
            Require(window.Scan().Rows.Count == 2, "restore hierarchy");
            window.ClearList();
            Require(window.Scan().Rows.Count == 0, "clear list");
            window.Restore();
            Require(window.Scan().Rows.Count == 2, "undo clear");
            Object.DestroyImmediate(sibling);
            Object.DestroyImmediate(mixed);
            window.Close();
            Strings.Russian = language;
            Require(plan.Fits && plan.Rows.Count == 1 && plan.Before == 2 && plan.After == 1, "scan");
            var sheet = plan.Sheets.Single();
            var r = plan.Tiles[a].Rect;
            var s = plan.Tiles[b].Rect;
            Require(!r.Overlaps(s) && r.width == 8 && r.y >= 2 && s.xMax + 2 <= sheet.Size, "layout");
            var overflow = new AtlasPlan(new[] { root }, excluded, 32, 10);
            Require(!overflow.Fits && AtlasWindow.OverflowReason(overflow, 32, 10).Contains("36 × 36"), "overflow");
            var region = AtlasWindow.Region(sheet, plan.Tiles[a], 0);
            Require(region.xMax >= r.xMax && region.yMax >= s.yMax && region.width <= sheet.Size, "content bounds");
            Require(AtlasWindow.Region(sheet, plan.Tiles[a], 1).width == sheet.Size, "full bounds");
            Require(AtlasWindow.Region(sheet, plan.Tiles[a], 2).size == new Vector2(r.width, r.height), "tile bounds");
            for (int i = 0; i < 5; i++)
            {
                var tex = AtlasBake.Render(sheet, i);
                var p = tex.GetPixel(r.x, r.y);
                var q = tex.GetPixel(s.x, s.y);
                Near(tex.GetPixel(r.x - 2, r.y - 2).r, p.r, "padding");
                if (i == 0)
                {
                    Near(p.a, .6f, "opacity");
                    Near(p.r, QualitySettings.activeColorSpace == ColorSpace.Linear ? Mathf.LinearToGammaSpace(.5f) : .5f, "color");
                }
                if (i == 1) { Near(p.r, .65f, "normal X"); Near(q.b, 1, "normal Z"); }
                if (i == 2) { Near(p.r, .7f, "metal"); Near(p.a, .4f, "gloss"); Near(q.r, .25f, "constant"); Near(q.a, .75f, "smoothness"); }
                if (i == 3) Near(p.g, .7f, "occlusion");
                if (i == 4) Near(p.r, 3, "HDR");
                Object.DestroyImmediate(tex);
            }
            a.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            var gloss = AtlasBake.Render(sheet, 2);
            Near(gloss.GetPixel(r.x, r.y).a, .3f, "albedo gloss");
            Object.DestroyImmediate(gloss);
            a.SetFloat("_Mode", 1);
            a.EnableKeyword("_ALPHATEST_ON");
            Require(scan().Sheets.Count == 2, "cutout separated");
            a.color = new Color(1, 1, 1, .7f);
            var opacity = AtlasBake.Render(sheet, 0, 4);
            Near(opacity.GetPixel(r.x, r.y).r, .7f, "cutout with albedo gloss");
            Object.DestroyImmediate(opacity);
            a.SetFloat("_Mode", 0);
            a.DisableKeyword("_ALPHATEST_ON");
            a.mainTextureScale = Vector2.one * 2;
            Require(scan().Tiles[a].Rect.width == 16, "tiling density");
            a.mainTextureScale = Vector2.one;
            var before = Directory.GetDirectories("Assets", "TextureAtlas_*").Length;
            int ticks = 0;
            try { AtlasExport.Save(plan, () => { if (++ticks == 4) throw new OperationCanceledException(); }); }
            catch (OperationCanceledException) { }
            Require(ticks == 4 && Directory.GetDirectories("Assets", "TextureAtlas_*").Length == before, "cancel");
            ticks = 0;
            try { AtlasExport.Save(plan, () => { if (++ticks == 12) throw new IOException("Injected"); }); }
            catch (IOException ex) { Require(ex.Message == "Injected", "unexpected failure"); }
            Require(ticks == 12 && Directory.GetDirectories("Assets", "TextureAtlas_*").Length == before, "rollback");
            var folder = AtlasExport.Save(plan, () => { });
            var again = AtlasExport.Save(plan, () => { });
            Require(folder != again && AtlasExport.Files(plan).All(f => File.Exists(folder + "/" + f)), "files");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/Model_1.prefab");
            var copy = prefab.GetComponentInChildren<MeshFilter>().sharedMesh;
            Require(copy.vertexCount == 6 && copy.subMeshCount == 1 && copy.uv2.Length == 6 && copy.uv[1] != copy.uv[3], "seam");
            Require(mesh.vertexCount == 4 && renderer.sharedMaterials[0] == a && !((Texture2D)a.mainTexture).isReadable, "original");
            var mat = prefab.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            Require(mat.IsKeywordEnabled("_METALLICGLOSSMAP") && !mat.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A"), "keywords");
            var normal = (TextureImporter)AssetImporter.GetAtPath(folder + "/Atlas_1_Normal.png");
            Require(normal.textureType == TextureImporterType.NormalMap && !normal.sRGBTexture, "normal import");
            AssetDatabase.DeleteAsset(again);
            AssetDatabase.DeleteAsset(folder);
            var flat = Object.Instantiate(child, root.transform);
            var plain = Object.Instantiate(mesh);
            plain.tangents = null;
            flat.GetComponent<MeshFilter>().sharedMesh = plain;
            flat.GetComponent<MeshRenderer>().sharedMaterials = new[] { b, b };
            foreach (int index in new[] { 1, 0 })
            {
                flat.transform.SetSiblingIndex(index);
                var split = scan();
                Require(split.Sheets.Count == 2 && split.Tiles[a].Sheet.UsesNormals &&
                    !split.Tiles[b].Sheet.UsesNormals && split.Included.Count() == 2, "shared tangentless mesh");
                folder = AtlasExport.Save(split, () => { });
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/Model_1.prefab");
                var flatCopy = prefab.GetComponentsInChildren<MeshFilter>().Single(f => f.sharedMesh.tangents.Length == 0);
                var flatMat = flatCopy.GetComponent<MeshRenderer>().sharedMaterial;
                Require(!flatMat.IsKeywordEnabled("_NORMALMAP") && !flatMat.GetTexture("_BumpMap"), "flat output");
                AssetDatabase.DeleteAsset(folder);
            }
            Object.DestroyImmediate(flat);
            Object.DestroyImmediate(plain);
            Filtering(root, renderer);
            var x = new Material(interactive);
            var y = new Material(interactive);
            x.SetTexture("_SpecGlossMap", Pattern(32, new Color(.23f, .8f, .1f, .95f)));
            x.EnableKeyword("_SPECGLOSSMAP");
            y.SetFloat("_Glossiness", .72f);
            renderer.sharedMaterials = new[] { x, y };
            var autodesk = scan();
            var rough = AtlasBake.Render(autodesk.Sheets.Single(), 5);
            var xr = autodesk.Tiles[x].Rect;
            var yr = autodesk.Tiles[y].Rect;
            Require(xr.width == 32, "roughness dimensions");
            Near(rough.GetPixel(xr.x, xr.y).r, .23f, "roughness R");
            Near(rough.GetPixel(yr.x, yr.y).r, .72f, "roughness scalar");
            Object.DestroyImmediate(rough);
            folder = AtlasExport.Save(autodesk, () => { });
            mat = AssetDatabase.LoadAssetAtPath<Material>(folder + "/Atlas_1_AutodeskInteractive.mat");
            Require(mat && mat.shader == interactive && mat.IsKeywordEnabled("_SPECGLOSSMAP") &&
                AssetDatabase.GetAssetPath(mat.GetTexture("_SpecGlossMap")) == folder + "/Atlas_1_Roughness.png" &&
                AtlasExport.Files(autodesk).All(f => File.Exists(folder + "/" + f)), "Autodesk export");
            AssetDatabase.DeleteAsset(folder);
            var two = new Material(Shader.Find("AtlasTests/Standard DoubleSided"));
            var other = new Material(two);
            renderer.sharedMaterials = new[] { a, two };
            Require(scan().After == 2, "mixed shaders");
            renderer.sharedMaterials = new[] { two, other };
            other.SetFloat("_Cull", 2);
            Require(scan().After == 2, "different culling");
            other.SetFloat("_Cull", 0);
            var doubles = scan();
            Require(doubles.After == 1, "same culling");
            folder = AtlasExport.Save(doubles, () => { });
            mat = AssetDatabase.LoadAssetAtPath<Material>(folder + "/Atlas_1_StandardDoubleSided.mat");
            Require(mat && mat.shader == two.shader && mat.GetFloat("_Cull") == 0 && mat.GetTexture("_MetallicGlossMap"), "double sided export");
            AssetDatabase.DeleteAsset(folder);
            Repeats(root, mesh, renderer);
            Object.DestroyImmediate(root);
            if (Environment.GetCommandLineArgs().Contains("-atlasPackage"))
            {
                string path = Path.GetFullPath("TextureAtlasBuilder.unitypackage");
                AssetDatabase.ExportPackage("Assets/TextureAtlasBuilder", path, ExportPackageOptions.Recurse);
                Require(File.Exists(path), "package");
            }
            Debug.Log("[AtlasTests] PASS " + QualitySettings.activeColorSpace);
        }
    }
}
