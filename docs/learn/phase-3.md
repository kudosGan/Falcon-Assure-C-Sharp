# Phase 3: risk, plans, exports

**Scores** (`RiskScoring.cs`). Likelihood times impact, before and after treatment. A deficient control raises
a risk automatically.

**Plans and tasks** (`Endpoints/Work.cs`). Tasks may depend on each other; a loop is refused.

**Exports** (`Documents.cs`). CSV cells that start like a formula are quoted so a spreadsheet will not run
them. PDFs use MigraDoc, pinned to 6.2.4 because 6.5 changed to the AGPL licence.

**Snapshots** record scores over time for the trend charts.
