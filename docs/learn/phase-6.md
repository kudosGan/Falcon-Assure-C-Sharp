# Phase 6: use cases and demo mode

**Demo data** (`Seed.cs`): two fictional organizations, one user per role. Only when `DEMO_MODE=true`, because
the password is published. Demo mode never sends email to a real server.

    DEMO_MODE=true dotnet run --project backend/src/Falcon.Api -- seed --reset

**Browser tests.** `contracts/e2e` is shared with the Python edition. `flows` follows the main use cases and
`guides` follows the tutorial steps.

**Worker** (`DailyWorker.cs`). Once a day it sends review reminders; Redis makes sure only one copy does.
`dotnet run --project backend/src/Falcon.Worker -- --once` runs the jobs now.
