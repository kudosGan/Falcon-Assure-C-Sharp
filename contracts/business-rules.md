# Business rules both backends must follow

## Tenancy
- Every record belongs to one organization. Another organization's record behaves as not found (404).
- Enforced in the API and by PostgreSQL row-level security (`schema.sql`). The application role is not a superuser and owns no tables.
- Composite foreign keys `(org_id, id)` stop cross-organization references.
- Platform admins see organization metadata only.

## Sign-in
- Argon2 password hashes, minimum 12 characters. Server-side sessions, HttpOnly cookie `fa_session`, header `X-CSRF-Token` on every change.
- 5 failed passwords or MFA codes lock the account for 15 minutes (423).
- A role may require MFA; until enrolled, only MFA setup and sign-out work. A required password reset blocks in the same way.

## Permissions
- read / create / edit / delete per feature: frameworks, systems, assessments, evidence, policies, risks, plans, reports, ai, users, settings, audit.
- Nobody can grant or manage more permissions than they hold.
- A system with attributes is visible only to users holding all of them (Org Admin sees all). This applies to lists, exports, search and AI retrieval.

## Assessments
- Status: incomplete, compliant, deficient, not_applicable. Maturity 0 to 5; difference = target - assessed.
- compliant and not_applicable need a statement. AI never changes status.
- Review: draft -> in_review -> approved. Approval needs assessments:create. With separation of duties the owner cannot approve.
- Changing status, maturity or statement returns the assessment to draft.
- Removing the last evidence from a compliant control makes it incomplete.
- A control that becomes deficient raises one open risk (3 x 3, or 4 x 4 if priority) and notifies the system owner.

## Authorization workflow
scope -> assess -> review -> authorize -> authorized
- scope needs a scope text, an owner and selected controls.
- assess needs no incomplete controls; review and authorize need every control approved (both gates configurable).

## Common services and policies
- A system inherits matching controls from a shared service; inherited assessments are read-only and follow the source.
- A published policy's status and maturity can be applied to every non-inherited assessment of its controls.

## Framework migration
- Uses imported mappings. `equivalent` carries status and maturity; other relations carry statement and evidence only.
- Target controls without a mapping are reported as gaps.

## Risk scoring
- score = likelihood x impact. Low 1-4, Medium 5-9, High 10-16, Critical 17-25.
- Cumulative score = sum of residual scores of risks that are not avoided; maximum = 25 x their number.
- A finished treatment task asks the risk owner to re-rate; it never closes the risk by itself.

## AI
- Every answer is a draft a person accepts, edits or discards. Provider, model, prompt version, user and outcome are logged.
- Uploaded text is sent as data, never as instructions. Retrieval is filtered by organization, permission and attributes first.
- Monthly token limit per organization; AI can be turned off.

## Audit
Append-only (database trigger and revoked privileges): sign-ins, denials, changes with before and after, exports, AI actions.

## Readiness (CPCSC Level 1)
- The built-in checklist holds control IDs and titles only, with a link to the official criteria.
- Steps are derived, never ticked by hand: scope (scope text and owner), assess (none incomplete), evidence (at least one compliant; each has evidence, a policy or an inherited result), plan (assessed, and each deficient control has a task), met (all compliant or not applicable).

## Custom frameworks
- Controls can be added only to the organization's own frameworks (shared: 403, another organization's: 404).

## Billing
- The webhook accepts only a valid Stripe signature no older than 300 seconds. Live keys are refused.
