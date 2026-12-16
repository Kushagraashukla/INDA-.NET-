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

Done through the API, not the UI: Company Commander, QM, Subedar Major, 2IC and CO approvals (QM needed a remark because the entitlement
check was NO_AUTHORISATION, which is the existing rule).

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

## 7. Test results

RESULT_PLACEHOLDER

## 8. Remaining bugs / caveats

- During testing I accidentally approved an unrelated demo record ("DEMO-0101 Soldier record verification") at the Company JCO step; this affects only the temporary demo-database copy, not the shipped demo DB.
- The ledger posts at the voucher's effective time, not the witness time (schema rule); witness time is on the handover row.
- Hindi strings are machine-written and need a native review.
- The rejection/return display in the HAV grid was not exercised in the UI (the only return/reject paths are covered by backend tests).
- No "waiting for role" column in the HAV tracking grid.
- UI Automation sees grid rows by their raw record text; this is cosmetic for screen readers and should be given proper automation names.

## 9. Unverified

- Faulty-serial path, urgent marking, return of an issued item and order expiry in the **desktop UI** (backend tests cover them).
- Reject/return by an approver through the UI for a W1 request.
- Hindi layout; high-DPI / other resolutions (tested at 1366x768 only).
- `./build.ps1` end to end (see section 7).
