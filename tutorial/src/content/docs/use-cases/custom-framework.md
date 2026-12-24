---
title: Create your own framework
description: Add a framework and its controls by hand on the Frameworks page.
sidebar:
  order: 7
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

Use this for a set of controls of your own, such as internal rules. If you already have them in a file, [import it](/use-cases/move-framework/#1-import-the-target-framework) instead. You need permission to create frameworks (Org Admin or Compliance Manager). Only your organization sees your framework.

## 1. Create the framework

1. Open **Frameworks** and select **New framework**.
2. Fill in **Name**, **Short key** and **Version**. **Source publication** is optional.
3. Select **Create**. The new framework is selected in the list.

## 2. Add controls

1. Make sure your framework is chosen in the **Framework** list.
2. Select **Add control**.
3. Fill in **Control ID** and **Title**. **Family** and **Control statement** are optional.
4. Select **Add control**.

The form closes after each control. Repeat from step 2 for the next one. A control ID can be used only once in a framework.

**Add control** appears only for your organization's own frameworks, including imported ones. You cannot add controls to the built-in frameworks. There is no button to edit or remove a single control, so check before you add it.

## 3. Use it for a system

A framework created by hand has no baselines, so you pick the controls yourself.

1. Open **Systems**, select **New system**, choose your framework, fill in **Name** and select **Create**.
2. On the system page, select **Select controls**.
3. Type the IDs in **Or control IDs (comma separated)**, then select **Add controls**.

Controls you add to the framework later are not added to existing systems automatically. Select them the same way.

## Delete a framework

Choose it in the **Framework** list, select **Delete** and confirm. A framework that a system or policy still uses cannot be deleted.
