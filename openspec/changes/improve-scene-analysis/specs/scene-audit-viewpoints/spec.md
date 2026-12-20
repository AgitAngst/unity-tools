# Spec Delta

## MODIFIED Requirements

### Requirement: Viewpoint placement
The tool SHALL place viewpoints of the loaded scenes from the sources the user ticks: a grid over the baked NavMesh
(step 4 m by default, 1 to 20 m, eye height 1.7 m above the NavMesh), SteamVR teleport points and teleport areas
when the SteamVR types exist (found by type name), enabled scene cameras other than the VR camera, and, when there
is neither a NavMesh nor teleports, a downward ray grid over the renderer bounds that keeps surfaces tilted up to
45°. The user SHALL be able to add a manual viewpoint at the Scene view camera position and full direction
(yaw and pitch), move a viewpoint with a handle in the Scene view and remove viewpoints. Placing again SHALL
replace only automatic viewpoints and SHALL clear every estimate; a moved automatic viewpoint SHALL become manual.
There SHALL be at most 500 automatic viewpoints (manual ones do not count); when the grid would give more, the
step SHALL grow and the summary SHALL say so. Viewpoints, placement settings and the last estimate SHALL be stored
in `SceneAuditPoints/<scene>-<hash>.json` next to `Assets/`, keyed by the set of loaded scenes like the audit
history. Placing, moving and estimating SHALL NOT change the scenes. A manual viewpoint and a camera viewpoint
SHALL store their own full direction (yaw and pitch); files written before this change SHALL load with pitch 0.
The user SHALL choose per viewpoint — or for the estimate run — whether its own direction is measured, the
360° directions, or both; automatic viewpoints without an own direction SHALL always use the 360° directions
at zero pitch.

#### Scenario: NavMesh grid
- **WHEN** a scene has a baked NavMesh floor of 20 × 20 m and the user places viewpoints from the NavMesh with a step of 4 m
- **THEN** about 25 viewpoints appear 1.7 m above the floor and the scene is not marked dirty

#### Scenario: Manual viewpoint survives placing again
- **WHEN** the user adds a viewpoint from the Scene view camera and then places NavMesh viewpoints again
- **THEN** the manual viewpoint stays and the automatic ones are replaced

#### Scenario: No NavMesh and no teleports
- **WHEN** the scene has no NavMesh and no SteamVR teleports
- **THEN** viewpoints are placed by downward rays on upward-facing surfaces

#### Scenario: Manual viewpoint keeps its tilt
- **WHEN** the user adds a manual viewpoint from a Scene view camera pitched 40° down and estimates with "own direction only"
- **THEN** the measured direction looks 40° down from the viewpoint, not horizontally

#### Scenario: Old viewpoint file
- **WHEN** a viewpoint file written before full directions existed is loaded
- **THEN** its viewpoints keep their positions and yaw, with pitch 0, and estimates are kept

### Requirement: Viewpoint estimate
For each viewpoint the tool SHALL evaluate, according to the chosen mode, its own full direction (yaw and pitch
for manual and camera viewpoints) and/or 8 directions 45° apart at zero pitch, with one view frustum for both
eyes (the field of view of the target headset — 110° vertical and aspect 0.9 for the Vive Pro and the Index,
116° and 1 for the Vive Pro 2 and the Vive Pro 2 Wireless —, near plane 0.05, far plane of the scene VR camera
or 1000) and, when a VR camera exists, its culling mask and per-layer cull distances. When no suitable VR camera
is found the tool SHALL warn on the Viewpoints tab and in the report provenance that the estimate assumes all
layers and the default far plane, instead of silently changing the numbers. The audit run and the estimate SHALL work in Edit Mode without a headset,
SteamVR, Play Mode or the test package, on the current scene and on manual viewpoints. A renderer SHALL count when it is
active (`enabled`, active in the hierarchy) and its bounds intersect the frustum — visibility to the SceneView (`isVisible`) SHALL NOT filter the collection, because in Edit Mode the SceneView switches LOD visibility, not `enabled`. The LOD model below decides the level of an active LOD-group renderer; an explicitly disabled renderer, including one inside the chosen LOD level, SHALL stay excluded and SHALL be diagnosed inactive. A LOD group SHALL show the level Unity would pick from the group
size and scale, the distance to its reference point, the field of view, `QualitySettings.lodBias` and
`maximumLODLevel`, and nothing below its last transition. Per direction the tool SHALL compute triangles of
the visible meshes, draw calls (material slots, one per particle, line and sprite renderer, extra pixel light
passes for Realtime and Mixed point and spot lights whose range touches the renderer, up to the Pixel Light
Count, shadow passes of shadow casters within the shadow distance for directional lights and within the range
for point and spot lights, doubled with VR in Multi Pass or Single Pass stereo) and the share of the screen
covered by the bounds of transparent renderers (render queue 2501 and above) and particles, in percent. An
optional "Account for walls" mode, off by default, SHALL hide a renderer when rays from the eye to its bounds
centre and four top corners hit colliders of other objects first; a collider on the renderer itself, on its
parents or inside its prefab instance SHALL NOT hide its own renderer. The result of a viewpoint SHALL be its
worst direction by draw calls, then by triangles; all directions SHALL be kept. Terrain SHALL NOT be counted.
The estimate SHALL run from its own button with a cancelable progress bar — including while the scene data is
being collected — and SHALL NOT be part of the audit run's stored result: an audit run MAY reuse the stored
estimate in memory (see scene-audit) but SHALL NOT change the viewpoint file; cancelling SHALL keep the
previous estimate and write nothing.

#### Scenario: LOD level by distance
- **WHEN** a LOD group with transitions 0.5 / 0.2 / 0.05 stands so that its screen height is 0.3 of the view
- **THEN** only the LOD1 renderers of that group are counted

#### Scenario: Object behind the viewer
- **WHEN** an object lies outside the view frustum of every direction of a viewpoint
- **THEN** its triangles and draw calls are not counted for that viewpoint

#### Scenario: Shadow passes
- **WHEN** a visible shadow caster with one material is lit by a Realtime directional light with 2 cascades and the stereo mode is Single Pass Instanced
- **THEN** it adds 1 draw call for itself and 2 for shadows

#### Scenario: Cancel
- **WHEN** the user cancels the progress bar during the estimate, including while scene data is collected
- **THEN** the previous estimate stays and nothing is written

#### Scenario: No VR camera
- **WHEN** the scenes have no enabled stereo camera and the user estimates viewpoints
- **THEN** the tab warns that the estimate assumes all layers and a 1000 m far plane, and the warning is stored with the estimate

#### Scenario: Explicitly disabled renderer inside the chosen LOD level
- **WHEN** in Edit Mode a LOD group's LOD1 renderer is explicitly disabled by the author
- **AND** a manual viewpoint stands where the group's screen height picks LOD1
- **THEN** the estimate counts nothing from that group at that viewpoint (no LOD1, no fallback to LOD0) and the diagnostics name the renderer inactive, with no headset, SteamVR or Play Mode involved

#### Scenario: Active but not visible in the SceneView
- **WHEN** the SceneView in Edit Mode does not show the active LOD0 renderer (`isVisible` false; the editor switches visibility, not `enabled`)
- **AND** a manual viewpoint stands where the group's screen height picks LOD0
- **THEN** the estimate counts the LOD0 renderers from the viewpoint as usual

#### Scenario: Own prefab collider does not hide itself
- **WHEN** a prefab carries its collider on its root and the renderer on a child, with "Account for walls" on
- **THEN** the prefab's renderer is counted unless another object's collider blocks every test ray

## ADDED Requirements

### Requirement: Separate maxima and level by all directions
The tool SHALL report the maximum of each metric (triangles, draw calls, transparent share) over a viewpoint's
directions separately, and a viewpoint's level and the "Only over budget" filter SHALL consider every direction,
not only the worst by draw calls.

#### Scenario: Tris-critical direction is not the worst by draw calls
- **WHEN** one direction is over the triangles Critical threshold and another has more draw calls within budget
- **THEN** the viewpoint is Critical, passes the "Only over budget" filter, and its triangles maximum names the first direction

### Requirement: One walls mode everywhere
The "Account for walls" toggle SHALL be the single source for the table, "What is heavy here", the frame budget,
history and the report: changing it without re-estimating SHALL mark the shown estimate as estimated with the
other mode instead of silently mixing the two.

#### Scenario: Toggle after an estimate
- **WHEN** the user estimated without walls, then ticks "Account for walls" without estimating again
- **THEN** the tab says the estimate was made without walls and "What is heavy here" does not silently switch the model

### Requirement: Estimate provenance and partial estimates
Every estimate SHALL store its provenance: time, tool version, walls mode, headset id and field of view, the VR
camera used (or the fallback warning), the quality level read and the scene set. Estimating only selected
viewpoints SHALL NOT refresh the global provenance of the whole set; the tab SHALL say which viewpoints the
last estimate covered.

#### Scenario: Selected-only estimate
- **WHEN** the user estimates 3 of 20 viewpoints
- **THEN** the summary names the partial estimate and the other 17 keep their previous state and provenance

### Requirement: Player zone in the maxima
When an active player zone and "Only in the player zone" apply, viewpoints outside the zone SHALL be excluded
from the frame‑budget maxima, the history worst values and the report maxima, while staying visible and
estimable on the tab with the outside mark; the summary SHALL say how many were excluded.

#### Scenario: Manual point outside the zone
- **WHEN** a manual viewpoint outside the active zone has the most draw calls and an audit run computes the frame budget
- **THEN** the frame maximum names the worst viewpoint inside the zone and the summary counts the excluded one
