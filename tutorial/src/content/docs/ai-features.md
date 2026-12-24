---
title: AI features
description: What the AI does, where data goes and how you stay in control.
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

AI output is a draft. It is saved to your records only when a person accepts it, and it never sets a control's compliance status.

## Providers

An Org Admin chooses one in **Settings** > **Organization** > **AI provider**.

| Choice | Where data goes |
|---|---|
| **Claude API (Anthropic)** | To Anthropic. Needs `ANTHROPIC_API_KEY` set on the server |
| **Ollama (this machine)** | To the Ollama server configured for the installation (by default on the same machine) |
| **Mock (no model)** | Nowhere |

If Claude is chosen and no API key is set, the **mock** is used. Its output starts with `[Mock AI: no model was called]`. It is placeholder text for trying the screens, not analysis.

Check **Assistant** before you rely on a draft: the line **Your data goes to** shows the destination, model and **Tokens this month**.

![Assistant page using the mock provider](/screenshots/assistant.png)

## What you can draft

| Button | Where | **Accept and save** / **Mark as reviewed** |
|---|---|---|
| **AI draft statement** | Control, **Assessment** tab | Saves the statement, marked as AI-started; the control returns to **Draft** |
| **AI review** | Control, **Evidence** tab | Records that you reviewed it; changes nothing else |
| **AI gap analysis** | System page | Creates a remediation plan with tasks |
| **AI risk suggestions** | System page | Adds risks |
| **AI draft from these controls** | **Policies** > **New policy** | Creates a draft policy |
| **Suggest** (**AI mapping suggestions**) | **Frameworks** > **Mappings** | Adds mappings |

Every draft box shows the provider and model. You can edit the text first (most drafts are JSON; keep it valid). **Discard** rejects it. Saving also needs your role's permission for that kind of record.

**AI review** can read text from PDF, DOCX, TXT, MD and CSV files, not from images or XLSX files.

## Ask your compliance data

1. Open **Assistant**.
2. Type a **Question** and select **Ask**.
3. Check the **Sources** under the **AI answer**.

It searches your organization's records that your role may read. The search matches shared words rather than meaning, so use the terms in your records. A real model can still be wrong: check the sources.

## Draft history

**Draft history** lists past requests with provider, prompt version and outcome. **Open** reopens an undecided draft. You see your own; the Org Admin sees all.

## Turn AI off or limit it

In **Settings** > **Organization**, untick **AI features enabled**, or set **Monthly AI token limit**. Requests are refused when AI is off or the limit is reached.
