# Research findings

Status: v1.0 — 2026-12-09. Input to PRODUCT_DESIGN.md, INFORMATION_ARCHITECTURE.md and DESIGN_SYSTEM.md.

## How this research was done (and its limits)

- **Sources reviewed:** the eight public sources named in the brief (below). Live retrieval of the pages was
  requested from this session but the fetch tool was **not granted permission during the session**, so the
  findings below come from **publicly documented knowledge of these programmes and standards** (official
  programme descriptions, published design-system guidance, and the WCAG 2.2 normative text). Items marked
  **[verify]** depend on the current wording of a live page and should be re-checked before they are quoted
  to the evaluation panel.
- **No proprietary or classified interface was inspected.** Nothing here describes the actual screens of
  GCSS-Army, Navy ERP or SAP Defense & Security; only what the programmes publish about themselves.
- No other product's visual identity was copied. The Command Ledger identity (DESIGN_SYSTEM.md) is original.

| # | Source | Link |
|---|---|---|
| S1 | GCSS-Army programme site | https://gcss.army.mil/ |
| S2 | GCSS-Army Common Core training | https://gcss.army.mil/Training/CommonCore |
| S3 | GCSS-Army Graphic Training Aids | https://gcss.army.mil/Training/GTA |
| S4 | US Navy ERP programme | https://www.secnav.navy.mil/rda/Pages/Programs/ERP.aspx |
| S5 | SAP S/4HANA Defense & Security overview | https://learning.sap.com/courses/sap-s-4hana-defense-security-overview/explaining-erp-for-defense |
| S6 | GOV.UK Service Manual / Design System | https://www.gov.uk/service-manual , https://design-system.service.gov.uk/ |
| S7 | US Web Design System (USWDS) | https://designsystem.digital.gov/ |
| S8 | W3C Web Accessibility Initiative, WCAG 2.2 | https://www.w3.org/WAI/ , https://www.w3.org/WAI/WCAG22/quickref/ |

## 1. Defence logistics programmes (S1–S5)

### Observed patterns

| Pattern | Evidence | Strength | Weakness / risk |
|---|---|---|---|
| **Role-based training and job aids.** GCSS-Army publishes role-specific courses and short, task-by-task Graphic Training Aids (GTAs) for supply, property-book and maintenance users. | S2, S3 [verify current list] | Users learn *tasks* ("issue to a hand receipt holder"), not modules. | Heavy reliance on training material signals that the screens alone were not self-explanatory. |
| **Property accountability concepts:** property book, hand receipt / sub-hand receipt, responsible officer, custody chains. | S1–S3 | Separates *who is accountable* from *who physically holds* an item. | ERP vocabulary is opaque to new users. |
| **Integrated supply + maintenance + finance** in one ERP; maintenance status feeds readiness. | S1, S4, S5 | One record of truth; equipment condition visible next to stock. | Broad ERP scope → deep menus and transaction codes; long learning curve. |
| **Organizational hierarchy / force structure** drives scope of data and authority (units, sub-units, plants/storage locations in SAP terms). | S5 | Data and permissions follow the chain of command. | Users must always know *which unit they are acting for*; ERPs often hide this in a header field. |
| **Workflow and approvals** for controlled transactions (segregation of duties). | S4, S5 | Maker–checker reduces fraud and error. | Approval inboxes in generic ERPs rarely show *what* is being approved without drilling in. |
| **Auditability and data integrity** as programme goals (auditable financial and property records). | S4 | Every change attributable. | Audit views are usually technical (table/field), unreadable for operators. |

### What we adopt

1. **Task-first navigation and wording** (from GTA practice): "Receive stock", "Issue equipment", "Return
   equipment" instead of "Create transaction document".
2. **Separate accountability facets on screen** — owned by / kept at / custodian / given to — mirroring the
   property-book vs hand-receipt distinction already present in the backend's holding facets.
3. **Working-unit context always visible** in the top bar and one click to change.
4. **Approval detail on the same screen as the decision** (items, quantities, requester, unit), plus an
   explicit explanation when the user may not decide (own request / not eligible).
5. **Readable audit trail**: changes shown as "field: old → new" with who/when.

### What we avoid

- Transaction codes, module-named menus and generic "document" vocabulary.
- Dense, multi-tab ERP forms for everyday tasks; deep drill-down to see what an approval contains.
- Relying on training material to compensate for unclear screens.

## 2. Public-sector design systems (S6, S7)

| Guidance | Source | How it influences the product |
|---|---|---|
| Plain language; write for the user's task, not the organisation's structure. | S6 | All labels and messages in Strings.en.json are task words; codes are translated (e.g. `POSTED` → "Recorded"). |
| **Check answers** before submitting a consequential transaction. | S6 (Check answers pattern) | Every stock workflow has a *Check and confirm* step listing every fact and the consequence. |
| **Confirmation page** with a reference number after completion. | S6 | The *Recorded* step shows the record number and its real status ("Waiting for approval" vs "Recorded"). |
| **Error summary** at the top + error next to the field; say what went wrong and how to fix it. | S6 (Error summary, error message) | Workflow problem summary + per-line errors; API errors rendered as what/why/what next. |
| Designing for users with **low digital skills / assisted digital**. | S6 | Large targets (36–44 px), one primary action per region, no hover-only actions, recognition over recall. |
| **Data tables**: clear headers, row rules, right-aligned figures, avoid heavy borders. | S7 | DataGrid style: horizontal rules only, quiet header band, tabular figures. |
| **Alerts** with icon + heading + body, colour plus text. | S7 | MessageBar component (info / success / warning / error) with icon and words. |
| **Step indicator** for multi-step processes. | S7 | Three-step indicator in every workflow (Enter → Check → Recorded). |
| **Design tokens** (spacing units, type scale, colour roles). | S7 | Token dictionary (Tokens.xaml, Palette.*.xaml) — 4-px spacing grid, role-named colours. |

Avoided: copying GOV.UK or USWDS visual identity (fonts, colours, crown/flag motifs). Only patterns are reused.

## 3. Accessibility (S8 — WCAG 2.2, applied to a desktop app)

| Criterion | Requirement | Implementation |
|---|---|---|
| 1.4.1 Use of colour | Colour is never the only carrier of meaning. | Status badges always show icon + word; legend in charts uses words. |
| 1.4.3 / 1.4.11 Contrast | ≥ 4.5:1 text, ≥ 3:1 UI components and focus indicators. | Palette chosen for contrast (DESIGN_SYSTEM.md §2); brass is used for rules and focus, not body text. |
| 1.4.4 Resize text | Text can be enlarged. | Text size preference 100 % / 115 % / 130 %; every font size is a dynamic resource. |
| 2.1.1 Keyboard | All functions by keyboard. | Tab order, Enter/Esc in dialogs, keyboard shortcuts for the everyday tasks. |
| 2.4.7 Focus visible | Visible focus. | 2-px brass focus ring offset around every focusable control. |
| 2.5.8 Target size (minimum) | ≥ 24×24 CSS px. | Controls 36–44 px high; icon buttons 36×36. |
| 3.2.3 Consistent navigation | Same navigation in the same order. | One command rail, fixed group order; unauthorised items hidden consistently. |
| 3.3.1 / 3.3.3 Error identification and suggestion | Errors identified in text with a suggestion. | Field errors + summary; API errors include "what to do next". |
| 3.3.4 Error prevention (legal, financial, data) | Reversible, checked or confirmed. | Review-and-confirm step; confirmations for approvals, rejections, cancellations, role changes; typed confirmation for restore. |
| 4.1.2 Name, role, value | Accessible names. | Icon-and-text buttons carry `AutomationProperties.Name`; verified with UI Automation during visual QA. |

## 4. Summary of influence

The research shaped five product decisions (details in PRODUCT_DESIGN.md): task-oriented navigation in
seven groups; an always-visible working unit; enter → check → recorded workflows with idempotent submission;
approval decisions taken on a screen that shows the full submitted record; and a restrained, high-contrast
visual system whose military character comes from structure and typography, not imagery.
