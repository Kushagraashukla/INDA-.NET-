# Change audit log (kya-kya badla)

Simple running list of every change made on top of the last commit. Nothing here is committed or pushed yet.
Each entry: **what** changed, **where** (main files), **why**. Newest block at the bottom.
Status words: DONE = built + tested, NOT-TRIED-ON-SCREEN = built and unit-tested but not clicked through in the app.

---

## Block 1 — Login, org cleanup, stock visibility (earlier today)
| # | What | Where | Why |
|---|------|-------|-----|
| 1 | Dropdown (demo) login fixed; unknown `w1.cnco` entry removed | `src/Inventory.Desktop/appsettings.json` | Sign-in failed for accounts that do not exist |
| 2 | Single battalion + single company in the demo data (other companies/platoons removed) | `.data/run-copy.db` (local copy) | Simple demo |
| 3 | Current stock readable across all companies/battalion for every portal; owner/store position uses "any scope" read | `IAccessControl.cs`, `AccessControl.cs` (`DemandAnywhereAsync`), `StockPositionQueries.cs`, `ListQueries.cs`, `WeaponQueries.cs` | Company NCO must see whole battalion stock |
| 4 | Current stock lists only items that are in store and not issued; new "issued to people" count | `StockPositionQueries.cs`, `InventoryContracts.cs`, `StockPositionViewModel.cs` | Issued items must not look available |
| 5 | Weapon record shows Custodian and "Given to" | `WeaponData.cs` | Fields were empty |
| 6 | Weapon register shows only issued weapons, with text "Permanently issued" / "Out on duty" | `WeaponViewModels.cs`, `StatusBadge.cs`, `Strings.*.json` | User request |
| 7 | Weapon register is org-wide (not only working unit) | `WeaponData.cs` | Register looked empty after an issue |
| 8 | Two tests rewritten for the new read rule | `InventoryServiceTests.cs`, `WeaponIdentityTests.cs` | Old rule changed |

## Block 2 — Official print format (all printable documents)
| # | What | Where | Why |
|---|------|-------|-----|
| 9 | New shared print layout: CONFIDENTIAL header/footer, emblem, EKBHARAT ARMOURY, underlined title, numbered sections, ruled tables, signature lines | NEW `Common/Documents/OfficialDocument.cs`; used by `DutyDocuments`, `PermanentIssueDocuments`, `ReturnDocuments`, `TransferDocuments`, `FaultyItemDocuments`, `AmmunitionDocuments`, `InspectionDocuments`, `WeaponRegistrationDocument`, `VerificationDocuments`, `WeaponLabels` | One professional format everywhere |
| 10 | PDF reports use the same letterhead | `Reporting/PdfReportRenderer.cs`, `Emblem.rgb.z` | Same look in PDF |
| 11 | Two tests updated to count the new layout markup | `KoteTrainingTests.cs`, `PermanentIssueWorkflowTests.cs` | They counted old `<h1>` / `class="copy"` |

## Block 3 — Order, Urgent flag, issue desk
| # | What | Where | Why |
|---|------|-------|-----|
| 12 | Newest-first order in "Your pending work", Approvals (waiting), issue desk lists, daily issue lines | `WorkflowQueries.cs`, `ApprovalsViewModel.cs`, `PermanentIssueData.cs`, `InspectionTasks.cs`, `DailyIssueViewModels.cs` | User asked for chronological, newest first |
| 13 | W1 "Urgent" red flag on the record everywhere (pending work, approvals, all demands, issue desk) | contracts `IsUrgent` on `ApprovalRequestListItem`, `DemandListItem`, `WorkTask`; `WorkflowQueryData.UrgentIdsAsync`; XAML rows; `StatusBadge` tone `URGENT` | Urgent must follow the record |
| 14 | Urgent can be switched off again (toggle) | `PermanentIssueService.ClearUrgentAsync`, endpoint `POST /api/permanent-issues/{id}/urgent/clear`, `InventoryApi.ClearUrgentAsync` | Toggle request |
| 15 | Sub Major desk: toggle before "Do this step" for Mark urgent; "Decide on Approvals page" row now opens the Approvals page on that record | `PermanentIssueViewModels.cs`, `PermanentIssuePages.xaml`, strings | UX request |

## Block 4 — Latest round (W1 fixes, logo, data)
| # | What | Where | Why |
|---|------|-------|-----|
| 16 | "Forward to higher formation (SIMULATED)" button hidden on W1 demands | `DemandViewModels.cs` (`CanForward`) | Not needed in W1 |
| 17 | After Kote NCO prepares the issue voucher, a "Print now?" prompt opens the 3-copy voucher | `PermanentIssueViewModels.cs` | Row left the desk, so NCO could not print |
| 18 | "Already holds" shown green (holds none) / red (already holds) in approval dialog, approvals detail, demand page | `HeldOfTypeView`, `Components.xaml` (`Border.FactTone`), `DialogWindow.xaml(.cs)`, `ConfirmRequest.FactTones` | Quick visual check for approvers |
| 19 | Printed documents use the logo picture supplied by the user (unchanged) | `Common/Documents/IndianArmyLogo.png`, `Reporting/Emblem.rgb.z`, `OfficialDocument.cs`, `PdfReportRenderer.cs` | Exact logo |
| 20 | Other companies/platoons DELETED from the demo data (not just hidden); feature in code untouched | `demo-database/inventory-demo-aniket.db` (backup of the original: `..\tools_tmp\inventory-demo-aniket.original.db`), `.data/run-copy.db`; README note | "As if they never existed" |


## Block 5 — Latest request (6 points)
| # | What | Where | Why |
|---|------|-------|-----|
| 21 | Click ANYWHERE on a row ticks its box (a second click on the already-selected row unticks). Buttons, text boxes and the box itself behave as before. Rows with no box (quantity typed instead) are ignored | NEW `Views/Components/RowTick.cs`, registered in `UiBehaviors.Register`; return desk item lists opt in (`c:RowTick.Enabled`) | Small tick box was hard to hit |
| 22 | "Your pending work" opens the exact record: Return desk, Transfer desk, Faulty desk, Permanent-issue desk, Duty desk, Incoming dispatches now select (and tick) the record from pending work; Return/Transfer/Faulty also tick the other rows waiting at the same step | `ReturnDeskViewModels`, `TransferDeskViewModels`, `FaultyDeskViewModels`, `PermanentIssueViewModels` (IssueDesk), `DutyViewModels` (DutyDesk), `DispatchViewModels`, `WorkspaceViewModel.OpenWork` | No more hunting for the soldier/record |
| 23 | Workflow name shown next to every record (pending work, approvals, all demands, W1 lists, return list, transfer list, All records) e.g. "Permanent issue of an item", "Return of an issued item", "Daily weapon issue (duty)" | NEW `ViewModels/Infrastructure/WorkflowNames.cs`, `WorkTask.WorkflowCode` (server+desktop), row records, XAMLs, `Strings.*.json` (`Wf.*`, `Column.Workflow`) | User request |
| 24 | "All records" rebuilt: lists every record from every workflow that the signed-in person raised, approved or worked on; filters = search, workflow, status, dates; opens the record in its own page | NEW `Queries/RecordQueries.cs`, NEW `Infrastructure/.../RecordQueryData.cs`, endpoint `GET /api/workflow/my-records`, DI in both `DependencyInjection.cs`, `InventoryApi.MyRecordsAsync`, `TransactionsViewModel` (`RegisterViewModels.cs`), `RegisterPages.xaml` | Page only showed stock documents of the unit |
| 25 | Other companies/platoons removed from `demo-database/inventory-demo-aniket.db` (only DEMO-BDE / DEMO-BN / DEMO-A remain); organisation feature in code untouched | `demo-database/inventory-demo-aniket.db`, README note | "As if never existed" |
| 26 | Return-to-ticket: opening a return ticket from pending work lands on that soldier's request already opened | see #22 | Point 6 of the request |
