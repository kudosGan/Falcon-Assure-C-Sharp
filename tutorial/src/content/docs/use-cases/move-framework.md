---
title: Move to another framework
description: Import a framework and mappings, carry over assessments and evidence, and list the gaps.
sidebar:
  order: 3
---

:::caution[Not available yet in the C# edition]
The C# edition is under construction, with no sign-in or data yet. This guide was written for the Python edition and has not been verified against this one. See [what works today](/getting-started/#what-works-today).
:::

Use this to move a system from one framework to another, for example from ITSG-33 to ITSP.10.033. Downloading these two catalogues is [not available yet in this edition](#add-the-canadian-catalogues), and **mappings between them are not included**. You supply the mapping file, from a source you are allowed to use. To type in a framework by hand, see [Create your own framework](/use-cases/custom-framework/).

## Add the Canadian catalogues

Downloading ITSG-33, ITSP.10.033 and ITSP.10.171 is not available yet in this edition, and there is no command for it. The details below describe the Python edition.

:::caution
Government of Canada text may be copied for non-commercial purposes. Using it in a paid product needs written permission first. See the [terms and conditions](https://www.canada.ca/en/transparency/terms.html).
:::

| Framework in the list | Controls | Baselines |
|---|---|---|
| **ITSG-33 Annex 3A (2015 profiles)** | 922 | **Profile 1 (PBMM)**, **Profile 3 (Secret MM)** |
| **ITSP.10.033 March 2026** | 1248 | **Medium impact (ITSP.10.033-01)** |
| **ITSP.10.171 October 2025** | 98 | **CPCSC Level 1**, **CPCSC Level 2** |

Counts include enhancements and withdrawn entries. **CPCSC Level 2** is all 98 requirements of ITSP.10.171: the program states 98 controls for Level 2, but check the official Level 2 documents when they are published. The import also adds the ITSP.10.171 requirement text to the Level 1 checklist. The text is in English.

No mappings between these catalogues are imported.

## Download a framework as CSV

On **Frameworks**, the **All frameworks** table lists every catalog with its version, control count, baselines and source. Select **Download CSV** in its row. The file has one row per control: `control_id`, `title`, `family`, `statement`, `guidance`, `parent_control_id`, `withdrawn`, `baselines`, `framework`, `version` and `source`. Downloads are recorded in the audit log.

**NIST SP 800-171 Rev. 3** and **NIST Cybersecurity Framework 2.0** are installed with NIST SP 800-53.

![Frameworks and controls](/screenshots/frameworks.png)

## 1. Import the target framework

Import the source framework the same way if it is not there yet.

1. Open **Frameworks** and select **Import framework**.
2. Fill in **Name**, **Short key**, **Version** and **Source publication**. **Source URL** is optional.
3. Choose a CSV or JSON **File** (UTF-8, up to 5 MB) and select **Import**.

Columns: `control_id`, `title`, `statement`, `family`, `guidance`, `parent_control_id`, `baselines`. Every row needs `control_id` and `title`. Separate several baseline names with `;`.

## 2. Import the mappings

1. Select **Mappings**.
2. Under **Import mappings**, choose **From**, **To** and a **File**, then select **Import**.
3. Read the result, "added, unknown". Unknown rows name a control ID that was not found.

Columns: `source_id`, `target_id`, `relation`, `source_note`. `relation` is `equivalent` or `related`.

**AI mapping suggestions** on the same panel can propose mappings. It reads at most 60 controls from each framework (narrow with **Family starts with (optional)**). Check every suggestion before **Accept and save**. The mock provider suggests none.

## 3. Move the system

1. Open the system that uses the source framework.
2. Under **Controls**, select **Move to framework**.
3. Set **Name of the new system** and **Target framework**, then select **Move**.
4. Read the summary of controls mapped, evidence files carried over and gaps. Expand **Gaps**, then select **Open the new system**.

A new system is created; the original is not changed. The new one starts at the **Scope** stage with all current (not withdrawn) controls of the target framework.

| Target control | What happens |
|---|---|
| Has an `equivalent` mapping | Status, maturity, statement and evidence are carried over |
| Has only `related` mappings | Statement and evidence are carried over; status stays **Incomplete** |
| Has no mapping | Listed as a gap |

Carried results are not approved, so review them in the new system. If no mapping connects the two, the move is refused and asks you to import a mapping file.

Note the gap list when you see it: it is shown right after the move. Afterwards, filter the new system by **Incomplete** (this also includes `related` controls).
