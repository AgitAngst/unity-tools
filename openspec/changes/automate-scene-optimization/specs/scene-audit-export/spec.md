# Spec Delta

## ADDED Requirements

### Requirement: Optimization session in the report
When an optimization session was applied in the current run, the JSON report SHALL contain an
`optimization` block: the copy path, the balance preset, and per operation its kind, effect units,
reliability and realized before/after delta, plus the set maxima before and after. Without a session the
block SHALL be absent, and the CSV report SHALL NOT gain columns.

#### Scenario: Report after applying
- **WHEN** the user applied three operations and exports JSON
- **THEN** `optimization` lists the copy path and the three operations with predicted and realized deltas

#### Scenario: No session
- **WHEN** the user exports JSON without running the optimization
- **THEN** the report has no optimization block and the CSV format is unchanged
