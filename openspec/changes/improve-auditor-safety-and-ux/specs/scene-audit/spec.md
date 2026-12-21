# Spec Delta

## ADDED Requirements

### Requirement: State files are never silently lost
Budgets, accepted problems and history files SHALL be written atomically (temporary file, then replace). When
such a file cannot be read, the tool SHALL keep the unreadable original as a `.broken-<date>` copy before any
later save and SHALL tell the user in the window, not only in the console.

#### Scenario: Corrupt accepted file survives the next save
- **WHEN** the accepted-problems file is unreadable and the user later marks a problem accepted
- **THEN** the unreadable original exists as a `.broken-<date>` copy and a banner in the window said so before the save

#### Scenario: Interrupted save keeps the previous file
- **WHEN** writing a state file is interrupted
- **THEN** the previous complete file is still there and loadable

### Requirement: Budgets are validated on load and edits are visible
Budgets loaded from file SHALL be validated: thresholds above zero, critical not below warning, render scale
within its allowed range. Corrections SHALL be reported in the window. Unsaved budget edits SHALL be marked as
unsaved and SHALL survive a script reload or be announced as lost before they can vanish silently.

#### Scenario: Hand-edited zero threshold is corrected visibly
- **WHEN** the budgets file contains a zero warning threshold
- **THEN** the loaded budgets use a corrected value and the Budgets tab names the correction

#### Scenario: Unsaved edits survive reload
- **WHEN** the user edits budgets, has not saved, and scripts reload
- **THEN** the edits are still shown as unsaved, or the window states they were discarded

### Requirement: Cancelled long actions say so and keep the previous result
Cancelling a full audit, a viewpoint estimate or a quick re-check SHALL show «cancelled — previous result kept»
in the window. A quick re-check SHALL have a cancelable progress bar and leave the list unchanged when cancelled.

#### Scenario: Cancelled audit keeps the old list visibly
- **WHEN** the user cancels a running full audit that had a previous result
- **THEN** the previous list remains and a notice in the window says the run was cancelled

#### Scenario: Cancelled re-check changes nothing
- **WHEN** the user cancels a quick re-check midway
- **THEN** no rows are replaced and the notice says the re-check was cancelled

### Requirement: Narrow window keeps status, titles and notes readable
At the 560 px minimum width the run bar SHALL still show the run status (second row when needed), group titles
SHALL NOT be clipped by their right-side buttons, and the History table SHALL have a narrow layout with the
note column readable. The Problems header SHALL be collapsible with the choice remembered.

#### Scenario: Status visible at minimum width
- **WHEN** the window is 560 px wide after a run
- **THEN** scope, run status, Optimize and Run buttons are all readable without overlap

#### Scenario: Long group title readable at minimum width
- **WHEN** a group has a long title plus gain, category and fix buttons at 560 px
- **THEN** the full title is readable in place or from its tooltip

### Requirement: Filter preferences are per project
Severity visibility, and comparable window filters, SHALL be stored per project like the audit scope, so hiding
an level in one project does not hide it in another.

#### Scenario: Hidden critical stays in its own project
- **WHEN** Critical is hidden in project A and the window opens in project B
- **THEN** project B shows Critical according to its own stored preference

### Requirement: Disabled actions explain themselves when relied on
Actions that are disabled because data is missing SHALL show the reason next to the control or in its tooltip
where the user looks: missing estimate for CSV export, zero safe fixes, missing run for export.

#### Scenario: CSV export before any estimate
- **WHEN** no viewpoint estimate exists yet
- **THEN** the disabled Save CSV control is accompanied by why it is unavailable

### Requirement: Reload of helper windows is announced
When a script reload discards an open confirmation or preview window, the tool SHALL state in the main window
that the window was closed by the reload and that nothing was applied.

#### Scenario: Reload during confirmation
- **WHEN** scripts reload while the fix confirmation window is open
- **THEN** the main window reports the closure and that nothing was applied
