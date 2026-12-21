namespace UnityTools.SceneOptimization
{
    public static partial class Strings
    {
        static void AddViewpoints()
        {
            // Target GPU on the Budgets tab and in the context line.
            Add("ui.gpu", "Target GPU", "Целевая видеокарта");
            Add("ui.gpu.tip", "Picking a GPU fills triangles and texture memory with its starting values; the other thresholds are the same for every GPU.",
                "Выбор подставляет треугольники и память текстур под карту; остальные пороги у всех карт одинаковы.");
            Add("ui.gpu.item", "{0} ({1} GB)", "{0} ({1} ГБ)");
            Add("ui.gpu.custom", "custom thresholds", "свои пороги");
            Add("ui.gpu.custom.tip", "Triangles or texture memory differ from the set of the GPU. \"Defaults\" brings its values back.",
                "Треугольники или память текстур отличаются от набора карты. «По умолчанию» вернёт её значения.");
            Add("ui.gpu.note", "Triangles and texture memory follow the GPU; the other thresholds are the same for every GPU. Starting values — refine them with the profiler on the target PC.",
                "Под карту подстраиваются треугольники и память текстур, остальные пороги у всех карт одинаковы. Значения стартовые — уточните профайлером на целевом ПК.");
            Add("ui.gpu.context", "GPU: {0}", "Видеокарта: {0}");
            Add("ui.gpu.context.edited", "GPU: {0}, custom thresholds", "Видеокарта: {0}, свои пороги");
            Add("ui.gpu.context.custom", "Custom thresholds", "Пороги: свои");
            Add("ui.b.transparent", "Transparent layers, overdraw %", "Слои прозрачного, overdraw %");
            Add("ui.budgets.reset.tip", "Thresholds of the chosen GPU and headset (its rate and percent stay), the others back to defaults.", "Пороги выбранных видеокарты и шлема (его частота и процент остаются), остальные — по умолчанию.");

            // Viewpoints tab.
            Add("ui.tab.viewpoints", "Viewpoints", "Точки обзора");
            Add("ui.vp.intro",
                "What the player sees from where they stand: 8 directions 45° apart, the LOD level Unity would pick, triangles, draw calls and the share of the screen under transparent objects. An upper estimate — no batching, occlusion culling or shader cost. The scene is not changed. Works right in Edit Mode: no headset, SteamVR or Play Mode is needed for the audit or this estimate — \"Add From Here\" puts a manual viewpoint at the Scene view camera, \"Estimate\" numbers it at once (the Play Mode tour is optional).",
                "Что видно из мест, где бывает игрок: 8 направлений через 45°, уровень LOD — как выбирает Unity, треугольники, draw calls и доля экрана под прозрачным. Это оценка сверху — без батчинга, occlusion culling и стоимости шейдеров. Сцена не меняется. Работает прямо в Edit Mode: ни шлем, ни SteamVR, ни Play Mode для аудита и этой оценки не нужны — «Добавить отсюда» ставит ручную точку в камеру Scene view, «Оценить» сразу даёт числа (замер в Play Mode — по желанию).");
            Add("ui.vp.estimate", "Estimate", "Оценить");
            Add("ui.vp.estimate.tip", "Estimates every viewpoint in Edit Mode — no headset or Play Mode needed. Nothing in the scene is changed.", "Оценивает все точки в Edit Mode — шлем и Play Mode не нужны. Сцена не меняется.");
            Add("ui.vp.place", "Place Viewpoints", "Расставить точки");
            Add("ui.vp.place.tip", "Places viewpoints by the NavMesh, SteamVR teleports, scene cameras or rays down. Manual viewpoints stay.",
                "Расставляет точки по NavMesh, телепортам SteamVR, камерам сцены или лучом вниз. Ручные точки остаются.");
            Add("ui.vp.addHere", "Add From Here", "Добавить отсюда");
            Add("ui.vp.addHere.tip", "Adds a viewpoint at the Scene view camera, looking where it looks.", "Добавляет точку в камеру Scene view, со взглядом туда же.");
            Add("ui.vp.walls", "Count walls", "Учитывать стены");
            Add("ui.vp.walls.tip", "Hides objects behind colliders of other objects (rays from the eye). Without colliders on walls nothing is hidden. Works on the next estimate.",
                "Скрывает объекты за коллайдерами других объектов (лучи от глаза). Без коллайдеров на стенах ничего не скрывается. Действует со следующей оценки.");
            Add("ui.vp.onlyOver", "Over budget only", "Только сверх бюджета");
            Add("ui.vp.allGood", "Every estimated viewpoint is within budget.", "Все оценённые точки в бюджете.");
            Add("ui.vp.summary", "Viewpoints: {0} · over budget: {1} · worst: {2} — {3} draw calls", "Точек: {0} · сверх бюджета: {1} · худшая: {2} — {3} draw calls");
            Add("ui.vp.summary.notEstimated", "Viewpoints: {0} · not estimated yet — press \"Estimate\"", "Точек: {0} · оценки ещё нет — нажмите «Оценить»");
            Add("ui.vp.sources.navmesh", "NavMesh {0}", "NavMesh {0}");
            Add("ui.vp.sources.teleport", "teleports {0}", "телепорты {0}");
            Add("ui.vp.sources.camera", "cameras {0}", "камеры {0}");
            Add("ui.vp.sources.manual", "manual {0}", "вручную {0}");
            Add("ui.vp.sources.ray", "rays {0}", "лучи {0}");
            Add("ui.vp.estimated", "estimated {0} in {1} s", "оценено {0} за {1} с");
            Add("ui.vp.walls.on", "walls counted", "стены учтены");
            Add("ui.vp.walls.off", "walls not counted", "стены не учтены");
            Add("ui.vp.stepGrown", "grid step grew to {0} m", "шаг сетки вырос до {0} м");
            Add("ui.vp.sel.count", "Selected viewpoints: {0}", "Выбрано точек: {0}");
            Add("ui.vp.sel.estimate", "Estimate selected ({0})", "Оценить выбранные ({0})");
            Add("ui.vp.sel.remove", "Remove selected ({0})", "Удалить выбранные ({0})");
            Add("ui.vp.sel.remove.tip", "Ctrl+Z brings them back.", "Ctrl+Z вернёт их.");
            Add("ui.vp.col.point", "Viewpoint", "Точка");
            Add("ui.vp.col.point.tip", "Click — the Scene view camera stands here and looks in the worst direction.", "Клик — камера Scene view встаёт сюда и смотрит в худшем направлении.");
            Add("ui.vp.col.kind", "Kind", "Вид");
            Add("ui.vp.col.kind.tip", "Where the viewpoint comes from.", "Откуда точка.");
            Add("ui.vp.col.tris", "Tris", "Треуг.");
            Add("ui.vp.col.tris.tip", "Triangles in the worst direction, at the LOD level Unity would pick.", "Треугольники в худшем направлении, на уровне LOD, который выберет Unity.");
            Add("ui.vp.col.dc", "Draw calls", "Draw calls");
            Add("ui.vp.col.dc.tip", "Material slots of what is seen, extra pixel light passes and shadow passes; ×2 with VR in Multi Pass or Single Pass stereo.",
                "Слоты материалов видимого, доп. проходы pixel lights и проходы теней; ×2 при VR в stereo Multi Pass или Single Pass.");
            Add("ui.vp.col.transparent", "Overdraw %", "Прозрачное");
            Add("ui.vp.col.transparent.tip", "Summed coverage of transparent objects and particles (overdraw); above 100 % means several layers over the same pixels.",
                "Доля экрана под прозрачными объектами и частицами; больше 100 % — слои overdraw.");
            Add("ui.vp.col.dir", "Direction", "Направление");
            Add("ui.vp.col.dir.tip", "The worst direction: 0° looks along +Z, 90° along +X.", "Худшее направление: 0° — вдоль +Z, 90° — вдоль +X.");
            Add("ui.vp.kind.Manual", "manual", "вручную");
            Add("ui.vp.kind.NavMesh", "NavMesh", "NavMesh");
            Add("ui.vp.kind.Teleport", "teleport", "телепорт");
            Add("ui.vp.kind.Camera", "camera", "камера");
            Add("ui.vp.kind.Ray", "ray", "луч");
            Add("ui.vp.manualName", "Point {0}", "Точка {0}");
            Add("ui.vp.rayName", "Ray {0}", "Луч {0}");
            Add("ui.vp.meta", "{0} · x {1} · y {2} · z {3}", "{0} · x {1} · y {2} · z {3}");
            Add("ui.vp.remove", "Remove Viewpoint", "Удалить точку");
            Add("ui.vp.dirs", "Directions", "Направления");
            Add("ui.vp.col.az", "Azimuth", "Азимут");
            Add("ui.vp.dirs.tip", "Click — the Scene view camera looks this way.", "Клик — камера Scene view смотрит сюда.");
            Add("ui.vp.worst", "worst", "худшее");
            Add("ui.vp.notEstimated", "Not estimated yet: press \"Estimate\".", "Оценки ещё нет: нажмите «Оценить».");
            Add("ui.vp.heavy", "What is heavy here · {0}", "Что здесь тяжёлое · {0}");
            Add("ui.vp.heavy.tip", "Click — select its copies in the scene.", "Клик — выделить копии в сцене.");
            Add("ui.vp.sort.tris", "Triangles", "Треугольники");
            Add("ui.vp.sort.dc", "Draw calls", "Draw calls");
            Add("ui.vp.heavy.tris", "{0} tris", "{0} треуг.");
            Add("ui.vp.heavy.dc", "{0} draw calls", "{0} draw calls");
            Add("ui.vp.heavy.screen", "{0} overdraw", "{0} overdraw");
            Add("ui.vp.heavy.none", "Nothing is seen in this direction.", "В этом направлении ничего не видно.");
            Add("ui.vp.mark.far", "far but LOD0", "далеко, а LOD0");
            Add("ui.vp.mark.far.tip", "Smaller than 5 % of the screen height and still drawn in full detail.", "Меньше 5 % высоты экрана, а рисуется в полной детализации.");
            Add("ui.vp.mark.nolod", "no LOD group", "нет LODGroup");
            Add("ui.vp.mark.nolod.tip", "More triangles than the object threshold and no LOD group.", "Треугольников больше порога объекта, LODGroup нет.");
            Add("ui.vp.mark.shadow", "small but casts shadows", "мелкий, но с тенью");
            Add("ui.vp.mark.shadow.tip", "Smaller than 30 cm and drawn again in every shadow pass.", "Меньше 30 см, а рисуется ещё раз в каждом проходе теней.");
            Add("ui.vp.mark.transparent", "large transparent", "крупный прозрачный");
            Add("ui.vp.mark.transparent.tip", "Transparent and covers more than a quarter of the screen: overdraw.", "Прозрачный и закрывает больше четверти экрана: overdraw.");
            Add("ui.vp.footer",
                "Click a viewpoint to put the Scene view camera there, facing its worst direction; click a direction to look there; click a row of \"What is heavy here\" to select its copies in the scene. Not counted: batching and instancing, Unity occlusion culling, objects spawned at runtime, shader and GPU cost.",
                "Клик по точке — камера Scene view встаёт в неё и смотрит в худшем направлении; клик по направлению — смотреть туда; клик по строке «Что здесь тяжёлое» — выделить её копии в сцене. Не учитываются: батчинг и instancing, occlusion culling Unity, объекты, которые появятся в игре, стоимость шейдеров и GPU.");
            Add("ui.vp.empty.title", "No viewpoints yet", "Точек обзора пока нет");
            Add("ui.vp.empty.text",
                "A viewpoint is a place where the player stands. The tool places viewpoints along the NavMesh, SteamVR teleports or scene cameras and estimates what each one sees. The scene is not changed: viewpoints live in SceneAuditPoints/ next to Assets/, and the folder can be committed.",
                "Точка обзора — место, где бывает игрок. Утилита расставит точки по NavMesh, телепортам SteamVR или камерам сцены и оценит, что видно из каждой. Сцена не меняется: точки хранятся в SceneAuditPoints/ рядом с Assets/, папку можно закоммитить.");
            Add("ui.vp.empty.button", "Place Viewpoints…", "Расставить точки…");
            Add("ui.vp.found", "Found: NavMesh — {0} · SteamVR teleports — {1} · scene cameras — {2}", "Найдено: NavMesh — {0} · телепорты SteamVR — {1} · камеры сцены — {2}");
            Add("ui.vp.yes", "yes", "есть");
            Add("ui.vp.no", "no", "нет");
            Add("ui.vp.empty.manual", "Or by hand: \"Add From Here\" puts a viewpoint at the Scene view camera.", "Или вручную: «Добавить отсюда» ставит точку в камеру Scene view.");
            Add("ui.vp.noSceneView", "Open a Scene view first.", "Сначала откройте Scene view.");
            Add("ui.vp.progress", "Estimating viewpoints", "Оценка точек обзора");
            Add("ui.vp.placed", "Viewpoints placed: {0}", "Расставлено точек: {0}");
            Add("ui.vp.label", "{0} · {1} draw calls · {2}", "{0} · {1} draw calls · {2}");
            Add("ui.vp.legend", "Viewpoints", "Точки обзора");
            Add("ui.vp.legend.ok", "within budget", "в бюджете");
            Add("ui.vp.legend.warning", "warning", "предупреждение");
            Add("ui.vp.legend.critical", "critical", "критично");
            Add("ui.vp.legend.none", "not estimated", "не оценена");
            Add("ui.vp.legend.note", "Colour — the worst of triangles, draw calls and transparent. Click a sphere to select the viewpoint.",
                "Цвет — по худшему из треугольников, draw calls и прозрачного. Клик по шарику — выбрать точку.");

            // Placement panel under "Place Viewpoints".
            Add("ui.vp.panel.title", "Where to take viewpoints from", "Откуда брать точки");
            Add("ui.vp.panel.navmesh", "NavMesh", "NavMesh");
            Add("ui.vp.panel.teleports", "SteamVR teleports", "Телепорты SteamVR");
            Add("ui.vp.panel.cameras", "Scene cameras", "Камеры сцены");
            Add("ui.vp.panel.rays", "Downward rays", "Лучом вниз");
            Add("ui.vp.panel.found", "found", "найден");
            Add("ui.vp.panel.missing", "not found", "не найден");
            Add("ui.vp.panel.teleports.found", "{0} points, {1} areas", "{0} точек, {1} областей");
            Add("ui.vp.panel.cameras.found", "{0}", "{0}");
            Add("ui.vp.panel.rays.info", "only without NavMesh and teleports", "только без NavMesh и телепортов");
            Add("ui.vp.panel.step", "Grid step, m", "Шаг сетки, м");
            Add("ui.vp.panel.eye", "Eye height, m", "Высота глаз, м");
            Add("ui.vp.panel.note",
                "Manual viewpoints stay: only automatic ones are replaced. At most 500 viewpoints — otherwise the step grows by itself. Ctrl+Z brings the previous viewpoints back.",
                "Ручные точки останутся: заменятся только авто-точки. Не больше 500 точек — иначе шаг вырастет сам. Ctrl+Z возвращает прежние точки.");
            Add("ui.vp.panel.place", "Place (≈ {0})", "Расставить (≈ {0})");

            // Directions mode, estimate camera and provenance (3.1.0).
            Add("ui.vp.mode", "Directions", "Направления");
            Add("ui.vp.mode.tip", "What the estimate measures for this viewpoint: its own direction, the 360° directions, or both. Automatic viewpoints always use 360°.", "Что оценка меряет для этой точки: её собственное направление, направления 360° или оба. У авто-точек всегда 360°.");
            Add("ui.vp.mode.own", "Own only", "Только своё");
            Add("ui.vp.mode.around", "360°", "360°");
            Add("ui.vp.mode.both", "Own + 360°", "Своё + 360°");
            Add("ui.vp.camera", "Estimate camera", "Камера оценки");
            Add("ui.vp.camera.tip", "The camera whose layers, cull distances and far plane the estimate sees through. Auto picks the VR camera of the scene.", "Камера, через чьи слои, дистанции отсечения и дальнюю плоскость смотрит оценка. Авто выбирает VR-камеру сцены.");
            Add("ui.vp.camera.auto", "Auto", "Авто");
            Add("ui.vp.camera.fallback", "No VR camera: the estimate assumes all layers and a 1000 m far plane.", "Нет VR-камеры: оценка считает все слои и дальнюю плоскость 1000 м.");
            Add("ui.vp.camera.used", "Camera: {0}", "Камера: {0}");
            Add("ui.vp.walls.mismatch", "The estimate was made in the other walls mode — press \"Estimate\" for current numbers.", "Оценка сделана в другом режиме стен — нажмите «Оценить» для текущих чисел.");
            Add("ui.vp.partial", "Estimated selected viewpoints only: {0} of {1}.", "Оценены только выбранные точки: {0} из {1}.");
            Add("ui.vp.zoneExcluded", "Outside the player zone, excluded from the frame maxima: {0}", "Вне зоны игрока, исключены из максимумов кадра: {0}");
            Add("ui.vp.heavyStale", "Stale: budgets or headset changed since the estimate.", "Устарело: бюджеты или шлем изменились после оценки.");
            Add("ui.vp.leader.tris", "Most triangles: {0}", "Больше всего треугольников: {0}");
            Add("ui.vp.leader.dc", "Most draw calls: {0}", "Больше всего draw calls: {0}");
            Add("ui.vp.leader.transparent", "Most transparent: {0}", "Больше всего прозрачного: {0}");
            Add("ui.vp.prev.none", "No previous estimate to compare with.", "Предыдущей оценки для сравнения нет.");
            Add("ui.vp.prev.delta", "Change: {0} draw calls · {1} tris", "Изменение: {0} draw calls · {1} треуг.");
            Add("ui.vp.prev.max", "Set maxima before: {0} draw calls · {1} tris", "Максимумы набора было: {0} draw calls · {1} треуг.");
            Add("ui.vp.prev.maxDelta", "Set maxima change: draw calls {0} · tris {1} · transparent {2} %", "Изменение максимумов набора: draw calls {0} · треуг. {1} · прозрачное {2} %");
            Add("ui.vp.summary.allOutside", "Viewpoints: {0} · every estimated viewpoint is outside the player zone — excluded from the frame maxima", "Точек: {0} · все оценённые точки вне зоны игрока — исключены из максимумов кадра");
            Add("ui.vp.diag.notRecorded", "No diagnostics recorded for this estimate.", "Диагностика для этой оценки не записана.");
            Add("ui.vp.heavy.note", "Draw calls here exclude shadow passes and the stereo doubling, so they add up to less than the direction total.", "Draw calls здесь без проходов теней и без удвоения стерео, поэтому сумма меньше итога направления.");
            Add("ui.vp.prev", "Before: {0} draw calls · {1} tris · {2}", "Было: {0} draw calls · {1} треуг. · {2}");
            Add("ui.vp.prev.now", "Now: {0} draw calls · {1} tris", "Стало: {0} draw calls · {1} треуг.");
            Add("ui.vp.diag.title", "Counted and excluded", "Учтено и исключено");
            Add("ui.vp.diag.counted", "Counted: {0} renderers", "Учтено: {0} рендереров");
            Add("ui.vp.diag.frustum", "Outside the frustum: {0}", "Вне кадра: {0}");
            Add("ui.vp.diag.lod", "LOD level not shown: {0}", "Уровень LOD не показан: {0}");
            Add("ui.vp.diag.layer", "Layer or cull distance of the estimate camera: {0}", "Слой или дистанция камеры оценки: {0}");
            Add("ui.vp.diag.walls", "Hidden by walls: {0}", "Скрыто стенами: {0}");
            Add("ui.vp.diag.inactive", "Inactive: {0}", "Неактивно: {0}");
            Add("ui.vp.diag.none", "Nothing is excluded in this direction.", "В этом направлении ничего не исключено.");
            Add("ui.vp.diag.wallsApprox", "Walls are approximate here (too many hits).", "Стены здесь приблизительно (слишком много попаданий).");
            Add("ui.vp.highlight", "Highlight in Scene view", "Подсветка в Scene view");
            Add("ui.vp.highlight.tip", "Outlines counted renderer bounds in green and excluded ones (chosen reason) in red. The scene is not changed.", "Обводит границы учтённых рендереров зелёным, исключённых (выбранная причина) — красным. Сцена не меняется.");
            Add("ui.vp.culprits", "Worst sources across all viewpoints", "Худшие источники по всем точкам");
            Add("ui.vp.culprits.row", "{0} · in {1} viewpoints · {2} copies · {3} tris · {4} draw calls", "{0} · в {1} точках · {2} копий · {3} треуг. · {4} draw calls");
            Add("ui.vp.reco.title", "What fixing gives (≈)", "Что даст исправление (≈)");
            Add("ui.vp.reco.tris", "≈ −{0} tris", "≈ −{0} треуг.");
            Add("ui.vp.reco.dc", "≈ −{0} draw calls", "≈ −{0} draw calls");
            Add("ui.vp.reco.both", "≈ −{0} tris, −{1} draw calls", "≈ −{0} треуг., −{1} draw calls");
            Add("ui.vp.reco.nolod", "add a LOD group", "добавить LODGroup");
            Add("ui.vp.reco.far", "make LOD kick in earlier", "раньше переключать LOD");
            Add("ui.vp.reco.shadow", "stop casting shadows", "выключить тени");
            Add("ui.vp.reco.transparent", "make opaque or smaller", "сделать непрозрачным или меньше");
            Add("ui.vp.dropped.unverified", "(unverified)", "(непроверено)");
            Add("ui.vp.dropped.noData", "(no data)", "(нет данных)");

            // Tour in Play Mode.
            Add("ui.vp.measure", "Measure in Play Mode", "Замерить в Play Mode");
            Add("ui.vp.measure.tip", "Enters Play Mode, puts the viewer at each viewpoint and measures the real frame time. Play Mode changes are gone when it ends.",
                "Входит в Play Mode, ставит игрока в каждую точку и меряет настоящее время кадра. Изменения Play Mode пропадают при выходе.");
            Add("ui.vp.seg.estimate", "Estimate", "Оценка");
            Add("ui.vp.seg.measured", "Measured", "Замер");
            Add("ui.vp.seg.tip", "What the table shows: the estimate in the editor or the tour in Play Mode.", "Что показывает таблица: оценку в редакторе или замер в Play Mode.");
            Add("ui.vp.tour.entering", "Entering Play Mode for the tour…", "Вход в Play Mode для замера…");
            Add("ui.vp.tour.running", "Measuring in Play Mode: viewpoint {0} of {1} · direction {2} of {3}", "Замер в Play Mode: точка {0} из {1} · направление {2} из {3}");
            Add("ui.vp.tour.left", "About {0} left. Measured viewpoints are kept; \"Cancel\" or leaving Play Mode stops the tour.",
                "Осталось ~{0}. Измеренные точки сохраняются; «Отмена» или выход из Play Mode остановят замер.");
            Add("ui.vp.tour.summary", "Measured: slower than {0} ms or dropping frames — {1} of {2}", "Замер: дольше {0} мс или с пропусками — {1} из {2}");
            Add("ui.vp.tour.summary.running", "Measuring: {0} of {1} viewpoints", "Замер идёт: {0} из {1} точек");
            Add("ui.vp.tour.none", "No tour yet: press \"Measure in Play Mode\".", "Замера ещё нет: нажмите «Замерить в Play Mode».");
            Add("ui.vp.tour.interrupted", "interrupted", "прерван");
            Add("ui.vp.tour.headset", "with headset", "со шлемом");
            Add("ui.vp.tour.noHeadset", "without headset", "без шлема");
            Add("ui.vp.tour.params", "{0} frames · {1} warm-up · {2} directions", "кадров {0} · разогрев {1} · направлений {2}");
            Add("ui.vp.tour.moved.Rig", "moved the VR rig", "двигался VR rig");
            Add("ui.vp.tour.moved.Object", "moved {0}", "двигался объект {0}");
            Add("ui.vp.tour.moved.Camera", "moved the camera", "двигалась камера");
            Add("ui.vp.tour.moving.Rig", "moving the VR rig", "двигается VR rig");
            Add("ui.vp.tour.moving.Object", "moving {0}", "двигается объект {0}");
            Add("ui.vp.tour.moving.Camera", "moving the camera", "двигается камера");
            Add("ui.vp.tour.meta", "{0} · worst direction {1}", "{0} · худшее направление {1}");
            Add("ui.vp.tour.took", "in {0}", "за {0}");
            Add("ui.vp.mover.Rig", "VR rig (auto)", "VR rig (авто)");
            Add("ui.vp.mover.Object", "Object…", "Объект…");
            Add("ui.vp.mover.Camera", "Camera", "Камера");
            Add("ui.vp.col.frame", "Frame, ms", "Кадр, мс");
            Add("ui.vp.col.frame.short", "Frame", "Кадр");
            Add("ui.vp.col.frame.tip", "Average frame time from the unscaled delta time. With the headset it stays near 1000 / refresh rate (11.1 ms at 90 Hz).",
                "Среднее время кадра по unscaled delta time. Со шлемом держится около 1000 / частота (11,1 мс на 90 Гц).");
            Add("ui.vp.col.peak", "Peak, ms", "Пик, мс");
            Add("ui.vp.col.peak.tip", "Longest frame of the measured ones.", "Самый долгий кадр из измеренных.");
            Add("ui.vp.col.cpu", "CPU", "CPU");
            Add("ui.vp.col.cpu.tip", "Main thread time, ms (as in the Stats window; may include waiting for the GPU).", "Время главного потока, мс (как в окне Stats; может включать ожидание GPU).");
            Add("ui.vp.col.gpu", "GPU", "GPU");
            Add("ui.vp.col.gpu.tip", "GPU time, ms: from the XR runtime with the headset, else (or when it gives none) from frame timing; — when unknown.",
                "Время GPU, мс: со шлемом — от XR-рантайма, без него (или если рантайм не дал) — из frame timing; «—», если неизвестно.");
            Add("ui.vp.col.dropped", "Dropped", "Пропущено");
            Add("ui.vp.col.dropped.short", "Drop.", "Проп.");
            Add("ui.vp.col.dropped.tip", "Frames the compositor dropped while measuring (headset only). \"—\" means no XR data was taken — not zero; it does not affect the level.", "Кадры, которые композитор пропустил за замер (только со шлемом). «—» — данных от XR нет, это не ноль; на уровень не влияет.");
            Add("ui.vp.col.setpass", "SetPass", "SetPass");
            Add("ui.vp.col.setpass.tip", "Average SetPass calls.", "Среднее число SetPass calls.");
            Add("ui.vp.col.dc.short", "DC", "DC");
            Add("ui.vp.movedByGame", "moved by the game", "сдвинуто игрой");
            Add("ui.vp.movedByGame.tip", "At the end of the warm-up (without one — before the last measured frame) the head was more than 0.5 m from the viewpoint: the game moves the player.",
                "К концу разогрева (без него — перед последним кадром замера) голова была дальше 0,5 м от точки: игра сдвигает игрока.");
            Add("ui.vp.pending", "waiting", "ждёт замера");
            Add("ui.vp.tour.allGood", "Every measured viewpoint fits the frame time.", "Все измеренные точки укладываются во время кадра.");
            Add("ui.vp.label.tour", "{0} · {1} ms · {2}", "{0} · {1} мс · {2}");
            Add("ui.vp.cmp", "Estimate ↔ measured · {0}", "Оценка ↔ замер · {0}");
            Add("ui.vp.cmp.estimate", "Estimate", "Оценка");
            Add("ui.vp.cmp.measured", "Measured", "Замер");
            Add("ui.vp.cmp.tris", "Triangles", "Треугольники");
            Add("ui.vp.cmp.note", "The measurement has batching, instancing and occlusion culling; the estimate is an upper bound without them.",
                "Замер — с батчингом, instancing и occlusion culling; оценка — верхняя граница без них.");
            Add("ui.vp.tour.footer",
                "A measurement in the editor is a guide; final numbers come from the profiler on a Development Build. With the headset the frame stays at 1000 / refresh rate, so the worst direction is picked by dropped frames, then by the larger of CPU and GPU. Without XR data the Dropped column shows \"—\" (no data) and does not affect the level.",
                "Замер в редакторе — ориентир; итоговые цифры — профайлер на Development Build. Со шлемом кадр держится на 1000 / частота, поэтому худшее направление выбирается по пропущенным кадрам, затем по большему из CPU и GPU. Без данных XR колонка «Пропущено» показывает «—» (нет данных) и на уровень не влияет.");
            Add("ui.vp.min", "{0} min", "{0} мин");
            Add("ui.vp.minsec", "{0} min {1} s", "{0} мин {1} с");
            Add("ui.vp.sec", "{0} s", "{0} с");

            // Panel under "Measure in Play Mode".
            Add("ui.vp.tour.title", "Measure in Play Mode", "Замер в Play Mode");
            Add("ui.vp.tour.which", "Viewpoints", "Какие точки");
            Add("ui.vp.tour.worst", "Worst by estimate", "Худшие по оценке");
            Add("ui.vp.tour.selected", "Selected ({0})", "Выбранные ({0})");
            Add("ui.vp.tour.all", "All ({0})", "Все ({0})");
            Add("ui.vp.tour.count", "How many worst", "Сколько худших");
            Add("ui.vp.tour.frames", "Frames per direction", "Кадров на направление");
            Add("ui.vp.tour.warmup", "Warm-up, frames", "Разогрев, кадров");
            Add("ui.vp.tour.dirs", "Directions", "Направлений");
            Add("ui.vp.tour.move", "What to move", "Что двигать");
            Add("ui.vp.tour.object", "Object", "Объект");
            Add("ui.vp.tour.headsetNote", "With no active headset in the measured frames the tour is mono in the Game view and marked \"without headset\".",
                "Если шлем не активен ни в одном кадре замера, замер идёт моно в Game view, с пометкой «без шлема».");
            Add("ui.vp.tour.note",
                "Lay the headset level; keep the Game view focused and the Scene view closed. While measuring, a Rigidbody on the moved object is kinematic and a CharacterController is off: Play Mode changes, gone when Play Mode ends.",
                "Положите шлем ровно; Game view — в фокусе, Scene view лучше закрыть. На время замера у двигаемого Rigidbody — kinematic, CharacterController выключен: это изменения Play Mode, при выходе они пропадают.");
            Add("ui.vp.tour.time", "{0} viewpoints · {1} directions × {2} frames ≈ {3}", "{0} точек · {1} направлений × {2} кадров ≈ {3}");
            Add("ui.vp.tour.start", "Measure (~{0})", "Замерить (~{0})");

            // History of the worst viewpoint.
            Add("ui.h.tour.worst", "Tour: worst time, ms", "Замер: худшее время, мс");
            Add("ui.h.tour.slow", "Tour: slow viewpoints", "Замер: медленных точек");
            Add("ui.h.vp.dc", "Worst viewpoint: draw calls", "Худшая точка: draw calls");
            Add("ui.h.vp.tris", "Worst viewpoint: triangles", "Худшая точка: треугольники");
            Add("ui.h.vp.transparent", "Worst viewpoint: transparent layers, overdraw %", "Худшая точка: слои прозрачного, overdraw %");
            Add("ui.h.vp.over", "Viewpoints over budget", "Точек сверх бюджета");
        }
    }
}
