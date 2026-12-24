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
| ASP.NET Core Identity's `UserManager` with a custom store, and Argon2id | The contract fixes the `users` table |
| Our own TOTP code, checked against the RFC 6238 vector | Identity's provider cannot use the contract's columns |
| PDFsharp/MigraDoc pinned to 6.2.4 (MIT) | 6.5 is AGPL-3.0, unsuitable for a commercial product. Do not upgrade without checking the licence |
| Direct reference to `System.Security.Cryptography.Pkcs` 10.x | The version PDFsharp 6.2 pulls in has known vulnerabilities |
| Other libraries: Konscious Argon2 (MIT), PdfPig (Apache-2.0), ExcelDataReader (MIT), AngleSharp (MIT), Anthropic SDK (Apache-2.0) | All allow commercial use |
| Claude is asked with server-side fallback on refusals | A declined request is retried by the API instead of failing |
| Daily jobs use a Redis claim | Two workers do not send the same reminder twice |
| Canadian catalogues are a separate command | Their text is licensed for non-commercial reproduction only |
