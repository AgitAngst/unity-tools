using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityTools.Atlas
{
    internal static class AtlasBake
    {
        internal static readonly string[] Files = { "Albedo.png", "Normal.png", "Metallic.png", "Occlusion.png", "Emission.exr", "Roughness.png" };

        static void Setup(Material pass, Tile tile, int pad)
        {
            var m = tile.Source;
            bool autodesk = tile.Sheet.Autodesk;
            foreach (var p in AtlasPlan.Props.Take(tile.Sheet.MapCount))
                pass.SetTexture(p, m.GetTexture(p) ?? Texture2D.whiteTexture);
            bool roughMap = autodesk && m.IsKeywordEnabled("_SPECGLOSSMAP") && m.GetTexture("_SpecGlossMap");
            bool fromColor = !autodesk && m.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            bool metal = m.IsKeywordEnabled("_METALLICGLOSSMAP") && m.GetTexture("_MetallicGlossMap");
            bool normal = AtlasPlan.UsesNormalMap(m);
            var r = tile.Rect;
            pass.SetVector("_Sampling", tile.Sampling);
            pass.SetVector("_Area", new Vector4(r.width, r.height, r.width + 2 * pad, r.height + 2 * pad));
            pass.SetVector("_Tint", QualitySettings.activeColorSpace == ColorSpace.Linear ? m.color.linear : m.color);
            pass.SetVector("_Glow", m.IsKeywordEnabled("_EMISSION") ? m.GetColor("_EmissionColor") : Color.black);
            pass.SetVector("_Flags", new Vector4(fromColor ? 1 : 0, normal ? 1 : 0, metal ? 1 : 0, roughMap ? 1 : 0));
            pass.SetInt("_Autodesk", autodesk ? 1 : 0);
            float gloss = !autodesk && (fromColor || metal)
                ? (m.HasProperty("_GlossMapScale") ? m.GetFloat("_GlossMapScale") : 1f)
                : m.GetFloat("_Glossiness");
            pass.SetVector("_Values", new Vector4(m.GetFloat("_BumpScale"), m.GetFloat("_Metallic"),
                gloss, m.GetFloat("_OcclusionStrength")));
        }

        // Supply a mip chain only for minified inputs that have none. Never edit the importer.
        static RenderTexture FilterInput(Material pass, Tile tile, int map)
        {
            var prop = AtlasPlan.Props[map];
            var source = tile.Source.GetTexture(prop) as Texture2D;
            if (!source || source.mipmapCount > 1 ||
                (Mathf.Abs(tile.Sampling.x) * source.width <= tile.Rect.width &&
                 Mathf.Abs(tile.Sampling.y) * source.height <= tile.Rect.height)) return null;
            var desc = new RenderTextureDescriptor(source.width, source.height, RenderTextureFormat.ARGBHalf, 0)
                { sRGB = false, useMipMap = true, autoGenerateMips = false, mipCount = -1 };
            var temp = RenderTexture.GetTemporary(desc);
            try
            {
                temp.wrapModeU = source.wrapModeU;
                temp.wrapModeV = source.wrapModeV;
                temp.filterMode = FilterMode.Trilinear;
                Graphics.Blit(source, temp);
                temp.GenerateMips();
                pass.SetTexture(prop, temp);
                return temp;
            }
            catch { RenderTexture.ReleaseTemporary(temp); throw; }
        }

        internal static Texture2D Render(Sheet sheet, int map, int channel = 0, Action tick = null)
        {
            var shader = Shader.Find("Hidden/UnityTools/AtlasBake");
            if (!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Bake.shader");
            bool hdr = map == 4;
            var result = new Texture2D(sheet.Size, sheet.Size, hdr ? TextureFormat.RGBAHalf : TextureFormat.RGBA32,
                false, map != 0 || channel != 0);
            var pass = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            var previous = RenderTexture.active;
            var srgb = GL.sRGBWrite;
            try
            {
                pass.SetInt("_Map", map);
                pass.SetInt("_Channel", channel);
                foreach (var tile in sheet.Tiles)
                {
                    tick?.Invoke();
                    var r = tile.Rect;
                    int pad = sheet.Padding, w = r.width + pad * 2, h = r.height + pad * 2;
                    Setup(pass, tile, pad);
                    var rt = RenderTexture.GetTemporary(w, h, 0, hdr ? RenderTextureFormat.ARGBHalf :
                        RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                    RenderTexture filtered = null, smoothness = null;
                    try
                    {
                        GL.sRGBWrite = false;
                        filtered = FilterInput(pass, tile, map);
                        if (map == 2 && pass.GetVector("_Flags").x != 0)
                            smoothness = FilterInput(pass, tile, 0);
                        Graphics.Blit(pass.GetTexture("_MainTex"), rt, pass);
                        RenderTexture.active = rt;
                        result.ReadPixels(new Rect(0, 0, w, h), r.x - pad, r.y - pad, false);
                    }
                    finally
                    {
                        RenderTexture.active = previous;
                        if (smoothness) RenderTexture.ReleaseTemporary(smoothness);
                        if (filtered) RenderTexture.ReleaseTemporary(filtered);
                        RenderTexture.ReleaseTemporary(rt);
                    }
                }
                result.Apply(false);
                return result;
            }
            catch { Object.DestroyImmediate(result); throw; }
            finally { GL.sRGBWrite = srgb; Object.DestroyImmediate(pass); }
        }

        static Texture2D SaveMap(Sheet sheet, string prefix, int map, Action tick)
        {
            string path = prefix + Files[map];
            var tex = Render(sheet, map, 0, tick);
            try { File.WriteAllBytes(path, map == 4 ? tex.EncodeToEXR() : tex.EncodeToPNG()); }
            finally { Object.DestroyImmediate(tex); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = map == 1 ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = map == 0;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.maxTextureSize = sheet.Size;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var loaded = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!loaded || loaded.width != sheet.Size) throw new IOException(path);
            return loaded;
        }

        internal static void Save(Sheet sheet, string prefix, Action tick)
        {
            var maps = Enumerable.Range(0, sheet.MapCount).Select(i => SaveMap(sheet, prefix, i, tick)).ToArray();
            var m = new Material(sheet.Tiles[0].Source);
            sheet.Output = m;
            for (int i = 0; i < maps.Length; i++) m.SetTexture(AtlasPlan.Props[i], maps[i]);
            m.color = Color.white;
            m.mainTextureScale = Vector2.one;
            m.mainTextureOffset = Vector2.zero;
            m.SetFloat("_BumpScale", 1);
            m.SetFloat("_OcclusionStrength", 1);
            if (sheet.Autodesk) m.EnableKeyword("_SPECGLOSSMAP");
            if (m.HasProperty("_SmoothnessTextureChannel")) m.SetFloat("_SmoothnessTextureChannel", 0);
            if (m.HasProperty("_GlossMapScale")) m.SetFloat("_GlossMapScale", 1);
            m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.EnableKeyword("_METALLICGLOSSMAP");
            if (sheet.UsesNormals) m.EnableKeyword("_NORMALMAP");
            else { m.DisableKeyword("_NORMALMAP"); m.SetTexture("_BumpMap", null); }
            if (sheet.Tiles.Any(t => t.Source.IsKeywordEnabled("_EMISSION")))
            {
                m.SetColor("_EmissionColor", Color.white);
                m.EnableKeyword("_EMISSION");
            }
            else m.SetColor("_EmissionColor", Color.black);
            AssetDatabase.CreateAsset(m, prefix + sheet.MaterialFile);
            if (!AssetDatabase.Contains(m)) throw new IOException(prefix);
        }
    }
}
