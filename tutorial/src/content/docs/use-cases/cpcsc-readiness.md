---
title: Work through a CPCSC Level 1 checklist
description: Start a Level 1 checklist on the CPCSC readiness page and follow its five steps.
sidebar:
  order: 6
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

The **CPCSC readiness** page shows facts about the Canadian Program for Cyber Security Certification, for defence suppliers, and tracks a Level 1 checklist. Every role can open it.

:::note
The built-in checklist holds control IDs and titles. If the [Canadian catalogues](/use-cases/move-framework/#add-the-canadian-catalogues) are installed, each control also shows its ITSP.10.171 requirement text. Neither is the official assessment criteria: read those at the official link. Ticking all five steps in Falcon Assure is not a certification.
:::

![CPCSC readiness page](/screenshots/readiness.png)

## Level facts

The page shows these as they were retrieved from the Government of Canada on 2026-12-23. Check the page and its links for what applies now.

| Level | Controls | Assessment |
|---|---|---|
| **Level 1** | 13 | Annual cyber security self-assessment |
| **Level 2** | 98 | External assessment by an accredited certification body, plus an annual affirmation |
| **Level 3** | 130+ | Assessment by National Defence, plus an annual affirmation |

Under Level 3 the page adds: "The program overview says 130+. The Cyber Centre publication ITSP.10.038 gives 201. Confirm with the official Level 3 documents."

Below the levels, **Program overview** and **Official Level 1 criteria** open the Government of Canada pages in a new tab.

## Start a checklist

You need permission to create systems (Org Admin or Compliance Manager).

1. Open **CPCSC readiness**.
2. Select **Start a Level 1 checklist**.
3. Fill in **Name**. Choose an **Owner** and describe the **Scope** (both can be added later).
4. Select **Create**.

A new system opens with the 13 Level 1 controls, using the framework **CPCSC Level 1 ITSP.10.171**.

## Follow the five steps

Work on the controls in the system itself. To get back to it, open **CPCSC readiness** and select **Open controls and reports** on its card.

Each card shows the number of controls met and five steps. A tick marks a step that is done, a circle one that is still to do. The steps update from your records; you do not tick them yourself. A control counts as met when it is **Compliant** or **Not applicable**.

| Step on the card | Ticked when | How to do it |
|---|---|---|
| **Describe the scope and name an owner** | The system has both a scope and an owner | On the system page, select **Edit**, fill in **Scope** and **Owner**, then **Save** |
| **Assess every control** | No control is **Incomplete** | [Assess each control](/use-cases/authorize-a-system/#3-assess-each-control) |
| **Attach evidence, a policy or an inherited result to every compliant control** | At least one control is **Compliant**, and each compliant one has evidence, a policy or an inherited result | Upload a file on the **Evidence** tab, [apply a policy](/use-cases/shared-controls-and-policies/#publish-and-apply), or [inherit the control](/use-cases/shared-controls-and-policies/#inherit-from-it) |
| **Plan a task for every deficient control** | No control is **Incomplete**, and each **Deficient** control has a task linked to it | [Add a task](/use-cases/supplier-assessment/#3-manage-the-plan) and choose the control under **Linked control** |
| **Every control is compliant or not applicable** | All 13 controls are met | Close the gaps and update each control |

If no control is deficient, the planning step is ticked as soon as every control is assessed.

Applying a policy overwrites the status of matching controls in other systems too. Read the warning in [Publish and apply](/use-cases/shared-controls-and-policies/#publish-and-apply) first.

The checklist system works like any other: you can [move it through the authorization stages](/use-cases/authorize-a-system/) and download its reports. The five steps do not require submitting or approving controls.

## Coming from CMMC?

No CMMC framework or mapping is included. Import your CMMC framework and a mapping file from an approved source, then use **Move to framework** to reuse assessments and evidence. See [Move to another framework](/use-cases/move-framework/) and choose **CPCSC Level 1 ITSP.10.171** as the **Target framework**.
