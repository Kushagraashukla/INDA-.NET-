# W3 P1 — Technical Readiness (preparation and verification only)

Prepared 17 Dec 2026. **Nothing was implemented.** No source, migration, schema, permission, role grant, seed, test, W1/W2 code or demo data was changed. `PostingEngine` and the generic `RETURN` behaviour are untouched. No service was started or stopped; ports 5080 and 5081 were not touched. Nothing was committed or pushed. No authority name, signature, date or approval appears here. **Every unapproved decision is PENDING.**

"Verified" means I read the source in this session. I ran no tests, so statements about tests mean "a test exists and I read it", not "I ran it". Where behaviour comes only from a code comment it is marked so.

Inputs read: `W3_PHASE_0_AUDIT.md`, `W3_POLICY_DECISIONS.md` (Revision 4), `W3_AUTHORITY_REVIEW_P1_READINESS.md`, the W1/W2 reports, and the source files named below.

---

## 1. Verified existing functionality (Task A)

### 1.1 Generic RETURN document lifecycle — VERIFIED

| Stage | Behaviour (file, member) |
|---|---|
| Create | `DocumentService.CreateAsync` → `DemandMakerAsync` demands `trx.document.create` in the unit → `CreateDraftAsync` builds a DRAFT with lines. Only kind `ISSUE` is refused here (`trx.issue.via_assignment`); **a `RETURN` can be created directly through the documents API**, not only through an assignment |
| Line rules | `FillReturnLineAsync`: the line must reference a **posted ISSUE line** (`trx.line.related`), same item type, serial and lot (`trx.line.related_item`); person/team are copied from the issue line. Outstanding quantity is **not** checked at draft time |
| Acknowledgement | `AcknowledgeAsync`: only while DRAFT; refused if already acknowledged; for `RETURN` the soldier is taken from the issue (`HolderOfIssueAsync`) and anyone else is refused (`trx.acknowledge.wrong_person`); stored in `trx_document_acknowledgement` (who recorded, which person, when). Recorded by the draft's maker (needs `trx.document.create`) |
| Submit | `SubmitAsync`: DRAFT only; refuses a W1 issue voucher (`IsHandoverVoucherAsync`, issue side only); requires the soldier's acknowledgement (setting `RequireAcknowledgement`, default on); `engine.ValidateAsync`; `CheckControlledAsync` (second person forced for controlled items); then `approvals.SubmitAsync`. With a request: status SUBMITTED. With none: demands `trx.document.post` and posts |
| Approval | Seeded `TRX.RETURN` rule: `RequiresApproval = true` with one `APPROVER` step (`SystemSeeder`, rule-seeding method). Only DUTY_OUT and DUTY_IN are exempt. The live rule can be changed by an administrator, so it must be read at deployment |
| Post | `DocumentApprovalHandler.OnApprovedAsync` sets APPROVED and calls `PostingEngine.PostAsync` as `SystemActor` |
| Reject | `DocumentApprovalHandler.OnRejectedAsync` sets REJECTED and now calls every handler's `OnRejectedAsync` (the B1 fix) |

### 1.2 `AssignmentService.CreateReturnAsync` — VERIFIED

One assignment only: it builds a RETURN draft from that assignment's issue lines (`asg.return.line` if a line is not part of it), inherits the issue's authority and cites its number, and calls `DocumentService.CreateAsync` (so the caller needs `trx.document.create`; **it does not demand `asg.manage`**, unlike `IssueAsync`). It requires an ACTIVE assignment (`asg.not_active`). Endpoint `POST /api/assignments/{id}/returns`.

### 1.3 `PostingEngine` return posting — VERIFIED

`PostAsync` is one `ExecuteInTransactionAsync`: plan movements → `CheckSerializedTimelinesAsync` → ledger entries → `ApplyToHoldingsAsync` → document POSTED → every `IDocumentEventHandler.OnPostedAsync` → final save → commit. Status must be DRAFT or APPROVED (`trx.document.not_postable`). The `Return` case takes the holding **currently assigned to the issue line's person/team at `IN_STORE`** and clears the assignee (`WithAssignee(null, null)`); `CheckOutstandingAsync` refuses a line larger than what is outstanding (`trx.related.exceeds_outstanding`) and requires the referenced issue document to be posted and not reversed. **Serviceability is never touched.** `ReturnConditionValueId` is stored on the line and has no effect on posting.

### 1.4 The two handlers — VERIFIED

- `PermanentIssueReturnHandler.OnPostedAsync` (`PermanentIssueHandlers.cs:199–`): for every line of a posted `RETURN` with a related issue line, finds the W1 handover by the issue line's document; if the handover is `ISSUED` or `ACCOUNTED`, sets the permanent issue stage `CLOSED` and writes event `RETURNED_W3`. It does not look at quantities. W1 demand lines are created with `Quantity = 1` (`PermanentIssueService.cs:85`), so each W1 issue is one item and this is correct for W1. It loops over all lines, so a RETURN document with lines from several W1 issues closes each.
- `AssignmentDocumentHandler` (Assignments module): on a posted RETURN, `RefreshAsync` recomputes outstanding for **each** issue document touched and closes the assignment at zero. Also loops, so one RETURN spanning several assignments is handled by the engine and handlers; no existing test exercises that, so P1 must test it.
- `DutyDocumentHandler.OnPostedAsync` acts only on `DUTY_OUT` and `DUTY_IN` and looks up lines in `dmd_duty_issue_line`; it ignores every other kind.

### 1.5 Approval and acknowledgement flow — VERIFIED

`ApprovalService.ResolveAsync` selects a rule by unit scope or falls back to the default role setting; `SubmitAsync(Mandatory: true)` forces one default-approver step. `SubmitAsync` is the same for every document kind. Soldier acknowledgement is per **document**, not per request. Maker-checker for approval: the engine refuses the maker as approver (per earlier W1/W2 work and tests; not re-read here).

### 1.6 Audit and ledger — VERIFIED

`AuditInterceptor` audits every entity except `LedgerEntry`, `Holding`, `AuditEntry`, `SecurityEvent`, `GeneratedReport`, `GeneratedReportContent` (`AuditInterceptor.cs:34`), so new W3 entities are audited with before/after values. The ledger is append-only by database triggers (`trg_trx_ledger_entry_no_update`/`_no_delete`); an existing test (`Ledger_posted_documents_and_their_lines_are_protected_in_the_database`) covers protection of posted documents and lines.

### 1.7 WPF "Return equipment" page — VERIFIED

`ReturnViewModel` (`PageKey.Return`, `Capability.RecordStock` = `inv.stock.view` **and** `trx.document.create`, `CapabilityProbe.cs:34`) lists **all ACTIVE assignments** of the unit (`Status: "ACTIVE"`), lets the user tick lines and a condition, and calls `POST /api/assignments/{id}/returns`, then acknowledge and send. It knows nothing about W3. W1 scenario 8 was run through it.

### 1.8 Permission and role seeding — VERIFIED

- `PermissionCatalog.All` holds `(Code, Module, Description)`. `idn_permission.module_code` has a database CHECK from `ModuleCodes.All` (`PermissionConfiguration.cs:17`), so a **new module code needs a migration that widens that CHECK**. The existing code `DMD` (Demands) already covers W1 and W2 permissions.
- Grants: fresh profiles come from `SystemSeeder.PortalProfiles`. For existing installations, `SeedAsync` keeps a **hard-coded list** of new permissions (`_newPermissions`, lines ~108–118); if a profile in `PortalProfiles` lists a permission that is "new", it is granted to the existing profile once (lines ~322–330). So a grant happens only if a permission is both (a) in that hard-coded list and (b) listed under a profile in `PortalProfiles`. **Adding a permission to the catalogue alone grants it to nobody.** This gives a clean control point for "do not grant automatically".

### 1.9 Migration conventions — VERIFIED

EF Core migrations in `Infrastructure/Persistence/Migrations`. The W2 migration (`20261216104246_DutyIssueReturn`) is one file: `CreateTable` with indexes and CHECKs; `Down()` drops the tables only. Earlier migrations that needed triggers use a second `…SchemaObjects` file and a `…Statements.DropAll` helper called before table changes. Names: `ix_<table>_<cols>`, `ux_<table>_<cols>`, `ck_<table>_<rule>`, `fk_<table>_<column>`. Column helpers (`SchemaConventions`): guid and text → TEXT, UTC timestamp → TEXT with a converter, `row_version` INTEGER default 1, `HasRestrictedReference` (restrict on delete), `HasCodeCheck`, `HasCheck`. Partial unique indexes are an established pattern (`HasFilter`, e.g. `ux_dmd_duty_issue_line_live_serial`, `ux_apr_request_subject_type_subject_id_pending`). `MigrationTests` pins the table count (88).

---

## 2. T1-P1 — proposed final schema package (Task B)

**PROPOSED — PENDING. Only `ret_return_request` and `ret_return_line`. Nothing from P2, P3, P4 or P5.** No migration file exists, so the hash is `PENDING`. Types are SQLite types as the project's conventions store them: TEXT for guids, text and UTC timestamps; INTEGER for numbers and booleans.

### 2.1 Changes against the Revision 4 T1-P1 draft (found while verifying)

| Change | Reason (verified) |
|---|---|
| `return_document_id` moves from the request to **each line** | A soldier's items normally sit in several assignments (each W1 issue is its own assignment of one item) and `AssignmentService.CreateReturnAsync` is per assignment. Ammunition must also be on its own document (`CheckAmmunitionAccountAsync`, `trx.account.mixed`). One request can therefore need **several** RETURN documents |
| `assignment_id` removed from the request | Same reason; the assignment is derivable from the issue line's document |
| `soldier_acknowledgement_id` removed; `soldier_acknowledged_at` kept as a summary | Acknowledgement is stored per document in `trx_document_acknowledgement`; the request records when the last one was done |
| Line statuses become EXPECTED, RECEIVED, POSTED, CANCELLED (was EXPECTED, RECEIVED) | P1 itself needs a posted state, and a CANCELLED line is needed when an item is returned through the generic path (6.3) |
| Lookup columns are lookup-value ids, not codes | `RETURN_CONDITION` is already stored as `ReturnConditionValueId`; the reason list should follow it |

The decision document's section 6D should be amended to match **before** the authority approves T1-P1. I have not amended it in this task.

### 2.2 `ret_return_request`

| Column | SQLite type | Null | Notes |
|---|---|---|---|
| id | TEXT | no | PK |
| return_number | TEXT | no | `RET-yyyy-nnnn`; UNIQUE |
| unit_id | TEXT | no | FK → `org_unit` |
| person_id | TEXT | no | FK → `per_person` |
| reason_value_id | TEXT | no | FK → `adm_lookup_value` (list `RETURN_REASON`, administrator-managed) **[D7 soft]** |
| reason_reference | TEXT | yes | mandatory per reason **[D7c]**; service rule |
| status_code | TEXT | no | default `REQUESTED`; CHECK list below |
| requested_by_user_id | TEXT | no | FK → `idn_user` |
| requested_at | TEXT | no | UTC |
| received_by_user_id / received_at | TEXT / TEXT | yes | KN receives; also records presentation |
| presented_at | TEXT | yes | step 2 time as recorded by the KN |
| verified_by_user_id / verified_at | TEXT / TEXT | yes | KJ |
| soldier_acknowledged_at | TEXT | yes | set when every document is acknowledged |
| kote_acknowledged_by_user_id / kote_acknowledged_at | TEXT / TEXT | yes | **[COND D9]**; witness columns are added to this package only if D9d requires one |
| accounted_by_user_id / accounted_at | TEXT / TEXT | yes | QM |
| cc_informed_at | TEXT | yes | **[COND D2d]** |
| closed_at | TEXT | yes | |
| remarks, cancel_reason | TEXT | yes | |
| row_version | INTEGER | no | default 1, concurrency token |

Status CHECK: `REQUESTED, PRESENTED, RECEIVED, VERIFIED, ACKNOWLEDGED, ACCOUNTED, CLOSED, CANCELLED`.

CHECKs (names `ck_ret_return_request_<rule>`):
1. `return_number` not blank.
2. `status_code <> 'CANCELLED' OR cancel_reason IS NOT NULL`.
3. Pairs: `(received_by_user_id IS NULL) = (received_at IS NULL)`; the same for verified, kote-acknowledged and accounted.
4. **KN≠KJ:** `verified_by_user_id IS NULL OR received_by_user_id IS NULL OR verified_by_user_id <> received_by_user_id` (NULL passes).
5. Sequence: `verified_at IS NULL OR received_at IS NOT NULL`; `kote_acknowledged_at IS NULL OR verified_at IS NOT NULL`; `accounted_at IS NULL OR (soldier_acknowledged_at IS NOT NULL AND kote_acknowledged_at IS NOT NULL)` **[COND D9]**.
6. **[COND D9b/D9c]** the Kote acknowledger differs from the receiver and/or the verifier, only as the authority decides.

Indexes: `ux_ret_return_request_return_number` (unique); `ix_ret_return_request_unit_id_status_code`; `ix_ret_return_request_person_id_status_code`.
Foreign keys (restrict): `unit_id`, `person_id`, `reason_value_id`, and every `*_by_user_id`.

### 2.3 `ret_return_line`

| Column | SQLite type | Null | Notes |
|---|---|---|---|
| id | TEXT | no | PK |
| request_id | TEXT | no | FK → `ret_return_request` |
| issue_line_id | TEXT | no | FK → `trx_document_line` (the original issue line; for W1 it belongs to the handover voucher / assignment issue document) |
| item_type_id | TEXT | no | FK → `inv_item_type` |
| serialized_item_id | TEXT | yes | FK → `inv_serialized_item` |
| lot_id | TEXT | yes | FK → `inv_lot` |
| expected_quantity | INTEGER | no | CHECK `> 0` |
| received_quantity | INTEGER | no | default 0; CHECK `>= 0 AND <= expected_quantity` |
| received_serial_number | TEXT | yes | as presented; service rule requires it for a serial item once RECEIVED |
| line_status_code | TEXT | no | default `EXPECTED`; CHECK `EXPECTED, RECEIVED, POSTED, CANCELLED` |
| condition_value_id | TEXT | yes | FK → `adm_lookup_value` (`RETURN_CONDITION`); service rule: set before KJ verification |
| return_document_id | TEXT | yes | FK → `trx_document`; the RETURN document this line is on |
| return_document_line_id | TEXT | yes | FK → `trx_document_line` |
| row_version | INTEGER | no | default 1 |

CHECKs: `serialized_item_id IS NULL OR lot_id IS NULL`; the quantity checks above; `line_status_code <> 'POSTED' OR return_document_id IS NOT NULL`.

Indexes: `ux_ret_return_line_request_id_issue_line_id` (unique); **partial unique** `ux_ret_return_line_open_issue_line` on `issue_line_id` `WHERE line_status_code IN ('EXPECTED','RECEIVED')` (one open W3 return per issue line; the pattern exists in `DutyConfigurations.cs:169`); `ix_ret_return_line_request_id`; `ix_ret_return_line_return_document_id`.

**Not in this package (confirmed):** `ASSESSED`, `UNRETURNED`, `DAMAGED`, `MISSING`, `WRONG_SERIAL` statuses; `defect_id`, `discrepancy_id`, recovery columns; the assessment table; certificate tables; connected-store tables.

### 2.4 Relationship with existing W1 and generic RETURN documents

- A W3 line points at the **same issue line** that `DocumentLine.RelatedLineId` of the RETURN line will point at. W3 does not write `RelatedLineId` itself: it creates the RETURN through `DocumentService.CreateDraftAsync` (public; creates the draft for a given maker without the creation permission check) and lets `FillReturnLineAsync` set it.
- Posting is unchanged, so the W1 handler and the assignment handler close W1 issues and assignments exactly as today. W3 adds only its own `IDocumentEventHandler` to mark lines POSTED and advance the request (and, importantly, an `OnRejectedAsync` and `OnCancelledAsync` to restore state: see 6.6 and the B1 lesson).
- No existing table, column or constraint changes.

### 2.5 Migration `Up()`, rollback, compatibility, impact

- **`Up()`:** one migration, `CreateTable` for the two tables in dependency order, then their indexes and CHECKs; no triggers (nothing in P1 is append-only). No `SchemaObjects` part is needed. The model snapshot is regenerated by `dotnet ef`. Seed data (reason list, permissions) comes from the startup seeder, not the migration.
- **`Down()`:** `DropTable` line then request. It does **not** remove seeded lookup values, permissions or settings. It deletes all W3 data, so it is for development databases only; the real rollback is restoring the backup.
- **SQLite CHECK compatibility:** VERIFIED. SQLite cannot alter a CHECK in place; this project's migrations widen CHECK lists with `DropCheckConstraint`/`AddCheckConstraint` (EF rebuilds the table), at least in `PortalsDemandsDispatch`, `KotePortalsAndRoles` and `KoteInspectionObservation`; triggers on the table are dropped first by a `Statements.DropAll` helper and recreated in a later `SchemaObjects` migration. P1's tables have no triggers, so a future widening for P2/P3 uses the plain route. If a later phase puts a foreign key from a new table to a P1 table, the rebuild must preserve it; this is a P2/P3 test item.
- **Data loss / upgrade impact:** none to existing rows; new tables are empty; a database at the current migration upgrades by adding two tables. The pinned table count in `MigrationTests` changes 88 → 90.
- **Application mode:** the earlier W2 rehearsal needed `Database__ApplyMigrations=true`; how a production install applies migrations is REQUIRES FURTHER VERIFICATION.

### 2.6 Backup and restore procedure (for the rehearsal and any real apply)

1. Stop the application. 2. Take a consistent copy with the SQLite backup API (the project has `SqliteBackupStore`; or `sqlite3 .backup`), not a raw copy of an open WAL database; record size and SHA-256. 3. Apply the migration to a **copy** first. 4. If it fails, restore the backup file over the database and delete its `-wal`/`-shm` files. 5. Seeded rows are removed only by restoring the backup.

### 2.7 Migration test plan (to run only after T1-P1 is approved; never on 5080/5081)

1. Apply to a copy at the current migration; `PRAGMA integrity_check`, `PRAGMA foreign_key_check`.
2. Row counts of every existing table equal before and after.
3. Table list and indexes match the package; `MigrationTests` count updated to 90.
4. Constraint tests: invalid status rejected; KN = KJ rejected; a second open line for one issue line rejected (partial index) while a CANCELLED/POSTED one is allowed; `received_quantity > expected_quantity` rejected; deleting a referenced unit/person/user rejected (restrict).
5. `Down()` on a second copy: the two tables gone, existing data unchanged.
6. Restore the backup over a third copy; compare hashes.
7. Full `./build.ps1` with the real exit code; W1 and W2 regression.

---

## 3. T2-P1 — exact permission matrix (Task C)

**PROPOSED — PENDING. Nothing is granted and the seeder is unchanged.** Module code for all five: `DMD` (no migration; a new module code `RET` would need a CHECK-widening migration on `idn_permission`, so it is not recommended). Enforcement uses the existing pattern `access.DemandAsync(permission, unitId, ct)` as `DutyService` does; the new service would sit in `Application/Modules/Demands` beside W1/W2 (REQUIRES the implementer to confirm against `MODULE_BOUNDARIES.md`).

| Permission | Exact operation | Intended role (proposal; authority confirms) | Backend enforcement | Maker-checker | Overlap that must NOT be reused | Required tests |
|---|---|---|---|---|---|---|
| `ret.raise` | Create, correct, submit and cancel a return request for a soldier of the user's unit, with a reason | Profile named by D1 | New W3 service `Raise/Correct/Cancel` → `DemandAsync(ret.raise, person's unit)` | None required by the brief. Raiser holds no receive/verify right | `asg.manage`, `trx.document.create`, `dmd.raise` | Account without it refused; account with it cannot receive or verify; other unit refused; cancel after RECEIVED refused |
| `ret.receive` | Record presentation; receive the item; compare serial; create the RETURN draft(s); record the soldier's acknowledgement at the counter | `KOTE_NCO` | W3 service `Receive` → `DemandAsync(ret.receive, unit)`; drafts created via `DocumentService.CreateDraftAsync(cmd, maker, ct)`. The soldier acknowledgement calls `DocumentService.AcknowledgeAsync`, which itself demands `trx.document.create` (held by `KOTE_NCO`) | KN is the receiver; the **KJ must differ** (service + CHECK 4) | `asg.manage`, `trx.document.create`, `duty.issue` | Wrong serial refused with nothing stored as received; partial quantity; duplicate receive refused; refused without permission |
| `ret.verify` | Verify and countersign the received lines | `KOTE_JCO` | W3 service `Verify` → `DemandAsync(ret.verify, unit)` | **Required:** refused if the user is `received_by_user_id` (service) and by CHECK 4. **Not** an approval | `apr.decide`, `duty.verify`, `hnd.verify` | KN verifying own receipt refused in service and by direct database write; condition must be set; refused without permission |
| `ret.acknowledge` | Record the Kote acknowledgement to the soldier on a verified request | **Role named by D9a** (nobody until D9 is recorded) | W3 service `KoteAcknowledge` → `DemandAsync(ret.acknowledge, unit)` | Per D9b/D9c (not decided) | `hnd.acknowledge`, `hnd.witness`, `duty.acknowledge` | Before VERIFIED refused; twice refused; D9b/D9c rules once decided; refused without permission |
| `ret.account` | Record the primary account entry and send the voucher(s) for posting | `QUARTERMASTER` | W3 service `Account` → `DemandAsync(ret.account, unit)`; posting goes through `DocumentService.SubmitAsync` (variant V1) or a W3 system-post path (variant V2), see 6.4 | **Not specified in the brief** whether the accounting user must differ from receiver/verifier; the engine already forces approver ≠ maker. Left as an authority question, no rule invented | **`trx.document.post`** (no W3 role gets it), `hnd.account`, `amm.account` | Before both acknowledgements refused; after accounting the request cannot be accounted again; refused without permission |

Notes:
- **No grant happens until** a permission is both in the seeder's hard-coded new-permission list and under a profile in `PortalProfiles` (1.8). P1 code can add the catalogue entries and leave both lists unchanged until T2-P1 is approved.
- The soldier's acknowledgement is recorded under the existing `trx.document.create` check inside `AcknowledgeAsync`. Which permission *should* record it is a small technical question for T2-P1 (wrap under `ret.receive`, as written above, or leave on `trx.document.create`).
- Variant V1 submits through `DocumentService.SubmitAsync`: the submitter needs `trx.document.create` (QM and KN hold it), and only when the live rule needs no approval does it demand `trx.document.post`, which neither holds, so it **fails closed**.

---

## 4. Technical risks resolved or open (Task D)

### 4.1 Can P1 work safely before P2? — YES for flow and stock, with one residual risk

The return posting moves custody only (1.3). P1 adds nothing that depends on assessment. The fail-closed rule (refuse to send any line whose condition is DEFECT_REPORTED) uses data P1 owns (`condition_value_id`). Residual risk: see 4.2.

### 4.2 Can undeclared damage enter serviceable stock? — YES

Verified: posting never changes serviceability; only maintenance and the W2 handler change it. An item returned without a declared defect becomes unassigned, `IN_STORE` and SERVICEABLE, as with the generic return today. P1 can make the declaration **auditable** (condition required before KJ verification; both KN and KJ recorded) but cannot detect damage nobody declared.
Options and consequences (authority to choose; none is chosen here):
- **A. Release P1 with P2.** Removes the residual risk for items sent for assessment; delays P1 use.
- **B. Release P1 alone.** Accept the same exposure as today; the declaration is recorded and attributable.
- **C. Release P1 alone with a mandatory "condition checked" attestation by KN and KJ per line.** Same exposure, stronger accountability; adds a rule to P1 (needs the authority's wording).

### 4.3 Can the generic "Return equipment" page bypass W3? — YES, by several routes

Verified routes: the WPF page; `POST /api/assignments/{id}/returns`; and `POST` of a `RETURN` directly through the documents API (only `ISSUE` is refused). All need only `trx.document.create` (+`inv.stock.view` for the page). None checks for a W3 request.
Options and consequences:
- **A. Coexist (no change).** Zero W1 risk; W3 is optional; a damaged or unrequested return can still bypass it.
- **B. Open-request guard** (the `IsHandoverVoucherAsync` pattern, applied to W3): refuse to *submit* a generic RETURN that touches an issue line with an open W3 line, and refuse to submit a W3-linked draft outside W3. Prevents double returns; does not stop a return with no W3 request. This adds a check in `DocumentService` submit and so is a change to shared code; it needs the authority's and a code-owner's approval, and must not alter behaviour when no W3 request exists.
- **C. Restrict generic returns for W1-issued items.** Closes the bypass; **changes W1 behaviour** (W1 scenario 8 uses this page) and needs its own approval.
- **D. Permission-based:** remove `trx.document.create` from Kote roles. Not viable: breaks receipts, transfers and W3 itself.

### 4.4 Preserving existing W1 return behaviour — ACHIEVABLE

W3 creates ordinary `RETURN` documents that reference the same issue lines, so `PermanentIssueReturnHandler` and `AssignmentDocumentHandler` behave identically. P1 adds one handler and never modifies them. Regression tests: the existing W1 return tests and the W1 scenario run, plus new tests that a W3-created return closes the W1 issue with the `RETURNED_W3` event and the assignment at zero outstanding. One thing to test, not assume: a single RETURN document spanning several assignments (1.4).

### 4.5 W2 isolation — VERIFIED by reading

W2 uses document kinds `DUTY_OUT`/`DUTY_IN` and its own tables; `DutyDocumentHandler` ignores `RETURN`. W2 items are `OUT_ON_DUTY` and unassigned, while the `Return` posting needs `IN_STORE` plus an exact assignee, so a W3 return cannot match a W2 holding. W3 tables reference no `dmd_duty_*` table and the W2 day-close reads only `dmd_duty_issue_line`. W2 tests must still run in the regression.

### 4.6 Concurrent returns and duplicate posting — COVERED by design and by existing tests

- `PostAsync` runs in one write transaction (documented in `EfUnitOfWork` as starting `BEGIN IMMEDIATE`; **a code comment, not independently tested here**), accepts only DRAFT/APPROVED, and `CheckOutstandingAsync` runs inside it, so a second post of the same lines fails `trx.related.exceeds_outstanding`.
- Existing tests: `Concurrent_submissions_of_one_document_post_it_exactly_once`, `Concurrent_postings_competing_for_the_same_stock_never_overdraw_it`, `A_posted_document_cannot_be_submitted_or_posted_again` (read, not run by me).
- New W3 risk: the generic path and W3 can each hold a draft for the same issue line; only the first posts. W3 must then move its line to CANCELLED rather than stay stuck (see B1). The partial unique index prevents two **W3** lines open for one issue line.

### 4.7 Future CHECK widening — SUPPORTED (see 2.5)

### 4.8 Other findings that affect P1 design

- **State restoration after refusal.** B1 showed a rejected approval strands a module's state. The W3 handler must implement `OnRejectedAsync` (request returns to its pre-posting status, lines unchanged) and `OnCancelledAsync` from the first release. Required tests listed below.
- **Controlled-item logic is duplicated.** `DutyService.SubmitForPostingAsync` re-implements `DocumentService.CheckControlledAsync`. W3 should reuse `DocumentService.SubmitAsync` (variant V1) rather than copy it a third time. Variant V2 (D2a = No) would need a posting path; adding a public method to `DocumentService` is additive but touches shared code, so it needs explicit approval; copying W2's logic does not touch shared code but duplicates it.
- **Request-to-document cardinality** (2.1) is the main design correction from this audit.
- **`RET-` numbering.** `RecordNumbers.NextAsync` needs a new `RecordSeries` value and a case counting `ret_return_request` (code only, no schema). Format `RET-yyyy-nnnn` follows `IND-`.
- **Notification type.** `idn_notification.notification_type_code` has a CHECK built from `NotificationTypes.All`; a new type needs a CHECK-widening migration. P1 should use `GENERAL` (no migration) unless the authority wants a distinct type.
- **Module code.** Use `DMD` (no migration).

---

## 5. Test specification (Task E)

**Legend:** **AUTO** = automated integration test (API/service level on a real SQLite file, as the existing suites are); **UI** = actual WPF run with real role logins; **MIG** = migration rehearsal on a disposable copy. None has been written or run for W3. W3 tests must not be reported as UI tests unless the WPF app was driven. All use disposable databases and never ports 5080/5081.

| # | Scenario | Type | Expected result |
|---|---|---|---|
| T1 | Request creation by the Havildar profile D1 names | AUTO + UI | `RET-yyyy-nnnn` issued; status REQUESTED; lines reference the soldier's open issue lines; audit rows written |
| T2 | Invalid request: other unit's soldier; soldier with nothing outstanding; blank reason | AUTO | Refused with a clear code |
| T3 | Duplicate prevention: second request for an issue line already open | AUTO | Refused by service and by the partial unique index (direct insert test) |
| T4 | Receive with the correct serial | AUTO + UI | Line RECEIVED; presentation and receipt recorded |
| T5 | Wrong serial | AUTO + UI | Refused; no line RECEIVED; nothing posted; same refusal as the generic return (`trx.line.related_item`). Recording the attempt is P3 |
| T6 | Partial return (quantity item or one of several lines) | AUTO | Received < expected; the rest stays outstanding on the issue; assignment stays ACTIVE |
| T7 | Over-return and duplicate return after posting | AUTO | Refused (`trx.related.exceeds_outstanding`); no second ledger entry |
| T8 | Soldier acknowledgement: correct soldier / wrong person / twice / after submit | AUTO | Only the issue holder accepted; wrong person and second refused; per-document rows stored |
| T9 | KJ verification: different user succeeds; KN verifying own receipt | AUTO + UI | Succeeds; own receipt refused in service **and** by a direct database write (CHECK) |
| T10 | Condition not set; condition DEFECT_REPORTED | AUTO | Verification refused; a DEFECT_REPORTED line is refused at posting (fail closed); nothing posted |
| T11 | Kote acknowledgement before VERIFIED / twice | AUTO | Refused. Cases for D9b/D9c added once decided |
| T12 | QM account step before acknowledgements; after | AUTO + UI | Refused, then the voucher(s) go for posting; request ACCOUNTED when posted |
| T13 | Approval path (variant V1): independent approver approves | AUTO + UI | Posted by `SystemActor`; stock IN_STORE, assignee cleared; W1 issue CLOSED with `RETURNED_W3`; assignment CLOSED at zero outstanding |
| T14 | Approval **rejected** | AUTO | Request returns to its prior status; lines unchanged; item still with the soldier; no ledger entry; a fresh attempt is possible (B1 regression pattern) |
| T15 | Controlled item (rifle) | AUTO + UI | Second person required exactly as for a generic return; safeguard unchanged |
| T16 | Duplicate submission and concurrent posting: two parallel submits/posts of the same request | AUTO | Exactly one posting; one set of ledger entries; no duplicate return |
| T17 | One request covering several assignments / ammunition and arms | AUTO | Several RETURN documents, one per assignment/account as the engine requires; every issue closes correctly; ammunition separate |
| T18 | Generic and W3 return racing on the same issue line | AUTO | First posts; the other fails; the W3 line ends CANCELLED, not stuck |
| T19 | W1 regression | AUTO + UI | Existing W1 tests pass; W1 scenario 8 through the generic page still works unchanged |
| T20 | W2 regression | AUTO | `DutyWorkflowTests`, `KoteDutyDrawTests` pass; a W3 return cannot match an `OUT_ON_DUTY` holding; day-close unaffected |
| T21 | Audit and ledger integrity | AUTO | `aud_entry` rows for each W3 change with the actor; ledger append-only; existing protection tests pass; integrity check clean |
| T22 | Permission denial | AUTO | Each of the five permissions: an account without it is refused in the backend (direct API call), including `KOTE_NCO` calling verify, `KOTE_JCO` calling receive, Havildar calling account |
| T23 | Migration | MIG | Section 2.7 |
| T24 | Hindi labels and window sizes for the new screens | UI | Same method as W2 |
| T25 | Full build | AUTO | `./build.ps1` with the real process exit code, 0 warnings, all tests pass |

---

## 6. Unresolved authority decisions (all PENDING)

For P1: **D1, D2a–D2d, D9a–D9e, T1-P1, T2-P1.** Before release: **D7** (soft), plus the choices in 4.2 and 4.3, and confirmation of **D3 option A** (P1's connected-stores comparison covers separate lines only). Not needed for P1: D4, D5, D6 (including D6g), D8.

Questions the verification added (none decided here):
- Variant V1 (independent approval after accounting) versus V2 (post by system after QM accounting): follows D2a, but the **order of steps** (brief: KJ → acknowledgements → QM account; approval not mentioned) should be confirmed in D2.
- Whether the accounting user (QM) must differ from the receiver and verifier.
- Which permission records the soldier's acknowledgement at the counter (existing `trx.document.create` or `ret.receive`).

---

## 7. Exact P1 implementation prerequisites

**Authority approvals (recorded with name, reference, date by the authority):**
1. D1. 2. D2a, D2b, D2c, D2d. 3. D9a–D9e. 4. T1-P1 against a named migration and hash. 5. T2-P1 per permission and per grant.

**Package finalisation (engineering, after the decisions):**
6. Amend `W3_POLICY_DECISIONS.md` section 6D to the schema in 2 (line-level document id, statuses, no assignment column).
7. Fix conditional columns: D9 (witness columns if D9d), D2d (`cc_informed_at`), D7 (reason list contents).
8. Generate the migration, compute the hash, and run the rehearsal in 2.7.

**Technical items to settle during implementation (no authority needed):**
9. Add `RecordSeries` entry for `RET-`. 10. Use module code `DMD`. 11. Use `GENERAL` notification type. 12. Add the W3 `IDocumentEventHandler` with posted, rejected and cancelled handling. 13. Prove the `BEGIN IMMEDIATE` behaviour with the concurrency test.

**Before release to users:** D7; decision on 4.2; decision on 4.3; D3 option A confirmed.

---

## 8. Verdict

**READY FOR AUTHORITY APPROVAL** — of the decisions and of the T1-P1 / T2-P1 design.

- The existing code was read and the design fits it: W3 can extend the generic `RETURN`, handlers, approval engine, ledger, audit and migration conventions without a parallel stock engine and without touching W1, W2 or `PostingEngine`.
- Schema and permission packages are specified column by column and permission by permission, with the verification that changed the design (one request can need several RETURN documents).
- **Not ready to implement:** no approval exists, no migration or hash exists (and none may be created yet), and the decision document's 6D needs the amendment in section 7 item 6.

## 9. Summary

**Technically ready:** verified understanding of the return lifecycle, handlers, approval and acknowledgement flow, audit, ledger and seeding; the proposed `ret_return_request` / `ret_return_line` schema; the five-permission matrix; the migration, rollback and backup plan; the CHECK-widening precedent; the risk analysis; and a 25-item test specification.

**Needs authority approval:** D1, D2, D9, T1-P1, T2-P1 (and, before release, D7, the P1-before-P2 choice, the generic-page choice and D3 option A).

**Next implementation step once those are recorded:** amend 6D, then generate the T1-P1 migration against a disposable copy, compute its hash, run the rehearsal, and only then write the P1 service, handler, permissions (catalogue only until grants are approved) and tests, in that order. No W3 code will be written until you tell me to begin.
