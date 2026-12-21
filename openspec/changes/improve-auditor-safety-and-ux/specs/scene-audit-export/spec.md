# Spec Delta

## ADDED Requirements

### Requirement: Command-line scope is explicit, never silently narrowed
When conflicting scope arguments are given together (folder together with scenes or build scenes), the
command-line export SHALL fail with an English usage error naming the conflict, instead of silently choosing
one. A requested scene that cannot be audited SHALL be named in the error output; a partial report SHALL NOT
be presented as a complete one.

#### Scenario: Conflicting folder and scenes
- **WHEN** `-auditFolder` and `-auditScene` are given together
- **THEN** the run exits non-zero with an error naming both arguments and writes no report

#### Scenario: One of several scenes fails
- **WHEN** one requested scene cannot be opened during a multi-scene export
- **THEN** the error names that scene and the exit code is non-zero
