# Changelog — unity-tools

Detailed history of the SceneOptimizationAuditor utility. Newest first. The build number (the fourth
component of the version shown in the window) is the repository commit count at that commit.

## 3.1.1 — headset-free checks straight from the editor

- The installed auditor now says the no-headset path out loud (Viewpoints intro and the "Estimate" tooltip,
  RU/EN): open the scene, `Tools → VR Scene Optimization Audit`, run the audit; for viewpoints use
  "Add From Here" and "Estimate" — all in Edit Mode, with no headset, SteamVR, Play Mode or test package.
  The Play Mode tour stays as an optional real-frame measurement; the existing estimate is reused, not duplicated.
- LOD collection (hypothesis 5.1, closed without a headset): renderers of a LOD group on an active GameObject
  are collected even when the editor/SceneView has switched them off; the estimator's own LOD model by
  viewpoint distance decides the level. Renderers disabled outside a LOD group and inactive objects stay
  excluded, and the diagnostics no longer report editor-switched LOD renderers as inactive. Verified in batch
  Edit Mode with editor-switched-off LOD1/LOD2 renderers and by a separate GUI test-editor SceneView
  near/far + repaint run (`scripts\run-lod-sceneview.ps1`, test project only), where the SceneView changed
  the visible LODs while the estimate kept counting its own level at both viewpoint positions.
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
