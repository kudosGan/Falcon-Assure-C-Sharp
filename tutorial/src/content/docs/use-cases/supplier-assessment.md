---
title: Prepare a supplier assessment
description: Find the gaps, plan the remediation and export a System Security Plan.
sidebar:
  order: 2
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

:::note[CPCSC]
For a CPCSC Level 1 checklist, use the **CPCSC readiness** page ([open it](http://localhost:5273/app/readiness) in a local installation) and follow [Work through a CPCSC Level 1 checklist](/use-cases/cpcsc-readiness/). For Level 2, [add the Canadian catalogues](/use-cases/move-framework/#add-the-canadian-catalogues) and create a system with **ITSP.10.171** and the **CPCSC Level 2** baseline. No Level 3 list is included. To assess against another framework, [import it](/use-cases/move-framework/#1-import-the-target-framework) from the official publication. The steps below work with any framework. Finishing them is not a certification.
:::

## 1. Assess the current state

1. [Create a system](/use-cases/authorize-a-system/#1-create-and-scope-the-system) for the environment in scope, or open **Supplier Portal** in the demo.
2. [Assess its controls](/use-cases/authorize-a-system/#3-assess-each-control). Record what exists today.
3. Back on the system page, choose **Deficient** or **Incomplete** in the status list to see the gaps.

## 2. Draft a remediation plan

1. On the system page, select **AI gap analysis**.
2. Review the box **AI draft — review before saving**. The draft is shown as JSON text that you can edit: each task has a `control_id`, `title`, `priority` and `rationale`.
3. Select **Accept and save**, or **Discard**.
4. Open **Action plans** and select **Remediation plan - (system name)**.

Accepted tasks are assigned to the system owner and linked to their controls. They start today and are due in 30, 60 or 90 days for high, medium or low priority.

Without a configured AI model, the draft is a [labelled mock](/ai-features/#providers): generic tasks for at most 10 controls. Treat it as a placeholder.

## 3. Manage the plan

1. In the plan, select a task title, or **New task**.
2. Set **Title**, **Start date**, **Due date**, **Assignee** and **Status** (**To do**, **In progress**, **Done**).
3. Optional: **Sub-task of**, **Starts after**, **Linked control** (for plans tied to a system), **Linked risk**, **Resources**, **Milestone**.
4. Select **Save**.

![A plan with its timeline](/screenshots/plan.png)

## 4. Export

On the system page:

- **Security plan (SSP)**: the System Security Plan as a PDF.
- **Plan of action (CSV)**: each control that is not **Compliant** or **Not applicable**, with its linked tasks.

:::note
The CSV shows only tasks linked to a control. Tasks from an accepted gap analysis are linked; for a task you add by hand, choose **Linked control**. A control with no linked task shows as `not planned`.
:::
