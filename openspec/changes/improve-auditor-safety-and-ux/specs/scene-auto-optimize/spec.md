# Spec Delta

## Purpose

Автоматическая оптимизация открытой сцены одной кнопкой в Edit Mode: анализ с автоточками в игровой зоне,
очередь проверяемых операций с предсказуемым эффектом, применение только к изолированной копии сцены,
повторное сканирование с сравнением до/после — без побочных изменений до явного подтверждения.

## ADDED Requirements

### Requirement: Analysis has no side effects before confirmation
The optimization analysis SHALL NOT write the viewpoint file, replace stored automatic viewpoints, clear the
last tour measure, or write a history point. Cancelling the analysis progress or the preview SHALL leave the
viewpoint file, tour, history files and the current Problems list exactly as they were.

#### Scenario: Cancelled preview changes nothing
- **WHEN** the user runs the optimization analysis and cancels the preview
- **THEN** the viewpoint file, tour data and history files are byte-identical to before the analysis, and the previous audit result stays shown

#### Scenario: Cancelled analysis progress changes nothing
- **WHEN** the user cancels the analysis while its progress bar runs
- **THEN** no viewpoint file, tour or history file is written and no preview opens

### Requirement: Applying saves the placed viewpoints explicitly
On Apply the tool SHALL save the analysis viewpoints and estimate as part of the same explicit action, and the
preview SHALL say so before the user applies. The stale-plan fingerprint SHALL cover the analysis snapshot, so
an unsaved analysis is still protected against changed scenes, budgets and assets.

#### Scenario: Applied optimization keeps its viewpoints
- **WHEN** the user applies the queue to the copy
- **THEN** the stored viewpoints are the analysis ones, and their estimates match the rescan conditions

#### Scenario: Scene changed since in-memory analysis
- **WHEN** a scene, budget file or touched asset changed after the in-memory analysis and the user presses Apply
- **THEN** the tool refuses, creates no copy and writes no viewpoint file

### Requirement: No unsaved scene is closed by an operation
Before any scene switch caused by optimization (opening copies, isolation, rollback), the tool SHALL check every
scene that switch would close. A dirty or untitled such scene SHALL block the operation with its name shown;
an unrelated dirty scene SHALL NOT block it. On every exit path the previous scene setup SHALL be restored.

#### Scenario: Dirty session scene blocks apply
- **WHEN** a scene of the optimization session is dirty and the user presses Apply
- **THEN** the refusal names that scene and no copy is created

#### Scenario: Dirty unrelated scene does not block
- **WHEN** an unrelated additively loaded scene is dirty and the session scenes are saved
- **THEN** apply proceeds and that unrelated scene is restored untouched afterwards

### Requirement: Preview groups, skips and failed copies are fully visible
The preview SHALL offer a group checkbox per operation kind, collapsible groups, and every skip with its reason
reachable in the window. A preparation-only kind SHALL be one aggregated row with its object count, expandable
to its objects. A failed copy creation SHALL show the folder path with a delete action for that folder.

#### Scenario: Whole group toggled at once
- **WHEN** the user unticks a kind group checkbox in the preview
- **THEN** all operations of that kind are deselected and the total updates

#### Scenario: Failed copy can be removed from the panel
- **WHEN** copy creation fails partway
- **THEN** the panel names the failed folder and offers to delete exactly that folder

### Requirement: Mesh merging never destroys object content
Mesh merging SHALL be proposed only for objects with no children and no components other than Transform,
MeshFilter and MeshRenderer, sharing one parent, one scene and one material. Every other candidate SHALL be
listed as skipped with its reason, and apply SHALL NOT leave an empty intermediate object behind.

#### Scenario: Object with a child light is skipped
- **WHEN** a merge candidate carries a child Light or any script component
- **THEN** it is not merged, stays in the copy untouched, and the preview lists it under skips with the reason

#### Scenario: Leaf objects merge as before
- **WHEN** candidates are plain leaf mesh renderers under one parent with one material
- **THEN** the copy holds one merged object and the originals in the copy are gone

### Requirement: User-facing optimization errors are localized
Refusals and failure texts shown in dialogs and panels SHALL come from the RU/EN string table. Raw English
sentences SHALL appear only in the console log with the `[SceneAudit]` prefix.

#### Scenario: Russian UI shows Russian refusal
- **WHEN** the language is Russian and apply is refused for a dirty scene
- **THEN** the dialog text is Russian and names the blocking scene
