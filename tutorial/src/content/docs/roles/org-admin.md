---
title: Org Admin
description: Manage users, roles, settings and the audit log.
sidebar:
  order: 1
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

The Org Admin can read, create, edit and delete in every area, and sees every system regardless of attributes. The person who creates an organization gets this role. Demo account: `admin@northwind.example`.

You can also [start a CPCSC Level 1 checklist](/use-cases/cpcsc-readiness/) and [create your own framework](/use-cases/custom-framework/).

## Add a user

![Users page](/screenshots/users.png)

1. Open **Users** and select **New user**.
2. Fill in **Name**, **Email**, **Role** and **Password (12 characters or more)**.
3. Select **Create**, then give the person the password yourself; no invitation is sent.

## Manage an account

Select a name on the **Users** page.

- **Unlock** (shown for a locked account), **Require password reset**, **Disable** or **Enable**.
- **Require password reset** blocks the person's work until they change their password in **Settings**.
- **Access control** tab: change **Role** and **Attributes (comma separated)**.
- **Task list** and **Recent activity** tabs.

You cannot disable yourself or change your own role.

## Limit who sees a system

Put attributes on a system (for example `secret, finance`). Other users see it only if their own attributes include **every** one of those.

## Roles

In **Settings** > **Roles**:

- Tick **Requires MFA** to make a role set up multi-factor authentication before doing anything else.
- To add a role, type a **New custom role name**, tick permissions and select **Create role**. To change a custom role, select **Edit** next to it, then **Save**. Built-in permissions are fixed. You cannot grant permissions you do not hold.

## Organization settings

In **Settings** > **Organization**, then **Save**:

| Field | Default |
|---|---|
| **Organization name** | |
| **AI provider** | |
| **Monthly AI token limit** | 500000 |
| **AI features enabled** | |
| **Review needs every control assessed** | On |
| **Authorization needs every control approved** | On |
| **Owners cannot approve their own controls** | On |

**Plan and billing** shows "Billing is not configured in this installation." unless Stripe test keys are set up. Live keys are not accepted.

## Audit log

**Settings** > **Audit log** lists who did what and when. Select **View** to see the values before and after. Entries cannot be edited or deleted.
