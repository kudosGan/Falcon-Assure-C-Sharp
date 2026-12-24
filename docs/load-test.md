# Load test (local, 2026-12-24)

Release build of the API on one PC (Ryzen 7 2700X, 8 cores, 16 GB, Windows), with PostgreSQL on the same machine.
The load generator ran there too. A real server will give different numbers.

    node scripts/loadtest.mjs http://127.0.0.1:8190     # demo data only: it adds comments

## Signed-in users, about 5 seconds between pages

| Users | Requests/s | Page p95 | Failed |
|---|---|---|---|
| 50 | 15 | 27 ms | 0 |
| 500 | 153 | 16 ms | 0 |
| 1000 | 308 | 25 ms (910 ms in a second run, just after a restart) | 0 |
| 2000 | 612 | 55 ms | 0 |
| 4000 | 573 | 12 s | 0 (overloaded) |

## No pauses (after the fix below)

| Concurrent | Requests/s | Page p95 | Failed |
|---|---|---|---|
| 10 | 1038 | 31 ms | 0 |
| 100 | 915 | 313 ms | 0 |
| 400 | 802 | 1.2 s | 0 |

## Found and fixed

With 100 or more concurrent page loads, some requests failed with error 500: the API could open 100 database
connections, all that PostgreSQL allows (error 53300). The pool is now 60 (`DB_POOL_SIZE`) and requests wait for
a free connection. At 200 concurrent, failures went from 17 to 0 and page p95 from 1.5 s to 0.6 s.

## Not covered

- Little data: 3 systems and 214 assessments in the organization used. Large organizations will be slower.
- Six shared sessions, not one per user. Sign-in itself was not load tested (it is limited to 20 a minute per
  address, and each password check uses 64 MB of memory by design).
- No file uploads, PDF reports or AI requests.
- One API process, no TLS, no reverse proxy, no network delay.
