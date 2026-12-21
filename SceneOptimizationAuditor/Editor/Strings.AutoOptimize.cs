using System;

namespace UnityTools.SceneOptimization
{
    public static partial class Strings
    {
        static void AddAutoOptimize()
        {
            Add("ui.auto.button", "Optimize scene", "Оптимизировать сцену");
            Add("ui.auto.button.tip", "Analyzes the open scenes in Edit Mode, places automatic viewpoints in the player zone and queues optimizations for an isolated copy. Originals are never changed.", "Анализирует открытые сцены в Edit Mode, расставляет автоточки в зоне игрока и готовит очередь оптимизаций для изолированной копии. Оригиналы не меняются.");
            Add("ui.auto.playRefuse", "Scene optimization works in Edit Mode. Leave Play Mode and press the button again — nothing was changed.", "Оптимизация сцены работает в Edit Mode. Выйдите из Play Mode и нажмите кнопку снова — ничего не изменено.");
            Add("ui.auto.dirty", "A scene has unsaved changes or no name. Save every scene first: optimization copies the saved files and refuses unsaved scenes.", "В сцене есть несохранённые изменения или нет имени. Сначала сохраните все сцены: оптимизация копирует сохранённые файлы и отказывается от несохранённых.");
            Add("ui.auto.noScenes", "No saved scenes are open. Open a scene, save it and press the button again.", "Нет открытых сохранённых сцен. Откройте сцену, сохраните её и нажмите кнопку снова.");
            Add("ui.auto.title", "Optimize scene — preview", "Оптимизировать сцену — предпросмотр");
            Add("ui.auto.intro", "Checked operations apply only to an isolated copy under Assets/SceneAuditOptimized. Originals, prefab sources and project settings stay untouched. Cancelling creates no copy.", "Выбранные операции применятся только к изолированной копии в Assets/SceneAuditOptimized. Оригиналы, источники префабов и настройки проекта не трогаются. Отмена копию не создаёт.");
            Add("ui.auto.profile", "Balance", "Баланс");
            Add("ui.auto.profile.conservative", "Conservative", "Консервативный");
            Add("ui.auto.profile.balanced", "Balanced", "Сбалансированный");
            Add("ui.auto.profile.performance", "Performance", "Производительности");
            Add("ui.auto.profile.custom", "Custom (saved budgets)", "Пользовательский (сохранённые бюджеты)");
            Add("ui.auto.profile.note", "A profile only changes candidate thresholds. Your saved budgets never change.", "Профиль меняет только пороги кандидатов. Сохранённые бюджеты не меняются никогда.");
            Add("ui.auto.hotspots", "Hot spots", "Горячие участки");
            Add("ui.auto.noHotspots", "No hot spots over budget at the counted viewpoints.", "Сверхбюджетных горячих участков на учтённых точках нет.");
            Add("ui.auto.hotspot", "{0}: {1} tris, {2} draw calls — {3}", "{0}: {1} tris, {2} draw calls — {3}");
            Add("ui.auto.cause.walls", "walls hide part of the scene", "стены скрывают часть сцены");
            Add("ui.auto.cause.lod", "LOD levels already drop heavy objects", "уровни LOD уже сбрасывают тяжёлые объекты");
            Add("ui.auto.cause.frustum", "most objects are outside the view frustum", "большинство объектов вне кадра");
            Add("ui.auto.cause.layer", "many objects are on excluded layers", "много объектов на исключённых слоях");
            Add("ui.auto.cause.shadow", "shadow casters cost extra passes", "источники теней стоят лишних проходов");
            Add("ui.auto.cause.far", "heavy objects are far and small on screen", "тяжёлые объекты далеко и малы на экране");
            Add("ui.auto.cause.nolod", "heavy objects have no LOD", "у тяжёлых объектов нет LOD");
            Add("ui.auto.cause.transparent", "large transparent objects overdraw the screen", "крупные прозрачные объекты перекрывают экран");
            Add("ui.auto.cause.none", "no single dominant cause", "нет одной главной причины");
            Add("ui.auto.apply", "Apply to a copy ({0})", "Применить к копии ({0})");
            Add("ui.auto.cancel", "Cancel", "Отмена");
            Add("ui.auto.conflict", "overlap — counted once at the larger value", "пересечение — считается один раз большим значением");
            Add("ui.auto.approx", "≈ approximate", "≈ приближённо");
            Add("ui.auto.exact", "exact", "точно");
            Add("ui.auto.prepOnly", "preparation only — manual Bake required, not counted", "только подготовка — нужен ручной Bake, в итог не входит");
            Add("ui.auto.lighting", "Lighting (separate confirmation)", "Освещение (отдельное подтверждение)");
            Add("ui.auto.lightingConfirm", "I confirm the lighting changes in the copy", "Подтверждаю изменения освещения в копии");
            Add("ui.auto.lightingNote", "Lighting applies only with its own confirmation and is never baked automatically.", "Освещение применяется только с отдельным подтверждением и никогда не запекается автоматически.");
            Add("ui.auto.total", "Total if applied: {0}", "Итого при применении: {0}");
            Add("ui.auto.skipped", "Skipped with reasons", "Пропущено с причинами");
            Add("ui.auto.kind.Shadows", "Shadows by distance", "Тени по расстоянию");
            Add("ui.auto.kind.LodDistances", "LOD distances", "Дистанции LOD");
            Add("ui.auto.kind.Instancing", "GPU Instancing", "GPU Instancing");
            Add("ui.auto.kind.DuplicateMaterials", "Duplicate materials", "Дубли материалов");
            Add("ui.auto.kind.Textures", "Textures", "Текстуры");
            Add("ui.auto.kind.StaticBatching", "Static Batching", "Static Batching");
            Add("ui.auto.kind.Occlusion", "Occlusion Culling preparation", "Подготовка Occlusion Culling");
            Add("ui.auto.kind.Lighting", "Lighting", "Освещение");
            Add("ui.auto.kind.LodGeneration", "LOD generation", "Генерация LOD");
            Add("ui.auto.kind.MeshMerge", "Mesh merging", "Объединение мешей");
            Add("ui.auto.op.shadows", "Turn off shadows beyond {0} m from counted viewpoints: {1}", "Выключить тени дальше {0} м от учтённых точек: {1}");
            Add("ui.auto.op.loddist", "New LOD transitions for {0}: {1}", "Новые переходы LOD для {0}: {1}");
            Add("ui.auto.op.instancing", "Enable GPU Instancing on {0} ({1} users of one mesh)", "Включить GPU Instancing у {0} ({1} пользователей одного меша)");
            Add("ui.auto.op.dupmats", "Replace {1} with {0} everywhere in the copy ({2})", "Заменить {1} на {0} везде в копии ({2})");
            Add("ui.auto.op.texture", "Cap {0} at {1} px{2}", "Ограничить {0} размером {1} пкс{2}");
            Add("ui.auto.op.textureReformat", " and compress", " и сжать");
            Add("ui.auto.op.static", "Mark {0} Batching Static", "Пометить {0} как Batching Static");
            Add("ui.auto.op.occlusion", "Mark {0} objects OcclusionCullingStatic in the copy", "Пометить {0} объектов OcclusionCullingStatic в копии");
            Add("ui.auto.op.lightingHard", "Hard shadows for {0} instead of soft", "Жёсткие тени у {0} вместо мягких");
            Add("ui.auto.op.lightingGi", "ReceiveGI Probes for small lightmapped {0}", "ReceiveGI Probes у малого запечённого {0}");
            Add("ui.auto.op.lightingProbe", "Box projection for reflection probe {0}", "Box projection у reflection probe {0}");
            Add("ui.auto.skip.physics", "has a collider — merging would destroy it, skipped", "есть коллайдер — объединение уничтожило бы его, пропущено");
            Add("ui.auto.skip.uv2", "has UV2 (lightmap data) — generation skipped", "есть UV2 (данные lightmap) — генерация пропущена");
            Add("ui.auto.op.lodgen", "Generate a reduced LOD mesh for {0}: {1} → {2} tris (bounds {3} m)", "Сгенерировать уменьшенный меш LOD для {0}: {1} → {2} tris (границы {3} м)");
            Add("ui.auto.op.merge", "Merge {0} objects with one material into one mesh: draw calls {1} → {2}", "Объединить {0} объектов с одним материалом в один меш: draw calls {1} → {2}");
            Add("ui.auto.gain.none", "—", "—");
            Add("ui.auto.gain", "{0} MB, {1} draw calls, {2} tris", "{0} МБ, {1} draw calls, {2} tris");
            Add("ui.auto.skip.blendshape", "blend shapes — generation skipped", "blendshape — генерация пропущена");
            Add("ui.auto.skip.skinned", "skinned mesh — generation skipped", "skinned-меш — генерация пропущена");
            Add("ui.auto.skip.unreadable", "mesh is not readable — generation skipped", "меш не читается — генерация пропущена");
            Add("ui.auto.skip.nottriangles", "not a triangle mesh — generation skipped", "не треугольный меш — генерация пропущена");
            Add("ui.auto.skip.shaderNoInstancing", "shader has no instancing support", "шейдер не поддерживает instancing");
            Add("ui.auto.skip.shaderInstancingUnknown", "cannot tell whether the shader supports instancing", "нельзя определить поддержку instancing у шейдера");
            Add("ui.auto.skip.negativeScale", "negative scale — merging skipped", "отрицательный масштаб — объединение пропущено");
            Add("ui.auto.skip.movers", "something moves it — skipped", "что-то движет объектом — пропущено");
            Add("ui.auto.skip.noViewpoints", "no counted viewpoints", "нет учтённых точек");
            Add("ui.auto.skip.embedded", "asset is embedded — skipped", "ассет встроен — пропущено");
            Add("ui.auto.skip.alreadyStatic", "already Batching Static", "уже Batching Static");
            Add("ui.auto.skip.nothing", "condition does not hold", "условие не выполнено");
            Add("ui.auto.panel.title", "Scene optimization session", "Сессия оптимизации сцены");
            Add("ui.auto.panel.copy", "Copy: {0}", "Копия: {0}");
            Add("ui.auto.panel.keptOld", "Previous copy kept (not deleted): {0} — {1}", "Предыдущая копия сохранена (не удалена): {0} — {1}");
            Add("ui.auto.panel.failed", "Copy failed: {0} The originals are untouched; the failed copy is not presented as ready.", "Копия не удалась: {0} Оригиналы не тронуты; неудавшаяся копия не выдаётся за готовую.");
            Add("ui.auto.panel.applied", "Applied: {0} of {1} operations", "Применено: {0} из {1} операций");
            Add("ui.auto.panel.beforeAfter", "Maxima before → after: {0} tris → {1} tris · {2} draw calls → {3} draw calls", "Максимумы до → после: {0} tris → {1} tris · {2} draw calls → {3} draw calls");
            Add("ui.auto.panel.rollbackOne", "Roll back", "Откатить");
            Add("ui.auto.panel.rollbackAll", "Roll back all and delete the copy", "Откатить всё и удалить копию");
            Add("ui.auto.panel.isolate", "Isolate in the copy", "Изолировать в копии");
            Add("ui.auto.panel.jump", "Jump to the worst point", "Перейти к худшей точке");
            Add("ui.auto.panel.jumpShort", "Jump to worst point", "К худшей точке");
            Add("ui.auto.panel.back", "Back to the original scenes", "Назад к исходным сценам");
            Add("ui.auto.stale", "The scene, budgets or viewpoints changed since the analysis. Nothing was copied — run the optimization analysis again.", "Сцена, бюджеты или точки изменились после анализа. Ничего не скопировано — запустите анализ оптимизации снова.");
            Add("ui.auto.appliedNote", "Applied to the copy only: {0}", "Применено только к копии: {0}");
            Add("ui.auto.rollbackNote", "Rolled back: {0}", "Откачено: {0}");
            Add("ui.auto.realized", "realized {0}", "реализовано {0}");
            Add("ui.auto.dupmats.count", "{0} material merged|{0} materials merged", "{0} материал слит|{0} материала слито|{0} материалов слито");
        }
    }
}
