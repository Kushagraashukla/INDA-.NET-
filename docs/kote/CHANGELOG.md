# Kote SOP work — change log

Branch `kote-sop-gap-fill` (local only; not pushed, not committed). Newest first.

## Cleaning of the arms in the training firing · 2026-12-29

- Schema (approved): migration `AddFiringCleaning` adds `pre_cleaning_id` and `post_cleaning_id` (nullable, restricted FK to `mnt_inspection`) to `mnt_training_firing`.
- Cleaning is an inspection of the new types `PRE_FIRING_CLEANING` / `POST_FIRING_CLEANING` (loaded by the SOP lists loader; names are working names, no checklist points yet, pending the client's OQ-09 content).
- Flow: plan → inspect → **clean (before issue)** → issue → **clean (after firing)** → return and close. Rounds cannot be issued without the pre-cleaning, and the firing cannot close without the post-cleaning (`trn.pre_cleaning.required`, `trn.post_cleaning.required`; a wrong type gives `trn.cleaning.type`).
- Print: `GET /api/maintenance/firings/{id}/record` is one document with the firing, the rounds, and the four inspection records (inspection and cleaning, before and after). Desktop: **Print firing record** on Training firings, plus a **Next step** column.
- Training register report gains the two cleaning columns. English and Hindi strings.

## End-to-end verification pass · 2026-12-15

- Fixed: English titles of the reports Annex A, Annex F, Board Register and Register Map were mixed up with their descriptions (Hindi text appeared in the English list).
- Fixed: "Who holds what" showed a bare reference (`#01A275B4`) for a soldier of a company when a battalion user without the personnel list permission opened it. The assignment list now carries `holderName` (additive field); the desktop uses it when the person cannot be looked up.
- Verified over HTTP, in the desktop UI and directly in the SQLite file: receipt, issue, soldier verification, inspections (templates, schedules, results), defects, repair case and return to service, boards, loss reports, observations, private arms registration, document library, SOP lists and all 42 reports. See the report to the user for what was not covered.

## Whole-document pass against the attached SOP · 2026-12-13

- **Annex A** report `ANNEX_A` (handing/taking-over certificate: aspects reviewed, outstanding matters, parties). **Annex F** report `ANNEX_F` (version, date, summary, prepared by, approved by, status).
- **Board of Survey / investigation proceedings files** (SOP 4.1): report `BOARD_REGISTER`.
- **Register map** report `REGISTER_MAP`: all 24 registers and the 14 additional records of SOP 4/4.1, and Parts I–XIV of SOP 17, each mapped to the report that holds it (REQ-00-03 nomenclature map; a report title can still be renamed in terminology).
- **Control points** (SOP 15) now list exactly the twelve SOP points, each with exceptions and OK/ATTENTION; vacant appointments are counted.
- **SOP lists loader** (`POST /api/maintenance/sop-starter`, admin page "Load the SOP inspection lists"): the eight inspection types of SOP 7 and the 25-line checklist of SOP 7.1, once; no interval is set because intervals come from orders.

## Annex C inspection observations; Annex B open items · 2026-12-13

- Checked against the attached SOP document (same SOP the build is based on). Gap found: Annex C (observation, risk, owner, corrective action, due date, closure evidence, reviewing authority) had no record.
- Migration `KoteInspectionObservation` adds columns to `rec_review_action` (kind, observation, risk, inspection, reviewed by/at; existing rows stay `REVIEW`). No new table: 77 tables, 17 migrations.
- `ReviewActionService.RecordObservationAsync` and `ReviewAsync` (reviewing authority must differ from the recorder; closure needs evidence). Endpoints `POST /api/reconciliation/observations` and `/review-actions/{id}/review`.
- Report `ANNEX_C`; observations appear on the pending tracker as `INSPECTION_OBSERVATION`; Annex E lists review decisions only. Desktop form **Record an inspection observation**, English and Hindi.
- Daily summary (Annex B) now also counts defects not yet in a case, pending repair cases and pending inspection observations.

## Handover count link, appointment roles, custody stamp · 2026-12-12

- Desktop: link a completed stock count to a handover; **Appointment roles** page (attach/remove a role for an appointment). English and Hindi.
- Vouchers register: the maker is shown with the appointment held on the posting date (REQ-01-03), read side only; the ledger is unchanged.
- Traceability rows REQ-01-08 and REQ-05-05 corrected.

## Document purpose, reconciliation and closure; custodian control point; two forms · 2026-12-12

- **Schema (approved by "finish all")**: migration `KoteDocumentClosure` adds `trx_document.purpose` (nullable text) and the table `trx_document_closure`
  (one row per posted document: reconciled at/by, closed at/by, remarks). Now 77 tables, 16 migrations. Nothing dropped or renamed.
- `CreateDocument` gained an optional `Purpose` (REQ-07-04). `DocumentClosureService` reconciles a posted document and then closes it; closing is refused
  while a discrepancy raised from the document is open (`trx.closure.discrepancy`) and needs `rec.record` on the unit (REQ-07-09). Endpoints
  `POST /api/reconciliation/document-closures/{id}/reconcile` and `/close`.
- Supporting vouchers register now shows purpose, the responsible person with rank and current appointment (REQ-07-06), and the reconciled and closed dates.
- Control points gained "Items with no custodian" (REQ-01-01); it reports exceptions, it does not block postings.
- Desktop: **Order a board** (capability `BoardOrder`, `rec.board.order`) and **Reconcile or close a document** forms, English and Hindi.

## Primary / subsidiary account reconciliation report · 2026-12-12

- New report `ACCOUNT_RECONCILIATION` (REQ-01-04, REQ-05-05): per item, the primary (ledger) total against in-store, on-charge and elsewhere,
  with any unaccounted difference; plus exceptions between the assignment register and the ledger (on charge with no active assignment, and the reverse).
  Ammunition rows are labelled separately. Read-only; no schema change. English and Hindi strings; included in the report-generation test.

## Desktop — three more forms · 2026-12-12

- New pages (Maintenance group, each shown only to accounts holding the matching right on the unit): **Plan a training firing** (`trn.record`),
  **Register a private arm** (`pvt.record`), **Propose a document or revision** (`adm.settings.manage`). Each validates required fields before
  sending, sends once (idempotent), says plainly what happens next, in English and Hindi. New capabilities `PrivateArmsRecord` and `TrainingRecord`.
  Files: `RecordFormViewModels.cs`, `OversightPages.xaml`, `Navigator.cs`, `PageRegistry.cs`, `CapabilityProbe.cs`, `Capability.cs`, `InventoryApi.cs`, `ApiContracts.cs`.
- Still without screens: linking inspections / issue / return to a firing, depositing and withdrawing a private arm, starting and accepting a handover
  (these need list screens first, because they act on an existing record).

## Desktop — Report loss or damage · 2026-12-12

- New page **Report loss or damage** (Maintenance group; shown to accounts holding `rec.record` on the unit): pick the serial-numbered item, choose
  loss or damage, date discovered, circumstances; sent once (idempotent) to `POST /api/reconciliation/loss-reports`; English and Hindi.
  Files: `LossViewModels.cs`, `OversightPages.xaml`, `Navigator.cs` (`PageKey.ReportLoss`), `PageRegistry.cs`, `InventoryApi.cs`, `ApiContracts.cs`, strings.
  Test: `A_loss_report_needs_the_item_and_the_circumstances_…`. Remaining screens (firing, handover, private arms, document revision) follow the same pattern.

## Phase 5 (part 2) — ammunition account and training register · 2026-12-12

- Reports `AMMUNITION_ACCOUNT` (lot-tracked, non-serialized stock only, kept apart from the arms account: balance by lot with expiry, and
  issues/expenditure/returns of the period; resolves D-05 at the reporting level — the ledger itself is still shared) and `TRAINING_REGISTER`
  (firings with order, both inspections, documents and rounds issued/expended/returned). Covered by the all-report-codes theory. 519 tests pass.

## Phases 9–10 (part) — daily summary and document library · 2026-12-12

- **Daily summary (Annex B):** report `DAILY_SUMMARY` — parade state, in/out register, stock in transit, and the open items needing a decision
  (unresolved discrepancies, loss reports not closed, condemnations awaiting approval, handovers not yet accepted). Test `The_daily_summary_…`.
- **Document library and SOP revision (§22, W-22, Annex F):** table `rec_controlled_document` (73 tables; migration `KoteDocumentLibrary`).
  `DocumentLibraryService.ProposeAsync` creates a new version (document code, category SOP/ORDER/ANNEXURE/OTHER, summary of change, review date); it becomes
  current only through the approval chain (`REC.SOP_REVISION`; the proposer cannot decide it); the previous version is then **superseded, never deleted**;
  one revision can be pending per document. Report `DOCUMENT_LIBRARY` flags current documents past their review date, and the audit checks gain
  `REVIEW_OVERDUE` (REQ-00-04). Test `KoteDocumentLibraryTests`.
- Not yet: desktop screens to propose and read documents, nomenclature mapping for register names (REQ-08-01), configurable intervals (currently the
  loss-inquiry 3-day limit is a constant), monthly dashboard, calendar, control-point checklist (§20), Annex E.

## Phase 7 — automated audit checks and audit pack · 2026-12-12

- New reports `AUDIT_CHECKS` and `AUDIT_PACK` (need the audit permission): six automated checks over the period — **late entries** (closes
  defect D-04), **missing authority/voucher**, **never acknowledged**, **unserviceable item still on a soldier's charge**, **open discrepancies**,
  **losses with no inquiry requested after 3 days** — each with its count and the first record numbers. The pack bundles the checks, the vouchers
  register, loss register, condemnation register and the discrepancy report in one file. No schema change.
- Test: `The_automated_audit_checks_count_late_entries_…`.

## Phase 8 (part) — handover and private arms · 2026-12-12

- **Handover (W-19, register 3, Annex A):** table `rec_handover`. `HandoverService`: initiate (appointment, outgoing ≠ incoming, order required) →
  link a *completed* stock verification begun after the handover → only the **incoming holder** accepts or disputes (dispute needs a reason).
  Report `HANDOVER_REGISTER`. API `/api/reconciliation/handovers…`. Test `KoteHandoverTests`.
- **Private arms (W-20, registers 14 and 15):** tables `rec_private_arm` and append-only `rec_private_arm_movement` (triggers in migration `KotePrivateArms`),
  permission `pvt.record` (Private arms custodian). Registering an arm needs approval by someone else (`REC.PRIVATE_ARM`); only an authorised arm
  can be deposited; deposit and withdrawal must alternate. Reports `PRIVATE_ARMS_REGISTER`, `PRIVATE_ARMS_MOVEMENTS`. Test `KotePrivateArmsTests`.
- 72 tables. Not yet: desktop screens for handover and private arms, authorisation register (register 21).

## Phase 6 (started) — loss and damage reporting (W-12, register 18) · 2026-12-12

- New table `rec_loss_report` (migration `KoteLossReport`; 69 tables). `LossReportService`: **report** a loss or damage (reconciliation right on the unit;
  kind LOSS/DAMAGE, quantity, discovery time not in the future, circumstances required; a serialized item is reported as one of its own type);
  **request an inquiry** through the approval chain (new action `REC.LOSS_INQUIRY`, seeded once; the reporter cannot decide it, so the board
  is only held on another authority's order, REQ-03-06); **close** with written findings, only after the inquiry was ordered. Reports are never
  edited or deleted. API `POST /api/reconciliation/loss-reports`, `/{id}/inquiry`, `/{id}/close`. Register 18: report `LOSS_REGISTER`.
- Test: `KoteLossTests`. Not yet: desktop screens, Annex D export, automatic preservation (lock) of related vouchers (REQ-05-09), tie to write-off.

## Phase 5 (started) — training firing with added inspections (W-07) · 2026-12-12

- New table `mnt_training_firing` (migration `KoteTrainingFiring`; 68 tables) and new permission `trn.record` (seeded on the Training officer, Ammunition
  custodian and Armourer profiles; added once to existing installations). `TrainingService`:
  1. **Start** a firing under a training order (order reference and purpose required).
  2. **Pre-training inspection** (the ADDED control): an inspection of the unit must be submitted and linked before anything can be issued
     (`trn.pre_inspection.required`).
  3. **Issue**: link the posted duty-out document; rounds issued are counted from ammunition (consumable) lines only.
  4. **Close**: link the posted duty-in document and a *new* post-training inspection; rounds expended + returned must equal issued, else the
     firing is left in `MISMATCH` for the discrepancy process (`CLOSED` otherwise).
- API: `POST /api/maintenance/firings`, `/firings/{id}/pre-inspection`, `/issue`, `/close`.
- Test: `KoteTrainingTests`. Not yet: desktop screens for firings, training expenditure register, separate ammunition account (D-05),
  explosives (W-09), ammunition mismatch workflow (W-11), automatic discrepancy on MISMATCH.

## Phase 4 (started) — condemnation (W-06, register 17) · 2026-12-12

- New table `mnt_condemnation` (migration `KoteCondemnation`; 67 tables): a technical authority (`mnt.certify`) proposes condemnation of an
  **unserviceable** item with a written reason; one live proposal per item; decided through the approval chain (new action `MNT.CONDEMNATION`,
  seeded once per installation) by someone other than the proposer; the approved record is the authority a later write-off cites.
  Files: `MaintenanceEntities.cs`, `MaintenanceService.cs` (`ProposeCondemnationAsync`, `CondemnationApprovalHandler`), `MaintenanceConfigurations.cs`,
  `WorkflowData.cs`, `IRecordNumbers.cs` (series `CND`), `ApprovalEntities.cs`, `SystemSeeder.cs`, `DependencyInjection.cs`.
- API `POST /api/maintenance/condemnations`; desktop button "Propose condemnation" on closed-not-repairable cases (English and Hindi).
- Register 17: report `CONDEMNATION_REGISTER`.
- Test: `Condemnation_is_proposed_by_a_technical_authority_…`. 504 tests pass.
- Not yet: the write-off document does not yet **require** an approved condemnation (planned with Phase 6 loss/write-off rules).

## Phase 3 (started) — supporting vouchers register · 2026-12-12

- **Register 24 — Supporting Vouchers Register** (new report `VOUCHER_REGISTER`, PDF and Excel, in the Reports screen under Accountability):
  every posted document in the period with its date, the date it was entered, a **LATE** flag when it was entered on a later day than it
  happened (this also gives the audit check for defect D-04 a first visible form), authority, voucher, from/to store, who made it,
  who acknowledged it and when, and whether it was reversed. Files: `ReportingContracts.cs` (code, `VoucherReportRow`, `GetVoucherRowsAsync`),
  `ReportBuilder.cs`, `ReportingData.cs`, desktop `ReportsViewModel.cs`, strings in English and Hindi. No schema change.
- Test: `The_supporting_vouchers_register_lists_references_acknowledgement_and_flags_late_entries`. 502 tests pass.
- Already covered from Phase 1 for W-01/02/03: references, acknowledgement, returns citing the issue voucher. The dispatch/receipt
  workflow (W-16) already existed with acknowledgement. Still open in Phase 3: purpose/category on a transaction (REQ-07-04), appointment
  stamped on entries (REQ-07-06, with Phase 8), reconcile/close step (REQ-07-09), pending tracker with age and owner (REQ-05-08).

## Phase 2 (started) — soldier self-service · 2026-12-12

- **Items on my charge** (portal P10): new navigation entry for any account linked to a person record. It opens the existing soldier page
  for that person (items held, serials, custody history). The API (`GET /api/soldiers/{id}`) now lets a person read **only their own**
  record without any permission; anyone else still needs personnel rights. No schema change.
- Desktop: `Capability.OwnCharge`, `PageKey.MyCharge` (navigates to the soldier page of the signed-in person), strings in English and Hindi.
- Test: `A_soldier_without_any_permission_reads_their_own_items_on_charge_and_nobody_elses`. 500 tests pass.
- **Not built as empty shells:** the Adjutant, Inspection & audit, Ammunition, Private arms and Technical portals have no data to show yet.
  Their screens are built together with the features they present (Phases 3–8) so that no empty page ships; their roles and portal
  codes already exist (Phase 1).

## Phase 1 (roles and portal codes) · 2026-12-12

- 12 SOP appointments added as separate roles (technical authority, board/inspecting officer, company 2IC, orderly officer, training officer,
  duty JCO, duty NCO, ammunition custodian, private arms custodian, storeman, sub-unit Havildar, soldier). Seeded on first start and added
  to existing installations; nothing existing is changed (the Adjutant profile keeps its current portal in existing installations).
- Orderly Officer, Duty JCO, Duty NCO and the Board officer hold no posting, issue or certification permission (REQ-03-07).
- New portal codes `ADJUTANT`, `INSPECTION_AUDIT`, `AMMUNITION`, `PRIVATE_ARMS`, `SOLDIER`. Migrations `20261212102550_KotePortalsAndRoles`
  (role check; SQLite rebuilds `idn_role`) and `20261212103420_KotePortalsAndRolesSchemaObjects` (restores its trigger).
- Tests: installation test now checks the 25 profiles, that the supervisory roles hold no accounting permission, and that only
  `ARMOURER` and `TECH_AUTHORITY` hold `mnt.certify`; upgrade test covers the rebuilt role table. 499 tests pass. Verified on the
  demo database with data (30 roles after upgrade).

## Phase 1 (partial) — record controls and serviceability certification · 2026-12-12

**Behaviour**
- A receipt, transfer, ownership transfer, issue, return, adjustment or write-off cannot be sent without an **authority reference** and a
  **voucher/document reference** (`trx.references.required`). Setting `REQUIRE_REFERENCES` (default on). Returns take the authority and
  the original issue voucher from the issue; a receipt against a dispatch takes the dispatch number as its voucher.
- A receipt, issue or return cannot be sent until the receiving party has **acknowledged** it (`trx.acknowledge.required`). Setting
  `REQUIRE_ACKNOWLEDGEMENT` (default on). Receipt: a named receiving-authority person. Issue/return: the soldier the items are issued to
  (resolved by the server, refused for anyone else). Receipt against a dispatch: unchanged (receiving user).
- Serviceability decisions need the new permission **`mnt.certify`**: asking for return to service and closing a case as not
  rectifiable. Recording defects and opening cases still needs `mnt.record`. Seeded on the `ARMOURER` profile; added once to existing
  installations' Armourer role.
- Desktop: Receive requires voucher, authority and receiving authority; Issue requires authorisation and voucher references; all three
  screens acknowledge before sending. Messages in English and Hindi.

**Schema (migration `20261212095607_KoteDocumentAcknowledgement`)**
- New table `trx_document_acknowledgement` (66 tables now): one append-only acknowledgement per document (user, optional person, time),
  with update/delete triggers like the other append-only tables. No existing column or table changed.

**Files changed**
- Domain: `Transactions/TransactionCodes.cs` (kind rules), `Transactions/DocumentAcknowledgement.cs` (new).
- Application: `Transactions/DocumentService.cs`, `Transactions/TransactionContracts.cs`, `Assignments/AssignmentService.cs`,
  `Maintenance/MaintenanceService.cs`, `Administration/SettingKeys.cs`, `Common/Security/PermissionCatalog.cs`, `Installation/SystemSeeder.cs`.
- Infrastructure: `Configurations/Transactions/TransactionConfigurations.cs`, `DataAccess/TransactionData.cs`, `InventoryDbContext.cs`,
  `SchemaSql.cs`, `Migrations/20261212095607_KoteDocumentAcknowledgement*.cs` + model snapshot.
- Api: `Endpoints/ApiEndpoints.cs` (`POST /api/documents/{id}/acknowledge` accepts an optional `personId`).
- Desktop: `Api/InventoryApi.cs`, `ViewModels/Pages/{WorkflowViewModel,ReceiveViewModel,IssueViewModel}.cs`, `Localization/Strings.{en,hi}.json`.
- Demo: `tools/demo/Seed-DemoData.ps1` (acknowledges and supplies references).
- Docs: `docs/database/DATABASE_DESIGN.md` (table count note), `docs/kote/*`.
- Tests: new `KoteRecordControlsTests` (4 tests); existing counts and fixtures updated (66 tables, 5 migrations, receipts with references).
  The shared `WorkflowWorld` switches the two new settings off, as it already does for the controlled-item safeguards, so unrelated
  workflow tests are not forced to carry them; the new tests switch them on.

**Verification**: `dotnet build` 0 warnings / 0 errors; 499 tests pass (495 existing + 4 new); the demo data loads end to end through the real API.

**Not done yet in Phase 1** (still open in `GAP_REPORT.md`): appointment-based permissions and the appointment switcher (D-07, needs the
product-owner decision recorded in GAP §8), the remaining roles of the 23, the masters of §6, and compliance defects D-05/D-06
(ammunition account, discrepancy rework).

### Desktop: private arms and handovers lists
- New read endpoints `GET /api/reconciliation/private-arms` and `/handovers`.
- New desktop pages "Private arms register" (deposit / withdraw / register) and "Handovers" (accept / dispute), with English and Hindi strings.
- Full suite: 522 passed, 0 failed. Nothing committed or pushed.

### Reports: pending tracker, calendar, control points, monthly dashboard, authorisation register
- `PENDING_TRACKER` (REQ-05-08): discrepancies, losses, condemnations, handovers, defects and open maintenance cases still waiting, with who holds each and the days waiting.
- `CALENDAR` (§19): inspections, document reviews, loss-inquiry deadlines and lot expiries due within 30 days, with overdue flagged.
- `CONTROL_POINTS` (§20, audit permission): the automated checks plus overdue inspections and expired lots, each OK / ATTENTION.
- `MONTHLY_DASHBOARD` (§21) and `AUTHORISATION_REGISTER` (register 21: authorised vs held vs deficiency, with the order).
- Test: `The_tracker_calendar_control_points_dashboard_and_authorisation_reports_all_generate`.

### Rules and settings
- **Write-off basis:** a write-off is refused (`trx.writeoff.basis`) unless each item has an approved condemnation or a closed loss report; setting `REQUIRE_WRITEOFF_BASIS`.
- **Ammunition mismatch (W-11):** closing a firing whose rounds do not balance raises a discrepancy on the return document at once.
- **Preservation (REQ-05-09):** a document with an open discrepancy raised from it cannot be reversed (`trx.under_review`).
- **Registers (REQ-08-01):** terms `report.<CODE>.title` rename a register; `report.<CODE>.not_applicable` = `true` switches it off.
- **Interval:** `LOSS_INQUIRY_DAYS` (default 3) replaces the fixed 3-day constant.
- Explosives (W-09) share the ammunition account; a note saying so is shown on the firing screen.

### Annex D / Annex E, review actions, appointment access (migration `KoteReviewActionAndAppointmentRole`, 75 tables, 14 migrations)
- Reports `ANNEX_D` (discrepancy report) and `ANNEX_E` (monthly review actions); open review actions also appear on `PENDING_TRACKER`.
- New table `rec_review_action` + `ReviewActionService` (record a monthly-review decision with owner and target date; the owner closes it with remarks); API `POST /api/reconciliation/review-actions` and `/{id}/complete`.
- New table `rec_appointment_role` + `AppointmentAccessService` (needs `idn.role.manage`): roles that go with an appointment. Accepting a handover ends the outgoing holder's grants of those roles and gives them to the incoming holder (D-07; no in-session switcher).
- Tests: `KoteReviewActionTests`, `KoteHandoverTests` (access moves), report generation test.

### Desktop: training firings and review actions
- New pages "Training firings" (link the inspection before issue, link the issue of rounds, close with the return and the inspection after; a mismatch is reported with the discrepancy raised) and "Record a review decision".
- New `GET /api/maintenance/firings`. Tests extended: firing list, handover list.

### Separate ammunition account (D-05, REQ-05-06, REQ-03-03)
- Ammunition (lot-tracked, consumable, counted by quantity) cannot be on the same document as arms or other stores (`trx.account.mixed`), and a document of ammunition can be sent only by a holder of the new permission `amm.account` (seeded on the Ammunition custodian; added once to existing installations). Setting `SEPARATE_AMMUNITION_ACCOUNT` (on).
- Design note: ammunition is separated by item class inside the one ledger and posting engine, with its own account report and permission, rather than a second physical ledger table.

