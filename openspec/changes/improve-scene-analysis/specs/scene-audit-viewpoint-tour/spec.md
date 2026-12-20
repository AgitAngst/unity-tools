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
