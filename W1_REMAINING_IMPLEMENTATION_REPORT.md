# W1 Remaining Implementation Report

Scope: finish the desktop side of the Permanent Issue workflow (W1) on top of the existing backend. The 14-step workflow, roles and
schema were not changed (no new tables, no new migration).

## 1. Screens completed (WPF, `src/Inventory.Desktop`)

| Screen | What it does |
|---|---|
| **Company Havildar portal** | Dashboard counts; soldier search and selection; permanent demand form (item, purpose, entitlement basis, validation); tracking grid with DEM number, stage, flags and reason/remarks (rejection and return reasons); detail panel (entitlement, order, reserved serial, voucher, the six handover people); approval-history grid; **Witness the handover** button, shown only at stage ACKNOWLEDGED; four print buttons. The HAV never gets an approve action. |
| **Permanent issue desk** | One screen for Kote JCO (reserve a serial), Kote NCO (prepare voucher, record soldier acknowledgement), Armourer (confirm serviceability, with a defect field), Kote JCO (verify), QM (account), Subedar Major (mark urgent). Shows only the steps the backend says are waiting for the signed-in user. Print buttons and detail panel. The "Decide" row opens the Approvals page. |
| **Ammunition custodian** | Summary line, stock by lot, pending documents, receipts and issues, standing report codes, Open-reports button (only with `rpt.generate`). Needs `amm.account`, separate from W1 permissions. |
| **Leave roster (Adjutant)** | Add a leave entry (absent approver and delegate from the backend candidate list, period, remarks); entries grid; cancel entry; list of requests nobody can decide; validation messages. |
| Approvals page (existing) | Now labels `DMD.PERMANENT_ISSUE` and shows a W1-correct approve note ("does not issue the item or change stock"). |

## 2. APIs connected

`GET/POST /api/permanent-issues` (+ `reserve`, `voucher`, documents `demand-form | issue-order | issue-voucher | charge-sheet`),
`/api/issue-handovers/{id}/serviceability | verify | acknowledge | witness | account`, `GET /api/portals/hav | issue-desk | ammunition`,
`GET/POST /api/delegations`, `POST /api/delegations/{id}/cancel`, **new** `GET /api/delegations/candidates?unitId=` (needs `dmd.roster.manage`;
lists active holders of `apr.decide` in the unit). Printables are fetched from the existing HTML endpoints, saved under `%TEMP%\InventoryPrint`
and opened; no document-generation logic was duplicated in the client.

## 3. Defects found by real UI testing and fixed

1. **Witness failed** (`CHECK ck_trx_document_effective_at`): `WitnessAsync` overwrote the voucher's `effective_at` with the later witness time,
   which violates `effective_at <= created_at`. Removed that assignment; the witness time stays on `dmd_issue_handover.witnessed_at`.
   (Integration tests had not caught it because their clock is fixed.)
2. Roster grid reused the form label "Delegate (leave empty if none)" as a column header → new `Roster.Col.Delegate`.
3. Workspace showed raw `[Access.HandoverWitness]`; added `Access.*` strings for the four new capabilities.
4. Approvals page showed raw `DMD.PERMANENT_ISSUE`, and a misleading "stock is updated" note → label and W1 note added.
5. Desk "Decide" row's button did nothing → now navigates to Approvals.
6. Added `mnt.certify` to the desk capability probe (the Armourer's step). The Armourer already reached the desk in testing, so this is
   a consistency change, not a verified fix.

## 4. Actual UI tests performed (real app + demo API on a copy of the demo database, driven with Windows UI Automation and screenshots)

Done in the running WPF app:
- HAV (`hav.demo`): sign-in, dashboard, soldier grid, form validation message, raising DEM-2026-0002, tracking grid, detail panel, approval-history grid, Witness button hidden until ACKNOWLEDGED and working after, charge-sheet button disabled until issued.
- Company JCO: approved through the existing Approvals page and dialog.
- Kote JCO: desk showed the right step; **reserved serial DEMO-RFL-0002**; later **verified** the item (a different user from preparer and Armourer).
- Kote NCO: **prepared the voucher**; **recorded the soldier's acknowledgement**.
- Armourer: **confirmed serviceability** (serviceable path); printed the issue voucher (HTML file produced).
- HAV: **witnessed** → ISSUED (after fix 1).
- QM: **entered the primary account**; charge sheet HTML produced → stage PENDING-RETURN.
- Adjutant: roster validation message, candidate pickers, **added** and **cancelled** an entry (verified in the API).
- Ammunition custodian: figures on screen (2 lines, 620 rounds, 3 receipts) match the API JSON.

Done through the API in that first session (superseded: all of these were later repeated in the UI, see section 7.1):
Company Commander, QM, Subedar Major, 2IC and CO approvals.

## 5. Tests

- Added `The_roster_candidate_list_is_for_roster_managers_only_and_lists_holders_of_the_approval_permission`.
- Full solution result: see section 7.

## 6. Files modified

Backend: `Application/Modules/Demands/PermanentIssueContracts.cs`, `PermanentIssueQueries.cs`, `IssueHandoverService.cs`;
`Infrastructure/.../PermanentIssueData.cs`; `Api/Endpoints/ApiEndpoints.cs`.
Desktop: `Api/PermanentIssueContracts.cs`, `Api/InventoryApi.cs`, `Services/Capability.cs`, `Services/CapabilityProbe.cs`,
`ViewModels/Infrastructure/Navigator.cs`, `ViewModels/Pages/PageRegistry.cs`, `PermanentIssueViewModels.cs`, `ApprovalsViewModel.cs`,
`Views/Pages/PermanentIssuePages.xaml`, `Localization/Strings.en.json`, `Strings.hi.json`.
Tests: `tests/Inventory.IntegrationTests/Api/PermanentIssueWorkflowTests.cs`.
Docs: `docs/database/DATABASE_DESIGN.md` (§16), `docs/database/ER_DIAGRAM.md` (§7), `docs/architecture/MODULE_BOUNDARIES.md`.

### 6.1 Files changed in the final quality gate (uncommitted)

`src/Inventory.Infrastructure/Persistence/DataAccess/PermanentIssueData.cs` (reason shown only for returned, cancelled or expired demands; matches `ORDER_EXPIRED`),
`src/Inventory.Application/Modules/Demands/IssueHandoverService.cs` (account step no longer reopens a CLOSED issue),
`tests/Inventory.IntegrationTests/Api/PermanentIssueWorkflowTests.cs` (three tests), this report.

## 7. Test results

### 7.1 Remaining UI verification (2026-12-16)

**Method.** The real WPF app (`Inventory.Desktop.exe`) was driven with Windows UI Automation, with screenshots taken after each step. It ran against a
**disposable copy of `demo-database/inventory-demo.db`** (`w1-uitest/inventory.db`, outside the repo) served by a separate API instance on port 5081.
The shipped demo database and the API already running on port 5080 were not touched. New test accounts (`hav.demo`, `kote.jco`) exist only in the copy.
No unrelated demo records were approved. The 14-step workflow was not changed. Screenshots are in `w1-uitest/evid/` (not committed).

| # | Scenario | Result | Method | Evidence |
|---|---|---|---|---|
| 1 | Company Commander approval | **PASS** | UI (`coy.cdr`, Approvals page and dialog) | DEM-2026-0001 went VERIFIED-COY to COY-APPROVED; `S1-coycdr-*.png` |
| 2 | QM entitlement verification | **PASS** | UI (`qm.officer`, Approvals page) | QM-CLEARED. The entitlement was NO_AUTHORISATION (shown on the desk), so the QM gave a remark (existing rule); `S2-qm-*.png` |
| 3 | Subedar Major verify and urgent mark | **PASS** | UI (`bn.sm`: desk "Mark urgent", then Approvals) | `isUrgent=true`, event MARKED_URGENT, then SM-VERIFIED. The urgent timer setting is not configured (event notes this); `S3-sm-*.png` |
| 4 | 2IC review | **PASS** | UI (`bn.2ic`) | 2IC-REVIEWED; `S4-2ic-*.png` |
| 5 | CO approval and Issue Order | **PASS** | UI (`bn.co`, then HAV portal) | CO-APPROVED, order IO-2026-0001 issued, all 7 steps APPROVED; HAV grid showed "CO approved, order issued"; Issue Order HTML printed from the HAV portal; `S5-*.png` |
| 6 | Reject / return with reason, then HAV tracking | **PASS** | UI (Company JCO "Return for correction" on DEM-2026-0002, "Reject" on DEM-2026-0003; HAV portal) | HAV grid showed status "Returned to HAV" with the reason text, and the approval-history grid showed "Returned for correction" with the same reason. A rejection also lands in "Returned to HAV" (backend design). HAV "Send again" resubmitted DEM-2026-0002 from the UI. `S6-*.png`, `S9-hav-resent.png` |
| 7 | Faulty serial and alternate serial | **PASS** | UI (Kote NCO voucher; Armourer defect text; Kote JCO reserve) | Armourer entered a defect, so voucher ISV-2026-0001 was cancelled, reservation DEMO-RFL-0002 RELEASED with the reason, SERIAL_FAULTY logged and stage back to CO-APPROVED. The faulty serial was no longer offered; the Kote JCO reserved DEMO-RFL-0003 (ACTIVE). Then voucher, serviceable confirm, verify, acknowledge, HAV witness and QM account all done in the UI; `S7-*.png`, `S8-*.png` |
| 8 | W3 return of an issued item and closure | **PASS** | UI (`store.clerk` "Return equipment"; `qm.officer` approves on the Approvals page) | Return DEMO-BN/RETURN/2026/00002 approved; DEM-2026-0001 PENDING-RETURN to CLOSED with event RETURNED_W3; HAV grid "Returned, closed"; `S8-return-*.png` |
| 9 | Issue Order expiry and reservation release | **PASS (UI-observed expiry, with two shortcuts)** | UI to observe the result only. Chain steps to CO-APPROVED for DEM-2026-0002 were run through the **API** (an approval-chain shortcut; those approvals are not UI-verified), and `valid_until` was back-dated by a direct edit of the disposable copy because the validity setting is unconfigured | Opening the HAV portal made the app expire the order: IO-2026-0002 EXPIRED, reservation RS-24-0103 RELEASED ("Issue order IO-2026-0002 expired uncollected"), demand stage EXPIRED, grid "Order expired"; `S9-hav-expired.png` |
| 10 | Hindi localisation and resolutions | **PASS** for 1366x728 (maximised), 1280x720, 1024x700 and 900x600. **BLOCKED** for 1920x1080 and for display scaling above 100% | UI (Display and language, then HAV portal and Permanent issue desk in Hindi) | Hindi applied at once; every label, grid header and button on both pages was translated, with no clipping or overlap, and the page scrolls when the window is short. The test PC screen is 1366x768 at 100%, so larger sizes and scaling could not be tested. Language was set back to English afterwards. The Hindi text is still an unreviewed machine translation; `S10-hi-*.png` |

### 7.2 Bug found and fixed

**Stale or missing reason in the HAV tracking grid** (`Infrastructure/Persistence/DataAccess/PermanentIssueData.cs`).
1. The "Reason / remarks" column showed the last return reason even after the demand was corrected and resent or had moved on
   (DEM-2026-0002 still showed "Entitlement basis unclear..." while its order was expired).
2. The expiry reason never showed, because the query matched event code `EXPIRED` while the service writes `ORDER_EXPIRED`.

Fix: the reason is shown only while the stage is RETURNED-TO-HAV, CANCELLED or EXPIRED, and `ORDER_EXPIRED` is matched.
**Retest (UI, same data):** DEM-2026-0002 showed "Order IO-2026-0002 passed its validity; the reservation was released.";
DEM-2026-0003 (still returned) kept its reason; closed DEM-2026-0001 showed none. PASS.
Automated regression tests were added afterwards (section 7.4).

### 7.3 Final build and test results (quality gate)

- `./build.ps1` (restore, build, test) executed on the final code: **exit 0**, 0 warnings, 0 errors, "Build and tests succeeded."
- Tests: **562 passed, 0 failed, 0 skipped** (UnitTests, Desktop.Tests, IntegrationTests).
- An earlier run of the script, before the last fix, also passed (561 tests).

### 7.4 Regression tests added (`tests/Inventory.IntegrationTests/Api/PermanentIssueWorkflowTests.cs`)

All three use the real API on a real SQLite file and read the HAV tracking list (the grid's source).
1. `A_return_reason_is_shown_to_the_HAV_only_while_the_demand_is_returned_and_not_after_it_is_sent_again`: the reason shows while RETURNED-TO-HAV and is null once resent.
2. `An_expired_order_shows_its_expiry_reason_and_not_an_earlier_return_reason`: after expiry the reason is the `ORDER_EXPIRED` text, not the old return reason.
   Tests 1 and 2 were run against the unfixed `PermanentIssueData.cs` and **failed**, then passed with the fix, so they do catch the bug.
3. `Accounting_an_item_that_was_already_returned_does_not_reopen_the_closed_permanent_issue`: see 7.5.

### 7.5 Second defect found in the final code review, and fixed

If the item was returned (W3) after the HAV's witness but before the QM entered it in the account, the permanent issue became CLOSED, and the
QM's account step then set the stage back to PENDING-RETURN (the handover guard only checks the handover status). Confirmed by test 3 (failed: expected CLOSED, got
PENDING-RETURN). Fix in `IssueHandoverService.AccountAsync`: the account entry is still recorded, but a CLOSED stage is no longer overwritten.
Retest: test 3 passes, and the 14-step and return tests still pass. This path was **not** exercised in the UI.

### 7.6 Final code review

Reviewed: `PermanentIssueData.cs`, the permanent-issue and handover endpoints and services, approval integration, leave delegation, the HAV portal, the desk and the Ammunition Custodian portal.
- Every mutating endpoint is gated by a unit-scoped permission inside its service; the list, desk and detail reads require a reader permission, or the demand's maker for detail. The ammunition portal needs `amm.account`, separate from W1. Covered by existing tests.
- Approval steps are decided only through the approval engine (the maker and a repeat approver are refused); the Kote JCO's reservation counts as the step-3 decision.
- No duplicate business logic found in the desktop (printables come from the API; the next-action list comes from the backend).
- Only the files listed in section 6.1 differ from the last commit; no unrelated module was changed.

### 7.7 Verified limitations

- Resolutions above 1366x768 and display scaling above 100% were not testable on the available PC.
- The expiry scenario depended on a back-dated `valid_until` on a test copy and API approvals; a real clock-driven expiry was not waited for.
- Hindi text is unreviewed machine translation.

### 7.8 Remaining configuration decisions (left unset on purpose, nothing was changed)

- `ISSUE_ORDER_VALIDITY_DAYS` is empty, so Issue Orders never expire until the unit sets a value.
- `URGENT_TIMER_HOURS` is not configured (urgent items have no due time).
- The entitlement scale in the demo data has no authorisation for the rifle, so the QM must give a remark (existing rule).
- The `DMD.PERMANENT_ISSUE` chain and portal profiles are provisional, pending unit confirmation.

### 7.9 Release readiness: **READY WITH LIMITATIONS**

No unresolved blocker. The limitations are in 7.7 and 7.8, plus the known defects in section 8.

## 8. Remaining bugs / caveats

- (From the first session) I accidentally approved an unrelated demo record ("DEMO-0101 Soldier record verification") at the Company JCO step; this affects only the temporary demo-database copy, not the shipped demo DB.
- The ledger posts at the voucher's effective time, not the witness time (schema rule); witness time is on the handover row.
- Hindi strings are machine-written and need a native review.
- No "waiting for role" column in the HAV tracking grid.
- The "Urgent" flag stays visible on expired or closed demands in the HAV grid (cosmetic; the urgent count on the dashboard covers open items only).
- A return recorded after the witness but before the QM account was fixed in the backend (7.5) but not checked in the UI.
- UI Automation sees grid rows by their raw record text; this is cosmetic for screen readers and should be given proper automation names.

## 9. Unverified

- Resolutions above 1366x768 (for example 1920x1080) and display scaling above 100%: not testable on this PC.
- Scenario 9 used a back-dated `valid_until` on the test copy and API setup for steps 1-7 of DEM-2026-0002; the real clock-driven expiry (with `ISSUE_ORDER_VALIDITY_DAYS` set) was not waited for.
- Hindi translation quality (needs a native reviewer).
