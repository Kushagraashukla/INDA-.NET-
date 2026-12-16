# HAV and Ammunition Custodian portals — W1 (Permanent Issue) implementation report

Scope: the Company Havildar (HAV) portal, the Ammunition Custodian portal and the 14-step Permanent Issue workflow (W1, Tier B) inside the existing system.
Status wording below follows the rule "do not claim a stage unless it is implemented **and** tested end to end".

## 1. Summary of the result

| Item | State |
|---|---|
| Backend of all 14 steps | Implemented and tested end to end through the real API on a real SQLite file |
| HAV portal (backend + desktop page) | Backend tested. The desktop page compiles and its template and localization tests pass, but **it was not run or clicked through** |
| Ammunition Custodian portal | Backend read model and permission tested only for the access rule. The desktop page compiles and loads in the template tests, but **it was not run or clicked through** and **its data was not asserted** |
| Printable documents | Implemented as print-ready HTML from the API and tested. There is **no desktop button** for them yet |
| Leave roster (Adjutant) | Backend tested. **No desktop page** |
| Test result | Full solution: **558 tests, 0 failed** (unit 86, desktop 51, integration 421 including 12 new W1 tests) |

I did not run `./build.ps1`. I ran `dotnet build InventorySystem.slnx` and `dotnet test --solution InventorySystem.slnx --no-build`, which are the commands it wraps.

## 2. Reused functionality (not duplicated)

- The generic approval engine (`ApprovalService`): rules, step snapshots, maker-checker (service and DB triggers), decisions APPROVED / RETURNED / REJECTED.
- The demand record (`dmd_demand`, `DemandService` numbers/events) as the parent of the permanent issue.
- `AssignmentService.IssueAsync` for the issue document and assignment, `PostingEngine` for the append-only ledger, `DocumentService.AcknowledgeAsync` for the soldier acknowledgement.
- `MaintenanceService` for the W4 defect and case on a faulty serial.
- `AssignmentService.CreateReturnAsync` (W3) for the return that closes the issue.
- The existing role/permission model, notifications tables, settings, record-number series, desktop shell, `Loc`, `PageRegistry`.

## 3. New functionality

### 3.1 Workflow steps and where each is enforced

| Step | What happens | Role / permission | Stage code after |
|---|---|---|---|
| 1 | HAV raises a demand for one named soldier and one serialized item type; number `DEM-yyyy-nnnn` | `dmd.raise` (HAV) | `RAISED` |
| 2 | Company JCO verifies soldier and holdings (approve, or return/reject with reason) | role COY_JCO, `apr.decide` | `VERIFIED-COY` |
| 3 | Company Commander approves (remark required when the soldier already holds the item type) | COY_COMMANDER | `COY-APPROVED` |
| 4 | Kote JCO reserves a serviceable, free, on-charge serial; the reservation itself decides the step | KOTE_JCO, `dmd.reserve` | `RESERVED` |
| 5 | QM checks entitlement against `inv_authorization` (remark required unless within scale) | QUARTERMASTER | `QM-CLEARED` |
| 6 | Subedar Major verifies, may mark URGENT (`dmd.urgent`); order draft is created | BN_SUB_MAJOR | `SM-VERIFIED` |
| 7 | 2IC reviews | BN_2IC | `2IC-REVIEWED` |
| 8 | CO approves, Issue Order `IO-yyyy-nnnn` is numbered at that moment | BN_CO | `CO-APPROVED` |
| 9 | Kote NCO prepares the voucher `ISV-yyyy-nnnn` (draft ISSUE document + assignment) | `hnd.prepare` | `ISV-DRAFT` |
| 10 | Armourer confirms serviceability (faulty path below) | `mnt.certify` | `ARMOURER-CONFIRMED` |
| 11 | Kote JCO physically verifies | `hnd.verify` | `VERIFIED` |
| 12 | Soldier acknowledges at the counter (recorded by the Kote NCO), then the HAV witnesses; the ledger posts here and the item becomes issued | `hnd.acknowledge`, then `hnd.witness` | `ACKNOWLEDGED` then `ISSUED` |
| 13 | QM records the primary-account entry once | `hnd.account` | `PENDING-RETURN` |
| 14 | Item stays outstanding until a W3 return posts, which sets the stage to `CLOSED` | W3 return | `CLOSED` |

Special cases implemented:

- Rejection or return at any approval step returns the demand to the HAV (`RETURNED-TO-HAV`) with the approver's reason, cancels the order and releases the reservation.
- Maker-checker at the handover: the Armourer cannot be the voucher preparer; the verifier cannot be the preparer or the Armourer; the witness cannot be the user who recorded the acknowledgement. The HAV (maker) cannot decide its own demand.
- Duplicate same-item warning (`identicalItemHeld`): the Company Commander step refuses an approval without a remark.
- Delegate roster (Adjutant, `dmd.roster.manage`): a named delegate becomes eligible for the absent approver's steps; the delegate must hold `apr.decide`. An absent approver cannot decide while listed. With no delegate named, the request stays pending and is flagged in the issue desk.
- Urgent lane: the Subedar Major marks urgent; notifications are written for the 2IC and CO holders; a due time is set only when `URGENT_TIMER_HOURS` is configured.
- Order expiry: an order past `ValidUntil` is expired, its voucher cancelled, its reservation released and the demand cancelled. This runs when the demand or desk is read or a step is taken. There is no background timer.
- Faulty serial at the Armourer: a defect description is required; the voucher is cancelled, the reservation released, a W4 defect and case are opened, and the stage returns to `CO-APPROVED` so another serial is reserved under the same order.
- Generic paths are closed on W1 records: the generic demand submit/cancel/dispatch/forward endpoints refuse a permanent-issue demand (`dmd.permanent.controlled`), and the generic document submit/cancel refuse a W1 voucher (`trx.w1.controlled`). A reserved serial cannot be issued on another document (`trx.serial.reserved`).

### 3.2 HAV portal (backend `GET /api/portals/hav`, soldier list `GET /api/permanent-issues/soldiers`)
Dashboard counts, unit info, soldier list and search, raise form (soldier, item type, purpose, entitlement basis), DEM reference, status tracking, last return/reject reason, approval history, witness action. The HAV has `dmd.raise`, `hnd.witness` and nothing that approves.

### 3.3 Issue desk (`GET /api/portals/issue-desk`)
Shows each role the permanent-issue steps waiting for it (reserve, prepare voucher, confirm serviceability, verify, acknowledge, witness, account, mark urgent) and the list of requests that nobody can decide. Approval-chain decisions are taken on the existing Approvals page.

### 3.4 Ammunition Custodian portal (`GET /api/portals/ammunition`)
Separate from the HAV portal and gated by `amm.account` only: lot-level stock, receipt and issue document lines, pending (draft/submitted/approved) ammunition documents, and the report codes `AMMUNITION_ACCOUNT` and `TRAINING_REGISTER`. It has no approval authority and nothing in it touches the W1 chain. Ammunition is limited to administrative accounting data.

### 3.5 Printable documents (`GET /api/permanent-issues/{id}/documents/{kind}`)
Kinds `demand-form`, `issue-order`, `issue-voucher`, `charge-sheet`; HTML for the browser's print dialog. The Issue Order is refused until the CO has approved; the voucher until it exists; the charge sheet until the item is issued. The voucher carries three copies (Kote, Company, Soldier). Signature lines are blank for wet signatures; names shown are those who took each recorded step.

## 4. Files changed

**Domain**: `Modules/Demands/PermanentIssueEntities.cs` (new), `Modules/Approvals/ApprovalEntities.cs` (action and subject codes).

**Application**: `Modules/Demands/` — `PermanentIssueContracts.cs`, `PermanentIssueService.cs`, `IssueHandoverService.cs`, `PermanentIssueHandlers.cs`, `PermanentIssueQueries.cs`, `PermanentIssueDocuments.cs` (all new), `DemandService.cs` and `DemandContracts.cs` (guards); `Modules/Approvals/ApprovalService.cs` and `ApprovalContracts.cs` (step observer, roster delegates, absent approvers); `Modules/Transactions/DocumentService.cs`, `PostingEngine.cs`, `IPermanentIssueControls.cs` (new); `Modules/Administration/SettingKeys.cs`; `Common/Security/PermissionCatalog.cs`; `Common/Abstractions/IRecordNumbers.cs`; `Installation/SystemSeeder.cs`; `DependencyInjection.cs`.

**Infrastructure**: `Persistence/DataAccess/PermanentIssueData.cs` (new), `WorkflowData.cs`, `DemandData.cs`, `Persistence/Configurations/Demands/PermanentIssueConfigurations.cs` (new), `InventoryDbContext.cs`, `SchemaSql.cs`, `DependencyInjection.cs`, `Persistence/Migrations/20261216055953_PermanentIssueWorkflow.cs` (+ Designer, snapshot).

**Api**: `Endpoints/ApiEndpoints.cs`.

**Desktop**: `Api/PermanentIssueContracts.cs`, `Api/InventoryApi.cs`, `ViewModels/Pages/PermanentIssueViewModels.cs`, `ViewModels/Pages/PageRegistry.cs`, `ViewModels/Infrastructure/Navigator.cs`, `Services/Capability.cs`, `Services/CapabilityProbe.cs`, `Views/Pages/PermanentIssuePages.xaml`, `Views/PageTemplates.xaml`, `Localization/Strings.en.json` and `Strings.hi.json`.

**Tests**: `tests/Inventory.IntegrationTests/Api/PermanentIssueWorkflowTests.cs` (new, 12 tests). Six existing expectations were updated for the schema change: table count 77 → 83 (in `MigrationTests`, `CoreSchemaTests` and `ModelCoverageTests`), applied migrations 17 → 18 and the last migration name (in `InstallationTests`, and the migration-history list in `MigrationTests`).

Also created: `PERMANENT_ISSUE_WORKFLOW_AUDIT.md` (the earlier audit). A source/test backup from before the work is at `%LOCALAPPDATA%\Temp\inv-backup\src-tests-before-w1.tar`.

## 5. Database and API changes

**Schema (additive, one migration `PermanentIssueWorkflow`; no existing table changed)**: `dmd_permanent_issue`, `dmd_issue_reservation`, `dmd_issue_order`, `dmd_issue_handover`, `dmd_issue_event`, `dmd_delegation`.
- Partial unique indexes: one ACTIVE reservation per serial and per demand; one live handover per order.
- `dmd_issue_event` is append-only; the other five are no-delete. Triggers are literal copies of the `SchemaSql` ones, as the earlier migrations do.
- This is a **schema addition beyond the 60/77-table design documents** that I made after the user told me to stop asking and proceed. `DATABASE_DESIGN.md` has not been updated. Please review and approve, or tell me to revert.
- No new `StepActions` or `DemandEvents` codes were added (both are CHECK-constrained); the new events live in `dmd_issue_event`. The urgent notification reuses the existing `GENERAL` type.

**Settings** (seeded empty, "NOT CONFIRMED by the unit"): `ISSUE_ORDER_VALIDITY_DAYS`, `URGENT_TIMER_HOURS`.

**Permissions added**: `dmd.reserve`, `dmd.urgent`, `dmd.roster.manage`, `hnd.prepare`, `hnd.verify`, `hnd.acknowledge`, `hnd.witness`, `hnd.account`. Installations that already exist receive them once on the role profiles below.

**Seeded approval rule**: `DMD.PERMANENT_ISSUE` with COY_JCO, COY_COMMANDER, KOTE_JCO, QUARTERMASTER, BN_SUB_MAJOR, BN_2IC, BN_CO.

**Endpoints (all new)**
- `/api/permanent-issues`: list, soldiers, detail, reservable serials, create, update, submit, cancel, reserve, release, urgent, voucher, documents/{kind}.
- `/api/issue-handovers/{id}`: serviceability, verify, acknowledge, witness, account.
- `/api/delegations`: list, create, cancel.
- `/api/portals`: hav, issue-desk, ammunition.

## 6. Role-permission matrix (seeded profiles)

| Role | W1 permissions added | Existing permissions it relies on |
|---|---|---|
| SUBUNIT_HAVILDAR (HAV) | `hnd.witness` | `dmd.raise`, `inv.stock.view` |
| COY_JCO, COY_COMMANDER, BN_2IC, BN_CO | none (decide through the chain) | `apr.decide` |
| KOTE_JCO | `dmd.reserve`, `hnd.verify` | `apr.decide` |
| QUARTERMASTER | `hnd.account` | `apr.decide` |
| BN_SUB_MAJOR | `dmd.urgent` | `apr.decide` |
| BN_ADJUTANT | `dmd.roster.manage` | `apr.decide` |
| KOTE_NCO | `hnd.prepare`, `hnd.acknowledge` | `trx.document.create`, `asg.manage` |
| ARMOURER | none | `mnt.certify` |
| AMMO_CUSTODIAN | none | `amm.account` (separate from every W1 permission) |

The HAV and the Ammunition Custodian share no permission, and the Custodian has none of the W1 permissions.

## 7. Status transitions

`DRAFT → RAISED → VERIFIED-COY → COY-APPROVED → RESERVED → QM-CLEARED → SM-VERIFIED → 2IC-REVIEWED → CO-APPROVED → ISV-DRAFT → ARMOURER-CONFIRMED → VERIFIED → ACKNOWLEDGED → ISSUED → PENDING-RETURN → CLOSED`

Side exits: any approval step → `RETURNED-TO-HAV` (reject or return; resend creates a new request); `ISV-DRAFT` → `CO-APPROVED` (faulty serial, reserve another); `CO-APPROVED`/`ISV-DRAFT` → `EXPIRED` (order validity passed); `DRAFT`/`RETURNED-TO-HAV` → `CANCELLED` by the HAV. Handover status: `ISV-DRAFT → ARMOURER-CONFIRMED → VERIFIED → ACKNOWLEDGED → ISSUED → ACCOUNTED`, or `CANCELLED`. Each transition checks the stage, the role and the maker-checker rules, and writes the actor, time and remarks to the approval step or `dmd_issue_event`. Repeating a step is refused.

## 8. Test results

Full run: **558 passed, 0 failed, 0 skipped**.

New W1 tests (`PermanentIssueWorkflowTests`, real API + real SQLite, 12):
1. Full 14 steps in order to issue, accounting; no skipped or self-decided stage; Issue Order numbered only at CO approval; validity not invented; approval alone moves no stock; generic submit/cancel refused on the voucher; each handover step refused out of order; maker-checker at verify, acknowledge and witness; second witness refused; QM entry once; full actor trail; the four printable documents (voucher has three copies) and their refusal before their step.
2. Rejection returns to the HAV with the reason and frees the serial; a serial cannot be reserved twice; a decided request cannot be decided again.
3. Entitlement outside scale requires a QM remark.
4. Duplicate item requires a Company Commander remark.
5. Reserve refused before the Company Commander approves and for an unserviceable serial.
6. Faulty serial: voucher cancelled, reservation released, defect created, another serial reserved, new voucher.
7. Order expiry with a configured validity (clock advanced); no step after expiry.
8. Urgent: only the Subedar Major; 2IC and CO notified.
9. Roster: flagged when no delegate; absent approver blocked; delegate without `apr.decide` refused; delegate with it decides; non-Adjutant cannot keep the roster.
10. W3 return closes the permanent issue and clears the holding.
11. Ammunition portal closed to the HAV; an unrelated role cannot raise a demand.
12. Generic demand endpoints refuse a permanent-issue demand.

Existing tests: all pass. Their expectations changed only where the schema grew (see section 4).

## 9. Remaining gaps (not done, not claimed)

- **Desktop pages are unverified in a running UI.** They build and the template/localization tests pass, but I did not launch the WPF client or click through them. Treat them as a first cut.
- **No desktop screen for the leave roster** and no desktop button for the printable documents (use the API URLs).
- **Ammunition Custodian data is not asserted.** The tests prove the access rule only; stock, document and pending contents were not checked with seeded ammunition.
- **Urgent "short timer" is a field, not an engine.** Without `URGENT_TIMER_HOURS` there is no due time; with it, overdue is only flagged on reads. No automatic escalation or reminders.
- **Expiry and the sweep run only on reads and steps**, not on a schedule.
- **Soldier acknowledgement is recorded by the Kote NCO at the counter**, because soldiers have no login. A soldier's own signed-in acknowledgement is not built.
- **The QM account entry (step 13) is a recorded confirmation.** The ledger itself posts at step 12.
- Not covered by a test: the Ammunition portal's contents, the desktop UI, order validity expiring mid-handover on the voucher, concurrent double-reserve race beyond the unique index, and the Hindi strings (machine-written, need a native-speaker review).
- Existing documents were not updated: `DATABASE_DESIGN.md`, `ER_DIAGRAM.md`, `MODULE_BOUNDARIES.md` do not describe the six new tables.

## 10. Unresolved policy decisions (need the unit's answer; I did not decide them)

1. **Issue Order validity N days** — `ISSUE_ORDER_VALIDITY_DAYS` is empty. Until set, orders never expire.
2. **Urgent timer length** — `URGENT_TIMER_HOURS` is empty.
3. **"Company JCO/NCO" at step 2** — only COY_JCO is in the chain. If the NCO may also verify, say so.
4. **Serialized items only** — a permanent issue reserves one serial. Non-serialized items are refused.
5. **Entitlement rule** — any status other than "within scale" needs a QM remark; it does not block. Confirm whether it should block.
6. **Leave roster rules** — an absent approver cannot decide while listed; the delegate needs `apr.decide`; who may be a delegate and for how long is not defined by the workflow.
7. **Acknowledgement actor** — Kote NCO records it for the soldier (see gaps).
8. **Faulty serial** — the same order is kept and a new serial is reserved. Confirm whether a new CO approval is needed.
9. **Schema approval** — the six additive tables (section 5).
10. **Provisional role profiles** — the seeded permission sets are provisional, like the existing profiles.
