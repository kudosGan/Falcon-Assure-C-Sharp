# Security review (self-review, 2026-12-24)

This was done by the author of the code. It is not an independent review.

## Covered by tests
- Another organization cannot read, change or link records; search, exports and AI stay inside the organization.
- The database alone enforces isolation; the app account is unprivileged; the audit log is append-only.
- Every endpoint except health, config, the API description, sign-up, sign-in and the Stripe webhook refuses
  anonymous callers.
- CSRF, lockout (password and MFA codes), MFA enforcement, forced password reset.
- Roles and attributes; nobody can grant more than they hold.
- Upload type, size and file name; downloads are attachments; CSV formula injection.
- Stripe webhook signature and age.

## Checked once by hand
- No raw SQL built from input (no `SqlRaw` calls in `backend/src`).
- `dotnet list package --vulnerable --include-transitive` and `npm audit` (front end): nothing reported.

## Open before real customers
- Independent penetration test.
- MFA secrets are stored unencrypted in the database.
- Rate limits are per process and reset on restart.
- No antivirus scan of uploads.
- No self-service password reset by email.
- No Content-Security-Policy header.
- SMTP without authentication or TLS.
- A slow AI call holds a database connection for its duration.
