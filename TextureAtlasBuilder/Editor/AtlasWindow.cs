using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static UnityTools.Atlas.Strings;

namespace UnityTools.Atlas
{
    internal static class Strings
    {
        internal static bool Russian = EditorPrefs.GetBool("UnityTools.Atlas.RU", Application.systemLanguage == SystemLanguage.Russian);
        internal static string T(string ru, string en) { return Russian ? ru : en; }
        internal static string Percent(float scale)
        {
            return scale < .001f ? T("< 0,1%", "< 0.1%") : (scale * 100).ToString("0.##",
                System.Globalization.CultureInfo.GetCultureInfo(Russian ? "ru-RU" : "en-US")) + "%";
        }
        internal static string Reason(string code)
        {
            switch (code)
            {
                case "skin": return T("Меш со скелетом", "Skinned mesh");
                case "mesh": return T("Нет меша или вершин", "Missing or empty mesh");
                case "slots": return T("Число материалов и подмешей различается", "Material and submesh counts differ");
                case "blend": return T("У меша есть Blend Shapes", "Mesh has blend shapes");
                case "triangles": return T("Нет треугольников в подмеше", "Submesh has no triangles");
                case "uv0": return T("Нет двумерной развёртки UV0", "Missing two-dimensional UV0");
                case "override": return T("Переопределены свойства материала", "Material property block");
                case "streams": return T("Дополнительные потоки вершин", "Additional vertex streams");
                case "uv": return T("Некорректные координаты UV0", "Invalid UV0 coordinates");
                case "transform": return T("Некорректный масштаб или сдвиг UV", "Invalid UV transform");
                case "missing": return T("Пустой слот материала", "Empty material slot");
                case "standard": return T("Нужен Standard, Standard DoubleSided или Autodesk Interactive", "Use Standard, Standard DoubleSided or Autodesk Interactive");
                case "layout": return T("Нужны свойства Standard Metallic", "Standard Metallic properties required");
                case "effects": return T("Прозрачный режим материала", "Transparent rendering mode");
                case "detail": return T("Включён Detail", "Detail enabled");
                case "parallax": return T("Включён Parallax", "Parallax enabled");
                case "specular": return T("Материал использует Specular", "Specular workflow");
                case "texture": return T("Нужны текстуры Texture2D", "Texture2D required");
                case "tangent": return T("Для нормалей нужны касательные и нормали меша", "Normal map requires mesh tangents and normals");
                default: return "";
            }
        }
    }

    internal sealed partial class AtlasWindow : EditorWindow
    {
        [SerializeField] List<GameObject> roots = new List<GameObject>();
        [SerializeField] List<Renderer> removed = new List<Renderer>();
        readonly HashSet<string> collapsed = new HashSet<string>();
        readonly HashSet<Renderer> excluded = new HashSet<Renderer>();
        [NonSerialized] AtlasPlan plan;
        [NonSerialized] Texture2D preview;
        [NonSerialized] Tile selected;
        [NonSerialized] bool busy;
        bool fit;
        int limit = 4096, pad = 8, tab, sheet, map, channel;
        string filter = "", error = "", output;
        Vector2 scroll;
        static readonly string[] Maps = { "Albedo", "Normal", "Metallic", "Occlusion", "Emission", "Roughness" };
        static readonly string[] Channels = { "RGB", "R", "G", "B", "A" };

        [MenuItem("Tools/Texture Atlas Builder")]
        internal static void Open()
        {
            var w = GetWindow<AtlasWindow>("Texture Atlas Builder");
            w.minSize = new Vector2(560, 460);
        }

        void OnEnable() { Undo.undoRedoPerformed += ResetPlan; }
        void OnSelectionChange() { Repaint(); }
        void OnDisable() { Undo.undoRedoPerformed -= ResetPlan; ClearImage(); stylesReady = false; }
        void OnHierarchyChange() { if (!busy) ResetPlan(); }
        void OnProjectChange() { if (!busy) ResetPlan(); }
        void OnInspectorUpdate()
        {
            if (plan != null && !busy && plan.Changed()) ResetPlan();
        }

        void ClearImage()
        {
            if (preview) DestroyImmediate(preview);
            preview = null;
        }

        void ResetPlan()
        {
            ClearImage();
            plan = null;
            selected = null;
            sheet = 0;
            error = "";
            Repaint();
        }

        void Run(Action<Action> work, int count)
        {
            if (busy) return;
            busy = true;
            error = "";
            EditorApplication.delayCall += () =>
            {
                if (!this) return;
                int step = 0;
                try
                {
                    work(() =>
                    {
                        if (EditorUtility.DisplayCancelableProgressBar("Texture Atlas Builder",
                            T("Обработка", "Processing") + "  " + (++step) + " / " + count, (float)step / count))
                            throw new OperationCanceledException();
                    });
                }
                catch (OperationCanceledException) { ShowNotification(new GUIContent(T("Отменено", "Cancelled"))); }
                catch (Exception ex)
                {
                    error = T("Не удалось собрать атлас. Проверьте исходники и папку Assets: ",
                        "Could not build atlas. Check inputs and Assets folder: ") + ex.Message;
                    Debug.LogError("[TextureAtlasBuilder] " + ex);
                }
                finally { EditorUtility.ClearProgressBar(); busy = false; Repaint(); }
            };
        }

        void Preview()
        {
            ClearImage();
            var snapshot = plan;
            var current = plan.Sheets[sheet];
            if (map >= current.MapCount) map = 0;
            if (selected == null || selected.Sheet != current) selected = current.Tiles[0];
            Run(tick =>
            {
                if (plan != snapshot || snapshot.Changed()) { ResetPlan(); return; }
                preview = AtlasBake.Render(current, map, channel, tick);
                preview.hideFlags = HideFlags.HideAndDontSave;
                tab = 1;
            }, current.Tiles.Count);
        }

        internal void Export(AtlasPlan snapshot)
        {
            if (plan != snapshot || busy) { ShowNotification(new GUIContent(T("Обновите просмотр", "Refresh preview"))); return; }
            Run(tick =>
            {
                if (plan != snapshot || snapshot.Changed()) { ResetPlan(); return; }
                output = AtlasExport.Save(snapshot, tick);
                EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(output));
                ShowNotification(new GUIContent(T("Копии созданы", "Copies created")));
            }, plan.Sheets.Sum(s => s.Tiles.Count * s.MapCount) + plan.Included.Count() + plan.Included.Select(e => e.Root).Distinct().Count());
        }

        internal bool Current(AtlasPlan snapshot) { return !busy && plan == snapshot && !snapshot.Changed(); }

        internal void Add(IEnumerable<GameObject> objects)
        {
            var added = objects.Where(o => o).Distinct().ToArray();
            if (!added.Any(o => o.GetComponentsInChildren<Renderer>(true).Any(r => r is MeshRenderer || r is SkinnedMeshRenderer)))
            {
                ShowNotification(new GUIContent(T("В выборе нет мешей", "No meshes in selection")));
                return;
            }
            Remember();
            removed.RemoveAll(r => !r || added.Any(o => r.transform.IsChildOf(o.transform)));
            foreach (var o in added)
                if (!roots.Contains(o)) roots.Add(o);
            ResetList();
        }

        internal AtlasPlan Scan()
        {
            return new AtlasPlan(roots, excluded, limit, pad, new HashSet<Renderer>(removed), fit);
        }

        internal void Remove(Renderer renderer)
        {
            if (!renderer || removed.Contains(renderer)) return;
            Remember();
            removed.Add(renderer);
            excluded.Remove(renderer);
            var hidden = new HashSet<Renderer>(removed);
            roots.RemoveAll(o => !o || !o.GetComponentsInChildren<Renderer>(true)
                .Any(r => (r is MeshRenderer || r is SkinnedMeshRenderer) && !hidden.Contains(r)));
            output = null;
            ResetPlan();
        }

        void AddButton(bool compact)
        {
            var objects = Selection.gameObjects;
            using (new EditorGUI.DisabledScope(objects.Length == 0))
            {
                var label = new GUIContent(T("Добавить выбранное", "Add selected"),
                    T("Выберите объекты в Hierarchy или модели в Project", "Select objects in Hierarchy or models in Project"));
                if (GUILayout.Button(label, compact ? EditorStyles.toolbarButton : primary,
                    GUILayout.Width(compact ? 144 : 172), GUILayout.Height(compact ? 18 : 26))) Add(objects);
            }
        }

        void Toolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(previous == null))
                    if (GUILayout.Button(new GUIContent(T("Вернуть", "Undo"), EditorGUIUtility.IconContent("Undo").image,
                        T("Отменить последнее изменение списка", "Undo last list change")), EditorStyles.toolbarButton)) Restore();
                using (new EditorGUI.DisabledScope(roots.Count == 0))
                    if (GUILayout.Button(T("Очистить", "Clear"), EditorStyles.toolbarButton)) ClearList();
                if (tab != 0) AddButton(true);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent(T("Справка", "Help"), EditorGUIUtility.IconContent("_Help").image), EditorStyles.toolbarButton))
                    EditorUtility.DisplayDialog("Texture Atlas Builder", T(
                        "Добавьте модели или объекты сцены. Отметьте нужные строки и проверьте карты. Щёлкните участок, чтобы найти материал.\n\nВ Assets появятся отдельные префабы. Пропущенные части сохранят исходные материалы. Проверьте копии перед заменой объектов.",
                        "Add models or scene objects. Check the rows to process and preview the maps. Click a tile to locate its material.\n\nSeparate prefabs go into Assets. Skipped parts retain their materials. Check copies before replacing objects."), "OK");
                GUILayout.Label(new GUIContent("v" + ToolVersion.Version + "." + ToolVersion.Build,
                    T("Последнее число — номер сборки", "Last number is the build")), EditorStyles.miniLabel);
                int lang = GUILayout.Toolbar(Russian ? 1 : 0, new[] { "EN", "RU" }, EditorStyles.toolbarButton, GUILayout.Width(68));
                if (Russian != (lang == 1)) EditorPrefs.SetBool("UnityTools.Atlas.RU", Russian = lang == 1);
            }
        }

        void OnGUI()
        {
            Styles();
            using (new EditorGUI.DisabledScope(busy || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                GUILayout.BeginArea(new Rect(0, 0, position.width, Mathf.Max(1, position.height - 36)));
                try { DrawContent(); }
                finally { GUILayout.EndArea(); }
                Footer();
            }
        }

        void DrawContent()
        {
                Toolbar();
                if (plan == null)
                {
                    try { plan = Scan(); }
                    catch (Exception ex) { EditorGUILayout.HelpBox(ex.Message, MessageType.Error); return; }
                }
                if (EditorApplication.isPlayingOrWillChangePlaymode) EditorGUILayout.HelpBox(T("Выйдите из Play Mode", "Exit Play Mode"), MessageType.Info);
                tab = GUILayout.Toolbar(tab, new[] { T("Объекты", "Objects") + " (" + plan.Rows.Count + ")", T("Атлас", "Atlas"), T("Настройки", "Settings") }, GUILayout.Height(24));
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(8);
                    using (new EditorGUILayout.VerticalScope())
                    {
                        GUILayout.Space(6);
                        if (plan.Rows.Count != 0 && tab == 0) Summary();
                        if (!plan.Fits || plan.Sheets.Any(s => s.Scale < 1)) Overflow();
                        if (plan == null) return;
                        if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
                        if (tab == 0) Objects();
                        else if (tab == 1) Atlas();
                        else Settings();
                    }
                    GUILayout.Space(8);
                }
        }

        void Objects()
        {
            var ev = Event.current;
            if (ev.type == EventType.DragUpdated || ev.type == EventType.DragPerform)
            {
                var items = DragAndDrop.objectReferences.OfType<GameObject>().ToArray();
                if (items.Length > 0)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    if (ev.type == EventType.DragPerform) { DragAndDrop.AcceptDrag(); Add(items); ev.Use(); return; }
                    ev.Use();
                }
            }
            if (plan.Rows.Count == 0)
            {
                Welcome();
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                AddButton(false);
                if (plan == null) return;
                GUILayout.FlexibleSpace();
                int mode = GUILayout.Toolbar(rowFilter, new[] { T("Все", "All"), T("Выбранные", "Selected"),
                    T("Пропущены", "Skipped") }, EditorStyles.miniButton, GUILayout.Width(278), GUILayout.Height(24));
                if (mode != rowFilter) { rowFilter = mode; scroll = Vector2.zero; collapsed.Clear(); }
            }
            GUILayout.Space(3);
            using (new EditorGUILayout.HorizontalScope())
            {
                Search();
                var available = plan.Rows.Where(e => e.Issue == null).ToArray();
                bool all = available.Length > 0 && available.All(e => e.Slots != null);
                using (new EditorGUI.DisabledScope(available.Length == 0))
                if (GUILayout.Button(new GUIContent(all ? T("Снять все", "Deselect all") : T("Выбрать все", "Select all"),
                    T("Включая скрытые фильтром", "Includes filtered-out objects")), EditorStyles.miniButton, GUILayout.Width(100)))
                {
                    Remember();
                    foreach (var row in available)
                        if (all) excluded.Add(row.Renderer); else excluded.Remove(row.Renderer);
                    ResetPlan();
                    return;
                }
                if (GUILayout.Button(collapsed.Count > 0 ? T("Развернуть", "Expand all") : T("Свернуть", "Collapse all"),
                    EditorStyles.miniButton, GUILayout.Width(96)))
                {
                    if (collapsed.Count > 0) collapsed.Clear(); else collapsed.UnionWith(plan.Groups.Keys);
                }
            }
            GUILayout.Space(4);
            using (var view = new EditorGUILayout.ScrollViewScope(scroll, GUILayout.ExpandHeight(true)))
            {
                scroll = view.scrollPosition;
                bool shown = false;
                foreach (var group in plan.Groups)
                {
                    string title = group.Key.Length == 0 ? T("Без шейдера", "Missing shader") : group.Key;
                    var rows = group.Value.Where(row => row.Entry.Renderer &&
                        (rowFilter == 0 || (rowFilter == 1 ? row.Entry.Slots != null : row.Entry.Issue != null)) &&
                        (filter.Length == 0 || (title + " " + row.Entry.Renderer.name + " " + row.Materials)
                            .IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
                    if (rows.Length == 0) continue;
                    shown = true;
                    using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
                    {
                        var eligible = rows.Where(row => row.Entry.Issue == null).ToArray();
                        int active = eligible.Count(row => row.Entry.Slots != null);
                        using (new EditorGUI.DisabledScope(eligible.Length == 0))
                        {
                            EditorGUI.showMixedValue = active > 0 && active < eligible.Length;
                            EditorGUI.BeginChangeCheck();
                            bool on = EditorGUILayout.Toggle(active == eligible.Length && active > 0, GUILayout.Width(18));
                            EditorGUI.showMixedValue = false;
                            if (EditorGUI.EndChangeCheck())
                            {
                                Remember();
                                foreach (var row in eligible)
                                    if (on) excluded.Remove(row.Entry.Renderer); else excluded.Add(row.Entry.Renderer);
                                ResetPlan();
                                return;
                            }
                        }
                        bool open = EditorGUILayout.Foldout(!collapsed.Contains(group.Key),
                            new GUIContent(title + "  ·  " + rows.Length, title), true);
                        if (open) collapsed.Remove(group.Key); else collapsed.Add(group.Key);
                        GUILayout.Label(T("Выбрано: ", "Selected: ") + active, EditorStyles.miniLabel, GUILayout.Width(100));
                    }
                    if (collapsed.Contains(group.Key)) continue;
                    for (int i = 0; i < rows.Length; i++)
                    {
                        ObjectRow(rows[i], i);
                        if (plan == null) return;
                    }
                }
                if (!shown)
                {
                    GUILayout.Space(12);
                    GUILayout.Label(T("По этому фильтру нет объектов", "No objects match this filter"), center);
                    if (GUILayout.Button(T("Показать все", "Show all"))) { filter = ""; rowFilter = 0; collapsed.Clear(); }
                }
            }
        }

        void ObjectRow(ShaderRow row, int index)
        {
            var e = row.Entry;
            var rect = EditorGUILayout.GetControlRect(false, 40);
            if (index % 2 == 0) EditorGUI.DrawRect(rect, new Color(0, 0, 0, .055f));
            if (e.Issue != null) EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3, rect.height), new Color(.95f,.72f,.2f));
            var check = new Rect(rect.x + 4, rect.y + 11, 18, 18);
            if (e.Issue == null)
            {
                bool on = EditorGUI.Toggle(check, e.Slots != null);
                if (on != (e.Slots != null))
                {
                    Remember();
                    if (on) excluded.Remove(e.Renderer); else excluded.Add(e.Renderer);
                    ResetPlan();
                }
            }
            else GUI.Label(check, EditorGUIUtility.IconContent("console.warnicon.sml"));
            var thumb = new Rect(rect.x + 26, rect.y + 4, 32, 32);
            var material = row.Thumbnail;
            var tint = material && material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
            tint.a = 1;
            if (material && material.HasProperty("_MainTex") && material.GetTexture("_MainTex") is Texture2D)
            {
                var saved = GUI.color;
                GUI.color = tint;
                GUI.DrawTexture(thumb, material.GetTexture("_MainTex"), ScaleMode.ScaleToFit, false);
                GUI.color = saved;
            }
            else if (material && material.HasProperty("_Color")) EditorGUI.DrawRect(thumb, tint);
            else GUI.Label(thumb, EditorGUIUtility.IconContent("Mesh Icon"));
            var line = new Rect(rect.x + 66, rect.y + 2, rect.width - 220, 18);
            var name = e.Renderer.name + (row.Mixed ? T(" · несколько шейдеров", " · multiple shaders") : "");
            EditorGUIUtility.AddCursorRect(line, MouseCursor.Link);
            if (GUI.Button(line, new GUIContent(name, e.Root.name + " / " + name), EditorStyles.boldLabel))
                EditorGUIUtility.PingObject(e.Renderer.gameObject);
            line.y += 17;
            string text = e.Issue == null ? row.Materials : Reason(e.Issue);
            bool advice = e.Issue != null || (e.Slots != null && e.Slots.Any(t => t.Transformed || t.Sheet.Scale < 1));
            if (advice) line.width -= 50;
            GUI.Label(line, new GUIContent(text, text), EditorStyles.miniLabel);
            if (advice)
            {
                var label = e.Issue == null ? T("UV и размер", "UV & size") : T("Как исправить", "How to fix");
                if (GUI.Button(new Rect(rect.xMax - 198, rect.y + 10, 114, 20), label, EditorStyles.miniButton))
                    AtlasAdvice.Open(this, e.Renderer);
            }
            else if (e.Slots != null)
                GUI.Label(new Rect(rect.xMax - 146, rect.y + 11, 62, 18),
                    new GUIContent(e.Slots.Length + " → " + e.Slots.Select(t => t.Sheet).Distinct().Count(),
                    T("Подмеши до и после", "Submeshes before and after")), EditorStyles.miniBoldLabel);
            if (GUI.Button(new Rect(rect.xMax - 80, rect.y + 10, 76, 20), new GUIContent(T("Удалить", "Remove"),
                T("Убрать меш из всех групп списка. Сцена и файлы сохранятся.",
                  "Remove this mesh from all groups. Scene and assets stay unchanged.")), EditorStyles.miniButton))
                Remove(e.Renderer);
        }

        void Atlas()
        {
            if (!preview)
            {
                GUILayout.FlexibleSpace();
                GUILayout.Label(T("Предпросмотр атласа", "Atlas preview"), heading);
                GUILayout.Label(T("Проверьте выбор объектов и нажмите «Предпросмотр» внизу окна.",
                    "Check the object selection, then click Preview below."), center);
                GUILayout.FlexibleSpace();
                return;
            }
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                sheet = EditorGUILayout.Popup(sheet, plan.Sheets.Select((s, i) => (i + 1) + " · " + s.Shader.name.Replace("/", " ∕ ") + " · " + s.Size + " px").ToArray());
                int count = plan.Sheets[sheet].MapCount;
                if (map >= count) map = 0;
                map = EditorGUILayout.Popup(map, Maps.Take(count).ToArray(), GUILayout.Width(112));
                channel = GUILayout.Toolbar(channel, Channels, EditorStyles.miniButton, GUILayout.Width(202));
            }
            if (EditorGUI.EndChangeCheck()) { Preview(); return; }
            var current = plan.Sheets[sheet];
            string legend = new[] { T("Цвет · A — прозрачность", "Color · A — opacity"), T("Нормали в касательном пространстве", "Tangent space normals"),
                current.Autodesk ? T("R — металличность", "R — metallic") : T("R — металличность · A — гладкость", "R — metallic · A — smoothness"),
                T("G — окклюзия", "G — occlusion"), T("Свечение HDR", "HDR emission"), T("R — шероховатость", "R — roughness") }[map];
            using (new EditorGUILayout.HorizontalScope())
            {
                viewMode = GUILayout.Toolbar(viewMode, new[] { T("Область", "Content"), T("Весь атлас", "Full atlas"), T("Участок", "Tile") },
                    EditorStyles.miniButton, GUILayout.Width(244), GUILayout.Height(22));
                GUILayout.Label(new GUIContent(legend, legend), EditorStyles.miniLabel);
            }
            GUILayout.Space(5);
            bool wide = position.width >= 760;
            if (wide) EditorGUILayout.BeginHorizontal();
            Canvas(current);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, wide ? GUILayout.Width(260) : GUILayout.ExpandWidth(true)))
            {
                if (wide) GUILayout.Label(T("Материал участка", "Tile material"), EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    int index = EditorGUILayout.Popup(current.Tiles.IndexOf(selected), current.Tiles.Select(t => t.Source.name).ToArray());
                    selected = current.Tiles[index];
                    GUILayout.Label(selected.Rect.width + " × " + selected.Rect.height, EditorStyles.miniLabel, GUILayout.Width(84));
                }
                var source = selected.Source;
                var texture = source.GetTexture(AtlasPlan.Props[map]);
                string sourceName = texture ? texture.name : T("Из параметров материала", "From material settings");
                GUILayout.Label(new GUIContent(sourceName, sourceName), EditorStyles.miniLabel);
                if (wide)
                {
                    GUILayout.Space(6);
                    for (int i = 0; i < current.MapCount; i++)
                    {
                        var tex = source.GetTexture(AtlasPlan.Props[i]);
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            if (GUILayout.Button(Maps[i], map == i ? EditorStyles.miniBoldLabel : EditorStyles.miniLabel, GUILayout.Width(88)) && map != i)
                            { map = i; Preview(); }
                            GUILayout.Label(tex ? tex.width + " × " + tex.height : T("Параметр", "Parameter"), EditorStyles.miniLabel);
                        }
                    }
                }
                if (GUILayout.Button(T("Выделить материал", "Select material"), EditorStyles.miniButton)) Selection.activeObject = source;
                if (wide)
                {
                    GUILayout.Space(8);
                    GUILayout.Label(T("Заполнение атласа", "Atlas coverage"), EditorStyles.boldLabel);
                    Coverage(current);
                    GUILayout.Label(T("Двойной щелчок по участку увеличит его. Повторный вернёт обзор.",
                        "Double-click a tile to enlarge it. Double-click again to return."), EditorStyles.wordWrappedMiniLabel);
                }
            }
            if (wide) EditorGUILayout.EndHorizontal();
            GUILayout.Space(6);
        }

        void Settings()
        {
            using (var view = new EditorGUILayout.ScrollViewScope(settingsScroll))
            {
            settingsScroll = view.scrollPosition;
            GUILayout.Label(T("Размер и края", "Size and edges"), EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
            EditorGUI.BeginChangeCheck();
            limit = EditorGUILayout.IntPopup(T("Лимит, px", "Size limit, px"), limit, new[] { "512", "1024", "2048", "4096" }, new[] { 512, 1024, 2048, 4096 });
            pad = EditorGUILayout.IntSlider(T("Отступ, px", "Padding, px"), pad, 1, 32);
            fit = EditorGUILayout.ToggleLeft(T("Подогнать при переполнении (снизить разрешение)", "Fit overflowing groups (reduce resolution)"), fit);
            bool changed = EditorGUI.EndChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(limit == 4096 && pad == 8 && !fit))
                if (GUILayout.Button(T("По умолчанию", "Restore defaults"), EditorStyles.miniButton))
                { limit = 4096; pad = 8; fit = false; changed = true; }
            }
            if (changed) { ResetPlan(); return; }
            }
            EditorGUILayout.HelpBox(T("Повторы UV, Tiling и Offset запекаются автоматически. Для чётких текстур оставьте подгонку выключенной. Отступ уменьшает швы на дальних mip-уровнях.",
                "UV repeats, Tiling and Offset are baked automatically. Keep fitting off for full resolution. Padding reduces bleeding at distant mip levels."), MessageType.Info);
            GUILayout.Space(8);
            GUILayout.Label(T("Заполнение по группам", "Coverage by group"), EditorStyles.boldLabel);
            if (plan.Sheets.Count == 0) GUILayout.Label(T("Выберите объекты для расчёта.", "Select objects to calculate coverage."));
            foreach (var group in plan.Sheets)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    GUILayout.Label(group.Shader.name + T("   ·   Материалы: ", "   ·   Materials: ") + group.Tiles.Count, EditorStyles.boldLabel);
                    if (group.Size <= limit) Coverage(group);
                    else GUILayout.Label(T("Не помещается", "Does not fit"));
                    if (group.Scale < 1) GUILayout.Label(T("Масштаб: ", "Scale: ") + Strings.Percent(group.Scale));
                }
            }
            }
        }
    }

    internal sealed class AtlasConfirm : EditorWindow
    {
        AtlasWindow owner;
        [NonSerialized] AtlasPlan plan;
        Vector2 scroll;
        string[] files;
        bool listFiles;

        internal static void ShowFor(AtlasWindow owner, AtlasPlan plan)
        {
            var w = CreateInstance<AtlasConfirm>();
            w.owner = owner;
            w.plan = plan;
            w.files = AtlasExport.Files(plan).ToArray();
            w.minSize = new Vector2(520, 340);
            w.maxSize = new Vector2(1200, 1000);
            w.titleContent = new GUIContent(T("Создание копий", "Create copies"));
            w.ShowUtility();
        }

        void OnGUI()
        {
            if (!owner || plan == null) { Close(); return; }
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape) { Close(); return; }
            bool valid = owner.Current(plan);
            GUILayout.Space(6);
            GUILayout.Label(T("Префабы: ", "Prefabs: ") + plan.Included.Select(e => e.Root).Distinct().Count() +
                T("     Меши: ", "     Meshes: ") + plan.Included.Count() + T("     Материалы: ", "     Materials: ") + plan.Sheets.Count +
                T("     Карты: ", "     Maps: ") + plan.Sheets.Sum(s => s.MapCount), EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(valid ? T("Новая папка в Assets. Сцена и исходники не изменятся. Undo не удаляет созданные файлы.",
                "A new folder in Assets. Scene and originals stay unchanged. Undo does not remove the new files.") :
                T("Данные изменились. Закройте окно и обновите предпросмотр.", "Inputs changed. Close this window and preview again."),
                valid ? MessageType.Info : MessageType.Warning);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (valid)
            {
                if (plan.Sheets.Any(s => s.Scale < 1))
                {
                    EditorGUILayout.HelpBox(T("Разрешение снижено. Минимальный масштаб: ", "Reduced resolution. Minimum scale: ") +
                        Strings.Percent(plan.Sheets.Min(s => s.Scale)) + T(". Для полной детализации отключите подгонку.", ". Disable fitting for full detail."), MessageType.Warning);
                    if (GUILayout.Button(T("Как исправить", "How to fix"), EditorStyles.miniButton))
                        AtlasAdvice.Open(owner, null);
                }
                int i = 0;
                foreach (var group in plan.Included.GroupBy(e => e.Root))
                {
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        GUILayout.Label(group.Key.name + "   →   Model_" + (++i) + ".prefab", EditorStyles.boldLabel);
                        foreach (var entry in group)
                        {
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                GUILayout.Label(entry.Renderer.name);
                                GUILayout.FlexibleSpace();
                                GUILayout.Label(T("Подмеши: ", "Submeshes: ") + entry.Slots.Length + " → " +
                                    entry.Slots.Select(t => t.Sheet).Distinct().Count(), EditorStyles.miniLabel);
                            }
                        }
                    }
                }
                if (plan.Rows.Count > plan.Included.Count())
                    EditorGUILayout.HelpBox(T("Исключённые части копируемых моделей сохранят исходные материалы.",
                        "Excluded parts of copied models retain their original materials."), MessageType.Info);
            }
            listFiles = EditorGUILayout.Foldout(listFiles, T("Все файлы", "All files") + " (" + files.Length + ")", true);
            if (listFiles) foreach (var file in files) GUILayout.Label(file, EditorStyles.miniLabel);
            EditorGUILayout.EndScrollView();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(T("Отмена", "Cancel"), GUILayout.Width(110), GUILayout.Height(26))) Close();
                using (new EditorGUI.DisabledScope(!valid))
                if (GUILayout.Button(T("Создать копии", "Create copies"), GUILayout.Width(160), GUILayout.Height(26))) { owner.Export(plan); Close(); }
            }
            GUILayout.Space(6);
        }
    }
}
