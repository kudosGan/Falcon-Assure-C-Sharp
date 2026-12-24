# Deployment

The Docker files have not been run on the machine this was written on (no Docker). CI runs them on push.

1. Linux host with Docker. Copy `.env.example` to `.env`; set long random database passwords.
2. Set `DEMO_MODE=false`, `COOKIE_SECURE=true`, `APP_ORIGIN=https://your.domain`. Use
   `DEPLOYMENT_MODE=single` for one customer.
3. `docker compose up -d --build`. The first start downloads the NIST catalogues, so it needs internet access.
4. Put a TLS reverse proxy in front of port 5273. Keep 8100 and 5433 private. Remove the `mailpit` service.
5. Open the app and create the first organization.
6. Email: `SMTP_HOST` and `SMTP_PORT` work without sign-in or TLS only. Add both before using a public server.
7. Optional Canadian catalogues (read the licence note in [phase 5](learn/phase-5.md) first):
   `docker compose run --rm setup canada`
8. Backups: run `scripts/backup.sh` nightly, copy `backups/` off the machine, and test a restore monthly.
9. Tutorial: `npm --prefix tutorial run build`, then serve `tutorial/dist`.

A platform admin has no sign-up screen; add the user with the database owner account.
