# Phase 1: organizations, sign-in, roles, isolation

**One request, one transaction.** `Ctx.cs` reads the session cookie, finds the user and organization, opens a
transaction and sets `app.org_id` inside it. PostgreSQL's row-level security then hides every other
organization's rows. The API also filters, so there are two independent walls.

**Looking a user up before we know the organization.** At sign-in there is no organization yet, so row-level
security would hide everything. The contract's `auth_find_user` and `auth_find_session` database functions
answer just that one question (`Tenant.cs`, `Lookups`).

**Passwords and MFA** (`Security.cs`). Argon2id hashes; one-time codes (TOTP) as in RFC 6238.

**Identity** (`Identity.cs`). ASP.NET Core Identity's `UserManager` handles lockout over our own `users` table.

**CSRF.** The cookie is HttpOnly. Every change also needs the `X-CSRF-Token` header, which another website
cannot read.

**Permissions** (`Organizations.cs`, the `Require` filter). A role lists actions per feature. A user's
attributes further limit which systems they see.

Check it: `IsolationTests.cs` and `SecurityTests.cs`.
