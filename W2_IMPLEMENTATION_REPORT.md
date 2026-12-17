# W2 — Daily Duty Issue & Return: Implementation Report

Date of testing: 16 and 17 Dec 2026 (system clock). Nothing in this report was committed or pushed. The release-readiness review of 17 Dec is in `W2_RELEASE_READINESS_REVIEW.md` (migration review, ammunition role proposal, controlled-item behaviour, policy list). Where the two documents differ, the review is newer.

## 1. Overall verdict: **NOT READY for release**

The complete W2 workflow (indent → approval → issue → KJ counter-check → soldier acknowledgement → return → KJ verification → day-close) is built and works end to end in the real WPF application on a disposable database. It is **not READY** because:

1. **New defect (found 17 Dec):** if the second-person approver rejects a controlled duty issue or return, the W2 line stays stuck (VERIFIED). The serial cannot be re-drawn and day-close is blocked permanently. Reproduced through the API; not fixed (outside the authorised scope). See review section 4.3.
2. The migration `20261216104246_DutyIssueReturn` (5 new tables) has been reviewed (recommendation: approve with conditions) but not authorised and not applied to any persistent database. Applying it also grants `duty.*` permissions to three existing profiles.
3. The ammunition/lot path cannot be used by any seeded role (see 13.1). The lot path was only tested with a **test-only** account. A narrow proposal is in the review, section 3.
4. The controlled-item (rifle/pistol) Tier-A question is unresolved. The existing second-person safeguard is retained. The approval path is now verified **in the UI** (approve only; the reject path is the defect in item 1).
5. Required policy values are unconfigured (cut-off, escalation, nominated-JCO standing order, training custody). They are deliberately not invented.
6. Several smaller functional gaps (section 14).

It would be **READY WITH LIMITATIONS** once the migration, ammunition role and controlled-item decisions are made.

## 2. Features implemented

| W2 step | Implemented as | Verified how |
|---|---|---|
| 1. HAV raises indent | Duty Indent Portal; `IND-yyyy-nnnn`; DUTY / PARADE / TRAINING; duplicate-request warning (non-blocking) | UI + automated |
| 2. Commander approves / returns | Existing approval engine, rule `DMD.DUTY_INDENT`, single COY_COMMANDER step; return needs a reason; approval moves no stock | UI + automated |
| 3. Kote NCO prepares issue | Kote Duty Desk: serial pick, lot/store pick for lot items; serial and quantity validated against the indent | UI + automated |
| 4. Kote JCO counter-check | Verification Desk: scan/enter serial, verify or reject with reason; the preparer cannot verify; only then does the existing DUTY_OUT post (via `SystemActor`, PostingEngine) | UI + automated |
| 5. Soldier acknowledgement | `duty.acknowledge`: the named soldier, or the HAV recording receipt | HAV-recorded: UI. Soldier's own login: automated only |
| 6. Return | NCO presents; wrong serial refused and recorded; partial lot return; KJ verifies; existing DUTY_IN | UI + automated |
| 7. Day-close | Day-close screen; blocks closure while a line has no accepted disposition; stores closing officer, totals, reasons, discrepancy links | UI + automated |

Special cases: damaged return (routes to maintenance), interim handover to a Havildar, cancellation before issue, partial issue/return, overdue-check with configurable cut-off, and W7 discrepancy creation from day-close.

Training is a separate activity type with its own policy settings. These settings are unconfigured and no values are assumed.

## 3. Existing files modified (all uncommitted)

Files marked (W1) changed during the earlier W1 phase, not for W2.

- `src/Inventory.Api/Endpoints/ApiEndpoints.cs`: `/api/duty` group
- `src/Inventory.Application/Common/Abstractions/IRecordNumbers.cs`, `Common/Security/PermissionCatalog.cs`, `DependencyInjection.cs`
- `src/Inventory.Application/Installation/SystemSeeder.cs`: profiles, settings, approval chain
- `src/Inventory.Application/Modules/Administration/SettingKeys.cs`
- `src/Inventory.Application/Modules/Demands/IssueHandoverService.cs` (W1)
- `src/Inventory.Domain/Modules/Approvals/ApprovalEntities.cs`
- `src/Inventory.Infrastructure/DependencyInjection.cs`, `Persistence/InventoryDbContext.cs`, `Persistence/Migrations/InventoryDbContextModelSnapshot.cs`
- `src/Inventory.Infrastructure/Persistence/DataAccess/WorkflowData.cs`
- `src/Inventory.Infrastructure/Persistence/DataAccess/PermanentIssueData.cs` (W1)
- `src/Inventory.Desktop/`: `Api/InventoryApi.cs`, `Localization/Strings.en.json`, `Strings.hi.json`, `Services/Capability.cs`, `Services/CapabilityProbe.cs`, `ViewModels/Infrastructure/Navigator.cs`, `ViewModels/Pages/PageRegistry.cs`, `Views/PageTemplates.xaml`
- Tests: `PermanentIssueWorkflowTests.cs` (W1); and pinned schema counts in `InstallationTests.cs`, `CoreSchemaTests.cs`, `MigrationTests.cs`, `ModelCoverageTests.cs`

The pinned counts changed because of the new tables: 83 → 88 tables, 18 → 19 migrations, and the latest-migration name. These are expected consequences of the new schema, not weakened tests.

## 4. New files created

- Domain: `Modules/Demands/DutyEntities.cs`
- Application (`Modules/Demands/`): `DutyContracts.cs`, `DutyService.cs`, `DutyHandlers.cs`, `DutyQueries.cs`, `DutyDocuments.cs`; `Modules/Transactions/DutyDrawGuard.cs`
- Infrastructure: `Persistence/Configurations/Demands/DutyConfigurations.cs`, `Persistence/DataAccess/DutyData.cs`, migration `20261216104246_DutyIssueReturn` (+ Designer)
- Desktop: `Api/DutyContracts.cs`, `ViewModels/Pages/DutyViewModels.cs`, `Views/Pages/DutyPages.xaml`
- Tests: `Api/DutyWorkflowTests.cs` (35), `Application/Workflows/KoteDutyDrawTests.cs` (5)
- Reports: `W2_EXISTING_SYSTEM_AUDIT.md`, this file

## 5. Database changes and migration status

New tables (88 total, up from 83): `dmd_duty_indent`, `dmd_duty_indent_line`, `dmd_duty_issue_line` (carries per-line day-close disposition, no sixth table), `dmd_duty_handover`, `dmd_duty_day_close`.

**Migration status: created, NOT applied to any persistent or shipped database.** It was applied only to the disposable copy `w2-uitest\inventory.db` (copied from the demo DB). The shipped demo DB and the API on port 5080 were not touched. A migration contents and impact review is owed before this is applied anywhere else.

## 6. Permission changes

New narrow permissions: `duty.raise`, `duty.issue`, `duty.verify`, `duty.acknowledge`.

Seeded profile additions: KOTE_NCO + `duty.issue`; KOTE_JCO + `duty.verify`; SUBUNIT_HAVILDAR + `duty.raise` and `duty.acknowledge`.

- No `doc.post` was granted to Kote NCO. Posting is done by `SystemActor` after KJ verification.
- The controlled-item second-person safeguard was **not** disabled.
- Maker-checker (the preparer cannot verify) is enforced in the backend.
- Unauthorized access is refused in the API, not only hidden in the UI. See 11.

## 7. API endpoints (`/api/duty`)

- GET: `/soldiers`, `/indents`, `/indents/{id}`, `/indents/{id}/available`, `/issue-lines`, `/handovers`, `/day-close/sheet`, `/day-closes`, `/day-closes/{id}`, `/documents/{kind}`
- POST: `/indents`, `/indents/{id}/submit`, `/indents/{id}/cancel`, `/indent-lines/{id}/cancel`, `/issues`, `/issue-lines/{id}/verify-issue`, `/acknowledge`, `/returns`, `/issue-lines/{id}/verify-return`, `/issue-lines/{id}/defect`, `/handovers`, `/handovers/{id}/verify`, `/day-close`, `/overdue-check`
- PUT: `/indents/{id}` (edit a returned indent)

## 8. WPF screens (all launched and driven)

- **A. Duty indents (Company Havildar)**: raise, track status, returned reason, approval history, record receipt, send again, cancel, print indent form.
- **B. Duty issue and return desk (Kote NCO)**: approved indents, serial/lot issue, return, handover, damaged returns and defect reporting.
- **C. Duty verification desk (Kote JCO)**: verify or reject issue and return, verify handovers, overdue check, print outstanding.
- **D. Duty day-close (Kote JCO)**: sheet, per-line dispositions, closing remarks, closed days, report prints.

## 9. Reports (generated from the UI print buttons; real records)

| Report | Result |
|---|---|
| Daily issue register | Generated; lists the 5 issue lines with preparer, verifier, acknowledgement, status |
| Daily return register | Generated; shows condition and the defect reference DEF/2026/00003 |
| Outstanding duty items | Generated; shows current custody and reasons |
| Damage / discrepancy summary | Generated; shows DEF/2026/00003, DSC/2026/00003 and the refused wrong serial |
| Day-close summary | Generated after selecting the closed day; totals, reasons, discrepancy link |
| Duty indent form | **Generated from the HAV screen in the UI on 17 Dec** (`duty-indent-form-IND-2026-0003.html`, 1,775 bytes, contents read). The "Authority" line is blank because no standing-order reference exists |

Files are HTML, written to `%TEMP%\InventoryPrint`. I inspected the saved files. A real printer or print dialog was not tested.

## 10. Automated test results

`./build.ps1` on the final code (including the two UI fixes of 17 Dec), run as `powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./build.ps1`: **process exit code 0**; 0 warnings, 0 errors; **602 total, 602 succeeded, 0 failed, 0 skipped** (7 min 46 s). The script printed "Build and tests succeeded." The exit code was captured by the wrapper this time (the 16 Dec run relied on the message and counts only).

W2 tests (automated API/integration, not UI): `DutyWorkflowTests` 35 and `KoteDutyDrawTests` 5. They cover:

- Indent create/approve/return/unauthorized/duplicate warning
- Approval does not move stock; issue refused against an unapproved indent
- Quantity and wrong-soldier refusal; invalid or unavailable serial
- Permanently assigned, W1-reserved, unserviceable and in-maintenance serials refused
- NCO/JCO maker-checker; acknowledgement by the correct person only
- Wrong-serial return refused; duplicate return; partial return; over-return
- Damaged return and maintenance routing; interim handover custody history
- Cancellation moves no stock
- Day-close blocked by an unexplained line; allowed with a documented reason; discrepancy linkage
- Lot items as well as serialized items

## 11. Actual WPF UI test results

Each ran in the real application with real role logins, on the disposable DB and the test API on port 5081. Screenshots are in `w2-uitest\evid\`.

| Scenario | Result | Evidence |
|---|---|---|
| HAV raises indents (IND-2026-0001, -0002) | PASS | UI |
| Commander approves via "Waiting for approval" | PASS | UI |
| Kote NCO prepares issue by serial | PASS | UI |
| KJ refuses a wrong scanned serial, then verifies | PASS | UI |
| Soldier receipt recorded (HAV records it) | PASS | UI |
| Wrong-serial return refused and flagged | PASS | UI |
| Correct return, KJ verifies, indent COMPLETED | PASS | UI |
| Damaged return, then armourer reports the defect | PASS | UI; DEF/2026/00003 in IN_MAINTENANCE |
| Partial return (4 of 10 lot) | PASS | UI; 6 remain outstanding |
| Interim handover, verified by KJ | PASS | UI |
| Day-close blocked, then dispositions, then closed | PASS | UI; N02 shows the block, N04 the close; API confirms the stored close |
| Discrepancy DSC/2026/00003 opened and visible in W7 screen | PASS | UI |
| Rejected/returned indent: reason shown to HAV, then Send again | PASS | UI; Commander returned IND-2026-0003, HAV saw the reason, status back to RAISED |
| Overdue check with no cut-off configured | PASS | UI; "No return cut-off time is configured yet, so nothing can be flagged as overdue." |
| Reports printed (4 + day-close summary) | PASS | UI-triggered; file contents inspected |
| Navigation hiding for unauthorized roles | PASS (partial) | Commander (`coy.cdr`) sees no duty desks. `store.clerk` sees the Duty issue and return desk only, which is intended for the damaged-returns section |
| Hindi at 1366×728, 1280×720, 1024×700, 900×600 | PASS (verification desk and day-close only) | UI; no clipping of labels. At 900×600 the day-close grid scrolls horizontally and a lot number is cut off |
| Controlled item (rifle) second-person approval | **PASS (UI, 17 Dec)** | Approve path only: KJ banner "a second person must approve", `co.viewer` approved in the Battalion unit, line ISSUED. The reject path is a defect (section 1, item 1); it was reproduced through the API, not the UI |
| Cancel an **approved** indent (IND-2026-0003) | **PASS (UI, 17 Dec)** | Reason kept, no stock moved, 0 issue lines |
| Cancel a no-show line | **NOT UI-TESTED** | Automated test only |
| Soldier acknowledging through their own login | **BLOCKED in the UI** | The soldier-linked demo account (`store.clerk`) has no screen or permission for it. API evidence only: unrelated user 403, soldier 204, duplicate 400 |
| Indent form print from the HAV screen | **PASS (UI, 17 Dec)** | File inspected |
| Day-close message after the fix | **PASS (UI, 17 Dec)** | Cleared when a closed day is selected |
| Day-close grid at 900×600 | **PASS for clipping (UI, 17 Dec)** | Numbers now wrap; the grid still scrolls sideways |
| 1920×1080 and display scaling above 100% | **BLOCKED** | PC is 1366×768 at 100% |

A direct API authorization check from the command line was attempted. My requests returned 400 because I built the request body wrongly, so that attempt proved nothing. Unauthorized-access refusal is covered by the automated tests. I also saw 403 from `store.clerk`, `coy.cdr` and `hav` posting a day-close and from `store.clerk` and `coy.cdr` posting an indent, but those requests had an empty body with no unit. The 403 may therefore come from the missing unit rather than from the permission, so treat those spot checks as weak evidence.

## 12. W1 regression

W1 tests are inside the 602 passing tests. Nothing in W1's 14-step flow was changed for W2. The only W1-area files that differ from the last pushed commit were changed in the earlier W1 phase.

## 13. Outstanding policy decisions (not invented)

1. **Ammunition/lot items.** The Battery, AA demo item counts as ammunition, so a duty issue needs `amm.account` as well as `duty.issue`. No seeded role holds both. The lot path was exercised only with a test-only account `kote.ammo`, which exists only in the disposable DB. A decision is needed on who may issue ammunition on duty.
2. **Controlled items.** Tier-A standing authority is unconfirmed, so the existing second-person safeguard remains.
3. **Nominated JCO** approval under standing order: not configured.
4. **Return cut-off time and escalation intervals** (KJ, CC, QM): settings exist and are empty.
5. **Training** custody duration, return deadline and approval chain: setting exists and is empty.

## 14. Known limitations and bugs

- **Defect (FIXED 17 Dec, see `W2_RELEASE_READINESS_REVIEW.md` section 4.3; original description follows): rejecting a controlled duty movement strands the line.** When the second-person approver rejects a controlled issue (or return), the document becomes REJECTED but the W2 line stays VERIFIED (or RETURN_PREPARED). The serial cannot be drawn again and the day-close stays blocked. Cause: the document-event handler has no rejection hook. Reproduced through the API on the disposable database; the return side was not exercised. No test covers it. Not fixed (outside the authorised scope).
- The day-close message "Select a closed day in the list first." was a stale refusal from the print button, drawn beside the Close button. **Fixed 17 Dec**: it clears when a day is selected. It is still drawn beside the Close button.
- The day-close grid at 900×600: clipping **fixed 17 Dec**; the grid still scrolls sideways below about 1000 px.
- A duty movement in a controlled item must be approved in the unit that owns the document (the Battalion), not in the company. An approver working in the company will not see the request. This is existing approval-scope behaviour, noted because it confused the first UI attempt.
- The return of ammunition needs only `duty.issue`, while its issue also needs `amm.account`. Inconsistent; reported, not changed.
- Closed-day reopen is not implemented (no policy).
- The handover recipient is not validated to be a Havildar.
- Day-close `blockingReason` text comes from the server in English only.
- The Hindi translation is unreviewed; the app itself says so.
- The returned-indent edit (PUT) exists in the API but has no screen. The HAV resends it unchanged.
- No soldier self-service screen; the HAV records receipt.
- The overdue check and its escalation to CC and QM can only run when a cut-off is configured. Escalation could not be exercised.
- Some required fields are labelled "(optional)" in the UI.
- The issue register shows "NOT ACKNOWLEDGED" for lines whose receipt was not recorded. That is correct behaviour, but it makes the register look incomplete in the demo data.

## 15. Exact remaining work

1. ~~Fix the rejection defect~~ **Done** (17 Dec): fixed with 4 new test cases; build 606/606, exit 0. See the review document, section 4.3 and 8.1.
2. Authorise the migration (and the three permission grants it triggers), then apply it to a copy of the real database first.
3. Decide the ammunition role and the controlled-item (Tier-A) policy (proposals in the review document).
4. Supply the policy values in section 13, then test the overdue escalation in the UI.
5. A UI path for the soldier's own acknowledgement, if the unit wants one; today only the HAV can record it in the UI.
6. UI-test the cancel of a no-show line.
7. Test at a larger resolution and at display scaling above 100%, if the unit uses them.
8. Get the Hindi text reviewed.

## Disposable test environment

The test API is still running on port 5081 against `w2-uitest\inventory.db`. Users created there for testing: `hav`, `kote.jco`, `kote.ammo` (test-only). None exist in the shipped demo database. On 17 Dec the disposable data also gained indents IND-2026-0003 (cancelled), -0004 (rifle DEMO-RFL-0002 issued) and -0005 (rifle DEMO-RFL-0003 stuck VERIFIED, the defect reproduction), and Imran Shaikh's RS-24-0105 line was acknowledged through the API. The shipped demo database and port 5080 were not touched.
