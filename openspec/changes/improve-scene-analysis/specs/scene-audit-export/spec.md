# Spec Delta

## MODIFIED Requirements

### Requirement: Viewpoints from the command line
With `-auditViewpoints` the command-line export SHALL estimate the saved viewpoints of the scene, or place them from
the NavMesh and teleports (downward rays when there are neither) when the viewpoint file has no viewpoints, inside the
player zone of the file when it has one and "Only in the player zone" is not unticked, save them in the viewpoint file,
put the estimate in the report and, with `-auditHistory`, in the history point. Placement SHALL happen before the
audit run whose report carries the frame budget, so a placed viewpoint is never missing from `frame` in the same
report; saved user placement settings (step, eye height, sources) SHALL be reused, not reset to defaults, unless
they were never saved. With `-auditFolder` the flag SHALL log an English warning that viewpoints do not apply to a
folder check and SHALL NOT place viewpoints into the preview scene.

#### Scenario: Nightly run with viewpoints
- **WHEN** the export runs with `-auditViewpoints -auditHistory` on a scene with saved viewpoints
- **THEN** the report has `hasViewpoints: true` and the history point stores the worst viewpoint values

#### Scenario: A zone and no viewpoints yet
- **WHEN** the viewpoint file has a player zone and no viewpoints and the export runs with `-auditViewpoints`
- **THEN** the viewpoints are placed inside the zone

#### Scenario: Placed points reach the same report
- **WHEN** the viewpoint file is empty and the export runs with `-auditViewpoints`
- **THEN** the same report's `frame` block is present and names a placed viewpoint

#### Scenario: Folder check
- **WHEN** the export runs with `-auditFolder` and `-auditViewpoints`
- **THEN** an English warning says viewpoints do not apply to a folder check and no viewpoints are placed

## ADDED Requirements

### Requirement: Estimate provenance in the report
The JSON report's `viewpoints` block SHALL carry the estimate provenance (walls mode, headset id, VR camera
or fallback warning, quality level, scene set) so numbers from different runs are comparable without guessing
which model produced them.

#### Scenario: Report after a fallback estimate
- **WHEN** an estimate ran without a VR camera and the user exports JSON
- **THEN** `viewpoints` records the fallback warning alongside the values

### Requirement: Diagnostics and comparison in the report
When diagnostics exist for the last estimate (see scene-audit-viewpoint-diagnostics), the JSON report SHALL
include per-viewpoint counted/excluded totals by reason and, when a previous estimate was kept, the delta of
the worst direction against it. Without diagnostics the fields SHALL be absent rather than zero-filled.

#### Scenario: Report with diagnostics
- **WHEN** the user estimated with walls on and exports JSON
- **THEN** each viewpoint carries how many renderers were hidden by walls in its worst direction

### Requirement: Tour dropped frames availability in the report
The JSON report's `viewpointTour` block SHALL say explicitly whether dropped-frame data exists: `dropped: -1` per point with `droppedAvailable: false` when no XR reading was taken (no XR device or the runtime gave none) — never a synthesised 0 — and `droppedAvailable: true` with `droppedUnverified: true` when runtime readings are present but their semantics are not yet verified. `slow` SHALL NOT be true because of an unknown dropped value.

#### Scenario: Report of a tour without XR
- **WHEN** the last tour ran without an active XR device and the user exports JSON
- **THEN** `viewpointTour.droppedAvailable` is false, every point's `dropped` is -1, and no point is `slow` solely because of dropped frames

### Requirement: Viewpoints CSV unchanged
The viewpoints CSV SHALL keep its existing 10-column format (`Point, Kind, X, Y, Z, Yaw, Tris, DrawCalls,
TransparentPercent, OverBudget`), RFC 4180 escaping and UTF‑8 with BOM, including empty numeric fields for
viewpoints that were not estimated.

#### Scenario: Unestimated row keeps ten fields
- **WHEN** one viewpoint is estimated and another is not and the user saves CSV
- **THEN** both rows split into exactly 10 fields and the unestimated row's numeric fields are empty
