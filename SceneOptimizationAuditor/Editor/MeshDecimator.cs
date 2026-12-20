using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace UnityTools.SceneOptimization
{
    // Own vertex-clustering decimator for LOD generation (no external simplifier in 2019.4):
    // vertices falling into one grid cell collapse to their average; degenerate triangles drop.
    // Submeshes stay separate (materials intact); normals and UVs are averaged with positions.
    public static class MeshDecimator
    {
        // Why a mesh cannot be decimated here; "" when it can. Skinned and blend-shape meshes are out:
        // clustering would break bones and morph targets.
        public static string SkipReason(Mesh mesh)
        {
            if (mesh == null) return "nomesh";
            if (mesh.blendShapeCount > 0) return "blendshape";
            if (!mesh.isReadable) return "unreadable";
            // UV2 carries lightmap data; clustering averages only UV/tangents would corrupt it.
            if (mesh.uv2 != null && mesh.uv2.Length > 0) return "uv2";
            for (int i = 0; i < mesh.subMeshCount; i++)
                if (mesh.GetTopology(i) != MeshTopology.Triangles) return "nottriangles";
            return "";
        }

        public static bool CanDecimate(Mesh mesh) { return SkipReason(mesh).Length == 0; }

        // keepShare: share of triangles to keep (0.5 for LOD1). Null when the mesh is not decimatable
        // or nothing would be saved.
        public static Mesh Decimate(Mesh mesh, float keepShare, string name)
        {
            if (!CanDecimate(mesh) || keepShare <= 0f || keepShare >= 1f) return null;
            if (mesh.vertexCount == 0) return null;
            float grid = Mathf.Max(2f, (float)Math.Pow(mesh.vertexCount / Mathf.Max(0.01f, keepShare), 1.0 / 3.0));
            var bounds = mesh.bounds;
            float maxDim = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, Mathf.Max(bounds.size.z)));
            float cell = maxDim > 0f ? maxDim / grid : 0.01f;
            if (cell <= 0f) cell = 0.01f;

            var result = new Mesh { name = name };
            var positions = mesh.vertices;
            var normals = mesh.normals;
            var uvs = mesh.uv;
            var tangents = mesh.tangents;
            bool hasNormals = normals != null && normals.Length == positions.Length;
            bool hasUvs = uvs != null && uvs.Length == positions.Length;
            bool hasTangents = tangents != null && tangents.Length == positions.Length;

            long trisBefore = 0, trisAfter = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                trisBefore += mesh.GetIndexCount(s) / 3;
                var indices = mesh.GetIndices(s);
                var map = new Dictionary<Vector3Int, int>();
                var sums = new List<Vector3>();
                var normalSums = new List<Vector3>();
                var uvSums = new List<Vector2>();
                var tangentSums = new List<Vector4>();
                var counts = new List<int>();
                var remap = new Dictionary<int, int>();
                for (int i = 0; i < indices.Length; i++)
                {
                    int vi = indices[i];
                    int mapped;
                    if (remap.TryGetValue(vi, out mapped)) continue;
                    var p = positions[vi];
                    var key = new Vector3Int(
                        Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
                    int slot;
                    if (!map.TryGetValue(key, out slot))
                    {
                        slot = sums.Count;
                        map[key] = slot;
                        sums.Add(Vector3.zero);
                        normalSums.Add(Vector3.zero);
                        uvSums.Add(Vector2.zero);
                        tangentSums.Add(Vector4.zero);
                        counts.Add(0);
                    }
                    sums[slot] += p;
                    if (hasNormals) normalSums[slot] += normals[vi];
                    if (hasUvs) uvSums[slot] += uvs[vi];
                    if (hasTangents) tangentSums[slot] += tangents[vi];
                    counts[slot]++;
                    remap[vi] = slot;
                }
                var kept = new List<int>();
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    int a = remap[indices[i]], b = remap[indices[i + 1]], c = remap[indices[i + 2]];
                    if (a == b || b == c || a == c) continue;
                    kept.Add(a); kept.Add(b); kept.Add(c);
                }
                trisAfter += kept.Count / 3;
                // Append this submesh's vertices, shifted by the current totals.
                int offset = result.vertexCount;
                var blockPos = new Vector3[sums.Count];
                var blockNormals = hasNormals ? new Vector3[sums.Count] : null;
                var blockUvs = hasUvs ? new Vector2[sums.Count] : null;
                var blockTangents = hasTangents ? new Vector4[sums.Count] : null;
                for (int i = 0; i < sums.Count; i++)
                {
                    blockPos[i] = sums[i] / counts[i];
                    if (blockNormals != null)
                    {
                        var n = normalSums[i];
                        blockNormals[i] = n.sqrMagnitude > 0f ? n.normalized : Vector3.up;
                    }
                    if (blockUvs != null) blockUvs[i] = uvSums[i] / counts[i];
                    if (blockTangents != null)
                    {
                        var t = tangentSums[i] / counts[i];
                        var xyz = new Vector3(t.x, t.y, t.z);
                        blockTangents[i] = xyz.sqrMagnitude > 0f
                            ? new Vector4(xyz.normalized.x, xyz.normalized.y, xyz.normalized.z, t.w >= 0f ? 1f : -1f)
                            : new Vector4(1f, 0f, 0f, 1f);
                    }
                }
                var allPos = Append(result.vertices, blockPos);
                result.vertices = allPos;
                if (hasNormals) result.normals = Append(result.normals, blockNormals);
                if (hasUvs) result.uv = Append(result.uv, blockUvs);
                if (hasTangents) result.tangents = Append(result.tangents, blockTangents);
                for (int i = 0; i < kept.Count; i++) kept[i] += offset;
                result.SetIndices(kept.ToArray(), MeshTopology.Triangles, s, false);
            }
            if (trisAfter <= 0 || trisAfter >= trisBefore)
            {
                UnityEngine.Object.DestroyImmediate(result);
                return null;
            }
            result.RecalculateBounds();
            return result;
        }

        static T[] Append<T>(T[] existing, T[] block)
        {
            if (existing == null || existing.Length == 0) return block;
            var merged = new T[existing.Length + block.Length];
            Array.Copy(existing, merged, existing.Length);
            Array.Copy(block, 0, merged, existing.Length, block.Length);
            return merged;
        }

        public static long Triangles(Mesh mesh)
        {
            if (mesh == null) return 0;
            long tris = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) tris += mesh.GetIndexCount(i) / 3;
            return tris;
        }

        // Bounds are usable for preview and LOD: finite size, no NaN.
        public static bool BoundsFinite(Mesh mesh)
        {
            if (mesh == null) return false;
            var b = mesh.bounds;
            return IsFinite(b.min) && IsFinite(b.max);
        }

        static bool IsFinite(Vector3 v)
        {
            return !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
                     float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
        }
    }
}
