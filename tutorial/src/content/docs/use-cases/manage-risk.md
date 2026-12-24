---
title: Manage risk
description: Register risks, treat them with action plans and follow the trend.
sidebar:
  order: 4
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

## 1. Register a risk

1. Open **Risk** and select **New risk**.
2. Enter a **Title**. **System** and **Owner** are optional; a risk without a system is organization-wide.
3. Set **Inherent likelihood** and **Inherent impact** (before treatment).
4. Set **Residual likelihood** and **Residual impact** (what remains).
5. Choose a **Status**: **Unaddressed**, **Accepted**, **Avoided** or **Mitigated**.
6. Add **Description** and **Treatment**, then select **Save**.

To change a risk, select its title in the **Risk register**.

A control newly marked **Deficient** raises a risk by itself, rated 3 by 3, or 4 by 4 for a **Priority control**. No second one is raised while that risk is **Unaddressed**.

## Scoring

Score = likelihood × impact, from 1 to 25.

| Score | Level |
|---|---|
| 1 to 4 | Low |
| 5 to 9 | Medium |
| 10 to 16 | High |
| 17 to 25 | Critical |

**Cumulative score** adds the residual scores of risks that are not **Avoided**, out of 25 per risk.

## 2. Treat it with an action plan

1. Open **Action plans** and select **New plan**.
2. Enter a **Name** (and optionally **System**, **Owner**, **Description**), then select **Create**.
3. Select **New task**, fill in **Title**, **Start date** and **Due date**, choose the risk under **Linked risk**, and select **Save**.

When a linked task is **Done**, the risk owner is notified to review the risk. The risk does not change by itself: edit its residual rating and status.

## 3. Follow the trend

![Risk page with heat map and charts](/screenshots/risk.png)

The **Risk** page shows **Heat map (residual)**, **Risks by level**, **Score, last 30 days**, **Count by level, last 30 days**, **Top 5 risks** and **Systems with deficient or unassessed controls**. Trends appear after a few days of activity; the demo history is fictional. Trends cover the whole organization, so a user who cannot see every system does not get them.

To export the register, open **Reports** and select **CSV** or **PDF** next to **risks**.

On a system page, **AI risk suggestions** drafts risks from weak controls. Nothing is saved until you select **Accept and save**.
