using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static UnityTools.Atlas.Strings;

namespace UnityTools.Atlas
{
    internal sealed partial class AtlasWindow
    {
        internal AtlasPlan Displayed { get { return plan; } }
        internal void Recheck() { ResetPlan(); }
        internal void ShowSettings() { tab = 2; Repaint(); }
    }

    internal sealed class AtlasAdvice : EditorWindow
    {
        AtlasWindow owner;
        Renderer targetRenderer;
        bool layout;
        Vector2 scroll;

        internal static void Open(AtlasWindow owner, Renderer renderer)
        {
            var w = CreateInstance<AtlasAdvice>();
            w.owner = owner;
            w.targetRenderer = renderer;
            w.layout = !renderer;
            w.minSize = new Vector2(480, 320);
            w.titleContent = new GUIContent(T("Подсказка по атласу", "Atlas advice"));
            w.ShowUtility();
        }

        internal static string ActionFor(string issue)
        {
            switch (issue)
            {
                case "skin": return T("Для статичной копии сохраните текущую позу через SkinnedMeshRenderer.BakeMesh и назначьте меш объекту с MeshFilter и MeshRenderer. Если нужна анимация, оставьте объект вне атласа.",
                    "For a static copy, save the pose via SkinnedMeshRenderer.BakeMesh and assign it to a MeshFilter with MeshRenderer. Leave animated objects out.");
                case "mesh": return T("Назначьте непустой Mesh в MeshFilter. Для модели из Project проверьте импорт геометрии.", "Assign a non-empty Mesh to the MeshFilter. Check geometry import for model assets.");
                case "blend": return T("Если морфинг не нужен, подготовьте статическую копию без Blend Shapes. Для анимации сохраните оригинал.", "Use a static copy without blend shapes if morphing is unnecessary. Keep the original for animation.");
                case "slots": return T("В Mesh Renderer → Materials задайте по одному материалу на каждый подмеш. Если дополнительные слоты нужны для нескольких проходов, исключите объект.", "In Mesh Renderer → Materials assign one material per submesh. Exclude objects needing extra passes.");
                case "triangles": return T("Удалите пустой подмеш или триангулируйте его в 3D-редакторе и переимпортируйте модель.", "Remove the empty submesh or triangulate it in your 3D editor and reimport.");
                case "uv0": return T("Создайте двумерную UV-развёртку в первом канале модели, затем переимпортируйте её. Generate Lightmap UVs создаёт другой канал.", "Create 2D UVs in the first channel and reimport. Generate Lightmap UVs creates a different channel.");
                case "uv": return T("Исправьте NaN или Infinity у указанной вершины в UV0. Координаты вне 0–1 допустимы.", "Repair NaN or Infinity in UV0 at the indicated vertex. Coordinates outside 0–1 are supported.");
                case "transform": return T("Проверьте UV0, Tiling и Offset: устраните нечисловые или чрезмерные значения. Обычные повторы сбрасывать не нужно.", "Fix non-finite or excessive UV0, Tiling or Offset values. Keep ordinary repeats.");
                case "override": return T("Найдите скрипт, вызывающий SetPropertyBlock. Для постоянных значений перенесите их в отдельный материал копии и очистите блок. Динамические объекты исключите.", "Find the script calling SetPropertyBlock. Bake static overrides into a material on a copy and clear the block. Exclude dynamic overrides.");
                case "streams": return T("Перенесите данные Additional Vertex Streams в основной меш копии и уберите дополнительный поток на ней.", "Merge Additional Vertex Streams into the copied mesh, then clear the extra stream on the copy.");
                case "missing": return T("В Mesh Renderer → Materials назначьте материал в указанный Element.", "Assign a material to the indicated Element in Mesh Renderer → Materials.");
                case "standard": return T("Исправьте отсутствующий шейдер либо перенесите карты на копию материала с Standard, Autodesk Interactive или Standard DoubleSided. Сравните вид с оригиналом.", "Restore the missing shader or transfer maps to a material copy using Standard, Autodesk Interactive or Standard DoubleSided. Compare with the original.");
                case "layout": return T("У варианта шейдера нет нужных свойств. Перенесите карты на совместимый вариант Standard Metallic, сохранив режим отсечения граней.", "The shader lacks required properties. Transfer maps to a Standard Metallic compatible shader preserving culling.");
                case "specular": return T("Подготовьте копию материала в режиме Metallic с пересчитанными картами. Specular и Metallic хранят разные данные.", "Convert a copy to the Metallic workflow with converted maps. Specular and Metallic store different data.");
                case "effects": return T("Прозрачную поверхность оставьте отдельно. Только если достаточно непрозрачности или жёсткой маски, выберите Opaque или Cutout на копии материала.", "Keep transparent surfaces separate. Use Opaque or Cutout on a copy only if hard edges are acceptable.");
                case "detail": return T("Запеките Detail Albedo и Detail Normal в основные карты копии материала и очистите Secondary Maps. Если нужен отдельный масштаб Detail, исключите объект.", "Bake Detail Albedo and Detail Normal into the base maps of a copy and clear Secondary Maps. Exclude objects needing separate detail tiling.");
                case "parallax": return T("Если рельеф нужен, оставьте материал отдельно. Иначе уберите Height Map на копии материала и сравните вид под углом.", "Keep the material separate if depth is needed. Otherwise remove Height Map on a copy and compare at an angle.");
                case "texture": return T("Сохраните статичный результат в Texture2D и назначьте его в указанный слот копии. Динамическую текстуру оставьте отдельно.", "Save a static result as Texture2D and assign it to this slot on a copy. Keep dynamic textures separate.");
                case "tangent": return T("В настройках импорта модели → Model задайте Normals: Import или Calculate и Tangents: Calculate Mikktspace. Нажмите Apply и проверьте освещение.", "In Model import settings use Normals: Import or Calculate and Tangents: Calculate Mikktspace. Apply and check lighting.");
                default: return T("Проверьте модели и материалы в Inspector.", "Check models and materials in Inspector.");
            }
        }

        static string Pair(Vector2 v)
        {
            return string.Format(System.Globalization.CultureInfo.GetCultureInfo(Russian ? "ru-RU" : "en-US"),
                "({0:0.####}; {1:0.####})", v.x, v.y);
        }

        static void Text(string value) { GUILayout.Label(value, EditorStyles.wordWrappedLabel); }

        static void Link(UnityEngine.Object obj, string label)
        {
            if (!obj) return;
            if (GUILayout.Button(new GUIContent(label + ": " + obj.name, obj.name), EditorStyles.miniButton))
            {
                Selection.activeObject = obj;
                EditorGUIUtility.PingObject(obj);
            }
        }

        static void MaterialData(Material m)
        {
            if (!m) return;
            Link(m, T("Материал", "Material"));
            if (m.shader) Text("Shader: " + m.shader.name);
            if (m.HasProperty("_MainTex"))
                Text("Tiling: " + Pair(m.mainTextureScale) + "     Offset: " + Pair(m.mainTextureOffset));
        }

        static void ShowEntry(Entry e)
        {
            Link(e.Renderer.gameObject, T("Объект", "Object"));
            var mats = e.Renderer.sharedMaterials;
            if (e.Issue != null)
            {
                EditorGUILayout.HelpBox(Reason(e.Issue), MessageType.Warning);
                if (e.Mesh)
                {
                    Text((string.IsNullOrEmpty(e.Mesh.name) ? e.Renderer.name : e.Mesh.name) + T("   ·   Подмеши: ", "   ·   Submeshes: ") + e.Mesh.subMeshCount +
                        T("   ·   Материалы: ", "   ·   Materials: ") + mats.Length);
                    if (e.Issue == "tangent") Text(T("Вершины: ", "Vertices: ") + e.Mesh.vertexCount + T("   Нормали: ", "   Normals: ") + e.Mesh.normals.Length + T("   Касательные: ", "   Tangents: ") + e.Mesh.tangents.Length);
                    if (e.Issue == "blend") Text("Blend Shapes: " + e.Mesh.blendShapeCount);
                }
                int slot = e.ProblemSlot;
                if (slot >= 0 && slot < mats.Length)
                {
                    Text("Materials → Element " + slot);
                    var m = mats[slot];
                    MaterialData(m);
                    if (e.Issue == "effects" && m && m.HasProperty("_Mode"))
                    {
                        int mode = (int)m.GetFloat("_Mode");
                        Text("Rendering Mode: " + (mode == 2 ? "Fade" : mode == 3 ? "Transparent" : mode.ToString()));
                    }
                    if (e.Issue == "triangles" && e.Mesh && slot < e.Mesh.subMeshCount)
                        Text(e.Mesh.GetTopology(slot) + " · " + e.Mesh.GetIndexCount(slot));
                }
                if (!string.IsNullOrEmpty(e.Detail)) Text(e.Detail);
                GUILayout.Space(8);
                GUILayout.Label(T("Как исправить", "How to fix"), EditorStyles.boldLabel);
                Text(ActionFor(e.Issue));
                Text(T("Пока причина не устранена, пропускается весь объект. После исправления нажмите «Проверить снова».",
                    "The entire renderer is skipped until resolved. Click Recheck after making changes."));
                return;
            }
            if (e.Slots == null) { Text(T("Объект не выбран.", "Object is unchecked.")); return; }
            Text(T("Повторы и сдвиг запекаются в карты. Менять оригинал не нужно.", "Repeats and offsets are baked into the maps. Keep the original unchanged."));
            for (int i = 0; i < e.Slots.Length; i++)
            {
                var tile = e.Slots[i];
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    MaterialData(tile.Source);
                    Text("UV0: " + Pair(e.Bounds[i].min) + " → " + Pair(e.Bounds[i].max));
                    Text(T("Общий участок: ", "Shared tile: ") + tile.Width + " × " + tile.Height + " → " +
                        tile.Rect.width + " × " + tile.Rect.height + " px");
                }
            }
        }

        static void LayoutHelp(AtlasPlan plan)
        {
            if (plan.Fits && plan.Sheets.All(g => g.Scale == 1))
            {
                Text(T("Переполнения нет. Подгонка не требуется.", "No overflow. Fitting is not needed."));
                return;
            }
            GUILayout.Label(T("Как исправить", "How to fix"), EditorStyles.boldLabel);
            Text(T("Сначала увеличьте лимит в настройках. Если он уже 4096 px, снимите галочки с части объектов и собирайте их отдельно. Уменьшение отступа помогает при небольшом превышении, но повышает риск швов.",
                "Increase the limit in Settings first. At 4096 px, uncheck some objects and export them separately. Smaller padding can help a small overflow but increases seam risk."));
            Text(T("«Подогнать» уменьшает карты переполненных групп. Проверьте детализацию вблизи. Чтобы сохранить разрешение, отключите подгонку. Повторы UV увеличивают площадь участка.",
                "Fit to atlas reduces resolution for overflowing groups. Inspect details up close. Disable fitting for full resolution. Repeated UVs need more space."));
            foreach (var s in plan.Sheets.Where(g => g.Scale < 1 || !g.Fits))
            {
                GUILayout.Label(s.Shader.name + " · " + Strings.Percent(s.Scale), EditorStyles.boldLabel);
                foreach (var t in s.Tiles.OrderByDescending(t => (long)t.Width * t.Height))
                {
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        MaterialData(t.Source);
                        Text("UV0: " + Pair(t.Min) + " → " + Pair(t.Min + t.Span));
                        Text(t.Width + " × " + t.Height + " px   +   " + s.Padding + T(" px с каждой стороны", " px per edge"));
                    }
                }
            }
        }

        void OnGUI()
        {
            if (!owner || (!layout && !targetRenderer)) { Close(); return; }
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape) { Close(); return; }
            using (var view = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = view.scrollPosition;
                var plan = owner.Displayed;
                if (plan != null)
                {
                    var entry = plan.Rows.FirstOrDefault(e => e.Renderer == targetRenderer);
                    if (layout) LayoutHelp(plan);
                    else if (entry != null) ShowEntry(entry);
                    else Text(T("Объект убран из списка.", "Object removed from the list."));
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(T("Настройки", "Settings"))) { owner.ShowSettings(); Close(); }
                if (GUILayout.Button(T("Проверить снова", "Recheck"))) { owner.Recheck(); Repaint(); }
                if (GUILayout.Button(T("Закрыть", "Close"))) Close();
            }
        }

        void OnInspectorUpdate() { Repaint(); }
    }
}
