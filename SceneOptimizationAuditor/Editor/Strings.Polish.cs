namespace UnityTools.SceneOptimization
{
    public static partial class Strings
    {
        static void AddPolish()
        {
            // Interface polish (3.4.0): info buttons, compact Problems header, short tab names,
            // preview gain parts and the words better/worse for history deltas.
            Add("ui.info.more", "More: {0}", "Подробнее: {0}");
            Add("ui.start.scope.here", "Chosen below, at the bottom left.", "Выбирается внизу слева.");
            Add("ui.start.run.here", "Press “Run audit” at the bottom right.", "Нажмите «Запустить аудит» внизу справа.");
            Add("ui.problems.header.tip", "Context, frame budget bars and the total gain of fixing everything.", "Контекст, полосы бюджета кадра и общий выигрыш от исправления всего.");
            Add("ui.problems.filters.tip", "Search, By category / By gain and Copies together filter the shown groups; the severity cards above hide whole levels.", "Поиск, «По категориям» / «По выигрышу» и «Копии вместе» фильтруют показанные группы; карточки выше скрывают уровни целиком.");
            Add("ui.problems.summary.noFrame", "Frame budget: no viewpoints", "Бюджет кадра: нет точек обзора");
            Add("ui.tab.lightmap.full", "Lightmap UVs — UV unwrapping for lightmaps", "Развёртка под свет — UV-координаты для лайтмапов");
            Add("ui.budgets.tip", "Thresholds are warning and critical values; Save writes them to the budgets file, Defaults restores the GPU/headset set. Nothing applies until Save and a new run.", "Пороги — значения предупреждения и критичности; «Сохранить» пишет их в файл бюджетов, «По умолчанию» возвращает набор видеокарты и шлема. Без сохранения и нового прогона ничего не применяется.");
            Add("ui.lm.onlyProblems.tip", "Shows only models with a lightmap UV problem.", "Показывает только модели с проблемой развёртки под свет.");
            Add("ui.lt.onlyMarked.tip", "Shows only objects, lights, reflections and shadows with marks.", "Показывает только объекты, источники, отражения и тени с пометками.");
            Add("ui.lt.seg.info", "Atlases, objects, lights, probes, reflections and shadows of the lighting check.", "Атласы, объекты, источники, пробы, отражения и тени проверки света.");
            Add("ui.hv.onlyNoLod.tip", "Shows only sources without LOD groups.", "Показывает только исходники без групп LOD.");
            Add("ui.hv.seg.info", "Triangles, draw calls or texture memory of each source; the summary counts the top sources.", "Треугольники, draw calls или память текстур по исходникам; сводка считает главные исходники.");
            Add("ui.prof.frames.tip", "Frames measured in Play Mode per snapshot.", "Кадров замеряется в Play Mode в одном снимке.");
            Add("ui.prof.warmup.tip", "Warm-up frames before measuring; they are not counted.", "Разминочные кадры перед замером; они не считаются.");
            Add("ui.prof.compare.tip", "Shows the change against the previous snapshot of this scene.", "Показывает изменение к предыдущему снимку этой сцены.");
            Add("ui.vp.filters.tip", "“Walls” hides objects behind other objects' colliders in the estimate; “Over budget only” hides points within the budgets.", "«Учитывать стены» скрывает в оценке объекты за коллайдерами других объектов; «Только сверх бюджета» скрывает точки в пределах бюджетов.");
            Add("ui.sh.info", "Shadows: the point, what to turn off beyond the radius, and the rows it changes. Nothing changes until “Turn off” is pressed.", "Тени: точка, что выключать дальше радиуса, и строки, которые изменятся. Ничего не меняется до нажатия «Выключить».");
            Add("ui.h.point2", "Info {0} · {1} tris · {2} DC · {3} MB", "Свед. {0} · {1} треуг. · {2} DC · {3} МБ");
            Add("ui.h.better", "better", "лучше");
            Add("ui.h.worse", "worse", "хуже");
            Add("ui.auto.gain.mb", "{0} MB", "{0} МБ");
            Add("ui.auto.gain.dc", "{0} draw calls", "{0} draw calls");
            Add("ui.auto.gain.tris", "{0} tris", "{0} tris");
            Add("ui.auto.group.count", "{0} ({1})", "{0} ({1})");
            Add("ui.auto.hotspots.tip", "The worst counted viewpoints by draw calls; jump moves the Scene view there. Analysis only — nothing is written.", "Худшие оценённые точки обзора по draw calls; переход ставит Scene view туда. Только анализ — ничего не записывается.");
            Add("ui.auto.hotspots.also", "Same points in other directions: {0}", "Те же точки в других направлениях: {0}");
            Add("ui.auto.profile.tip", "Candidate thresholds only; saved budgets are untouched.", "Только пороги кандидатов; сохранённые бюджеты не трогаются.");
            Add("ui.fix.groupScene.tip", "Scene changes: applied in the open scenes and rolled back with Undo.", "Изменения сцены: применяются в открытых сценах и откатываются Undo.");
            Add("ui.fix.groupAssets.tip", "Asset changes: written to files and applied across the whole project; Undo does not roll them back.", "Изменения ассетов: пишутся в файлы и применяются во всём проекте; Undo их не откатывает.");
            Add("ui.auto.conflictShort", "overlap", "пересечение");
            Add("ui.auto.prepShort", "prep only", "только подготовка");
            Add("ui.vp.intro.short", "What the player sees from each viewpoint — an upper estimate in Edit Mode; nothing is changed.", "Что видно из каждой точки — оценка сверху в Edit Mode; сцена не меняется.");
            Add("ui.vp.footer.short", "Click a point or a direction to look there; click a heavy row to select its copies.", "Клик по точке или направлению — посмотреть туда; клик по строке тяжёлого — выделить копии.");
            Add("ui.vp.summary.details", "Details", "Подробности");
            Add("ui.vp.summary.details.tip", "Counts by kind, leaders, previous maxima and exclusions.", "Числа по видам, лидеры, предыдущие максимумы и исключения.");
            Add("ui.vp.summary.tip", "Headline over the points that count for the frame budget; the compact line below carries the date, the walls mode and the maxima delta. Warnings are never hidden behind info.", "Заголовок по точкам, значимым для бюджета кадра; компактная строка ниже — дата, режим стен и дельта максимумов. Предупреждения за ⓘ не прячутся.");
            Add("ui.vp.summary.delta", "ΔDC {0} · Δtris {1}", "ΔDC {0} · Δtris {1}");
            Add("ui.vp.summary.leaderTris", "tris leader: {0}", "лидер по треугольникам: {0}");
        }
    }
}
