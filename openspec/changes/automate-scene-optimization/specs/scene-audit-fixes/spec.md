# Spec Delta

## ADDED Requirements

### Requirement: Automated optimization applies to copies only
The automated scene optimization (scene-auto-optimize) SHALL NOT apply operations to original scenes, shared
assets, prefab sources or project settings through this fixing path: it SHALL apply them only inside the
isolated copy it created. The existing one-by-one and safe fixes on originals SHALL keep their current
semantics, confirmation and Undo behaviour unchanged.

#### Scenario: Automation does not use original-target fixes
- **WHEN** the user applies the optimization queue
- **THEN** no original-target fix runs, and the only changed scene is the SceneAuditOptimized copy

#### Scenario: Manual fix still offered on the original
- **WHEN** the user fixes one issue row in the Problems list
- **THEN** the existing confirmation and Undo behaviour applies exactly as before
