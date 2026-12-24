# Phase 7: billing, backups, security review, deployment

**Billing** (`Endpoints/Billing.cs`). Stripe Checkout starts an upgrade. The webhook has no session, so it
trusts only Stripe's signature, no older than five minutes. Without keys, checkout answers 503.

**Backups.** `scripts/backup.sh` (Docker) and `scripts/backup.ps1` (local) save the database and uploads.

See [deployment](../deployment.md) and [security review](../security-review.md).
