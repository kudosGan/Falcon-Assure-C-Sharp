---
title: Compliance Manager
description: Run assessments, approvals, risks, plans and policies.
sidebar:
  order: 2
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

Demo account: `manager@northwind.example`.

| Area | Access |
|---|---|
| Frameworks, systems, assessments, evidence, policies, risks, plans, reports, AI | Read, create, edit, delete |
| Users, organization settings, audit log | Read only |

## Typical work

- Create systems and move them through [authorization](/use-cases/authorize-a-system/).
- **Approve** or **Return** submitted controls. You cannot approve a control you own unless the Org Admin turns that rule off.
- [Import frameworks and mappings](/use-cases/move-framework/), or [create your own framework](/use-cases/custom-framework/).
- [Start a CPCSC Level 1 checklist](/use-cases/cpcsc-readiness/).
- Keep the [risk register](/use-cases/manage-risk/) and action plans.
- Publish [policies](/use-cases/shared-controls-and-policies/) and apply them to systems.
- Export from **Reports**. To save a layout, choose a **Dataset**, give a **Name**, adjust **Fields (comma separated)** and optionally a filter, then select **Save template**.

## Limits

- You cannot add or change users or roles, or save organization settings. The **Organization** tab is visible, but saving has no effect.
- Attributes apply to you: you see a tagged system only if you hold all its attributes.
