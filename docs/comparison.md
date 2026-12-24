# Comparison with the Python edition

## Phase 0 (2026-12-23), Windows, no Docker

| Check | Result |
|---|---|
| xUnit | 11 passed |
| Contract API tests | `test_health` passed. The other 8 need later phases (2 failed, 6 errors) |
| Front-end Vitest | 3 passed, from a path without `#` |
| Tutorial build | Passed, 15 pages, from a path without `#` |
| Playwright flows | Not run: they need sign-in and data |
| `docker compose up` | Not tested: Docker is not installed |

### Problems met

- A `#` in the folder name breaks Vite's dev server, Vitest and the Astro build.
- Without `#` being fixed, the app is served from a watched build, so the browser needs a refresh.

### Differences observed

- Python's database is created by its dev script; here the first migration run creates it.
- Migration history is in schema `ef`; the Python edition uses Alembic's table.
- Worker: only a Redis heartbeat so far.
- OpenAPI: ASP.NET generates 3.1 with its own title and schema names; only health and config exist.

### To fix in the Python edition first

- The landing page has two buttons ("Falcon Application" and "See the product"); the prompt asks for one.
- `frontend/` has no `.dockerignore`, so a local `node_modules` would be copied into the image
  (added here; it is configuration only).

## Phases 1 to 7 (2026-12-24), Windows, no Docker

| Check | Result |
|---|---|
| xUnit | 55 passed |
| Contract API tests, unmodified | 9 of 9 passed |
| Playwright flows and guides, unmodified | 16 of 16 passed |
| Front-end Vitest and type check | 3 passed, from a path without `#` |
| Canadian import against the Python parsers | Same IDs and text: 922, 1248, 98 |
| Backup and restore (local) | Restored into a scratch database with equal row counts |
| Vulnerable packages (NuGet, npm) | None reported |
| `docker compose up` | Not tested: Docker is not installed |
| Real Claude, Ollama, Stripe and SMTP services | Not called: tests use fakes |

### Differences from the Python edition

- The front end has a header and footer that the Python edition does not (asked for in this project).
- PDF layout differs: MigraDoc here.
- Maintenance commands are `dotnet Falcon.Api.dll migrate | catalog | canada | seed | setup`.

### To fix in the Python edition too

- MFA secrets unencrypted, no Content-Security-Policy, SMTP without TLS (see the security review).
