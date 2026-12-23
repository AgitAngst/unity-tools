# Changelog — unity-tools

Detailed history of the SceneOptimizationAuditor utility. Newest first. The build number (the fourth
component of the version shown in the window) is the repository commit count at that commit.

## 3.4.0 — interface polish over the 3.3.0 safety pass (polish-auditor-interface)

Presentation only: no check, fix, file format, report or score changed, and no action was removed.
All 3.3.0 safety decisions (no-write analysis, protected state files, visible batch scope, validated
budgets, per-scene isolation) are untouched; the window was verified against before/after screenshots
of one test scene at explicitly set sizes (560×460 and 900×640), RU/EN × dark/light.

### One primary action and one scope choice per screen

- Getting-started screen: step 3 is now text ("Press “Run audit” at the bottom right") and step 2 is text
  ("Chosen below, at the bottom left") — the single Run button and the single scope popup live in the
  bottom run bar. The task cards and their launch are unchanged.
- Toolbar before the first run draws no batch actions at all. After a run the set is the same as in 3.3.0,
  but a disabled "Fix safe" now explains itself in its tooltip and an ⓘ beside it; the permanent grey
  reason rows are gone (they also overflowed the toolbar wrap calculation and clipped the export button
  at 560 px in the before frames).

### Compact Problems header

- The run-details header is folded by default (a stored per-project choice is respected; only the
  default for projects without the preference flipped). Folded, it shows two short lines: the worst
  frame budget in words with its Warning threshold and level word, and the total fix gain. Expanded,
  it shows the same context, budget bars, worst viewpoints and gain as before. At 560×460 the first
  critical group is now visible without scrolling (header ≤180 px from the tab top).

### Info buttons everywhere

- One ⓘ helper (`AuditorWindow.Info.cs`): an 18 px `miniButton` beside the short label, accessible
  name "More: <parameter>"; pressing toggles the tooltip text under the row, pressing again hides it,
  the setting value never changes, and the open state is session-only (nothing written per project).
  The button glyph is a bold "i" — the editor font has no circled-i glyph (the before/after check
  showed a box), so ⓘ itself could not be drawn.
- Placed on: the Problems header and filters and the disabled toolbar action; Budgets (GPU, headset,
  refresh rate, render scale, thresholds header); Light segments and the "Only marked" filter, the
  Shadows segment panel; Heavy segments and "Only without LOD"; Lightmap "Problems only"; Profiler
  frames/warm-up/compare; History scene picker; Viewpoints walls/over-budget filters — and, in the
  smaller dialog variant, AutoOptimize preview (Balance, Hot spots) and FixConfirm group titles.
  Errors, state banners, the unsaved-budgets mark and load corrections stay visible in place.

### Keyboard, targets and clipped labels

- Severity cards are real toggle buttons (Tab focus, Enter/Space) instead of a hand-caught MouseDown;
  tint, bottom stripe, icon, count and the word "hidden" are unchanged. A caption that does not fit
  at 560 px is ellipsised with the full caption (including the hidden state) in the tooltip.
- Row actions (Fix / Fix all / Settings / re-check, copies rows, the selection-bar re-check) are at
  least 22 px high; the group row grew from 26 to 30 px.
- Tab names are short and symmetric: RU "Развёртка" for EN "Lightmap UVs", with the full names
  ("Развёртка под свет" / "Lightmap UVs — UV unwrapping for lightmaps") in the tab tooltip. The count
  stays only on Problems. No label is clipped at 560 px in either language (verified on the after set);
  tabs wrapping to two rows remains the accepted behaviour.
- Budget-bar text splitting was checked on the new before frames (`bars-zoom` crops): the fill edge
  falls between glyphs, no letter is bisected, so the boundary was deliberately not shifted (task 5.3).

### Tabs

- Budgets: the "[Unsaved] Defaults / Save" bar is pinned at the bottom of the tab and does not scroll
  away; the unsaved notice (full text in its tooltip) sits on that bar. Unsaved-edit mechanics and
  validation are unchanged. Overview bars and the threshold table share one label column,
  `min(210 px, 35 % of width)`. Threshold fields are explicit drafts (3.4.0.83): a plain text field
  whose buffer is kept separate from the model and applied — parsed, clamped, RU decimal comma or EN
  point — on Enter, on focus loss, and explicitly before Save; Escape cancels, "Defaults" clears
  drafts, and nothing is written per keystroke. (The delayed fields they replace could discard the
  typed text without committing when Save was clicked; a functional keyboard test now proves the
  typed value reaches the model and the file.)
- History: at widths below 640 each point now takes two lines (date + critical/warning on top; info,
  triangles, draw calls, texture memory and the note small underneath) instead of silently dropping
  four columns. The narrow date column is measured with `CalcSize` from the widest full date plus a
  6 px gap (3.4.0.83), so the last minute digits are no longer clipped by the Critical column.
  A/B toggles carry their header tips as accessible names. At widths below 640 the trends are folded by
  default until opened manually. Trend captions wrap instead
  of clipping at 560 px, and deltas now say "(better)/(worse)" in words next to the arrow and sign,
  because the good direction depends on the metric (comparison rows and trend rows).
- Viewpoints: the points table scrolls in its own bounded area (10 % of the window height, 46–120 px)
  and the selected point's details plus the culprits list scroll in the pinned area under it — at
  560×460 the details header and first blocks stay visible while the table scrolls. The two-column
  threshold (720 px) and all detail content are unchanged.

### Optimize preview and fix confirmation (presentation only)

- Operation effects name only nonzero parts ("40 MB", "≈ 0.2 MB"); the ≈ prefix marks an approximate
  estimate inline, exactness is the absence of the prefix, and overlap / prep-only are a short word
  in the same row (full text in the tooltip) — the second reliability line under every operation is gone.
- Group headers carry the operation count. Hot spots are deduplicated by place: the worst point of a
  place is one row, the other points of the same place are named in one small line. The EN jump button
  now says "Jump to worst point" (150 px). Preview behaviour (no-write analysis, total on its own row,
  lighting confirmation, cancel) is unchanged; the auto-optimize and fixes test steps stay green.

### Verification

- New `polish340` test step: WCAG contrast ≥4.5:1 for TextCritical/TextWarning/TextOk, the link colour
  and secondary text in both skins (dark 4.86–7.30:1, light 4.55–5.73:1 against the sampled editor
  backgrounds #3C3C3C / #CBCBCB — no colour values had to change), the shared budget label column,
  nonzero-only preview effects, and the short tab names / new string keys.
- Before/after screenshot sets (`shots-before340`, `shots-after340`): same test scene and data,
  sizes set in code (560×460 and 900×640), all eight tabs, first-run screen, optimize preview and fix
  confirmation, RU/EN, dark fully and light in a separate run (skin switched before, restored after);
  the after frames show 3.4.0.80 = `ToolVersion.Full`. Live-editor verification remains the owner's.

## 3.3.0 — safety and UX pass over the auditor (improve-auditor-safety-and-ux)

### Analysis without side effects (tasks 1.x)

- "Optimize scene" no longer writes anything before the preview: the viewpoint placement and
  estimate live in an in-memory snapshot (no viewpoints file write, no history point, no result
  replacement, no tour reset). Cancelling the analysis progress or the preview leaves the viewpoints
  file, the tour, the history and the current Problems list byte-identical.
- The staleness fingerprint of an unsaved analysis is computed over the snapshot plus the scene /
  budgets / asset files; "Apply" is the explicit action that saves the analysed viewpoints file (the
  preview says so in one line), after which the ordinary file fingerprint applies. A scene changed
  after the analysis blocks Apply before any copy is created and before any points file is written.
- Optimization refusals are localized (RU/EN `Strings` keys with the scene name where relevant);
  the raw English remains only in the `[SceneAudit]` console log.

### State files are never silently lost (tasks 2.x)

- Budgets, accepted problems and history share one write pattern: a temporary file next to the
  target, then replace. An interrupted save leaves the previous complete file.
- An unreadable state file is marked on load, kept as a `.broken-<date>` copy before the first save
  overwrites it, and named in a window banner with the copy path — the viewpoints-file pattern,
  now everywhere.
- Budgets are validated on load: thresholds above zero, critical not below warning, render scale
  within 20–500; every correction is named on the Budgets tab, and Save failures surface as a dialog.
  Unsaved budget edits are marked in the tab and survive a script reload through the window state.

### No unsaved scene is ever closed silently (tasks 3.x)

- Scene-switching operations never close a dirty or untitled scene silently. Apply, rollback,
  isolation and opening an issue's scene refuse by name before anything is closed (an unrelated
  dirty scene blocks those Single-mode opens too, because they would close it — it is named, never
  prompted away). Build-scene runs are the exception that proves the rule: when a dirty or untitled
  scene is loaded, closed scenes are opened additively, audited with numbers scoped to that scene
  alone (collection, camera, lights, LOD, walls and cache reuse never count the neighbour), and
  closed again — the dirty scene stays loaded and untouched. The previous setup/active scene is
  restored on every exit path.
- A failed optimization copy keeps its folder in the session: the panel shows the path and a delete
  action for exactly that folder, gated by a confirmation dialog and by an exact match with the
  failure-time contents manifest captured when creation failed (marker alone is not enough);
  anything added or changed since the failure refuses the delete instead of silent `-2/-3` growth.

### Fixes cover exactly what is visible (tasks 4.x)

- The toolbar "Fix safe" batch now uses the same visibility predicate as the list (severity cards,
  search, accepted toggle): its count equals the confirmation window's list, and hidden issues are
  never included. A banner above the list names how many issues the filters hide, with "show hidden".
- Applying fixes returns a per-issue outcome: the window shows "applied N of M" and lists every
  failed or skipped fix with its reason before the re-audit replaces the list.
- Releasing an accepted mark under a disabled check says so (the issue stays accepted because the
  check is off, and where to turn it back on). `Strings.Format` logs a bad template with its key in
  English instead of showing raw placeholders.

### Cancellation and outcomes are visible (tasks 5.x)

- Cancelling a full run, a viewpoint estimate or a quick re-check keeps the previous result and
  says so in the window. The re-check progress bar is cancelable between categories; a cancelled
  re-check replaces no rows.
- A confirmation/preview window lost to a script reload announces in the main window that nothing
  was applied.
- Disabled actions explain themselves where relied on: CSV export without an estimate, "Fix safe"
  with zero visible fixes, report export before any run.

### Optimization preview and mesh merge (tasks 6.x)

- Group toggles (all/none per operation kind), collapsible groups, preparation-only operations as
  one aggregated row with an object count and expandable details, and every skip listed in full
  (no first-20 cut). The lighting confirmation shows how many lighting operations are selected.
- Mesh merge now accepts only plain leaves: no children, no components besides
  Transform/MeshFilter/MeshRenderer, one parent and one scene; everything else is a skip with a
  reason (children, extra component, different parents). The temporary merged object is created
  only once at least two instances really merge.

### Viewpoints staleness and honest metric names (tasks 7.x)

- The shared estimate cache and the Heavy/diagnostics keys now include the scene stamp; saving a
  scene after the estimate shows "the scene changed since the estimate" with a re-estimate action
  instead of mixing stored counters with freshly collected objects.
- The transparent metric is labelled as summed coverage (overdraw / transparent layers) in the
  viewpoints table, directions, heavy entries, budgets, history and reports — values, thresholds
  and JSON/CSV field names unchanged.

### Narrow window at 560 px (tasks 8.x)

- The run bar takes a second row when the status would not fit: scope, run status, Optimize and Run
  are all readable at the 560 px minimum. Group titles are never clipped by their right-side buttons
  (category and gain move into the title tooltip when tight).
- The History point table has a narrow layout (date, critical, warning, note) so notes stay readable.
  The Problems header and the optimization session panel are collapsible with the choice remembered;
  severity-filter preferences are stored per project (`productGUID`), like the audit scope.

### Hypotheses reproduced, then fixed or closed (tasks 9.x)

- 9.1 Re-check counting with two rows of one check on one object: counters now match rows as queues
  (went/left/added count rows, provenance follows the pair).
- 9.2 The frame-rate-script cache keyed by mtime alone went stale on a same-mtime content change;
  it now keys by a hash of the file text.
- 9.3 Report JSON stripping was fooled by a viewpoint name containing the needle text; stripping is
  now string-aware. Covered by a hostile-name test.
- 9.4 CLI: `-auditFolder` combined with `-auditScene`/`-auditBuildScenes` now fails non-zero naming
  both arguments and writes no report; a scene that cannot be audited is named and no partial report
  is presented as complete.
- 9.5 The re-collection price on a shared-cache miss is measured in the `safety330` test log; the
  cache keys keep reuse within one estimate generation.
- 9.6 The preview total sits on its own row above the buttons, so the 520x340 minimum cannot clip it.

### Verification (task 10.x)

- Compilation under Unity 2019.4 (`scripts\compile-check.ps1`) is clean; the affected audit test
  steps (safety330, auto-optimize, recheck, viewpoints, scope, accepted, history, window-fields,
  export-unit, cli-json, cli-bad-scene, fixes, frame-budget, keep-result) are green. Window
  screenshots at 560 px and wide, RU/EN, were reviewed visually. Live-editor and headset behaviour
  remain the owner's to verify.

## 3.2.1 — player zone position by numbers and spawn at the origin

### Numeric position, honest size labels, deterministic height (tasks 1.x–2.x)

- The player-zone panel now edits the rectangle's world position numerically: X/Y/Z fields for the centre of its
  floor (`center`), applied with Undo and saved to the viewpoint file like size/turn/height; no grid-snap mode.
  The fields are delayed (commit on Enter or focus loss), so typing negative or fractional values is not fought by
  clamping and the keyboard focus stays in the field.
- Size is two fields, "Width, m" and "Length, m", measured along the rectangle's own rotated axes (clamped to the
  0.5 m minimum), instead of one `Vector2Field` whose X/Y sub-labels promised world axes on a turned zone.
- The height range (absolute floor Y to top Y) is applied by `ZoneRect.SetHeightRange`: a valid range applies as
  typed; when it is too small, the bound the user just edited wins and the other bound shifts so the height is the
  minimum — the corrected value is shown in the field instead of silently discarding the typed top.

### Spawn at the world origin (task 3.x)

- New "+ Zone at (0, 0, 0)" button next to "+ Rectangle Under the Camera": creates and selects a rectangle centred
  exactly at the world origin (default 10 × 10 m, 3 m high, turn 0), without raycasting or the Scene view camera.
  Existing rectangles are kept; Undo/Redo and saving behave like the under-camera button. The selection is stored
  on the set (`zoneSelected`), so Undo of spawning restores the previously selected rectangle and Redo selects
  the spawned one again.
- The panel grows to fit: one row per field (position, width, length, turn, height) and the two creation buttons
  on separate rows, so nothing overflows the `helpBox` background in RU or EN and the legend below the panel
  moves with the new height.

## 3.2.0 — one-button scene optimization into an isolated copy

### One button (tasks 1.x)

- New "Optimize scene" button in the bottom run bar (left of Run), Edit Mode only and headset-free:
  in Play Mode it refuses with an explanation and changes nothing; unsaved or untitled scenes refuse too.
- One run places automatic viewpoints inside the active player zone (manual viewpoints keep their
  yaw/pitch and direction modes), estimates them, runs the full audit and builds the queue.
- Hot spots name the worst viewpoints (triangles / draw calls) with causes from the 3.1.x diagnostics
  (walls, LOD, frustum, layers) and the top culprit source. No FPS or millisecond gains are promised anywhere.

### Queue: effect, reliability, conflicts, balance (tasks 2.x)

- Operations carry gains in audit units (MB, draw calls, triangles) with an exact/approximate (≈) mark,
  sorted by their share of the user's own budgets.
- Overlapping operations on one object/asset are totalled once at the larger estimate per unit per key
  (the `FixGain.Sum` rule); conflicts are shown in the preview for the user to resolve.
- Four balance profiles — Conservative, Balanced, Performance, Custom. A profile only widens or narrows
  candidate thresholds; Custom takes the saved thresholds exactly as they are. Choosing or applying any
  profile never writes the saved budgets.

### Isolated copy, preview, rollback, rescan (tasks 3.x)

- Applying copies the scene and every touched asset to `Assets/SceneAuditOptimized/<scene>-<fingerprint>/`
  (new GUIDs) and edits only the copies: originals, shared assets, prefab sources and project settings
  stay byte-identical. Prefab instances in the copy get overrides (or an unpack inside the copy only).
- Stale-plan guard: a SHA-256 fingerprint of the saved scene files, the budgets text and the viewpoint
  file is taken at analysis; apply/rollback refuse on mismatch. A foreign folder at the copy name is
  never overwritten or deleted — the next free suffix is used. Queue maths counts originals only.
- Rollback recreates the copy from the original (per operation and whole): the replacement is built
  fully before the old one is removed, and only a folder carrying this session's marker is deleted.
  A failed apply marks the copy failed with the English error and never presents it as ready.
- After applying, the copy is rescanned under the same conditions (budgets, profile, viewpoint sources
  and directions) and shows before/after maxima plus each operation's realized delta next to its prediction.

### Operations package A (tasks 4.x)

- Shadows by distance from counted viewpoints (cast/receive/GI), baked objects protected by keepBaked.
- LOD distances: new screen-relative transitions from the screen share at counted viewpoints,
  strictly decreasing, inside the profile gate.
- GPU Instancing only for instancing-capable shaders above the per-mesh user threshold (skips are named).
- Duplicate materials merged only on exact equality (shader, render queue, keywords, every property).
- Texture size/compression on the copied importer's Standalone settings, normal-map roles by the checks' rules.
- Static Batching preparation for motionless candidates (script hierarchy excluded, with reasons).

### Operations package B (tasks 5.x)

- Occlusion spike result (corrected after the 7.3 review): Unity 2019.4 has no Bake-named method, but
  `StaticOcclusionCulling.Compute()` exists and bakes every loaded scene — so it runs only inside the
  copy creation, with exclusively copy scenes loaded (the original setup is saved and restored), and
  the result is verified from the written `OcclusionCullingData` asset in the copy (originals untouched;
  no global bake-settings changes, no main-thread waiting loops).
  Preparation-only with zero effect remains the fallback when no verified bake path produces data.
- Lighting (soft→hard shadows, small lightmapped objects to light probes) as its own group behind its
  own confirmation; lightmaps are never baked automatically.
- LOD generation by the tool's own vertex-clustering decimator (static triangle meshes without
  skinning/blend shapes; submeshes and materials kept; preview of triangles and bounds before applying).
- Mesh merging by material (`CombineMeshes`, world matrices baked; skipped on negative scale or movers;
  draw calls before/after in the preview, triangles never claimed as saved).

### Visualization, report and docs (tasks 6.x–7.x)

- The 3.1.x heat map and counted/excluded highlight are reused: selecting an operation isolates exactly
  its objects (in the copy once applied), and the worst point is one click away (`LookFrom`).
- JSON reports gain an `optimization` block with a session (copy path, profile, per-operation predicted
  and realized deltas, maxima before/after); without a session the block is absent and CSV is unchanged.
- New `auto-optimize` test step; utility page, guide, UI guideline, TESTPLAN and this changelog updated;
  version 3.2.0.

## 3.1.1 — headset-free checks straight from the editor

- The installed auditor now says the no-headset path out loud (Viewpoints intro and the "Estimate" tooltip,
  RU/EN): open the scene, `Tools → VR Scene Optimization Audit`, run the audit; for viewpoints use
  "Add From Here" and "Estimate" — all in Edit Mode, with no headset, SteamVR, Play Mode or test package.
  The Play Mode tour stays as an optional real-frame measurement; the existing estimate is reused, not duplicated.
- LOD collection (hypothesis 5.1, closed without a headset): a separate GUI test-editor SceneView
  near/far + repaint run (`scripts\run-lod-sceneview.ps1`, test project only) proved that in Edit Mode the
  SceneView switches LOD visibility (`isVisible`), not `enabled`. The estimate therefore keeps the standard
  active filter and never filters by `isVisible`: an active renderer the SceneView does not show is counted
  from a viewpoint by the estimator's own LOD model, while an explicitly disabled renderer — including one
  inside the chosen LOD level — is not counted (no fallback to another level) and is diagnosed inactive.
  Verified in batch Edit Mode and in the GUI SceneView run.
- Dropped frames without XR (hypothesis 5.4, no manual headset check required): with no active XR device
  (or no runtime reading) dropped frames are explicitly "no data" — −1 in the points file and the JSON
  export with `droppedAvailable: false`, "— (no data)" in the tour table — never 0 and never synthesised,
  and unknown readings do not influence the worst direction, the slow verdict or the level. Readings taken
  from a real runtime keep the "(unverified)" label and `droppedUnverified: true` until the counter
  semantics (cumulative or per frame) are confirmed; no physical headset check is claimed.
- Docs: the utility page, the user guide, `docs/ui-guideline.md`, `TESTPLAN.md`, `HANDOFF.md` and the project
  `CLAUDE.md` now carry the durable rule that checks work without a headset, straight from the editor.

## 3.1.0 — viewpoint directions, one walls mode, provenance, load diagnostics

### Manual viewpoints: full direction, direction modes, explicit estimate camera

- A manual viewpoint and a scene-camera viewpoint now store the full direction: `yaw` and `pitch`
  (the camera's `eulerAngles.x`, positive looks down). "Add From Here" keeps the Scene view camera's tilt.
- Each viewpoint — and each estimate run — chooses what is measured: its own direction only, the 360°
  directions, or both (`dirMode`: Own / Around / Both). Automatic viewpoints always measure the 360°
  directions at zero pitch. Viewpoint files from before this change load with pitch 0 and the previous
  both behaviour; no migration is needed.
- The tour applies the stored pitch on the viewpoint's own step: a plain camera gets yaw and pitch, a rig
  root turns by yaw and the head's pitch is set for that step; the 360° steps leave the head's pitch alone.
- The estimate camera is an explicit setting in the viewpoint file (`estimateCameraName`, empty = auto:
  the scene VR camera, whose layers, cull distances and far plane the estimate sees through). With no
  suitable camera the estimate still assumes all layers and the default 1000 m far plane, but it now warns
  about it on the tab, in the stored provenance and in the JSON report (`fallbackWarning`) instead of
  silently changing the numbers.

### One walls mode, separate maxima, player zone in the maxima, partial estimates

- "Account for walls" is stored in the viewpoint set and is the single source for the table, "What is
  heavy here", the frame budget, the history and the report. Toggling it without re-estimating shows
  "The estimate was made in the other walls mode" instead of silently mixing models.
- A collider on the renderer itself, on a parent (a prefab root carrying the collider, the renderer on a
  child) or anywhere inside the same prefab instance no longer hides its own renderer. The wall raycast
  buffer grew from 16 to 128 hits; an overflow is marked ("walls are approximate") in the diagnostics.
- The maximum of each metric (triangles, draw calls, transparent share) is reported separately over all
  directions, and a viewpoint's level plus the "Over budget only" filter consider every direction, not
  only the worst by draw calls. The table shows the separate maxima; the summary and the Scene view load
  map name a leader per metric.
- Points outside the active player zone stay visible and estimable on the tab (with the outside mark and
  an excluded counter in the summary) but are excluded from the frame-budget maxima, the history worst
  values and the report maxima.
- Estimating only selected viewpoints writes its own partial provenance (time and covered ids) and says
  so in the summary; the global provenance and its timestamp are not refreshed, and the other viewpoints
  keep their previous numbers.
- Every full estimate stores its provenance: time, tool version, walls mode, headset id and field of view,
  the estimate camera or the fallback, the quality level and the scene set. "What is heavy here" is
  marked stale when the headset or budgets changed since the estimate.

### Collection, cancellation, reuse, saving, placement panel, CLI

- Cancellation works while the scene data is being collected (renderer, LOD-group and light phases) and
  inside a heavy viewpoint's wall tests, not only between viewpoints; a cancelled estimate keeps the
  previous one and writes nothing.
- One collection per run: the estimate's scene collection is reused by "What is heavy here" and the
  diagnostics instead of collecting the scenes again per panel.
- An audit run reuses the stored estimate for the frame budget only on a full provenance match (same
  scene set, no scene dirty since, same walls mode, headset, quality level and estimate camera or
  fallback); otherwise it estimates in memory. The viewpoint file is never written by an audit run.
- The placement panel takes its survey (NavMesh triangulation, teleport spots and areas, scene cameras,
  renderer bounds) once when it opens; the live preview count follows the sliders from that cache without
  downward raycasts over the whole level.
- The viewpoint file is saved atomically (temporary file, then replace); an interrupted save leaves the
  previous complete file and logs an English error. An unreadable file is reported on load and backed up
  as `.broken-<date>` before the next save overwrites it. Pending viewpoint moves are flushed when the
  scene set changes or the window closes.
- CLI: with `-auditViewpoints` missing automatic viewpoints are placed (inside the player zone when the
  file has one) and estimated **before** the audit of that scene, reusing the saved placement settings
  (step, eye height, sources are never reset), so the same report's `frame` block already names a placed
  viewpoint. With `-auditFolder` the flag logs an English warning that viewpoints do not apply to a
  folder check and places nothing.

### Load diagnostics (new)

- For the shown direction of a viewpoint: what was counted (the existing heavy list) and how much was
  excluded grouped by reason — outside the frustum, LOD level not shown, layer or cull distance of the
  estimate camera, hidden by walls (objects named), inactive — including an explicit "nothing is
  excluded" when that is the case.
- A Scene view highlight toggle outlines counted renderer bounds in one colour and excluded ones (chosen
  reason filter) in another, without changing any scene object.
- The load map colours every viewpoint sphere by its worst metric over all directions; the summary names
  the leader for triangles, draw calls and transparent share separately.
- A global culprits ranking lists sources (prefab, model, mesh) by total contribution over the worst
  directions of all estimated viewpoints, with viewpoint and copy counts; recommendations sort the
  obvious remedies (add LOD, earlier LOD, stop casting shadows, make transparent opaque or smaller) by
  their approximate (≈) saving in triangles and draw calls. Clicking a row selects its objects.
- Re-estimating keeps the previous estimate's per-viewpoint worst values; the tab shows the
  before → now delta for the selected viewpoint and signed set-maxima deltas (draw calls, triangles and
  transparent share, over the same comparable in-zone viewpoints on both sides; nothing is shown without
  a comparable previous snapshot), and says when no previous estimate exists.
- The JSON report's `viewpoints` block carries the estimate provenance and, when diagnostics exist,
  per-viewpoint counted/excluded totals by reason for the worst direction plus the previous-estimate
  delta. Without diagnostics the fields are absent from the JSON text (only the `hasDiagnostics` /
  `hasPrevious` flags remain) rather than zero-filled, and a partial estimate's provenance
  (`hasPartial`, `partialAt`, `partialCount`, `partialWallsCounted`, per-point `partial`) is reported
  alongside the full estimate's. The viewpoints CSV format is unchanged (10 columns).

### Hypotheses checked before promising anything

- Transparent bounds touching the near plane (containing the eye) count as 100% of the screen —
  confirmed by test, unchanged.
- SteamVR dropped frames are labelled "(unverified)" in the tour table and `droppedUnverified: true` in
  the report until a real headset confirms whether the runtime counter is cumulative since start or
  per frame; the numbers keep the previous behaviour meanwhile.
- LOD renderers switched off by the editor and shadow passes "within the shadow distance" are unchanged
  and documented as unverified pending the owner's live checks in the editor.

### Documentation

- The utility page, the user guide, `docs/ui-guideline.md` and `TESTPLAN.md` describe the above; the
  "manual points outside the zone also enter the frame budget" contradiction and the stale frames in the
  CLI description are corrected (eight tabs, current version).
