---
title: Getting started
description: Start Falcon Assure, sign in and find your way around.
---

Falcon Assure keeps your frameworks, systems, assessments, evidence, risks and action plans in one place.

## Open the application

These guides use the addresses of an installation on your own machine. On Windows without Docker, run this in the project folder:

```
powershell -ExecutionPolicy Bypass -File start.ps1
```

1. Open `http://localhost:5273/`. This is the landing page.
2. Select **Falcon Application** to sign in, or **See the product** to read about the main use cases first.

## Sign in to the demo

The demo is there when the installation runs in demo mode.

1. Open `http://localhost:5273/product`.
2. Select **Try the demo**. The **Email** and **Password** fields are filled in for you.
3. Select **Sign in**.

![Sign-in page with the demo accounts](/screenshots/sign-in.png)

| Email | Role | Guide |
|---|---|---|
| `admin@northwind.example` | Org Admin | [Org Admin](/roles/org-admin/) |
| `manager@northwind.example` | Compliance Manager | [Compliance Manager](/roles/compliance-manager/) |
| `owner@northwind.example` | Control Owner | [Control Owner](/roles/control-owner/) |
| `auditor@northwind.example` | Auditor | [Auditor](/roles/auditor/) |

You can also select **Login** at the top of any public page and type an account yourself. The password for all four is `Demo-Falcon-2026!`. A yellow banner, **Demo data — fictional organization**, shows that you are in a demo organization.

## Create your own organization

1. Open `http://localhost:5273/app`.
2. Select **Create an organization**. This button appears only when sign-up is open (an installation set to a single organization closes it once that organization exists).
3. Fill in **Organization name**, **Your name**, **Email** and **Password (12 characters or more)**.
4. Select **Create**. You become the Org Admin.

## Find your way around

The menu on the left shows only what your role can read.

| Menu item | What it holds |
|---|---|
| **Dashboard** | Compliance posture now and over time |
| **Systems** | Systems, their controls and authorization workflow |
| **Frameworks** | Control catalogs and mappings between them |
| **CPCSC readiness** | CPCSC level facts and your Level 1 checklists |
| **Policies** | Policies you can apply to many systems |
| **Risk** | Risk register and charts |
| **Action plans** | Plans, tasks and a timeline |
| **Assistant** | AI questions and draft history |
| **Reports** | Table exports and saved report templates |
| **Users** | Accounts and access |
| **Settings** | Your account; organization settings, roles and audit log if permitted |

![Dashboard](/screenshots/dashboard.png)

On the **Dashboard**, **Compliant share of applicable controls** leaves out controls marked **Not applicable**. **Export PDF** downloads the dashboard. **Notifications**, at the top right, lists things that need your attention.

## Frameworks

Installed for you: NIST SP 800-53 Rev. 5 with the Low, Moderate, High and Privacy baselines, NIST SP 800-171 Rev. 3, NIST Cybersecurity Framework 2.0, and **CPCSC Level 1**.

ITSG-33, ITSP.10.033 and ITSP.10.171 are [added with one command](/use-cases/move-framework/#add-the-canadian-catalogues). You can also [import a framework](/use-cases/move-framework/#1-import-the-target-framework) or [create your own](/use-cases/custom-framework/).

On the **Frameworks** page, select a name in the **All frameworks** table, or choose it in the **Framework** list, to read its controls.

## Secure your account

Open **Settings**, then the **My account** tab.

- **Language**: English or Français. PDF and CSV exports stay in English.
- **Multi-factor authentication**: select **Set up MFA**, add the key shown to your authenticator app (there is no QR code), enter the **6-digit code** and select **Turn on**. At your next sign-in you enter a code and select **Verify**.
- **Change password**: fill in **Current password** and **New password (12 characters or more)**, then select **Change password**.

Five wrong passwords lock an account for 15 minutes. There is no "forgot password" link.

To leave, select **Sign out** under your name.

The **Falcon Assure Academy** link under the menu opens these guides. In the Academy, **Falcon Application** takes you back.
