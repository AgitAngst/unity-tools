using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static UnityTools.Atlas.Strings;

namespace UnityTools.Atlas
{
    internal sealed partial class AtlasWindow
    {
        [NonSerialized] bool stylesReady;
        [NonSerialized] GUIStyle center, heading, number, primary;
        [NonSerialized] ListState previous;
        int rowFilter, viewMode;
        Vector2 settingsScroll;

        sealed class ListState
        {
            internal GameObject[] Roots;
            internal Renderer[] Removed, Excluded;
        }

        void Remember()
        {
            previous = new ListState { Roots = roots.ToArray(), Removed = removed.ToArray(), Excluded = excluded.ToArray() };
        }

        internal void ClearList()
        {
            Remember();
            roots.Clear();
            removed.Clear();
            excluded.Clear();
            ResetList();
        }

        internal void Restore()
        {
            if (previous == null) return;
            roots = previous.Roots.Where(o => o).ToList();
            removed = previous.Removed.Where(r => r).ToList();
            excluded.Clear();
            excluded.UnionWith(previous.Excluded.Where(r => r));
            previous = null;
            ResetList();
        }

        void ResetList()
        {
            collapsed.Clear();
            filter = "";
            output = null;
            rowFilter = tab = 0;
            scroll = Vector2.zero;
            ResetPlan();
        }

        void Styles()
        {
            if (stylesReady) return;
            center = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            heading = new GUIStyle(center) { fontSize = 16, fontStyle = FontStyle.Bold };
            number = new GUIStyle(EditorStyles.boldLabel) { fontSize = 18, alignment = TextAnchor.MiddleLeft };
            primary = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fixedHeight = 0 };
            stylesReady = true;
        }

        void Welcome()
        {
            GUILayout.FlexibleSpace();
            GUILayout.Label(EditorGUIUtility.IconContent("Texture2D Icon"), center, GUILayout.Height(32));
            GUILayout.Label(T("Соберите атлас для моделей", "Build a texture atlas"), heading, GUILayout.Height(32));
            GUILayout.Label(T("Перетащите сюда объекты из Hierarchy или модели из Project.\nМожно выделить их в Unity и нажать кнопку ниже.",
                "Drop scene objects from Hierarchy or models from Project here.\nOr select them in Unity and use the button below."), center, GUILayout.Height(44));
            GUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                AddButton(false);
                GUILayout.FlexibleSpace();
            }
            GUILayout.Space(18);
            GUILayout.Label(T("Сначала вы увидите карты и число подмешей до и после.\nКопии сохранятся отдельно. Сцена и исходники не изменятся.",
                "Preview the maps and compare submesh counts before saving.\nCopies are saved separately. The scene and originals stay unchanged."), center, GUILayout.Height(46));
            GUILayout.FlexibleSpace();
        }

        void Summary()
        {
            var bounds = EditorGUILayout.GetControlRect(false, 48);
            float width = (bounds.width - 12) / 4;
            int skipped = plan.Rows.Count(e => e.Issue != null);
            string[] titles = { T("Выбрано", "Selected"), T("Материалы", "Materials"), T("Подмеши", "Submeshes"), T("Пропущено", "Skipped") };
            string[] values = { plan.Included.Count() + " / " + plan.Rows.Count, plan.Tiles.Count + " → " + plan.Sheets.Count,
                plan.Before + " → " + plan.After, skipped.ToString() };
            for (int i = 0; i < titles.Length; i++)
            {
                var box = new Rect(bounds.x + i * (width + 4), bounds.y, width, 46);
                GUI.Box(box, GUIContent.none, EditorStyles.helpBox);
                GUI.Label(new Rect(box.x + 9, box.y + 2, width - 14, 16), titles[i], EditorStyles.miniLabel);
                GUI.Label(new Rect(box.x + 8, box.y + 16, width - 12, 26), values[i], number);
                if (i == 3 && skipped > 0)
                    GUI.Label(new Rect(box.xMax - 26, box.y + 18, 20, 20), EditorGUIUtility.IconContent("console.warnicon.sml"));
                if ((i == 1 && plan.Tiles.Count > plan.Sheets.Count) || (i == 2 && plan.Before > plan.After))
                    EditorGUI.DrawRect(new Rect(box.x, box.yMax - 3, width, 3), new Color(.3f,.7f,.35f));
            }
        }

        void Search()
        {
            var evt = Event.current;
            if (evt.type == EventType.KeyDown && evt.control && evt.keyCode == KeyCode.F)
            {
                EditorGUI.FocusTextInControl("AtlasSearch");
                evt.Use();
            }
            if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape && GUI.GetNameOfFocusedControl() == "AtlasSearch")
            {
                filter = "";
                GUI.FocusControl(null);
                evt.Use();
            }
            var area = EditorGUILayout.GetControlRect(false, 19, GUILayout.MinWidth(100), GUILayout.ExpandWidth(true));
            GUI.SetNextControlName("AtlasSearch");
            string next = EditorGUI.TextField(area, filter);
            if (next.Length == 0 && GUI.GetNameOfFocusedControl() != "AtlasSearch")
                GUI.Label(new Rect(area.x + 4, area.y, area.width - 6, 18),
                    T("Поиск по объекту, материалу, шейдеру", "Search objects, materials, shaders"), EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(filter.Length == 0))
                if (GUILayout.Button(new GUIContent(T("Сброс", "Clear"), "Esc"), EditorStyles.miniButton, GUILayout.Width(52)))
                { next = ""; GUI.FocusControl(null); }
            if (next != filter) { filter = next; scroll = Vector2.zero; collapsed.Clear(); }
        }

        internal static string OverflowReason(AtlasPlan snapshot, int limit, int padding)
        {
            var tile = snapshot.Tiles.Values.FirstOrDefault(t => Math.Max(t.Rect.width, t.Rect.height) + padding * 2 > limit);
            if (tile == null)
                return T("Группа не помещается: ", "Group does not fit: ") +
                    snapshot.Sheets.First(s => s.Size > limit).Shader.name + ". " +
                    T("Снимите часть галочек или увеличьте лимит.", "Deselect some objects or increase the limit.");
            return tile.Source.name + T(" с отступом: ", " including padding: ") + (tile.Rect.width + 2 * padding) + " × " +
                (tile.Rect.height + 2 * padding) + T(" px. Лимит: ", " px. Limit: ") + limit + " px. " +
                T("Уменьшите отступ или исключите объект.", "Reduce padding or exclude the object.");
        }

        void Overflow()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bool reduced = plan.Fits;
                string message = reduced ? T("Подгонка снижает детализацию. Минимальный масштаб: ", "Fitting reduces detail. Minimum scale: ") +
                    Strings.Percent(plan.Sheets.Min(s => s.Scale)) : OverflowReason(plan, limit, pad);
                EditorGUILayout.HelpBox(message, MessageType.Warning);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(128)))
                {
                    if (GUILayout.Button(T("Как исправить", "How to fix"), EditorStyles.miniButton))
                        AtlasAdvice.Open(this, null);
                    if (GUILayout.Button(new GUIContent(fit ? T("Без подгонки", "Full size") : T("Подогнать", "Fit to atlas"),
                        T("Уменьшить разрешение только переполненных групп", "Reduce resolution of overflowing groups only")), EditorStyles.miniButton))
                    { fit = !fit; ResetPlan(); }
                }
            }
        }

        static void Coverage(Sheet group)
        {
            float ratio = group.Tiles.Sum(t => (float)t.Rect.width * t.Rect.height) / group.Size / group.Size;
            var bar = EditorGUILayout.GetControlRect(false, 18);
            EditorGUI.ProgressBar(bar, ratio, group.Size + " × " + group.Size + "   ·   " + Mathf.RoundToInt(100 * ratio) + "%");
        }

        internal static Rect Region(Sheet group, Tile tile, int mode)
        {
            if (mode == 2) return new Rect(tile.Rect.x, tile.Rect.y, tile.Rect.width, tile.Rect.height);
            if (mode == 1) return new Rect(0, 0, group.Size, group.Size);
            return new Rect(0, 0, group.Tiles.Max(t => t.Rect.xMax) + group.Padding,
                group.Tiles.Max(t => t.Rect.yMax) + group.Padding);
        }

        void Canvas(Sheet group)
        {
            var frame = GUILayoutUtility.GetRect(100, 10000, 80, 10000, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (Event.current.type == EventType.Layout) return;
            EditorGUI.DrawRect(frame, new Color(0, 0, 0, .18f));
            var region = Region(group, selected, viewMode);
            float k = Mathf.Min((frame.width - 20) / region.width, (frame.height - 20) / region.height);
            if (k <= 0) return;
            var area = new Rect(frame.center - region.size * (k * .5f), region.size * k);
            if (Event.current.type == EventType.Repaint && viewMode != 2)
            {
                var grid = new Color(1, 1, 1, .09f);
                EditorGUI.DrawRect(area, new Color(0, 0, 0, .16f));
                for (float x = area.x; x < area.xMax; x += 16)
                    EditorGUI.DrawRect(new Rect(x, area.y, 1, area.height), grid);
                for (float y = area.y; y < area.yMax; y += 16)
                    EditorGUI.DrawRect(new Rect(area.x, y, area.width, 1), grid);
            }
            foreach (var tile in group.Tiles)
            {
                if (viewMode == 2 && tile != selected) continue;
                var r = new Rect(area.x + (tile.Rect.x - region.x) * k, area.yMax - (tile.Rect.yMax - region.y) * k,
                    tile.Rect.width * k, tile.Rect.height * k);
                var ev = Event.current;
                EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
                if (ev.type == EventType.MouseDown && ev.button == 0 && GUI.enabled && r.Contains(ev.mousePosition))
                {
                    selected = tile;
                    if (ev.clickCount == 2) viewMode = viewMode == 2 ? 0 : 2;
                    ev.Use();
                    Repaint();
                    break;
                }
                if (ev.type != EventType.Repaint) continue;
                int p = viewMode == 2 ? 0 : group.Padding;
                var dest = new Rect(r.x - p*k, r.y - p*k, r.width + 2*p*k, r.height + 2*p*k);
                float size = group.Size;
                GUI.DrawTextureWithTexCoords(dest, preview, new Rect((tile.Rect.x - p) / size, (tile.Rect.y - p) / size,
                    (tile.Rect.width + 2*p) / size, (tile.Rect.height + 2*p) / size), false);
                GUI.Label(r, new GUIContent("", tile.Source.name), GUIStyle.none);
                if (tile == selected || r.Contains(ev.mousePosition))
                {
                    Handles.DrawSolidRectangleWithOutline(new Rect(r.x-1, r.y-1, r.width+2, r.height+2), Color.clear, Color.black);
                    Handles.DrawSolidRectangleWithOutline(r, Color.clear, Color.white);
                }
            }
        }

        void Footer()
        {
            float y = position.height - 36;
            EditorGUI.DrawRect(new Rect(0, y, position.width, 36), new Color(0,0,0,.09f));
            EditorGUI.DrawRect(new Rect(0, y, position.width, 1), new Color(0,0,0,.24f));
            if (plan == null) return;
            var status = new Rect(10, y + 6, position.width - 206, 24);
            string reason = !plan.Fits ? T("Превышен лимит атласа", "Atlas size limit exceeded") :
                plan.Rows.Count == 0 ? T("Добавьте модели для начала", "Add models to start") :
                plan.Sheets.Count == 0 ? T("Отметьте доступные объекты", "Check eligible objects") : "";
            if (!string.IsNullOrEmpty(output) && AssetDatabase.IsValidFolder(output))
            {
                if (GUI.Button(status, new GUIContent(T("Открыть в Project", "Show in Project"), output)))
                {
                    Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(output);
                    EditorGUIUtility.PingObject(Selection.activeObject);
                }
            }
            else GUI.Label(status, reason != "" ? reason : T("Группы: ", "Groups: ") + plan.Sheets.Count +
                T("   ·   Лимит: ", "   ·   Limit: ") + limit + T(" px   ·   Отступ: ", " px   ·   Padding: ") + pad + " px", EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(reason.Length != 0))
            {
                var label = new GUIContent(preview ? T("Создать копии…", "Create copies…") : T("Предпросмотр", "Preview"),
                    EditorGUIUtility.IconContent(preview ? "Prefab Icon" : "PlayButton").image, reason);
                if (GUI.Button(new Rect(position.width - 184, y + 4, 176, 28), label, primary))
                {
                    if (preview) AtlasConfirm.ShowFor(this, plan);
                    else Preview();
                }
            }
        }
    }
}
