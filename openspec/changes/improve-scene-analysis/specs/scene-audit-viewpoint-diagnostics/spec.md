# Spec Delta

## Purpose

Диагностика оценки по точкам обзора: видно, что учтено и что исключено в выбранном направлении и по какой
причине, где на уровне тяжелее всего, какие источники виноваты суммарно и сколько даст их исправление.

## ADDED Requirements

### Requirement: Counted and excluded with reasons
For the shown direction of a viewpoint the tool SHALL list what was counted (top sources by triangles and by
draw calls) and how much was excluded, grouped by reason: outside the frustum, LOD level not shown, layer or
cull distance of the estimate camera, hidden by walls, inactive. Excluded counts SHALL be shown even when the
reason is "nothing".

#### Scenario: Why an object is missing
- **WHEN** a heavy object behind a wall is not in a direction's totals with walls on
- **THEN** the diagnostics name it under "hidden by walls" instead of it silently vanishing

#### Scenario: Clean direction
- **WHEN** a direction excludes nothing
- **THEN** the diagnostics say so explicitly rather than showing an empty block

### Requirement: Scene view highlight of counted and excluded
While the Viewpoints tab is open, the user SHALL be able to toggle a highlight for the selected viewpoint's
shown direction: counted renderer bounds in one colour, excluded ones (with the chosen reason filter) in
another, without changing any scene object.

#### Scenario: Toggle the highlight
- **WHEN** the user turns the highlight on for a viewpoint
- **THEN** its counted objects are outlined in the Scene view and the excluded-by-walls ones are marked differently

### Requirement: Load map and worst places
The Scene view SHALL colour every viewpoint sphere by its worst metric against the thresholds (not only by
draw calls), and the tab SHALL rank viewpoints by each metric separately so the worst place for triangles,
for draw calls and for transparent share can each be found directly.

#### Scenario: Worst by triangles differs
- **WHEN** viewpoint A has most triangles and viewpoint B most draw calls
- **THEN** each names its own metric leader in the summary and the map colours both accordingly

### Requirement: Global culprits ranking
The tool SHALL rank sources (prefab, model or mesh) by their total contribution across the worst directions
of all estimated viewpoints, with copy counts, so the few sources that load many places are visible at once.

#### Scenario: One prefab everywhere
- **WHEN** the same 30k‑triangle prefab is the top source in 12 viewpoints
- **THEN** the ranking lists it once with 12 viewpoints and 12 copies at the top

### Requirement: Before and after comparison
Re-estimating SHALL keep the previous estimate's per-viewpoint worst values as a comparison snapshot; the tab
SHALL show the delta (before → now) for the selected viewpoint and for the set maxima, and SHALL say when no
previous estimate exists.

#### Scenario: After fixing a prefab
- **WHEN** the user fixes a prefab and re-estimates
- **THEN** the viewpoint shows its draw calls before and now with the delta, in the direction that was worst before

### Requirement: Savings estimate and recommendations by effect
For each ranked source the tool SHALL estimate the saving of the obvious remedy (add LOD, stop casting
shadows, make transparent material opaque or smaller) in triangles and draw calls, mark it approximate, and
sort recommendations by the larger effect first in both languages.

#### Scenario: No-LOD prefab first
- **WHEN** a no-LOD 30k prefab appears in many viewpoints and a small caster appears in one
- **THEN** the recommendations list the prefab first with an approximate triangles saving and select its copies on click
