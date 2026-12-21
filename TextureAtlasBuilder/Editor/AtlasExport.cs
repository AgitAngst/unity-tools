using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace UnityTools.Atlas
{
    internal static class AtlasExport
    {
        internal static Mesh Remap(Entry entry, out Material[] materials)
        {
            var source = entry.Mesh;
            var ids = new List<int>();
            var uv = new List<Vector2>();
            var original = source.uv;
            var groups = entry.Slots.Select(t => t.Sheet).Distinct().ToList();
            var triangles = groups.Select(_ => new List<int>()).ToArray();
            var vertices = new Dictionary<Tile, Dictionary<int, int>>();
            for (int slot = 0; slot < entry.Slots.Length; slot++)
            {
                var tile = entry.Slots[slot];
                var dest = triangles[groups.IndexOf(tile.Sheet)];
                Dictionary<int, int> lookup;
                if (!vertices.TryGetValue(tile, out lookup)) vertices.Add(tile, lookup = new Dictionary<int, int>());
                foreach (int index in source.GetTriangles(slot))
                {
                    int next;
                    if (!lookup.TryGetValue(index, out next))
                    {
                        lookup[index] = next = ids.Count;
                        ids.Add(index);
                        var rect = tile.Rect;
                        var local = tile.Local(original[index]);
                        uv.Add(new Vector2(rect.x + local.x * rect.width,
                            rect.y + local.y * rect.height) / tile.Sheet.Size);
                    }
                    dest.Add(next);
                }
            }
            materials = groups.Select(g => g.Output).ToArray();
            var mesh = new Mesh { name = source.name + " Atlas",
                indexFormat = ids.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            try
            {
                mesh.vertices = Copy(source.vertices, ids);
                mesh.normals = Copy(source.normals, ids);
                mesh.tangents = Copy(source.tangents, ids);
                mesh.colors = Copy(source.colors, ids);
                mesh.SetUVs(0, uv);
                for (int i = 1; i < 8; i++)
                {
                    var attr = VertexAttribute.TexCoord0 + i;
                    if (!source.HasVertexAttribute(attr)) continue;
                    var data = new List<Vector4>();
                    source.GetUVs(i, data);
                    var dim = source.GetVertexAttributeDimension(attr);
                    if (dim == 2) mesh.SetUVs(i, ids.Select(j => (Vector2)data[j]).ToList());
                    else if (dim == 3) mesh.SetUVs(i, ids.Select(j => (Vector3)data[j]).ToList());
                    else mesh.SetUVs(i, ids.Select(j => data[j]).ToList());
                }
                mesh.subMeshCount = groups.Count;
                for (int i = 0; i < groups.Count; i++) mesh.SetTriangles(triangles[i], i, false);
                mesh.bounds = source.bounds;
                return mesh;
            }
            catch { Object.DestroyImmediate(mesh); throw; }
        }

        static T[] Copy<T>(T[] values, List<int> ids)
        {
            return values.Length == 0 ? values : ids.Select(i => values[i]).ToArray();
        }

        static string Prefix(int i) { return "Atlas_" + (i + 1) + "_"; }
        static string Model(int i) { return "Model_" + (i + 1) + ".prefab"; }
        static string Geometry(int i) { return "Mesh_" + (i + 1) + ".asset"; }

        internal static IEnumerable<string> Files(AtlasPlan plan)
        {
            for (int i = 0; i < plan.Sheets.Count; i++)
            {
                var sheet = plan.Sheets[i];
                foreach (var file in AtlasBake.Files.Take(sheet.MapCount)) yield return Prefix(i) + file;
                yield return Prefix(i) + sheet.MaterialFile;
            }
            int mesh = 0, model = 0;
            foreach (var group in plan.Included.GroupBy(e => e.Root))
            {
                foreach (var entry in group) yield return Geometry(mesh++);
                yield return Model(model++);
            }
        }

        internal static string Save(AtlasPlan plan, Action tick)
        {
            if (!plan.Fits || plan.Sheets.Count == 0 || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Atlas plan");
            string guid = AssetDatabase.CreateFolder("Assets", "TextureAtlas_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var folder = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(folder)) throw new IOException("Assets");
            try
            {
                for (int i = 0; i < plan.Sheets.Count; i++)
                    AtlasBake.Save(plan.Sheets[i], folder + "/" + Prefix(i), tick);
                int mesh = 0, model = 0;
                foreach (var group in plan.Included.GroupBy(e => e.Root))
                {
                    tick();
                    var scene = EditorSceneManager.NewPreviewScene();
                    try
                    {
                        var holder = EditorUtility.CreateGameObjectWithHideFlags("Atlas staging", HideFlags.HideAndDontSave);
                        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(holder, scene);
                        holder.SetActive(false);
                        var copy = Object.Instantiate(group.Key, holder.transform, false);
                        copy.name = group.Key.name;
                        var renderers = copy.GetComponentsInChildren<Renderer>(true);
                        foreach (var e in group)
                        {
                            tick();
                            Material[] mats;
                            var result = Remap(e, out mats);
                            AssetDatabase.CreateAsset(result, folder + "/" + Geometry(mesh++));
                            if (!AssetDatabase.Contains(result)) throw new IOException(result.name);
                            var renderer = renderers[e.Index];
                            renderer.GetComponent<MeshFilter>().sharedMesh = result;
                            renderer.sharedMaterials = mats;
                        }
                        var path = folder + "/" + Model(model++);
                        if (!PrefabUtility.SaveAsPrefabAsset(copy, path)) throw new IOException(path);
                    }
                    finally { EditorSceneManager.ClosePreviewScene(scene); }
                }
                return folder;
            }
            catch
            {
                if (!AssetDatabase.DeleteAsset(folder)) throw new IOException(folder);
                throw;
            }
        }
    }
}
