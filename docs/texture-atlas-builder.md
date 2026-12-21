# Texture Atlas Builder 0.5.1

Редакторская утилита для **Unity 2019.4+, Built-in: Standard (Metallic), Standard DoubleSided и Autodesk Interactive**. На каждый совместимый набор материалов создаёт пять карт (шесть у Autodesk) с общей раскладкой и один материал с исходным шейдером. Пересчитывает UV0 на копиях мешей и объединяет подмеши одного MeshRenderer, использующие одну группу. Число объектов от этого не уменьшается.

## Установка и работа

1. Скопируйте `TextureAtlasBuilder` с `.meta` в `Assets` или импортируйте локальный пакет через **Assets → Import Package → Custom Package…**. Аудитор и тесты для работы не нужны.
2. В Edit Mode откройте **Tools → Texture Atlas Builder**. Выберите модели в Project или объекты в Hierarchy и нажмите **«Добавить выбранное»**. Можно перетащить их на вкладку «Объекты». Вложенные объекты учитываются один раз.
3. Раскройте группу шейдера. Поиск работает по имени шейдера, объекта и материала. Галочка группы меняет выбор показанных доступных строк. «Выбрать все» и «Снять все» действуют и на скрытые поиском строки. Меш с разными шейдерами виден в нескольких группах с общей галочкой. Счётчики учитывают его один раз. Реальное число draw calls проверьте в Frame Debugger.

   **«Удалить»** убирает конкретный Renderer из всех групп и сбрасывает предпросмотр. Другие экземпляры того же меша остаются. «Вернуть» отменяет последнее изменение списка, включая очистку и смену галочек. Также можно добавить объект или его родителя повторно. Если копируется родитель, его исключённые дочерние объекты сохраняются в префабе с исходными материалами.

   **«Пропущены»** показывает объекты, которые нельзя обработать, с причиной под именем. «Выбранные» оставляет строки с галочками. Ctrl+F переводит фокус в поиск, Esc очищает его. Сводка всегда относится ко всему списку.
4. В «Настройках» задайте лимит стороны (512–4096) и отступ (1–32, изначально 8 пикселей с каждой стороны). Учитываются максимальные размеры карт материала и число повторов. Без карт выделяется 16 × 16. Процент заполнения — доля площади под материалами без отступов. Даже одна текстура 4096 × 4096 с полями не войдёт в лимит 4096 в исходном разрешении.
5. Нажмите «Предпросмотр». Выберите группу, карту и RGB или канал R/G/B/A. «Область» показывает занятый прямоугольник с отступами, «Весь атлас» — полную раскладку, «Участок» — выбранный материал без полей. Сетка обозначает свободное место. Щёлкните участок или выберите имя в списке. Двойной щелчок увеличивает участок или возвращает обзор. «Выделить материал» открывает исходный материал в Inspector. На широком окне можно переключать карты по названию справа.
6. «Создать копии…» показывает соответствие объектов и префабов, число подмешей и раскрываемый список «Все файлы». Подтвердите создание. «Открыть в Project» выделяет новую папку `Assets/TextureAtlas_…`. При отмене незавершённая папка удаляется. Готовые ассеты остаются в проекте до ручного удаления.

## Повторы UV и предупреждения

Не сбрасывайте **Tiling** и **Offset**. Утилита запекает их в карты с учётом Wrap Mode каждой текстуры. UV0 могут выходить за 0–1. На копии материала Tiling становится (1, 1), Offset — (0, 0). Кнопка **«UV и размер»** показывает координаты каждого подмеша, параметры материала и размеры общего участка до и после подгонки.

Для одного материала выделяется общий прямоугольник по UV выбранных подмешей. Например, при UV 0–1 и Tiling (3, 2) карта 1024 × 1024 потребует 3072 × 2048 плюс отступы. Большие промежутки между UV разных объектов тоже увеличивают размер.

1. У пропущенной строки нажмите **«Как исправить»**. В окне показана первая причина, а для ошибки материала — конкретный `Materials → Element`. Кнопками объекта и материала можно выделить их в Unity.
2. После правки нажмите **«Проверить снова»**. Если проблем несколько, утилита покажет следующую. Пока есть препятствие, весь Renderer остаётся без обработки.
3. При переполнении нажмите **«Как исправить»** над списком, посмотрите размеры материалов, увеличьте лимит или разделите объекты на несколько запусков. **«Подогнать»** разрешает уменьшить разрешение карт переполненных групп. Масштаб показан до записи. **«Без подгонки»** возвращает полный размер. При большом числе повторов проверьте детализацию и швы вблизи и вдали.

## Файлы и ограничения

| Карта | Что записано |
|---|---|
| Albedo.png | Цвет с учётом tint, альфа прозрачности; RGB в sRGB |
| Normal.png | Нормали с учётом масштаба, импорт Normal Map |
| Metallic.png | R — металличность; у Standard и DoubleSided в A — итоговая гладкость из Metallic, Albedo или параметра |
| Roughness.png | Только Autodesk Interactive: R — шероховатость из `_SpecGlossMap.r` при `_SPECGLOSSMAP` или `_Glossiness` без инверсии |
| Occlusion.png | G — окклюзия с учётом силы |
| Emission.exr | Линейные значения HDR-свечения в Linear, значения проекта в Gamma |

Файлы начинаются с `Atlas_N_`. Запечённые параметры получает `Standard.mat`, `AutodeskInteractive.mat` или `StandardDoubleSided.mat`. `Mesh_N.asset` и `Model_N.prefab` — новая геометрия и копии корней с обработанными объектами. У пропущенных частей такой иерархии остаются исходные ссылки. Исходники и настройки импорта не меняются. Замена в сцене ручная. Ссылки на другие объекты сцены и несохранённые ресурсы могут не перенестись в префаб.

Шейдер определяется автоматически. Разные шейдеры и режимы отсечения граней образуют отдельные группы. Для Standard DoubleSided нужен установленный в проекте шейдер со свойствами и каналами Standard Metallic. Допустим префикс пути, например `Custom/Standard DoubleSided`, и вариант `Standard (Double Sided)`. Специальные карты обратной стороны не упаковываются. Сторонний шейдер в пакет не входит.

Поддерживаются Opaque и Cutout с конечными двумерными UV0. Skinning, Detail, Parallax, переопределения свойств и дополнительные потоки вершин пропускаются. Анимация материалов и повторное запекание света не поддерживаются. Проверьте LOD, освещение и швы на расстоянии: дальние mip-уровни могут смешивать участки. Карты без компрессии и с mipmaps могут увеличить расход памяти — сравните размер в Profiler перед заменой.

В отступах Repeat продолжает рисунок, Clamp растягивает край. При уменьшении используются mip-уровни исходной карты. Если их нет, утилита создаёт временную копию с mip-уровнями в видеопамяти. Это увеличивает пиковый расход памяти.

Если хотя бы у одного выбранного меша общего материала отсутствуют нормали или касательные, этот материал остаётся отдельно от материалов с активной картой нормалей. Поэтому после проверки может получиться больше групп. Меш с собственной активной картой нормалей без нужных данных пропускается.

## Разработка

В `TextureAtlasBuilder/Editor`: `AtlasPlan.cs` — отбор и раскладка, `AtlasBake.cs` и `Bake.shader` — карты и материал, `AtlasExport.cs` — меши и префабы, `AtlasWindow.cs` — окно и подтверждение. Номер сборки перед коммитом обновляет `scripts/stamp-version.ps1 -Tool TextureAtlasBuilder`. Проверки — [TESTPLAN](../TESTPLAN.md).

## Changelog

### 0.5.1

- Extended each source texture's wrap mode into tile padding to preserve bilinear samples across repeat boundaries.
- Filtered downscaled maps using mip levels, generating temporary GPU mip chains for inputs without them and leaving importer settings untouched.
- Checked all selected users of each material before grouping. Meshes missing normals or tangents no longer inherit normal mapping from another material.
- Added Unity regression tests for both tile edges, alternating stripes with and without mipmaps, and exported prefab materials in both renderer orders.

### 0.5.0

- Baked repeated UV coordinates, negative tiling and offsets into aligned maps using source texture wrap modes. Normalized UV0 on mesh copies and reset the copied material transform.
- Added per-renderer diagnostics, material slot navigation, corrective steps, manual rechecking and UV extent inspection.
- Added optional downscaling for overflowing groups with scale warnings in the preview and export confirmation.

### 0.4.0

- Added an onboarding screen, selection and reduction counters, tinted thumbnails, status filters, keyboard search and single-step list undo.
- Pinned the action bar and added actionable size warnings, per-group coverage and default settings.
- Added content, full atlas and tile views, double-click zoom, a grid for unused area and a high-contrast selection outline.
- Added a prefab and submesh summary, expandable file list and stale-input checks to the export dialog.

### 0.3.0

- Added a prominent Add selected button on the Objects tab and per-renderer removal without editing source assets or the scene.
- Grouped rows by shader with collapsible headers, filtered group selection and shader name search. Shared selection and totals remain consistent across multi-shader meshes.

### 0.2.0

- Added Autodesk Interactive support with a linear Roughness atlas and scalar fallback.
- Preserved compatible Standard DoubleSided shaders and separated groups with different culling or custom properties.
- Added shader names to group selection, shader-specific map previews and output filenames.

### 0.1.0

- Added an independent bilingual Unity editor window with hierarchy selection, compatibility checks, material lookup and per-channel preview.
- Added aligned Standard maps, padded texture regions, HDR emission, normal decoding and smoothness transfer.
- Added UV seam splitting, compatible submesh merging, separate prefab export and cleanup on cancellation or failure.
