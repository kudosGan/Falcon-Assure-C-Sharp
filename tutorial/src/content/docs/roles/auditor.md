---
title: Auditor
description: Read everything, change nothing.
sidebar:
  order: 4
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

The Auditor role has read access to every area. Demo account: `auditor@northwind.example`.

## Review a system

1. Open **Systems** and select a system.
2. Select a control ID and read **Details**, **Assessment** (including **Comments** and **History**), **Inheritance** and **Evidence**.
3. Select an evidence file name to download it. Downloads are recorded in the audit log.
4. On the system page, download **Assessment report**, **Security plan (SSP)** or **Plan of action (CSV)**.

For a [CPCSC Level 1 checklist](/use-cases/cpcsc-readiness/), open **CPCSC readiness** to see its five steps, then select **Open controls and reports**.

## Review the organization

- **Reports**: export **systems**, **assessments**, **risks** and **tasks** as CSV or PDF, and run saved templates.
- **Users**: accounts and their access.
- **Settings** > **Audit log**: who did what and when.
- **Assistant**: see where AI data goes. You cannot ask questions.

## Limits

You cannot create, edit, approve, upload or delete compliance records. The **Organization** tab is visible, but saving has no effect. You can still change your own language, password and MFA under **My account**.

If the organization tags systems with attributes, you see a tagged system only if your account holds all its attributes. Ask the Org Admin to check this before an audit.
