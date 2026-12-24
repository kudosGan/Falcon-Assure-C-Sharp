# Contract changelog

## 0.2.0 (2026-12-23)
- `GET /api/readiness`: CPCSC level facts and a five-step checklist per Level 1 system.
- `POST /api/frameworks` and `POST /api/frameworks/{framework_id}/controls`: custom frameworks by hand.
- `POST /api/billing/webhook`: a signed Stripe event moves the organization to the pro plan.
- `GET /api/frameworks` lists the CPCSC Level 1 checklist last.
- `GET /api/frameworks/{framework_id}/controls.csv`: every control of a framework as CSV (audited).
- NIST SP 800-171 Rev. 3 and CSF 2.0 are imported with NIST 800-53; the ITSP.10.033-01 Medium profile is a baseline.
- Optional import of ITSG-33, ITSP.10.033 and ITSP.10.171 (`python -m app.canada`); no API or schema change.
- CORS for the configured application origin, so the web app can call the API on another address.
- Browser tests `guides.spec.ts` follow the user guides.
- Test run: backend 34, contract 9, browser 6 flows + 10 guide walkthroughs, frontend 3; all passed.

## 0.1.0 (2026-12-23)
First contract: OpenAPI description, SQL schema with row-level security, business rules, API contract tests,
Playwright flows with a configurable base URL, and demo data.
