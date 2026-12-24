# Falcon Assure (C# edition)

> **Work in progress.** Phase 0 of 7: the foundations. There is no sign-in or data yet.

A second backend, in ASP.NET Core, for the same product as the Python edition. Both follow `contracts/`.

## Before you start

The folder path must not contain `#` (a folder called `... C#` breaks Vite's dev server, the front-end
tests and the tutorial build). Use a name such as `falcan-csharp`.

## Run it

With Docker (not tested yet):

    cp .env.example .env      # set the two database passwords
    docker compose up --build

On Windows without Docker (.NET 10, Node 24, Python 3.12+ for the bundled PostgreSQL):

    powershell -ExecutionPolicy Bypass -File start.ps1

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
    pytest contracts/api_tests -k health     # with API_BASE_URL=http://localhost:8100 and the API running

Stop the local database with `scripts/db.ps1 stop`.

More in [docs](docs/).
