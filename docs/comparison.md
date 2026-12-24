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
