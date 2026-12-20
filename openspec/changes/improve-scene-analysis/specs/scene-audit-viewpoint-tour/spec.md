# Spec Delta

## MODIFIED Requirements

### Requirement: Moving the viewer
The tour SHALL move, as the user chooses, the root of the VR camera rig (default; the VR camera is an enabled
camera with Target Eye other than None), an object the user picks or the camera itself. For the rig the tour
SHALL move and turn the root around the head so that the head stands at the viewpoint and looks in the measured
direction. For a viewpoint's own direction (manual and camera viewpoints, when the tour measures it, see
scene-audit-viewpoints modes) the tour SHALL also apply the stored pitch: a plain camera gets yaw and pitch,
a rig root turns by yaw around the head and the head's pitch is set to the stored pitch for that step. While
measuring, a Rigidbody on the moved object SHALL be kinematic and a CharacterController on it disabled; these
are Play Mode changes and SHALL NOT reach the scene on disk.

#### Scenario: Rig with a tracked head
- **WHEN** the head camera is 0.3 m off the rig root and turned 20° by tracking
- **THEN** after the move the head camera is at the viewpoint and faces the measured direction

#### Scenario: Own direction with pitch
- **WHEN** a manual viewpoint was stored looking 40° down and the tour measures its own direction with the camera mover
- **THEN** the camera stands at the viewpoint pitched 40° down for that step

## ADDED Requirements

### Requirement: Dropped frames from a verified source
The tour SHALL count dropped frames using the semantics verified for the actual XR runtime: if the runtime
reports a cumulative counter since start, per-direction dropped frames SHALL be the difference over the
measured frames; if it reports per-frame values, they SHALL be summed. Until the semantics are verified on a
real headset, the tab and the report SHALL label dropped frames as unverified instead of presenting them as
settled fact.

#### Scenario: Cumulative counter
- **WHEN** the runtime's dropped-frame counter reads 104 at the first measured frame and 107 at the last
- **THEN** that direction records 3 dropped frames, not the sum of the readings

#### Scenario: Unverified source
- **WHEN** no headset verification exists for the runtime in use
- **THEN** the tour table marks the dropped-frames column as unverified

### Requirement: No XR data is explicit and inert
When no XR device is active (or the runtime gives no reading) dropped frames SHALL be explicitly "no data"
(−1 in the points file and the report, "—" on the tab), never 0 and never synthesised. Unknown readings
SHALL NOT influence the worst direction, the slow verdict or the level; with no XR data they SHALL be
decided by frame/CPU/GPU time alone. The tour SHALL remain optional: the Edit Mode audit and estimate
SHALL NOT depend on it.

#### Scenario: No XR device
- **WHEN** the tour runs with no active XR device
- **THEN** every direction records dropped = −1 ("no data", not 0), the table shows "—" with the no-data label, and the worst direction and level come from frame/CPU/GPU time alone

#### Scenario: Unknown counter does not pick the worst
- **WHEN** with the headset one direction has dropped = −1 (unknown) and a slower CPU/GPU cost than another with dropped = 0
- **THEN** the unknown direction is not ranked below the known one by its −1; the cost decides unless both readings are known
