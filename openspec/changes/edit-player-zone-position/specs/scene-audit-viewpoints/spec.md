# Spec Delta

## ADDED Requirements

### Requirement: Numeric world position of a zone rectangle
The zone panel SHALL offer numeric X/Y/Z fields for the selected rectangle's existing reference point —
`center`, the middle of its floor — in world coordinates. Editing them SHALL apply with Undo and save to the
viewpoint file like the other numeric fields; no grid-snap mode SHALL be added.

#### Scenario: Type a position
- **WHEN** the user types position (5, 1.5, −3) for a rotated zone rectangle
- **THEN** its floor centre stands exactly there in world coordinates, size/turn/height unchanged, and one Undo restores the previous position

#### Scenario: Position drives placement filtering
- **WHEN** the user moves a zone by typing a new position and places viewpoints with "Only in the player zone"
- **THEN** automatic viewpoints are placed by the zone at the new position

### Requirement: Zone at the world origin
Next to "Rectangle under the camera" the panel SHALL offer a "+ Zone at (0, 0, 0)" button (RU/EN) that
creates and selects a new rectangle with centre exactly at world origin, default size and height, zero
turn, without raycasting surfaces or using the Scene view camera. Existing rectangles SHALL be kept; Undo,
Redo and saving SHALL behave like the under-camera button.

#### Scenario: Spawn at origin
- **WHEN** the user presses "+ Zone at (0, 0, 0)" with two rectangles already present
- **THEN** a third rectangle appears selected with centre (0, 0, 0), size 10×10 m, height 3 m, turn 0, and the other two are unchanged

#### Scenario: Undo the spawn
- **WHEN** the user undoes right after spawning at the origin
- **THEN** the spawned rectangle is gone and the previous selection/state is restored; Redo brings it back

### Requirement: Honest size and height fields
The size fields SHALL be labelled width and length (metres), not as world X/Y, because they are measured
along the rectangle's own rotated axes. The height range (absolute floor Y to top Y) SHALL be applied
deterministically: the bound the user edited wins, and the other bound shifts so the height is at least
the minimum size, instead of silently discarding the typed top.

#### Scenario: Inverted height range typed at the top
- **WHEN** the user types the top below the current floor
- **THEN** the floor stays and the height becomes the minimum, with the shown top corrected to floor plus minimum

#### Scenario: Inverted height range typed at the floor
- **WHEN** the user types the floor above the current top
- **THEN** the top stays and the floor moves down to top minus the minimum height

#### Scenario: Width and length on a turned zone
- **WHEN** a zone is turned 45° and the user edits width/length numbers
- **THEN** the numbers change the rectangle along its own axes and the panel labels never promise world axes
