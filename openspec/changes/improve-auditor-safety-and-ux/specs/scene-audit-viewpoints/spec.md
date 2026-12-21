# Spec Delta

## ADDED Requirements

### Requirement: Stale estimate data is marked by scene stamp
Viewpoint diagnostics, «What is heavy here» and culprits SHALL be treated as stale when saved scene files
changed since the estimate (scene stamp mismatch), whatever the headset, camera and quality. A stale panel
SHALL say the scene changed since the estimate and offer re-estimation, instead of mixing stored counters
with freshly collected objects.

#### Scenario: Saved scene edit marks panels stale
- **WHEN** a scene is saved with edits after the estimate and the user opens a viewpoint
- **THEN** the panels show the stale notice with a re-estimate action and no mixed-generation numbers

#### Scenario: Matching stamp reuses the cache
- **WHEN** scene files are unchanged since the estimate
- **THEN** the shared cache may be reused and no stale notice shows

### Requirement: Transparent metric is named as overdraw
The transparent metric SHALL be labelled as summed screen coverage (overdraw) in the viewpoints table,
directions, heavy entries, budgets and reports — never as a plain share of the screen. The computed values
and thresholds SHALL NOT change.

#### Scenario: Over-budget transparent point label
- **WHEN** a direction has transparent coverage above 100 %
- **THEN** every label for that value speaks of overdraw/layers, in RU and EN

### Requirement: Cancelled estimate is announced
Cancelling a viewpoint estimate SHALL show that it was cancelled and that the previous estimate (if any)
remains shown.

#### Scenario: Cancel during estimate
- **WHEN** the user cancels the estimate progress
- **THEN** a notice says the estimate was cancelled and the previous numbers stay on screen
