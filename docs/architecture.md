# Architecture

    Browser -- React app (5273) -- /api proxy -- Falcon.Api (8100) -- PostgreSQL + pgvector (5433)
                                                     |                        |
                                     Falcon.Worker --+-- Redis protocol       +-- row-level security

## Folders

| Folder | What it holds |
|---|---|
| `backend/src/Falcon.Api` | HTTP endpoints |
| `backend/src/Falcon.Worker` | Background jobs |
| `backend/src/Falcon.Data` | Settings, database, business rules, AI, documents, importers |
| `backend/tests/Falcon.Tests` | xUnit tests |
| `contracts/` | Copied from the Python edition. Never edited here |
| `frontend/` | The React app, copied; only configuration changes |
| `tutorial/` | Astro Starlight guides |
| `scripts/`, `start.ps1` | Running without Docker |

## Start-up order

database -> `setup` (creates the app role, runs migrations) -> API and worker -> web server.

## Two database accounts

`falcon_owner` runs migrations. The API and worker connect as `falcon_app`, which is not a superuser,
cannot bypass row-level security and owns no tables. Every request sets `app.org_id`
inside its transaction, and the policies filter on it.

## Data model

The source of truth is `contracts/schema.sql`.

```mermaid
erDiagram
  organizations ||--o{ users : has
  organizations ||--o{ roles : has
  roles ||--o{ users : grants
  users ||--o{ sessions : opens
  frameworks ||--o{ controls : contains
  frameworks ||--o{ baselines : offers
  baselines }o--o{ controls : selects
  controls ||--o{ mappings : maps
  organizations ||--o{ systems : owns
  systems ||--o{ assessments : has
  controls ||--o{ assessments : assessed_by
  systems ||--o{ assessments : "inherited from"
  assessments ||--o{ evidence : proven_by
  assessments ||--o{ comments : has
  assessments ||--o{ assessment_history : records
  policies ||--o{ policy_versions : versions
  policies }o--o{ controls : addresses
  systems ||--o{ risks : carries
  assessments ||--o{ risks : raises
  systems ||--o{ plans : has
  plans ||--o{ tasks : contains
  risks ||--o{ tasks : treated_by
  organizations ||--o{ audit_log : records
  organizations ||--o{ snapshots : records
  organizations ||--o{ notifications : sends
  organizations ||--o{ report_templates : saves
  organizations ||--o{ ai_drafts : records
  organizations ||--o{ chunks : "searchable text"
```
