# Spec Delta

## ADDED Requirements

### Requirement: Selected viewpoint details stay visible at minimum height
On the Viewpoints tab the points table SHALL scroll in its own area, and the details of the selected
point (directions and heaviest sources) SHALL remain visible at 560×460 without scrolling the whole
tab. Estimation and measurement data SHALL be unchanged.

#### Scenario: Details visible at minimum size
- **WHEN** the window is set to 560×460, viewpoints are estimated, and a point is selected
- **THEN** its directions table and heaviest sources are visible without scrolling the tab, and scrolling the points list does not move them

#### Scenario: Wide window keeps today layout
- **WHEN** the window is wide enough for two columns
- **THEN** directions and heaviest sources sit side by side as before, with the same values
