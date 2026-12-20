# Spec Delta

## MODIFIED Requirements

### Requirement: Scene budgets
The tool SHALL estimate triangles and draw calls per frame from the viewpoints of the open scenes — every run SHALL
estimate them in memory as "Estimate" on the Viewpoints tab does (headset field of view, LOD, shadow passes, doubled
unless Single Pass Instanced, without batching) and SHALL NOT change the viewpoint file — and SHALL compare the worst
viewpoint, one for triangles and one for draw calls, with the Warning and Critical thresholds, which are per frame. The
whole scene (triangles of LOD0 and draw calls of every material slot plus shadow passes, without culling or batching)
SHALL be shown for reference only, without a threshold colour. Without viewpoints the frame budget SHALL be shown as
not estimated with a way to place viewpoints, and an Info row SHALL say so with the whole-scene figures. Texture memory
SHALL be estimated for the whole scene and compared with its thresholds. All values SHALL be labelled as estimates.
Threshold overrides SHALL be stored per project in `ProjectSettings/SceneOptimizationAuditor.json` and the file SHALL be
written only when the user saves budgets. A run MAY reuse the stored viewpoint estimate for the frame budget only
when its provenance matches the run (same scene set, no scene dirty since the estimate, same walls mode, headset,
quality level and VR camera or fallback); otherwise it SHALL estimate in memory. The frame maxima SHALL be taken
per metric over the viewpoints that count for the frame budget (inside the active player zone when it applies),
each metric naming its own worst viewpoint.

#### Scenario: Budget exceeded
- **WHEN** the worst viewpoint sees more triangles than the Warning threshold
- **THEN** the triangle bar turns yellow and a Meshes Warning names the viewpoint, the estimate and the threshold

#### Scenario: Whole scene over, every frame within
- **WHEN** the whole scene has 19,000 draw calls without culling and the worst viewpoint 800 with the threshold at 1,000
- **THEN** the draw call bar is green at 800, the line under it gives 19,000 for the whole scene without a colour and
  there is no draw call budget problem

#### Scenario: No viewpoints
- **WHEN** the open scenes have no viewpoints
- **THEN** the triangle and draw call bars say there are no viewpoints and offer to place them, the list has an Info row
  with the whole-scene figures and no budget problem for triangles or draw calls

#### Scenario: Reused estimate
- **WHEN** a stored estimate's provenance matches the run and no scene changed since it
- **THEN** the run reuses it for the frame budget without estimating again, and the viewpoint file is unchanged

#### Scenario: Stale estimate
- **WHEN** a scene was edited after the stored estimate was made
- **THEN** the run estimates the viewpoints in memory for the frame budget and still does not write the viewpoint file

## ADDED Requirements

### Requirement: One scene-data collection per estimate
An estimate SHALL collect the scene data once and share it across viewpoints, directions and the "What is
heavy here" breakdown of the same run, instead of collecting the whole scene again per viewpoint or per panel.

#### Scenario: Heavy list after an estimate
- **WHEN** the user opens "What is heavy here" right after estimating
- **THEN** the breakdown reuses the estimate's collection and matches the direction's totals except shadow passes, which it labels as excluded

### Requirement: Atomic viewpoint file
Saving the viewpoint file SHALL be atomic (write a temporary file, then replace): a failure or interrupted
write SHALL leave the previous complete file in place and log an English error; an unreadable file SHALL be
reported and SHALL NOT silently replace the set with an empty one on the next save without a warning.

#### Scenario: Interrupted save
- **WHEN** saving the viewpoint file fails partway
- **THEN** the previous file still loads with all viewpoints and the error appears in the console

### Requirement: Placement preview without full recomputation
The placement panel's live count SHALL reuse the survey taken when the panel opened (NavMesh triangulation and
renderer bounds) and SHALL NOT re-run downward raycasts over the whole level for every slider move.

#### Scenario: Step slider on a large level
- **WHEN** the user drags the grid-step slider in the placement panel
- **THEN** the count updates from the cached survey and the editor stays responsive
