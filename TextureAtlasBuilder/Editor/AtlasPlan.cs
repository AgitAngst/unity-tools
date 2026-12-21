using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace UnityTools.Atlas
{
    internal sealed class Tile
    {
        internal Material Source;
        internal RectInt Rect;
        internal Sheet Sheet;
        internal Vector2 Min, Span;
        internal Vector4 Sampling;
        internal bool Transformed;
        internal int Width, Height;
        Vector2 low = Vector2.positiveInfinity, high = Vector2.negativeInfinity;
        bool textured;

        internal void Include(Rect uv)
        {
            low = Vector2.Min(low, uv.min);
            high = Vector2.Max(high, uv.max);
        }

        internal void Prepare()
        {
            var scale = Source.mainTextureScale;
            var offset = Source.mainTextureOffset;
            bool outside = low.x < 0 || low.y < 0 || high.x > 1 || high.y > 1;
            Min = outside ? low : Vector2.zero;
            Span = outside ? high - low : Vector2.one;
            var start = Vector2.Scale(Min, scale) + offset;
            var extent = Vector2.Scale(Span, scale);
            Sampling = new Vector4(extent.x, extent.y, start.x, start.y);
            Transformed = outside || scale != Vector2.one || offset != Vector2.zero;
            textured = AtlasPlan.Props.Take(Sheet.MapCount).Any(p => Source.GetTexture(p));
            Width = Pixels(Rect.width, extent.x);
            Height = Pixels(Rect.height, extent.y);
        }

        int Pixels(int source, float extent)
        {
            // Bound arithmetic before planning; no texture is allocated until the layout fits.
            return textured ? (int)Math.Min(1000000000d, Math.Ceiling(source * Math.Max(1d, Math.Abs(extent)))) : source;
        }

        internal Vector2 Local(Vector2 uv)
        {
            return new Vector2(Span.x == 0 ? .5f : (uv.x - Min.x) / Span.x,
                Span.y == 0 ? .5f : (uv.y - Min.y) / Span.y);
        }
    }

    internal sealed class Sheet
    {
        internal readonly List<Tile> Tiles = new List<Tile>();
        internal int Size, Padding;
        internal float Scale = 1;
        internal bool Fits;
        internal bool UsesNormals, MissingBasis;
        internal Material Output;
        internal Shader Shader { get { return Tiles[0].Source.shader; } }
        internal bool Autodesk { get { return Shader.name == "Autodesk Interactive"; } }
        internal int MapCount { get { return Autodesk ? 6 : 5; } }
        internal string MaterialFile { get { return Autodesk ? "AutodeskInteractive.mat" :
            Shader.name == "Standard" ? "Standard.mat" : "StandardDoubleSided.mat"; } }

        internal bool Pack(int limit, int padding, bool fit)
        {
            foreach (var t in Tiles) t.Prepare();
            if (TryPack(limit, padding, 1)) return true;
            if (!fit) return false;
            float low = 0, high = 1;
            for (int i = 0; i < 16; i++)
            {
                float scale = (low + high) / 2;
                if (TryPack(limit, padding, scale)) low = scale;
                else high = scale;
            }
            return TryPack(limit, padding, low > 0 ? low : 1);
        }

        bool TryPack(int limit, int padding, float scale)
        {
            Padding = padding;
            Scale = scale;
            foreach (var t in Tiles)
                t.Rect = new RectInt(0, 0, Math.Max(1, Mathf.CeilToInt(t.Width * scale)),
                    Math.Max(1, Mathf.CeilToInt(t.Height * scale)));
            var sorted = Tiles.OrderByDescending(t => t.Rect.height).ThenByDescending(t => t.Rect.width).ToArray();
            for (Size = 32; Size <= limit; Size *= 2)
            {
                int x = 0, y = 0, row = 0;
                foreach (var tile in sorted)
                {
                    var r = tile.Rect;
                    int w = r.width + padding * 2, h = r.height + padding * 2;
                    if (w > Size || h > Size) { y = Size + 1; break; }
                    if (x + w > Size) { x = 0; y += row; row = 0; }
                    if (y + h > Size) { y = Size + 1; break; }
                    tile.Rect = new RectInt(x + padding, y + padding, r.width, r.height);
                    x += w;
                    row = Math.Max(row, h);
                }
                if (y + row <= Size) return true;
            }
            return false;
        }
    }

    internal sealed class Entry
    {
        internal GameObject Root;
        internal Renderer Renderer;
        internal Mesh Mesh;
        internal Tile[] Slots;
        internal string Issue;
        internal int ProblemSlot = -1;
        internal string Detail;
        internal Rect[] Bounds;
        internal int Index;
    }

    internal sealed class ShaderRow
    {
        internal Entry Entry;
        internal string Materials;
        internal Material Thumbnail;
        internal bool Mixed;
    }

    internal sealed class AtlasPlan
    {
        internal static readonly string[] Props = { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap", "_SpecGlossMap" };
        static readonly string[] Required = { "_Color", "_Metallic", "_Glossiness", "_BumpScale", "_OcclusionStrength", "_EmissionColor" };
        static readonly string[] Baked = Required.Concat(new[] { "_GlossMapScale", "_SmoothnessTextureChannel" }).ToArray();

        static bool Supported(Material m)
        {
            if (!m || !m.shader) return false;
            string name = m.shader.name;
            if (name == "Standard" || name == "Autodesk Interactive") return true;
            string leaf = name.Substring(name.LastIndexOf('/') + 1).Replace(" ", "").Replace("-", "")
                .Replace("_", "").Replace("(", "").Replace(")", "");
            return leaf.Equals("StandardDoubleSided", StringComparison.OrdinalIgnoreCase);
        }

        static IEnumerable<string> Maps(Material m)
        {
            return Props.Take(m.shader.name == "Autodesk Interactive" ? 6 : 5);
        }
        internal readonly List<Entry> Rows = new List<Entry>();
        internal readonly SortedDictionary<string, List<ShaderRow>> Groups =
            new SortedDictionary<string, List<ShaderRow>>(StringComparer.Ordinal);
        internal readonly List<Sheet> Sheets = new List<Sheet>();
        internal readonly Dictionary<Material, Tile> Tiles = new Dictionary<Material, Tile>();
        internal IEnumerable<Entry> Included { get { return Rows.Where(e => e.Slots != null); } }
        internal bool Fits = true;
        internal int Before, After;
        readonly Dictionary<UnityEngine.Object, int> revisions = new Dictionary<UnityEngine.Object, int>();

        void Track(UnityEngine.Object obj)
        {
            if (obj) revisions[obj] = EditorUtility.GetDirtyCount(obj);
        }

        internal bool Changed()
        {
            return revisions.Any(pair => !pair.Key || EditorUtility.GetDirtyCount(pair.Key) != pair.Value)
                || Included.Any(e => e.Renderer.HasPropertyBlock());
        }

        static bool Finite(Vector2 v)
        {
            return !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsInfinity(v.x) && !float.IsInfinity(v.y);
        }

        static string Check(Entry entry, Material[] mats)
        {
            var renderer = entry.Renderer;
            var mesh = entry.Mesh;
            if (!(renderer is MeshRenderer)) return "skin";
            if (!mesh || mesh.vertexCount == 0) return "mesh";
            if (mesh.blendShapeCount > 0) return "blend";
            if (mesh.subMeshCount != mats.Length || mats.Length == 0) return "slots";
            if (!mesh.HasVertexAttribute(VertexAttribute.TexCoord0) ||
                mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord0) != 2) return "uv0";
            if (renderer.HasPropertyBlock()) return "override";
            if (((MeshRenderer)renderer).additionalVertexStreams) return "streams";
            var uv = mesh.uv;
            if (uv.Length != mesh.vertexCount) return "uv0";
            entry.Bounds = new Rect[mats.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                entry.ProblemSlot = i;
                var m = mats[i];
                if (mesh.GetTopology(i) != MeshTopology.Triangles || mesh.GetIndexCount(i) == 0) return "triangles";
                if (!m) return "missing";
                if (!Supported(m)) return "standard";
                entry.Detail = string.Join(", ", Required.Concat(Maps(m)).Where(p => !m.HasProperty(p)));
                if (entry.Detail.Length > 0) return "layout";
                if (m.shader.name != "Autodesk Interactive" && m.IsKeywordEnabled("_SPECGLOSSMAP")) return "specular";
                if (m.IsKeywordEnabled("_DETAIL_MULX2")) return "detail";
                if (m.IsKeywordEnabled("_PARALLAXMAP")) return "parallax";
                if ((m.HasProperty("_Mode") && m.GetFloat("_Mode") != 0 && m.GetFloat("_Mode") != 1) ||
                    m.IsKeywordEnabled("_ALPHABLEND_ON") || m.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON")) return "effects";
                entry.Detail = Maps(m).FirstOrDefault(p => m.GetTexture(p) && !(m.GetTexture(p) is Texture2D));
                if (entry.Detail != null) return "texture";
                if (m.IsKeywordEnabled("_NORMALMAP") && m.GetTexture("_BumpMap") &&
                    (mesh.tangents.Length != mesh.vertexCount || mesh.normals.Length != mesh.vertexCount)) return "tangent";
                var low = Vector2.positiveInfinity;
                var high = Vector2.negativeInfinity;
                foreach (int index in mesh.GetTriangles(i))
                {
                    if (!Finite(uv[index])) { entry.Detail = index + ": " + uv[index]; return "uv"; }
                    low = Vector2.Min(low, uv[index]);
                    high = Vector2.Max(high, uv[index]);
                }
                var scale = m.mainTextureScale;
                var offset = m.mainTextureOffset;
                if (!Finite(scale) || !Finite(offset) || !Finite(high - low) ||
                    !Finite(Vector2.Scale(low, scale) + offset) || !Finite(Vector2.Scale(high, scale) + offset) ||
                    !Finite(Vector2.Scale(high - low, scale))) return "transform";
                entry.Bounds[i] = Rect.MinMaxRect(low.x, low.y, high.x, high.y);
            }
            entry.ProblemSlot = -1;
            return null;
        }

        static bool Compatible(Material a, Material b)
        {
            if (a.shader != b.shader) return false;
            // Preserve custom culling, back-face parameters and any other unbaked properties.
            int count = ShaderUtil.GetPropertyCount(a.shader);
            int maps = a.shader.name == "Autodesk Interactive" ? 6 : 5;
            for (int i = 0; i < count; i++)
            {
                string p = ShaderUtil.GetPropertyName(a.shader, i);
                if (Baked.Contains(p) || Array.IndexOf(Props, p, 0, maps) >= 0) continue;
                switch (ShaderUtil.GetPropertyType(a.shader, i))
                {
                    case ShaderUtil.ShaderPropertyType.TexEnv:
                        if (a.GetTexture(p) != b.GetTexture(p) || a.GetTextureScale(p) != b.GetTextureScale(p) ||
                            a.GetTextureOffset(p) != b.GetTextureOffset(p)) return false;
                        break;
                    case ShaderUtil.ShaderPropertyType.Color:
                    case ShaderUtil.ShaderPropertyType.Vector:
                        if (a.GetVector(p) != b.GetVector(p)) return false;
                        break;
                    default:
                        if (a.GetFloat(p) != b.GetFloat(p)) return false;
                        break;
                }
            }
            var bakedKeywords = new[] { "_NORMALMAP", "_EMISSION", "_METALLICGLOSSMAP",
                "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A", "_SPECGLOSSMAP" };
            return a.renderQueue == b.renderQueue && a.doubleSidedGI == b.doubleSidedGI &&
                a.enableInstancing == b.enableInstancing && a.globalIlluminationFlags == b.globalIlluminationFlags &&
                a.GetTag("RenderType", false) == b.GetTag("RenderType", false) &&
                new HashSet<string>(a.shaderKeywords.Except(bakedKeywords)).SetEquals(b.shaderKeywords.Except(bakedKeywords));
        }

        internal static bool UsesNormalMap(Material m)
        {
            return m.IsKeywordEnabled("_NORMALMAP") && m.GetTexture("_BumpMap");
        }

        Tile Add(Material m, bool missingBasis)
        {
            Tile tile;
            if (Tiles.TryGetValue(m, out tile)) return tile;
            bool normal = UsesNormalMap(m);
            var sheet = Sheets.FirstOrDefault(s => !(normal && s.MissingBasis) &&
                !(missingBasis && s.UsesNormals) && Compatible(s.Tiles[0].Source, m));
            if (sheet == null) Sheets.Add(sheet = new Sheet());
            sheet.UsesNormals |= normal;
            sheet.MissingBasis |= missingBasis;
            var maps = Maps(m).Select(p => m.GetTexture(p)).Where(t => t).ToArray();
            foreach (var texture in maps) Track(texture);
            int w = maps.Length == 0 ? 16 : maps.Max(t => t.width);
            int h = maps.Length == 0 ? 16 : maps.Max(t => t.height);
            tile = new Tile { Source = m, Rect = new RectInt(0, 0, w, h), Sheet = sheet };
            Tiles.Add(m, tile);
            sheet.Tiles.Add(tile);
            return tile;
        }

        void Group(Entry entry, Material[] materials)
        {
            var groups = materials.DefaultIfEmpty().GroupBy(m => m && m.shader ? m.shader.name : "").ToArray();
            foreach (var group in groups)
            {
                List<ShaderRow> rows;
                if (!Groups.TryGetValue(group.Key, out rows))
                    Groups.Add(group.Key, rows = new List<ShaderRow>());
                rows.Add(new ShaderRow
                {
                    Entry = entry, Mixed = groups.Length > 1, Thumbnail = group.First(),
                    Materials = string.Join(", ", group.Where(m => m).Distinct().Select(m => m.name))
                });
            }
        }

        internal AtlasPlan(IEnumerable<GameObject> roots, HashSet<Renderer> excluded, int limit, int padding,
            HashSet<Renderer> removed = null, bool fit = false)
        {
            var unique = roots.Where(r => r).Distinct().ToArray();
            var pending = new List<KeyValuePair<Entry, Material[]>>();
            var missingBasis = new HashSet<Material>();
            foreach (var root in unique.Where(r => !unique.Any(o => o != r && r.transform.IsChildOf(o.transform))))
            {
                var all = root.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    var r = all[i];
                    if (removed != null && removed.Contains(r)) continue;
                    if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                    var f = r.GetComponent<MeshFilter>();
                    var mats = r.sharedMaterials;
                    var e = new Entry { Root = root, Renderer = r, Index = i, Mesh = f ? f.sharedMesh : null };
                    Track(r);
                    Track(f);
                    Track(e.Mesh);
                    foreach (var m in mats) Track(m);
                    Rows.Add(e);
                    Group(e, mats);
                    e.Issue = Check(e, mats);
                    if (e.Issue != null || excluded.Contains(r)) continue;
                    if (!e.Mesh.HasVertexAttribute(VertexAttribute.Normal) ||
                        !e.Mesh.HasVertexAttribute(VertexAttribute.Tangent)) missingBasis.UnionWith(mats);
                    pending.Add(new KeyValuePair<Entry, Material[]>(e, mats));
                }
            }
            // A later renderer can constrain a material already seen on a complete mesh.
            foreach (var item in pending)
            {
                var e = item.Key;
                e.Slots = item.Value.Select(m => Add(m, missingBasis.Contains(m))).ToArray();
                for (int slot = 0; slot < e.Slots.Length; slot++) e.Slots[slot].Include(e.Bounds[slot]);
                Before += e.Slots.Length;
                After += e.Slots.Select(t => t.Sheet).Distinct().Count();
            }
            foreach (var sheet in Sheets)
            {
                sheet.Fits = sheet.Pack(limit, padding, fit);
                Fits &= sheet.Fits;
            }
        }
    }
}
