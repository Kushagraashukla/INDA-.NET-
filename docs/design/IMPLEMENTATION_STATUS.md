# Implementation status — Command Ledger

Status: 2026-12-11. Uncommitted working tree (nothing committed or pushed in this phase).

## 1. What exists

| Area | Location |
|---|---|
| WPF client (API-only, ADR-14 accepted) | `src/Inventory.Desktop/` |
| Portals and profiles (roles with `portal_code`; one active grant per session) | Identity module, `SessionService.SwitchProfileAsync`, `PUT /api/session/profile` |
| Demands (raise, correct, chain, return, reject, dispatch link, receipt) | `Application/Modules/Demands`, `dmd_*` tables |
| Dispatch in transit and receipt against a dispatch with acknowledgement | `DocumentService`, `PostingEngine` |
| Technical acceptance gate (serial/lot via inspections; quantity-only via policy) | `Maintenance/TechnicalAcceptance.cs` |
| Workflow guidance and task list (computed by the API) | `Application/Queries/WorkflowQueries.cs`, `/api/workflow/*` |
| Reports added | DEMAND_REGISTER (with status and unit summaries), DISPATCH_REGISTER, IN_TRANSIT, ACCEPTANCE_PENDING (PDF/XLSX) |
| Demo data (fictitious; Brigade > 3 Bn > 6 Coy > 3 Pl) | `tools/demo/Seed-DemoData.ps1` |

Schema: see DATABASE_DESIGN.md §14 (63 tables, two migrations, post-migration integrity check).

## 2. Provisional configuration (pending unit confirmation)

| Item | Where configured |
|---|---|
| 14 portal profiles and their permissions | Roles screen (seeded by the installer, granted to nobody) |
| Demand chain: Coy Cdr approve → QM verify → Sub Maj verify → Adjt prepare → 2IC review → CO approve → Bde authorise | Approval rules, action `DMD.DEMAND` |
| Who may raise demands (`dmd.raise`); a maker who alone holds the first stage cannot submit | Role permissions |
| Onward distribution (demo): transfers verified by Kote JCO, authorised by Kote CO; A Coy receipts checked by Coy JCO | Approval rules scoped to the battalion / company |
| Technical acceptance settings | Settings: `TECHNICAL_ACCEPTANCE_*` |

## 3. Verified in this phase

- `./build.ps1`: 0 warnings, 0 errors; full suite passed (see the final report for the exact count).
- Fresh database: created, migrated (3 migrations), set up and seeded through the API only.
- End-to-end on the running API with the real demo accounts and profiles:
  - the full 7-stage chain, with stage skipping refused;
  - dispatch with Kote JCO verification and Kote CO authorisation;
  - dispatch linked to the demand;
  - receipt refused without acknowledgement, then acknowledged;
  - Company JCO check, and a second receipt refused;
  - demand RECEIVED; guidance reports acceptance pending;
  - onward issue of the received quantity items refused (quantity policy unresolved);
  - the four new reports generated;
  - ledger integrity check: no differences.
- Real WPF at 1366×768: demands list and detail, guidance panel, portal and profile pickers; Hindi with the dark theme and 115% text on the workspace.

## 4. Known limitations

- Dashboards are profile-aware through the API task list and profile line, not separate tailored layouts per appointment.
- Quantity-only acceptance has no per-quantity acceptance record (needs an approved schema change); the policy is a global setting.
- Repair cases and defects are scoped by the unit owning the item; items held nowhere need installation-wide rights.
- A reversed receipt against a dispatch blocks a new receipt of that dispatch (unique live receipt).
- The demo brigade has no brigade store, so the demo dispatches run from the battalion store to a company store.
- Hindi is a working translation pending official review.
