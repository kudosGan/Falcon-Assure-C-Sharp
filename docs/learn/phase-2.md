# Phase 2: frameworks, systems, assessments, evidence, dashboard

**Catalogues** (`Catalog.cs`). NIST files are downloaded from the official OSCAL repository, cached in
`.devdata/oscal`, and imported by the database owner. No control text is typed by hand.

**Shared and private frameworks.** A framework without an organization is visible to all; an imported or
hand-written one belongs to its organization.

**Assessments** (`Compliance.cs`). A system gets one per control in its baseline. Marking one compliant needs
evidence; removing the last evidence reopens it.

**Uploads** (`Files.cs`). Type and size are checked, the content must match the extension, files are stored
under a random name and only ever downloaded, never run.

**Workflow.** A system moves scope, assess, review, authorize. The API lists what blocks the next step.

Check it: `WorkflowTests.cs`.
