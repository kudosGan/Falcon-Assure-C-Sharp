---
title: Reuse shared controls and policies
description: Assess a shared service or a policy once and apply it to many systems.
sidebar:
  order: 5
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

## Shared services

### Set up the service

1. [Create a system](/use-cases/authorize-a-system/#1-create-and-scope-the-system) and tick **Shared service other systems can inherit from**. For an existing system, use **Edit**.
2. Assess its controls.

The demo already has **Corporate Identity Service**.

### Inherit from it

1. Open an ordinary system (not a shared service).
2. Next to **Inherit controls from:**, select the service.
3. A message shows how many controls were inherited.

Only controls that both systems have are inherited. Status, maturity, statement and review state come from the service, and later changes there flow to the inheriting systems. Inherited controls cannot be edited on the inheriting system; the **Inheritance** tab links to the service.

A shared service that others inherit from cannot be deleted.

## Policies

![Policies page](/screenshots/policies.png)

### Write a policy

1. Open **Policies** and select **New policy**.
2. Under **Controls this policy addresses**, search (for example `AC-2`) and select controls. Choose the framework to search first.
3. Fill in **Name**, **Owner**, **Next review date** and **Policy text**, then select **Save**.

**AI draft from these controls** drafts a policy from the selected controls. **Accept and save** creates it as a draft policy.

### Publish and apply

1. Select **Edit**.
2. Set **Status** to **Published**, choose an **Assessment result** and **Maturity**, then select **Save**.
3. Select **Apply to systems**. The button is disabled until the policy is published.

Applying sets the assessment result and maturity on every matching control in the systems you can see. Empty statements are filled with a reference to the policy. Inherited controls follow their shared service instead. The message counts only the controls updated directly.

:::caution
Applying overwrites the current status and maturity of those controls and sets them back to **Draft** for review. A policy applied as **Compliant** does not add evidence.
:::

Changing **Policy text** creates a new version. An overdue review date is shown in red.
