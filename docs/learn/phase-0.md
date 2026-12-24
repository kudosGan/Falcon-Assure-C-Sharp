# Phase 0: foundations

**Three projects, one solution.** `Falcon.Api` answers HTTP, `Falcon.Worker` runs jobs, and
`Falcon.Data` holds what both need (settings and the database). The tests use all of it.

**Settings** (`AppSettings.cs`) come from environment variables, then `.env`. Docker sets variables;
on your machine the file is used. The names match the Python edition.

**Migrations.** `dotnet run --project backend/src/Falcon.Api -- migrate` first creates the limited
database role, then EF Core runs `0001_Initial`, which is plain SQL. EF records it in
`ef.migrations_history`, so running it again does nothing.

**Why two database roles.** Row-level security does not apply to a table's owner. So the app must
connect as someone who owns nothing. `DatabaseTests.cs` checks this.

**Health check.** `/api/health` runs `SELECT 1`. It returns 200 only if the database answers, else 503,
so Docker does not treat a broken API as ready.

**Minimal APIs** (`PublicEndpoints.cs`). Each route is a function; its parameters are supplied by
dependency injection. `JsonPropertyName` keeps the contract's `snake_case` names.

**Tests** create a fresh database, migrate it and drop it, which also proves migrations work on an
empty database.
