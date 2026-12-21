# Spec Delta

## ADDED Requirements

### Requirement: Toolbar safe fixes cover exactly the visible list
The toolbar «Fix safe» action SHALL include only safe fixable issues that are currently visible in the Problems
list (severity cards, search, accepted visibility applied). Its count SHALL match the visible safe set, and
the confirmation window SHALL list exactly that set. Issues hidden by filters SHALL NOT be included.

#### Scenario: Hidden critical issues are not in the safe batch
- **WHEN** the Critical card is hidden and safe critical issues exist
- **THEN** «Fix safe (N)» counts and lists only visible issues, and no hidden critical issue is applied

#### Scenario: Search narrows the safe batch
- **WHEN** a search text filters the list
- **THEN** «Fix safe» offers only matching safe issues, the same set the confirmation window shows

### Requirement: Apply outcome is reported to the user
Applying fixes SHALL report in the window how many were applied of how many requested, and every failed or
skipped fix SHALL be named with its reason in the window, not only in the console.

#### Scenario: One fix fails among many
- **WHEN** one of several confirmed fixes throws or targets a gone object
- **THEN** the user sees «applied N of M» and the failed item with its reason before the re-audit replaces the list

#### Scenario: All fixes succeed
- **WHEN** every confirmed fix applies
- **THEN** the user sees the applied count in the window

### Requirement: Releasing an accepted mark explains disabled checks
When releasing an accepted mark from an issue whose check is disabled project-wide, the tool SHALL say that the
issue stays accepted because the check is disabled and where the check is re-enabled.

#### Scenario: Release under a disabled check
- **WHEN** the user releases the mark on an issue of a disabled check
- **THEN** a notice explains the issue stays accepted due to the disabled check and names the Budgets tab section
