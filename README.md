# Falcon Assure (C# edition)

A second backend, in ASP.NET Core, for the same product as the Python edition. Both follow `contracts/`.

## Before you start

The folder path must not contain `#` (a folder called `... C#` breaks Vite's dev server, the front-end
tests and the tutorial build). Use a name such as `falcan-csharp`.

## Run it

With Docker (not tested on the author's machine; CI runs it):

    cp .env.example .env      # set the two database passwords
    docker compose up --build

On Windows without Docker (.NET 10, Node 24, Python 3.12+ for the bundled PostgreSQL):

    powershell -ExecutionPolicy Bypass -File start.ps1

The first start downloads the NIST catalogues. For demo data, set `DEMO_MODE=true` in `.env`, start again,
and sign in as `admin@northwind.example` (or `manager@`, `owner@`, `auditor@`) with `Demo-Falcon-2026!`.
Otherwise create your organization on the sign-up page.

AI uses a built-in mock until you set `ANTHROPIC_API_KEY`, or choose Ollama in the organization settings.

| Open | Address |
|---|---|
| Application | http://localhost:5273 |
| API health | http://localhost:8100/api/health |
| OpenAPI description | http://localhost:8100/api/openapi.json |
| Tutorial | `npm --prefix tutorial ci; npm --prefix tutorial run dev`, then http://localhost:4421 |

## Tests

    powershell -ExecutionPolicy Bypass -File scripts/db.ps1     # or any PostgreSQL with pgvector on 5433
    dotnet test backend
    npm --prefix frontend test
    pytest contracts/api_tests               # with API_BASE_URL=http://localhost:8100 and the API running
    cd contracts/e2e; npm ci; npx playwright test flows guides   # APP_BASE_URL=http://localhost:5273, fresh demo

Stop the local database with `scripts/db.ps1 stop`.

## Backups

    powershell -ExecutionPolicy Bypass -File scripts/backup.ps1     # local
    sh scripts/backup.sh                                            # Docker

More in [docs](docs/): [deployment](docs/deployment.md), [security review](docs/security-review.md).
