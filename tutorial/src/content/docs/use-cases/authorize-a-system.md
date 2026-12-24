---
title: Authorize a new system
description: Scope a system, select controls, assess, collect evidence, review and produce the report.
sidebar:
  order: 1
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

A system moves through five stages: **Scope**, **Assess**, **Review**, **Authorize**, **Authorized**.

You need two people: one to assess and another to approve. With the default settings, the owner of a control cannot approve it. In the demo, sign in as the Org Admin or Compliance Manager and make **Casey Owner (demo)** the system owner.

## 1. Create and scope the system

1. Open **Systems** and select **New system**.
2. Choose a **Framework**.
3. Fill in **Name**, **Owner**, **Baseline or profile** and **Scope**. **Description** is optional.
4. Leave **Attributes (comma separated)** empty unless you want to limit who sees the system (see [Org Admin](/roles/org-admin/#limit-who-sees-a-system)).
5. Select **Create**.

The baseline adds its controls. To add more, use **Select controls**, choose a **Baseline or profile** or type IDs in **Or control IDs (comma separated)**, then select **Add controls**.

![A system page with its workflow and controls](/screenshots/system.png)

## 2. Start the assessment

Select **Move to next stage**. The button stays disabled while the line **Before the next stage:** lists something: a missing scope, owner or controls.

## 3. Assess each control

1. Select a control ID, for example **AC-1**.
2. Read the **Details** tab, then open the **Assessment** tab.
3. Set **Status** (**Incomplete**, **Compliant**, **Deficient** or **Not applicable**), **Assessed maturity (0 to 5)** and **Implementation statement**. **Compliant** and **Not applicable** need a statement.
4. Select **Save**.
5. Open the **Evidence** tab, choose a file and select **Upload**. Allowed: PDF, PNG, JPG, DOCX, XLSX, TXT, MD and CSV, up to 10 MB.
6. Use **Next ›** to go to the next control.

![A control's Assessment tab](/screenshots/control.png)

- A control marked **Deficient** raises a risk automatically. See [Manage risk](/use-cases/manage-risk/).
- If you delete the last evidence of a **Compliant** control, it returns to **Incomplete**.

## 4. Submit and approve

1. On the **Assessment** tab, select **Submit for review**. An **Incomplete** control cannot be submitted.
2. A Compliance Manager or Org Admin who does not own the control opens it and selects **Approve**, or **Return** to send it back.

Changing the status, maturity or statement afterwards sets the control back to **Draft**, so it needs a new approval. [Inherited controls](/use-cases/shared-controls-and-policies/) are submitted and approved on the shared service.

## 5. Move to authorization

Select **Move to next stage** on the system page for each step.

| From | To | Required by default |
|---|---|---|
| Assess | Review | No control is **Incomplete** |
| Review | Authorize | Every control is **Approved** |
| Authorize | Authorized | Every control is **Approved** |

An Org Admin can change these rules in **Settings** > **Organization**. **Reopen assessment** returns an authorized system to **Assess**.

## 6. Produce the documents

At the top of the system page:

- **Assessment report**: PDF with the summary, control results and a signature table for the system owner, security assessor and authorizing official. Signing happens outside the application.
- **Security plan (SSP)**: PDF with every control, its text, status, responsible person and implementation.
- **Plan of action (CSV)**: controls that are not **Compliant** or **Not applicable**.

Reports for demo organizations are marked as demo data.
