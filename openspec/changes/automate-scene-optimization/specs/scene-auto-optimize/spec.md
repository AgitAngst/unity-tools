# Spec Delta

## Purpose

Автоматическая оптимизация открытой сцены одной кнопкой в Edit Mode: анализ с автоточками в игровой зоне,
приоритетная очередь проверяемых операций с предсказуемым эффектом, применение только к изолированной
копии сцены и повторное сканирование с сравнением до/после.

## ADDED Requirements

### Requirement: One-button optimization analysis
The window SHALL offer one "Optimize scene" action that, in Edit Mode and without a headset, SteamVR or Play
Mode, runs the audit and a viewpoint estimate: automatic viewpoints in the active player zone (or the stored
placement when there is no zone), manual viewpoints kept with their directions and modes, all directions
measured. The result SHALL name the hot spots (viewpoints and sources) with their causes from the existing
diagnostics. In Play Mode the action SHALL refuse with an explanation.

#### Scenario: One click in Edit Mode
- **WHEN** the user presses "Optimize scene" in Edit Mode on a scene with a player zone and no VR camera setup for Play
- **THEN** the analysis completes, automatic viewpoints exist only inside the zone, manual ones are kept, and hot spots with causes are listed

#### Scenario: Refused in Play Mode
- **WHEN** the user presses "Optimize scene" while the editor is in Play Mode
- **THEN** the tool explains it works in Edit Mode and changes nothing

### Requirement: Operation catalogue with conditions
Each of the following operations SHALL be offered only when its conditions hold, and SHALL say why when skipped:
unneeded shadows preparation, LOD distances, GPU Instancing, duplicate materials, texture size/compression,
Static Batching, Occlusion Culling preparation, lighting changes, LOD generation, mesh merging. An operation
whose API or condition is unavailable in Unity 2019.4 SHALL be marked as such, never silently counted as applied.

#### Scenario: Skipped with a reason
- **WHEN** a mesh has blend shapes and LOD generation is considered
- **THEN** the operation is listed as skipped with that reason, not applied and not counted in the effect

### Requirement: Shadows preparation by distance
The shadows operation SHALL propose switching off cast/receive shadows or GI contribution for renderers whose
nearest distance to every counted viewpoint exceeds the chosen radius, keeping baked-shadow objects unless the
user unticks "keep baked". It SHALL be offered only for renderers that currently cast, receive or contribute.

#### Scenario: Far caster proposed
- **WHEN** a renderer casts shadows and is farther than the radius from all counted viewpoints
- **THEN** the queue proposes turning its cast shadows off in the copy, with the shadow-pass saving in draw calls

### Requirement: LOD distances
The LOD-distance operation SHALL propose new screen-relative transition heights for a LOD group derived from
the screen share at the counted viewpoints, only when the group has at least two levels and the new transitions
stay strictly decreasing and within the balance preset limits.

#### Scenario: Far heavy group
- **WHEN** a LOD0 group is counted at screen share below its first transition from every viewpoint
- **THEN** the queue proposes lowering its first transition, with the triangles freed at that share

### Requirement: GPU Instancing and duplicate materials
GPU Instancing SHALL be proposed only for a material whose shader supports instancing, with at least the
threshold number of non-static users of one mesh. Duplicate materials SHALL be proposed for replacement by one
kept material only when the shader and all property values match; near-duplicates SHALL NOT be merged.

#### Scenario: Incompatible shader
- **WHEN** a shared material's shader does not support instancing
- **THEN** GPU Instancing is not proposed for it and the queue says why

#### Scenario: Exact duplicates only
- **WHEN** two materials differ in one texture
- **THEN** they are not proposed for merging

### Requirement: Texture size and compression
The texture operation SHALL propose, per texture used by counted viewpoints, a smaller max size and/or an
enabled compressed format for the Standalone platform, within the balance preset, reusing the audit's own
texture checks and thresholds. Textures with alpha-critical or normal-map roles SHALL follow the existing
checks' rules instead of a blanket resize.

#### Scenario: Oversized texture
- **WHEN** a 4096 texture is used in a hot spot and the balance preset caps it at 2048
- **THEN** the queue proposes the capped copy with the megabytes freed, marked exact for the size part

### Requirement: Static Batching preparation
Static Batching SHALL be proposed only for active mesh renderers that nothing moves (no animator, rigidbody,
navmesh agent or script on the object or its parents, as the existing check decides) and that are not already
batching-static.

#### Scenario: Moving object excluded
- **WHEN** a renderer sits under a script-driven parent
- **THEN** Static Batching is not proposed for it

### Requirement: Occlusion Culling preparation
The occlusion operation SHALL set OcclusionCullingStatic candidates in the copy and SHALL bake only through a
path verified to exist in Unity 2019.4; when no verified bake path exists it SHALL state that Bake must be run
manually in the Occlusion Culling window and SHALL NOT count any saving for occlusion.

#### Scenario: No verified bake path
- **WHEN** the editor has no verified programmatic occlusion bake
- **THEN** the queue marks occlusion as preparation-only requiring a manual Bake and excludes it from the total effect

### Requirement: Lighting changes only with explicit confirmation
Lighting operations (source shadow mode, receive GI, reflection probe settings) SHALL appear as their own
explicitly confirmable group, separate from the one-click queue; baking lightmaps SHALL NOT be automated.

#### Scenario: Lighting behind its own confirmation
- **WHEN** the queue contains a soft-shadows lighting change
- **THEN** applying anything else does not apply it, and it applies only after its own explicit confirmation

### Requirement: LOD generation with preview
LOD generation SHALL create reduced meshes with the tool's own decimation (no external simplifier), only for
static triangle meshes without skinning or blend shapes, and SHALL show a preview (triangles before/after per
level, bounds) before anything is applied. Levels SHALL be added to the copy's LOD group or a new one.

#### Scenario: Preview before apply
- **WHEN** the user selects LOD generation for a 30k static mesh
- **THEN** the preview shows the level triangles and the group transitions, and nothing is created until confirmed

### Requirement: Mesh merging with preview
Mesh merging SHALL propose combining static mesh renderers that share one material into one mesh in the copy,
only when transforms are removable without negative-scale or mover problems, and SHALL show objects and draw
calls before/after in the preview. Triangle totals SHALL NOT be claimed as saved by merging.

#### Scenario: Same-material neighbours
- **WHEN** ten static cubes share one material in a hot spot
- **THEN** the preview proposes one merged mesh with draw calls before 10 and after 1, triangles unchanged

### Requirement: Priority queue by expected effect
The queue SHALL sort operations by expected effect in the audit's units (MB, draw calls, triangles) with the
share of the user's budgets, and SHALL show each estimate's reliability (exact or approximate). Overlapping
operations on the same object or asset SHALL NOT be summed: per unit the largest estimate per key counts, and
conflicts SHALL be shown for the user to resolve. The tool SHALL NOT invent frame-time or FPS gains.

#### Scenario: Overlapping texture operations
- **WHEN** one texture has both a resize and a recompression operation
- **THEN** the total megabytes count the larger saving once, and both rows stay visible with the overlap noted

#### Scenario: No FPS promise
- **WHEN** the queue is shown after a full analysis
- **THEN** no row or total mentions FPS or milliseconds gained

### Requirement: Preview before applying
Before applying, the tool SHALL show a preview window (per the UI guideline) listing every operation with a
checkbox, its effect and reliability, grouped by kind, with conflicts marked; cancelling SHALL change nothing,
in the original scene or anywhere else.

#### Scenario: Cancel changes nothing
- **WHEN** the user cancels the preview
- **THEN** no copy is created and the original scene and assets are untouched

### Requirement: Isolated copy apply
Applying SHALL create an isolated copy — a copy of the scene and copies of every touched asset under
`Assets/SceneAuditOptimized/` — and SHALL apply operations only there. Original scenes, shared assets, prefab
sources and project settings SHALL NOT be modified; operations needing a prefab source SHALL become instance
overrides in the copy or be skipped with a reason.

#### Scenario: Original untouched
- **WHEN** the user applies five operations
- **THEN** the copy scene exists under SceneAuditOptimized, the original scene file and its shared materials are byte-identical, and project settings are unchanged

#### Scenario: Shared prefab
- **WHEN** an operation targets a prefab instance whose source is shared
- **THEN** the copy carries an override (or a stated skip) and the prefab asset itself is unchanged

### Requirement: Rollback per operation and whole
The user SHALL be able to roll back the applied operations one at a time and all at once; rollback SHALL
recreate the copy from the original (or delete it) and SHALL leave unexplored originals untouched. A failed or
cancelled apply SHALL leave no half-applied copy presented as ready.

#### Scenario: Roll back one operation
- **WHEN** the user rolls back the texture operation after applying three
- **THEN** the copy matches the state after the other two, and the original was never touched

#### Scenario: Failed apply
- **WHEN** applying fails partway (for example a read-only copied asset)
- **THEN** the copy is marked failed with the English error, and the original scene loads unchanged

### Requirement: Rescan and before/after
After applying, the tool SHALL rescan the copy under the same conditions (same budgets, balance, viewpoint
sources and directions) and SHALL show before/after per metric maxima and per applied operation, using the
existing before/after comparison of estimates.

#### Scenario: Same conditions rescan
- **WHEN** the user applies operations and rescans
- **THEN** the comparison names each operation's realized delta against its predicted effect, in the same units

### Requirement: Quality balance and user budgets
The user SHALL choose a balance preset (conservative, balanced, performance or custom) that only widens or
narrows candidate thresholds; the frame and memory thresholds SHALL remain the user's own budgets from the
Budgets tab, and choosing any preset — custom included — SHALL NOT write or change the saved budgets. The
custom preset SHALL use the saved thresholds exactly as they are. The tool SHALL NOT claim physical checks,
gameplay effects or headset results from an Edit Mode run.

#### Scenario: Conservative preset
- **WHEN** the user picks the conservative preset
- **THEN** only candidates above the stricter thresholds are queued, with the same effect units and reliability labels

#### Scenario: Performance preset queues more, budgets stay
- **WHEN** the user picks the performance preset on the same analysis
- **THEN** the queue holds at least the balanced candidates, and the saved budget values are byte-identical afterwards

#### Scenario: Custom preset changes nothing saved
- **WHEN** the user picks the custom preset and applies operations to the copy
- **THEN** candidates follow the saved budgets and the saved budget file is unchanged

### Requirement: Stale plan, collisions and safe rollback
The session SHALL fingerprint the saved scenes, budgets text and viewpoint file at analysis and refuse
apply/rollback on mismatch or on unsaved/untitled scenes. An existing copy folder without this session's
marker SHALL NOT be overwritten or deleted. Rollback SHALL build the replacement copy before removing
the old one. Queue totals SHALL count only the originals, never the copy.

#### Scenario: Scene changed since analysis
- **WHEN** a scene file changed after the queue was built and the user presses Apply
- **THEN** the tool refuses, creates no copy and leaves everything untouched

#### Scenario: Foreign folder is never taken over
- **WHEN** the chosen copy folder already exists with user files and no session marker
- **THEN** the session uses the next free folder name and the foreign files stay untouched

#### Scenario: Failed rollback keeps the working copy
- **WHEN** recreating the copy during a rollback fails partway
- **THEN** the previous copy remains the session's copy and is not deleted

### Requirement: Heat map, isolation and jump to the worst point
The tool SHALL reuse the existing viewpoints heat colours and counted/excluded highlight: the queue SHALL
isolate an operation's culprit objects in the Scene view, and SHALL jump the Scene view camera to the worst
counted viewpoint for the selected operation, without changing scene objects.

#### Scenario: Isolate a culprit
- **WHEN** the user selects the duplicate-materials operation in the queue
- **THEN** only its materials' users are highlighted in the copy scene and the worst viewpoint is one click away
