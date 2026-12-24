# Decisions

| Decision | Why |
|---|---|
| .NET 10 and 10.x packages | Current LTS. The newest packages target .NET 11, which is not LTS |
| The first EF Core migration runs the contract's `schema.sql` unchanged | Same tables and row-level security as the Python edition; a test fails if the copy drifts |
| Migration history lives in schema `ef` | `schema.sql` grants the app role access to every table in `public` |
| App role name `falcon_app` | `schema.sql` grants to that name |
| "Falcon Assure" spelling | The Python edition, its UI and its contracts use it. The name is set by `PRODUCT_NAME` |
| Valkey in Docker Compose, Garnet for local development | Both speak the Redis protocol under permissive licences; current Redis images do not |
| `pixeltable-pgserver` for local PostgreSQL | This machine has no Docker; the Python edition does the same |
| No API documentation page yet, only `openapi.json` | The contract does not require it |

## To settle in Phase 1

- ASP.NET Core Identity expects its own tables, and the contract fixes the `users` table. The plan is
  Identity's user manager with a custom store over that table, with Argon2 as its password hasher.
