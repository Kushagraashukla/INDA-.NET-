# Implementation status — desktop client

Status: 2026-12-09. Branch: `main` (uncommitted; nothing committed or pushed).

## 1. What exists

| Area | Location |
|---|---|
| WPF client (net10.0-windows, MVVM with CommunityToolkit.Mvvm, Generic Host) | `src/Inventory.Desktop/` |
| Client tests (unit, view model, localization, contract tests against the real API) | `tests/Inventory.Desktop.Tests/` |
| Architecture rule: the client references **no** backend project and no database/server package | `tests/Inventory.UnitTests/Architecture/ProjectReferenceRulesTests.cs` |
| Demonstration data (fictitious, via the API only) | `tools/demo/Seed-DemoData.ps1` |
| Design documents | `docs/design/*.md` |
| Screenshots of the running application (1366 × 768, demo data) | `docs/design/screenshots/` |

Packages added (central versions): `CommunityToolkit.Mvvm 8.4.2` (source-generated MVVM, no reflection) and
`Microsoft.Extensions.Hosting 10.0.15` (DI, configuration, logging — same stack as the API). Vulnerability
audit: none found. No backend source file was changed; the solution file and the architecture test were
extended to include the two new projects.

## 2. Screens and their API connection

All screens listed in PRODUCT_DESIGN.md §4 are implemented and read/write **only through the API**. Verified
live against a demonstration database: sign-in, setup state, offline state, workspace (three roles), current
stock with holding facets, receive (entered, reviewed and recorded → "Waiting for approval"), issue, replace,
all records, record detail, approvals (queue, detail, eligibility, confirmation dialog), items that need
checking, defects and repairs, reports, audit records, user accounts, roles and permissions, organization,
backup and restore, preferences (Hindi, dark, large text).

## 3. Build and tests

`./build.ps1` (restore, build, all tests) — **succeeded**: 457 tests, 0 failed, 0 skipped
(417 existing backend tests + 37 desktop tests + 3 new architecture test cases). Warnings are errors; 0 warnings.

Desktop tests cover: Bearer and Idempotency-Key headers; problem-details parsing and error-kind mapping; 401
session expiry (and no expiry on a failed sign-in); network failure; list query building; capability probing
(403 = not allowed, 5xx is an error, never a permission); unit ordering; review validation (missing fields,
future time); receipt submit outcome; failed submit keeps review open and the retry reuses the draft and key;
refused action explained with the unit; maker is told another approver must decide; eligible checker can
decide and rejection requires a reason; unknown workspace figures shown as "—"; navigation falls back for
unavailable pages; status tones; error messages without technical detail; plain-language differences; audit
change formatting; English/Hindi key parity, placeholder parity and every used key present; language switch.
**Contract tests** host the real API over a real SQLite file and run: first-time setup, sign-in, mandatory
password change, capability discovery, a receipt through the Receive view model, the maker–checker refusal
(`apr.maker_checker`), approval through the Approvals view model, and the resulting stock position.

## 4. Visual QA (real application, 1366 × 768)

Defects found on screen and fixed: all pre-sign-in panels rendering at once (binding source); clipped toolbar
buttons and truncated columns on Current stock / All records / Items that need checking / Reports / Issue /
Return; Approve/Reject bar not appearing (change notification); duplicated success messages; success messages
in the information colour; empty message bars reserving space; English-only date placeholder; repeated
breadcrumb on the workspace; icon-and-text buttons without accessible names (found via UI Automation; 19 fixed);
language files compiled as satellite resources (found by tests). Also added from QA: "With people" quantity on
Current stock (issued items stay "in store" in the backend's presence model) and custodian appointment titles.

Known visual limitations: at "Extra large" text some table headers truncate at 1366 px; record numbers use
the full width of their column; the report list repeats its group label on each row.

## 5. Unsupported features (API gaps, not faked)

See API_UI_MAPPING.md §4: G-01 own permissions, G-02 user names for non-administrators, G-03 serial lookup by
id, G-04 teams, G-05 outstanding return quantity, G-06 inspection types/templates/schedules ("upcoming
inspections"), G-07 approval step history, G-08 discrepancy/case detail, G-09 notifications.

Client features not yet built although the API supports them: editing lines of a draft; reversals;
accounting periods; approval rules; inspections (recording); stock-check recording (start, counts,
complete); personnel and catalogue maintenance screens; item authorizations; terms editing; ledger rebuild.
No offline entry or synchronisation (by design; would need the architecture in §7 first).

## 6. Remaining business decisions (not decided by the client)

| ID | Decision needed | Why it matters |
|---|---|---|
| B-01 | ADR-14 / OQ-16: confirm **option A (WPF → local API)** as the approved integration (the brief instructs it; the ADR is still "Pending"). | Update ARCHITECTURE_DECISIONS.md. |
| B-02 | Who are the checkers: grant the seeded **`APPROVER`** role, or change the approval rules to name operational roles/appointments? | Users with only `apr.decide` are not eligible under the seeded rules. |
| B-03 | May storekeepers **register new serial numbers and lots during a receipt**? The API requires `inv.catalogue.manage` (installation-wide) for that. | Otherwise receipts of new serialized items need an administrator first. |
| B-04 | Should approvers see the submitted record? `APPROVER` alone cannot read document lines (needs `inv.stock.view`). | Approving without seeing items is unsafe; the demo grants a viewer role too. |
| B-05 | Approve G-01/G-02 API additions (`GET /api/session/me`, maker names). | Removes probing and "Another user (#ref)". |
| B-06 | Hindi wording review by an official translator; whether reports need Hindi output (OQ-17). | Current Hindi is a careful working translation; reports are English only. |
| B-07 | Teams on issue (G-04), outstanding quantities (G-05), inspection schedules (G-06). | Needed for complete issue/return/maintenance journeys. |

## 7. If offline manual entry is ever required

Not implemented. It would need: a local queue with client-generated idempotency keys; replay in order after
reconnection; server-side duplicate detection by key; conflict handling when stock changed meanwhile (the API's
posting validation already rejects impossible postings — the client must show each rejected queued entry for
correction); and a decision on whether queued entries may be back-dated beyond `BACKDATE_MAX_DAYS`.

## 8. Running it

```powershell
# API on a separate demonstration database (Development may create it)
$env:Database__Path = 'E:\DevTemp\inventory-demo\inventory.db'
dotnet run --project src\Inventory.Api
# first time only: load fictitious demonstration data through the API
.\tools\demo\Seed-DemoData.ps1 -DataFolder 'E:\DevTemp\inventory-demo'
# client
dotnet run --project src\Inventory.Desktop
```

Demo accounts (demonstration passwords): `store.clerk` / `Demo-Clerk-2026`, `qm.officer` / `Demo-QM-2026`,
`co.viewer` / `Demo-View-2026`, `admin` / `Demo-Admin-2026`.
