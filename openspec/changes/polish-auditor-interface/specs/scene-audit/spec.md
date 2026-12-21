# Spec Delta

## ADDED Requirements

### Requirement: One primary action and one scope choice per screen
Each screen SHALL present at most one primary action and at most one scope control for the same
decision. On the getting-started screen the run button SHALL exist only in the bottom run bar; the
run step and the scope step SHALL be text without a second button or popup.

#### Scenario: First run from getting started
- **WHEN** the window opens before any run in Russian or English
- **THEN** exactly one "Run audit" button is visible, in the bottom bar, and the scope is chosen there only

#### Scenario: Before the first run the toolbar stays quiet
- **WHEN** no result exists yet
- **THEN** no batch-fix or export control occupies the toolbar with a permanent inline reason; unavailability is told by tooltip or info

### Requirement: Problems header is compact by default
After a run the Problems tab SHALL show verdict and severity cards, then one summary line with the
worst frame budget in words, the total fix gain, and a Details control. Context, budget bars, worst
viewpoints and gain details SHALL be folded by default and their open state remembered per project.

#### Scenario: First critical group visible at minimum size
- **WHEN** the window is set to 560×460, a run finished, and no header preference was stored yet
- **THEN** the first critical group is visible without scrolling, and the summary line names the worst budget

#### Scenario: Stored choice is respected
- **WHEN** the user expanded the details in a project and reopened the window there
- **THEN** the details are expanded as chosen, while another project follows its own stored choice

### Requirement: Info buttons explain settings without hover
Every setting or control whose explanation exists today only as a tooltip SHALL also have an ⓘ
button beside its short label on all eight tabs and in confirmation and preview dialogs. Activating
it SHALL toggle the explanation under the row, SHALL NOT change the value, and pressing again SHALL hide it.

#### Scenario: Budget explanation by keyboard
- **WHEN** the user tabs to the ⓘ of "Target headset" on the Budgets tab and presses Enter
- **THEN** the explanation appears under that row in the window language and the headset value is unchanged

#### Scenario: Errors stay visible
- **WHEN** budget edits are unsaved or a load correction is reported
- **THEN** the message stays visible in place and is not hidden behind an info button

### Requirement: Filters and row actions work from the keyboard with usable targets
Severity cards SHALL be real toggle buttons reachable by Tab, operable by Enter or Space, with a
visible count and hidden state in words. Row actions in the Problems list SHALL be at least 22 px
high, and the History A/B toggles SHALL carry accessible names.

#### Scenario: Toggle Info from the keyboard
- **WHEN** the user tabs to the Info card after a run and presses Space
- **THEN** Info groups appear or disappear exactly as by mouse click, and the choice persists

#### Scenario: Small targets are gone
- **WHEN** a group row shows Fix all and re-check
- **THEN** both controls are at least 22 px high at window widths 560 and wide

### Requirement: No label is clipped at minimum width, two tab rows are allowed
At 560 px wide, in Russian and English, no tab, card caption, run-bar or table-column label SHALL be
clipped; tabs MAY wrap to two rows instead of shrinking labels. Budget overview bars and the
threshold table SHALL share one label column width.

#### Scenario: Russian captions at minimum width
- **WHEN** the window is 560 wide in Russian after a run
- **THEN** every severity card caption, including the hidden state, reads in full

#### Scenario: English scope button at minimum width
- **WHEN** the window is 560 wide in English
- **THEN** the scope button and both run-bar actions read in full with no overlap

### Requirement: Budget actions stay reachable while scrolling
The Budgets tab SHALL keep its "Default", "Save" and unsaved-changes notice in a bar pinned at the
bottom of the tab content, reachable at 560×460 without scrolling; saving clears the notice.

#### Scenario: Save without scrolling
- **WHEN** the user edits a threshold at 560×460 and wants to save
- **THEN** Save and the unsaved notice are visible without scrolling, and after saving the notice is gone

### Requirement: Narrow history keeps every point value reachable
At widths below 640 the History point table SHALL NOT silently drop Info, triangles, draw calls or
texture memory values; each point SHALL show all of them in a two-line row or behind its info control.

#### Scenario: All values of a point at minimum width
- **WHEN** the window is 560 wide and a history point row is shown
- **THEN** its Info count, triangles, draw calls, texture memory and note are all readable in place or on expansion

### Requirement: Interface before/after evidence comes from one scene at a set geometry
Interface acceptance SHALL use before/after screenshots of the same test scene and data, taken at
explicitly set window sizes (minimum 560×460 and one wide size), for all eight tabs, the optimize
preview and a fix confirmation, in Russian and English and in both editor skins. A frame whose
visible build differs from the current tool version, or whose size is only inferred from image
pixels, SHALL NOT count as evidence.

#### Scenario: Evidence set is complete and comparable
- **WHEN** the change is handed over
- **THEN** a before set and an after set exist with identical scene, data and set sizes, all tabs and dialogs, both languages and both skins, and the after frames show the current version

#### Scenario: Light skin is evidenced
- **WHEN** the after set is reviewed
- **THEN** the main window in the light skin is present for both languages, not only the zone panel
