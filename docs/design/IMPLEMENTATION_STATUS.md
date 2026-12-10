# Implementation status — desktop client

Status: 2026-12-10 (integration and functional-completion phase). Code on `main` (f35adae); these documents on `feature/desktop-integration-docs`.

## 1. What exists

| Area | Location |
|---|---|
| WPF client "Command Ledger" (net10.0-windows, MVVM with CommunityToolkit.Mvvm, Generic Host) | `src/Inventory.Desktop/` |
| Client tests (unit, view model, localization, contract tests against the real API) | `tests/Inventory.Desktop.Tests/` |
| Backend support for the client (read routes, requester names, serial registration on receipt) | `Application/Queries/DetailQueries.cs`, `Infrastructure/Persistence/DataAccess/DetailQueryData.cs`, `Api/Endpoints/ApiEndpoints.cs` |
| Architecture rule: the client references **no** backend project and no database/server package (ADR-14, accepted) | `tests/Inventory.UnitTests/Architecture/ProjectReferenceRulesTests.cs` |
| Demonstration data (fictitious, via the API only) | `tools/demo/Seed-DemoData.ps1` |
| Design documents and screenshots (1366 × 768, demo data) | `docs/design/` |

Packages (central versions): `CommunityToolkit.Mvvm 8.4.2`, `Microsoft.Extensions.Hosting 10.0.15`. No package
was added in this phase. `dotnet list package --vulnerable --include-transitive`: no vulnerable packages in any
project. **No database schema change and no migration.**

## 2. Decisions resolved in this phase

| ID | Decision | Outcome |
|---|---|---|
| B-01 | ADR-14 / OQ-16 | **Accepted: option A, WPF → local API only.** ARCHITECTURE_DECISIONS.md updated. |
| B-02 | Who are the checkers | `APPROVER` stays the default checker role in the seeded rules. Rules remain configurable (Approval rules screen); maker-checker and self-approval prevention unchanged in Application. |
| B-03 | Serials and lots during receipt | Allowed for a user with `trx.document.create` on the **receiving unit** (`receivingUnitId`), without `inv.catalogue.manage`. Serial uniqueness and tracking mode are still validated; item types and categories still need `inv.catalogue.manage`. |
| B-04 | Approver sees the submitted record | `apr.decide` on the scope unit grants **read-only** access to the document detail. No write permission is implied; the maker still cannot approve their own record. |
| B-05 | API additions | `GET /api/session/me`, `makerName` on documents/approvals, and the routes in API_UI_MAPPING.md §4. |

## 3. Screens and workflows

All screens read and write **only through the API**. The client shows or hides screens from the signed-in user's
grants (`/api/session/me`), but every action is still authorized by the API.

New or completed in this phase:

- **Shell.** Capabilities and the initial working unit come from `/api/session/me`; the user's display name is shown.
- **Receive.** Serial numbers and lots are registered for the receiving unit by a storekeeper.
- **Issue.** Issue to a team (team and responsible person).
- **Return / Replace.** The outstanding quantity per line comes from the API; fully returned lines are hidden.
- **Record detail.**
  - Draft line editing (add, remove, change quantity; saved with `PUT lines`).
  - Reversal of a posted record, with a reason; it creates a new draft.
  - Requester names are shown.
- **Waiting for approval.** Requester names and the approval steps with decisions and remarks.
- **Inspections (new).**
  - Due list, with overdue and due-soon marks.
  - Recorded list.
  - Record an inspection, from a schedule or ad hoc.
  - Checklist per item, with a mandatory-answer check.
  - Submit for approval.
- **Stock check (new).**
  - Start a stock check.
  - Count each line: book against counted, with the difference shown.
  - Complete the check; differences go to the existing discrepancy and reconciliation workflow ("Items that need checking").
- **Accounting periods (new).** Open the next period, close a period (confirmed), request re-opening.
- **Approval rules (new).**
  - List of rules, with ended rules optional.
  - Create a rule with up to two role steps, or a rule saying no approval is needed (confirmed).
- **Personnel.** Register a person and post them to the working unit.
- **Item catalogue.** Add a category and an item type (catalogue managers only).
- **Preferences.** The Hindi option carries a visible note that the translation is a working translation awaiting official review.

## 4. Build and tests

`./build.ps1` (restore, build, all tests): **succeeded**, 0 warnings, 0 errors. **470 tests: 470 passed, 0 failed, 0 skipped.**
The tests run in three projects: UnitTests (incl. architecture), IntegrationTests (real SQLite files) and Desktop.Tests.

Added in this phase:

- **Integration tests (`DesktopSupportEndpointsTests`, 5).**
  - `/me` returns only the caller's own grants; anonymous → 401.
  - An approver reads the record and the requester name; a user outside the scope → 403; self-approval refused.
  - A storekeeper registers a serial and a lot on the receiving unit. A duplicate serial is refused, and so is the wrong tracking mode. No unit or another unit → 403. Creating an item type → 403.
  - Outstanding quantity after a partial return.
  - Permission checks on reference lists.
- **Desktop tests.**
  - Scope resolution, including installation-wide grants and the choice of the first unit.
  - Return limited to the outstanding quantity.
  - Team-issue validation.
  - Mandatory checklist answers.
  - Serial count 0/1.
  - Draft line save versus reversal availability.
  - Approval steps loaded.
- **Contract test against the real API.** A storekeeper without catalogue rights receives serial-numbered items, then:
  - a stock check finds a −1 difference;
  - an overdue schedule is listed;
  - an inspection is recorded, submitted and approved;
  - the schedule moves to its next due date.

The earlier tests still cover:

- sign-in, first-time setup and the mandatory password change;
- session expiry (401 → sign-in);
- maker-checker refusal and approval through the screens;
- duplicate prevention (Idempotency-Key reused on retry);
- input kept after a failed submit;
- English/Hindi key and placeholder parity.

## 5. Fresh-database and real-application verification

**Fresh database.** The API was started on an empty folder. It created and migrated the database, and setup reported "pending". First-time setup and the demonstration seed (through the API only) succeeded.

**Real application.** Verified in the running WPF application at 1366 × 768 against that API:

- **Storekeeper (`store.clerk`).**
  - Draft line edit saved (the API shows the new quantity and the maker name).
  - Reversal drafted with a reason.
  - Team issue sent for approval.
  - Person registered and posted.
  - Stock check started, counted and completed with two differences to resolve.
  - Inspection recorded: the mandatory check was refused until answered, then the inspection was submitted and is waiting for approval.
- **Quartermaster (`qm.officer`, approver).**
  - Requester names and approval steps shown.
  - The inspection was approved; the decision was sent through the API, which reports APPROVED.
  - The Inspections screen then showed the record as Approved, with the optics schedule moved to its next due date.
  - Accounting periods are visible.
- **Administrator.** Approval rules and catalogue maintenance screens render.
- **Restrictions.** The storekeeper receives 403 from the backups, users, approval rules and audit routes, and those screens are hidden.

**Not verified end to end in this pass:**

- Hindi, dark theme and large text were not re-checked on the five new screens. Key parity is tested, and those modes were verified on the earlier screens.
- PDF/Excel output and backup/restore were not re-run in this phase. They were verified in the previous phase, and no change touched them.
- No fresh install from an installer exists: there is no installer yet.
- No screen-reader session was run. The new buttons have `AutomationProperties.Name`, and UI Automation found them by name.

The demo API process was stopped twice by the development tool's background time limit. It was restarted on the same database, and nothing was lost.

## 6. Remaining limitations

- Still-open API gaps G-08 (discrepancy/case detail), G-09 (notifications) and G-10 (rule configuration guidance): see API_UI_MAPPING.md §4.
- No client screens yet for the following, which administrators still reach through the API and the demo script:
  - maintenance configuration (inspection types, templates, schedules);
  - item authorizations, terms and identifier corrections;
  - ledger rebuild;
  - appointment holdings and team maintenance.
- At "Extra large" text, some table headers truncate at 1366 px.
- B-06: the Hindi wording needs review by an official translator; reports are English only (OQ-17).
- No offline entry or synchronisation (by design).

## 7. Running it

```powershell
$env:Database__Path = 'E:\DevTemp\inventory-demo\inventory.db'
dotnet run --project src\Inventory.Api
.\tools\demo\Seed-DemoData.ps1 -DataFolder 'E:\DevTemp\inventory-demo'   # first time only
dotnet run --project src\Inventory.Desktop
```

Demo accounts (demonstration passwords): `store.clerk` / `Demo-Clerk-2026`, `qm.officer` / `Demo-QM-2026`,
`co.viewer` / `Demo-View-2026`, `admin` / `Demo-Admin-2026`.
