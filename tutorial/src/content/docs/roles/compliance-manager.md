---
title: Compliance Manager
description: Run assessments, approvals, risks, plans and policies.
sidebar:
  order: 2
---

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
- Export from **Reports**. To save a layout, choose a **Dataset**, give a **Name**, adjust **Fields (comma separated)** and, if you want a filter, set **Filter field** and **Filter contains**. Then select **Save template**. Your template appears under **Saved report templates** with **CSV** and **PDF** links.

## Limits

- You cannot add or change users or roles, or save organization settings. You can open the **Organization** tab, but its fields are greyed out: "You can view these settings but not change them."
- Attributes apply to you: you see a tagged system only if you hold all its attributes.
