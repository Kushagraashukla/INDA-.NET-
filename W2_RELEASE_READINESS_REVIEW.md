# W2 — Release Readiness Review

Review date: 17 Dec 2026 (system clock). Scope: a focused release-readiness review of the W2 Daily Duty Issue & Return workflow. Nothing was committed or pushed. No migration was applied to any persistent database. The shipped demo database and the API on port 5080 were not touched. The test API on port 5081 (disposable database `w2-uitest\inventory.db`) was left running.

## 10. Final verdict (stated first): **NOT READY**

W2 works end to end in the real application and all automated tests pass. It is still not releasable, for these reasons:

| # | Blocker | Kind | Section |
|---|---|---|---|
| B1 | ~~If the second-person approver *rejects* a controlled (rifle/pistol) duty issue or return, the W2 line is left stuck.~~ **FIXED and re-tested** (section 4.3). No longer a blocker. | Code defect | 4.3 |
| B2 | Migration `20261216104246_DutyIssueReturn` has not been authorised by the responsible authority. On upgrade, the startup seeder also grants the new `duty.*` permissions to three existing profiles. | Authorisation decision | 2 |
| B3 | No seeded role can issue ammunition on duty. | Permission decision | 3 |
| B4 | Cut-off, escalation, nominated-JCO and training values are not supplied. | Policy decision | 5 |
| B5 | Tier-A relaxation for controlled items is not confirmed. The safeguard stays on. | Policy decision | 4 |

B1 is now fixed. It becomes READY WITH LIMITATIONS once B2, B3 and B5 are decided. B4 can wait if the unit accepts that nothing will be flagged overdue until the values are set.

---

## 1. Verified implementation status

I checked the actual code, not only the previous report.

- **Schema and entities:** five tables in `DutyEntities.cs`, mapped in `DutyConfigurations.cs`, created by the migration, plus a pinned 88-table count in the schema tests.
- **Service:** `DutyService.cs` implements indent create/edit/submit/cancel, issue preparation, KJ counter-check, acknowledgement, return, KJ return verification, defect report, handover, day-close and overdue check. Every public action demands a permission in the backend (`duty.raise`, `duty.issue`, `duty.verify`, `duty.acknowledge`, plus `amm.account` for ammunition lines).
- **Posting:** stock moves only through the existing `PostingEngine`, by `SystemActor`, after the KJ's counter-check. No user holds a posting permission for duty movements. `DutyDrawGuard` still refuses unserviceable, permanently assigned and W1-reserved serials.
- **Maker-checker:** enforced in the service and again by database CHECK constraints (see 2).
- **API:** 25 endpoints under `/api/duty` (listed in `W2_IMPLEMENTATION_REPORT.md`).
- **WPF:** four screens, all launched and driven in this and the previous session.
- **Tests:** `DutyWorkflowTests` (35) and `KoteDutyDrawTests` (5) are part of the 602 passing tests. They are automated API/integration tests, not UI tests.
- **W1 and other controlled-item workflows:** not modified for W2.

The rejection path (B1) was untested when this review was first written. It is now fixed and covered by 4 new test cases (section 4.3), bringing the W2 tests to 39 in `DutyWorkflowTests`.

---

## 2. Migration review — `20261216104246_DutyIssueReturn`

Recommendation: **APPROVE the schema, on three conditions** (listed at the end of this section). It was not applied to any persistent database.

### 2.1 Overall shape

- It only creates five tables and their indexes. It does **not** alter, drop or backfill any existing table. Existing W1 and inventory rows cannot be changed by the migration itself.
- Every foreign key uses `ReferentialAction.Restrict`, so no cascade can delete a parent's history.
- Defaults follow project convention: `row_version` = 1, timestamps stored as text, ids as 36-character text with a `length(id)=36` CHECK.
- It was applied successfully, with the real demo data present, to a disposable copy of the demo database. That copy now has 19 migrations and 88 tables, and the five tables hold real rows from the UI testing. `MigrationTests` also applies all 19 migrations to a fresh database.

### 2.2 Tables and columns (as created)

**`dmd_duty_indent`** (19 columns)

| Column | Type | Null | Default |
|---|---|---|---|
| id | TEXT | no | |
| indent_number | TEXT | no | |
| unit_id | TEXT | no | |
| activity_type_code | TEXT | no | 'DUTY' |
| duty_reference | TEXT | no | |
| expected_issue_at | TEXT | no | |
| expected_return_at | TEXT | yes | |
| status_code | TEXT | no | 'DRAFT' |
| raised_by_user_id | TEXT | no | |
| created_at | TEXT | no | |
| submitted_at | TEXT | yes | |
| approval_request_id | TEXT | yes | |
| authority_reference | TEXT | yes | |
| decision_by_user_id | TEXT | yes | |
| decision_at | TEXT | yes | |
| decision_reason | TEXT | yes | |
| cancel_reason | TEXT | yes | |
| remarks | TEXT | yes | |
| row_version | INTEGER | no | 1 |

- PK `pk_dmd_duty_indent (id)`.
- FKs: `unit_id` → org_unit; `raised_by_user_id`, `decision_by_user_id` → idn_user; `approval_request_id` → apr_request.
- Unique: `ux_dmd_duty_indent_indent_number`. Index: `(unit_id, status_code)`.
- CHECKs: activity in (DUTY, PARADE, TRAINING); status in (DRAFT, RAISED, APPROVED, RETURNED, REJECTED, CANCELLED, COMPLETED); non-empty duty reference; submitted-at present unless DRAFT or CANCELLED; id length.

**`dmd_duty_indent_line`** (10 columns): id, indent_id, line_no, item_type_id, person_id, requested_quantity, approved_quantity (null), activity_description (null), status_code (default 'OPEN'), row_version.

- FKs → `dmd_duty_indent`, `inv_item_type`, `per_person`.
- Unique `(indent_id, line_no)`. Index `(person_id, item_type_id)`.
- CHECKs: requested_quantity > 0; approved_quantity null or between 0 and requested; status in (OPEN, FULFILLED, CANCELLED).

**`dmd_duty_issue_line`** (42 columns, 21 foreign keys) holds the actual custody record: the prepare, verify, issue, acknowledge, return, verify-return, mismatch, disposition and defect columns.

- Required columns: indent_id, indent_line_id, item_type_id, person_id, quantity, issue_document_id, issue_document_line_id, prepared_by_user_id, prepared_at.
- Defaults: returned_quantity 0, mismatch_count 0, status 'PREPARED', row_version 1.
- FKs → indent, indent line, item type, person, serialized item (×2), lot, document and document line (×2 each), mnt_defect, rec_discrepancy, `dmd_duty_day_close`, and idn_user (×6).
- **Unique partial index** `ux_dmd_duty_issue_line_live_serial (serialized_item_id) WHERE serialized_item_id IS NOT NULL AND status_code IN ('PREPARED','VERIFIED','ISSUED','HANDED_OVER','RETURN_PREPARED')`. This is what stops one serial being drawn twice at the database level.
- Other indexes: `indent_id`, `indent_line_id`, `issue_document_id`, `(status_code, person_id)`.
- CHECKs:
  - Maker-checker at the database: `verified_by_user_id <> prepared_by_user_id`, and `return_verified_by_user_id <> returned_by_user_id`.
  - Status and return-condition (SERVICEABLE or DEFECT_REPORTED) code lists.
  - Disposition in (RETURNED, INTERIM_HANDOVER, OUTSTANDING_WITH_REASON, DAMAGED, DISCREPANCY, CANCELLED_NO_SHOW).
  - `quantity > 0 AND 0 <= returned_quantity <= quantity`.
  - A line past PREPARED/REJECTED/CANCELLED must have a verifier.
  - A serialized line has no lot and quantity 1.

**`dmd_duty_handover`** (13 columns): issue_line_id, serialized_item_id/lot_id (null), from_person_id, to_person_id, handover_at, reason, recorded_by/at, verified_by/at (null).

- FKs → issue line, serial, lot, persons, users.
- Index on `issue_line_id`.
- CHECKs: from ≠ to; reason not blank; `verified_by <> recorded_by`.

**`dmd_duty_day_close`** (14 columns): unit_id, duty_date, closed_by_user_id, closed_at, six non-negative count columns, status_code (default 'CLOSED', CHECK = 'CLOSED'), summary (null), row_version.

- Unique `(unit_id, duty_date)`: one close per unit per day, enforced by the database.

### 2.3 Findings

| # | Finding | Severity |
|---|---|---|
| M1 | **Seeded data side effects on upgrade.** After the migration, the system seeder (idempotent; the database initializer runs it right after migrating) adds 4 permissions (`duty.raise/issue/verify/acknowledge`), 4 empty settings, the approval rule `DMD.DUTY_INDENT` with one COY_COMMANDER step, and **grants the new permissions once to the existing profiles KOTE_NCO, KOTE_JCO and SUBUNIT_HAVILDAR** (`SystemSeeder.SeedPortalProfilesAndDemandChainAsync`). That is a permission change on an upgraded installation. Applying the migration therefore also hands those profiles new rights without a separate decision. Condition 1 covers this. | Needs authorisation |
| M2 | `Down()` drops the five tables only. It leaves the seeded permissions, role grants, settings and approval rule, and approval requests/audit rows that refer to W2 subjects. It is not a clean undo. | Medium |
| M3 | EF migrations are tracked in `__EFMigrationsHistory` (19 rows on the test copy). Re-applying is a no-op, which is the intended idempotency. The `CreateTable` statements themselves are not `IF NOT EXISTS`, so running the SQL by hand a second time would fail. The seeder is idempotent. | Low |
| M4 | A database that is still behind also receives the pending W1 migration `20261216055953_PermanentIssueWorkflow` first. W2 depends on it only through ordering. | Info |
| M5 | `dmd_duty_issue_line` has no index on `serialized_item_id` beyond the partial unique one. A "who ever held this serial" lookup over historic lines would scan the table. The table is small, so this is low priority. | Low |
| M6 | `ck_dmd_duty_issue_line_item` allows a non-serialized line with no lot (a quantity-only item). That is intended: quantity-only stores are supported. | Info |
| M7 | The migration must not be run while the API is in use. The built-in installer takes a pre-migration backup first (`DatabaseInitializer`, `BackupKinds.PreMigration`). | Info |

### 2.4 Data-loss and compatibility

- **Forward:** no existing data is modified, so no data-loss risk on apply. The five new tables start empty.
- **Rollback:** `Down()` deletes all W2 data (indents, issue lines, handovers, day-closes). Because of M2, the supported rollback is to **restore the pre-migration backup** that the installer creates, not to run `Down()` on a live database.
- **W1 and inventory records:** structurally untouched. Foreign keys only point *from* W2 tables *to* existing ones.

### 2.5 Conditions for approval

1. The responsible authority explicitly authorises the three permission grants in M1, or asks for them to be removed before the migration is applied.
2. Apply first to a **copy** of the real database, with the installer's pre-migration backup confirmed.
3. Treat the backup, not `Down()`, as the rollback plan.

---

## 3. Ammunition duty role — permission proposal

### 3.1 What the code and the seeded roles actually do

Checked in `DutyService.cs` and in the permission sets read back from the database:

| Step | Check in code | Seeded holder |
|---|---|---|
| Prepare issue | `duty.issue` at the indent unit **and** the store unit; **plus `amm.account`** if any line is ammunition | `duty.issue`: KOTE_NCO only. `amm.account`: AMMO_CUSTODIAN only |
| Present return | `duty.issue` only (no ammunition check) | KOTE_NCO |
| Verify issue / return | `duty.verify` | KOTE_JCO |
| Post to the ledger | `SystemActor`, no user | none |

Seeded role permissions (read from the test database):

- KOTE_NCO: `asg.manage, duty.issue, hnd.acknowledge, hnd.prepare, inv.stock.view, per.manage, trx.document.create`
- AMMO_CUSTODIAN: `amm.account, inv.stock.view, rec.record, trn.record, trx.document.create`
- KOTE_JCO: `apr.decide, dmd.reserve, duty.verify, hnd.verify, inv.stock.view, rec.record`

**The exact missing capability:** no role holds `duty.issue` and `amm.account` together. Because the rule is "ammunition is kept in its own account and posted only by the ammunition custodian" (setting `SEPARATE_AMMUNITION_ACCOUNT`, Kote SOP #68), an ammunition duty issue cannot be prepared by anyone in a default installation.

A second observation: the *return* of ammunition is not restricted to the custodian (it needs only `duty.issue`). That is inconsistent with the issue side. It is reported here and was not changed.

### 3.2 Answers

- **Who prepares an ammunition duty issue?** The **Ammunition custodian** (`AMMO_CUSTODIAN`), because it is the role that already owns the ammunition account.
- **Who verifies it?** The **Kote JCO** (`duty.verify`), as for arms. The custodian and the KJ are different people, so maker-checker holds.
- **Who posts it?** Nobody: the system posts after verification. No posting permission is needed or proposed. A controlled-item second approval does not arise for ordinary ammunition lots.
- **Does the test-only account have broader permissions than necessary?** Yes. `kote.ammo` holds KOTE_NCO and AMMO_CUSTODIAN together, which adds `asg.manage`, `per.manage`, `hnd.prepare`, `hnd.acknowledge`, `trx.document.create`, `rec.record` and `trn.record`. The duty issue needs only `duty.issue`, `amm.account` and `inv.stock.view`. The account exists only in the disposable database, created on port 5081. It was **not** created in the shipped demo database, and it must not become a pattern for real accounts.

### 3.3 Proposal (not applied — needs authorisation)

| Option | Change | Effect | Assessment |
|---|---|---|---|
| **A (recommended, narrowest existing-permission fix)** | Grant `duty.issue` to the seeded role `AMMO_CUSTODIAN` only | The custodian can prepare and receive back ammunition duty issues. The NCO stays arms-only. No new permission. | One permission added to one role. Side effect: the custodian could then also prepare *arms* duty issues, which the NCO is meant to do. |
| B | Grant `amm.account` to KOTE_NCO | NCO can issue ammunition | **Rejected.** It gives the NCO the whole ammunition account, far wider than duty issue. |
| C | New permission `duty.issue.ammunition`, required for ammunition lines instead of the `amm.account` check | Narrowest of all | Needs a code change and a new permission; only worth it if option A's side effect is unacceptable. |

Whichever is chosen, it must be an explicit authorisation. I changed no role.

---

## 4. Controlled items — safeguard status

The existing second-person safeguard is **enabled and unchanged**: setting `CONTROLLED_ITEM_SAFEGUARDS` = `true`.

### 4.1 Exact behaviour (read from `DutyService.SubmitForPostingAsync` and `ApprovalService`)

For a duty issue **and** a duty return, once the Kote JCO has verified, the service checks every line's item type. If any is `IsControlled` (rifle, pistol, grenade in the demo data):

1. The document is submitted to the approval engine with `Mandatory = true`.
2. The seeded rules for `TRX.DUTY_OUT` and `TRX.DUTY_IN` have **no approval steps**, so the engine falls back to the default approver role (setting `APPROVAL_DEFAULT_ROLE_CODE`, seeded `APPROVER`) with a single step.
3. The document stays `SUBMITTED`. **No stock moves.** The line shows "Verified, awaiting approval to post" and the flag "Awaiting second-person approval".
4. A holder of the APPROVER role (in the demo: `co.viewer`, `qm.officer`) approves. The approver must work in the unit that owns the document, here the Battalion rather than the company.
5. On approval the movement is posted by the system and the line becomes ISSUED (or RETURNED).

Both the counter-check by the Kote JCO and the second-person approval are therefore required. The Tier-A "no per-item approval" wording in the SOP is **not** implemented for controlled items.

### 4.2 Verified in the real UI (this session)

Rifle indent IND-2026-0004 for Arjun Mehta:

- The Commander approved it.
- The Kote NCO prepared DEMO-RFL-0002.
- The Kote JCO verified it. The banner read "This is a controlled item: a second person must approve before the stock moves."
- `co.viewer` approved document DEMO-BN/DUTY_OUT/2026/00006 in "Waiting for approval".
- The line became ISSUED (status read back through the API after the UI action).

Screenshots: `evid\Q07`, `Q08`, `Q10`.

### 4.3 NEW DEFECT (B1) — rejection leaves the line stuck

Found while reviewing the code, then reproduced against the disposable database through the API (not through the UI):

1. A second rifle indent IND-2026-0005 was approved, prepared (DEMO-RFL-0003) and verified by the KJ.
2. `co.viewer` **rejected** the approval request.
3. Result: the document became REJECTED, but the W2 issue line stayed `VERIFIED`.
4. Consequences, each seen in the test:
   - Re-preparing DEMO-RFL-0003 is refused: "already prepared or out on duty" (the unique partial index counts VERIFIED as live).
   - The serial no longer appears in the list of available serials.
   - The day-close sheet blocks the line with "The verified issue is waiting for its approval before the stock moves." The JCO has no disposition that clears it.

Cause: `DocumentApprovalHandler.OnRejectedAsync` only sets the document to REJECTED. `IDocumentEventHandler` has `OnPosted` and `OnCancelled` only, so `DutyDocumentHandler` is never told about a rejection. The return side (`RETURN_PREPARED`) has the same shape and was not exercised.

That review did not fix it. The defect was then fixed in a separate B1-only task (below).

#### B1 fix (17 Dec 2026)

**Root cause (confirmed):** the approval engine reached the document through `DocumentApprovalHandler.OnRejectedAsync`, which only set the document to REJECTED. `IDocumentEventHandler` had no rejection hook, so `DutyDocumentHandler` never learned of it and the W2 line kept its `VERIFIED` / `RETURN_PREPARED` status.

**Change (smallest safe integration, no schema, permission or policy change):**
- `Modules/Transactions/TransactionContracts.cs`: `IDocumentEventHandler` gained `OnRejectedAsync(document, reason, ct)` as a **default interface method** that does nothing. The other five handlers are untouched.
- `Modules/Transactions/TransactionSupportServices.cs`: after `DocumentApprovalHandler` marks the document REJECTED, it reads the deciding step's remarks and calls every handler's `OnRejectedAsync`. The approval engine itself is unchanged and nobody is bypassed.
- `Modules/Demands/DutyHandlers.cs`: `DutyDocumentHandler.OnRejectedAsync` applies the transitions below. It does nothing unless the document is REJECTED and the line is in the exact expected state, so a second call changes nothing.
- `Modules/Demands/DutyService.cs`: `ClearReturn` changed from `private` to `internal` so the handler reuses the KJ-refusal logic.
- `tests/Inventory.IntegrationTests/Api/DutyWorkflowTests.cs`: new tests.

**Exact transitions** (these reuse the existing KJ-refusal behaviour):

| Rejected document | Line before | Line after | Other effects |
|---|---|---|---|
| `DUTY_OUT` (issue) | `VERIFIED` | `REJECTED` | `RejectReason` = "Not approved by the second person: <approver remark>". The KJ verification is kept. No stock moves. The serial leaves the unique "live serial" index, so it can be drawn again. |
| `DUTY_IN` (return), no handover on record | `RETURN_PREPARED` | `ISSUED` | Return fields cleared (`ClearReturn`). `ConditionRemarks` = "Return not approved by the second person: <remark>". Still outstanding. No stock moves. |
| `DUTY_IN` (return), a handover is on record | `RETURN_PREPARED` | `HANDED_OVER` | Same as above. |

The approver's identity, time and reason stay on the approval step. The `aud_entry` log records the line change (`VERIFIED→REJECTED`, `RETURN_PREPARED→ISSUED/HANDED_OVER`) under the approver's username.

**Regression tests added** (4 cases, all in `DutyWorkflowTests`; automated API/integration tests, **not UI tests**):
1. `A_controlled_issue_refused_by_the_second_person_frees_the_serial_and_posts_nothing`: line REJECTED with reason and KJ kept; ledger count unchanged and holding still in store; document and request REJECTED; step decision, remark and decider recorded; audit entry present; the same serial is then drawn through a new indent and approved, ending ISSUED / out on duty.
2. `A_controlled_return_refused_by_the_second_person_restores_the_custody_the_line_had` (theory, 2 cases: issued and handed over): previous status restored, nothing returned, reason recorded, return document cleared, ledger unchanged and holding still out on duty, audit entry, line still in the outstanding list, and a later return approved by the second person ends RETURNED / in store.
3. `A_repeated_rejection_event_cannot_change_the_line_again_or_touch_a_newer_one`: replays the issue and return rejection events twice each; the old line is unchanged and a newer VERIFIED / RETURN_PREPARED line is untouched.

**Proof the tests are meaningful:** with the hook disabled in a disposable copy, all 4 new cases failed. With the fix restored, `DutyWorkflowTests` passed 39 of 39.

**Real UI verification (actually performed, against a fixed API on port 5082 and a copy of the test database; the 5081 API still runs the old code):**
- Set-up through the API (not UI): indent IND-2026-0006 for a rifle, approved, prepared (DEMO-RFL-0004) and counter-checked by the KJ.
- In the WPF app, `co.viewer` (Battalion unit, "Waiting for approval") **rejected** `DEMO-BN/DUTY_OUT/2026/00008` with a reason. The screen showed "rejected. Your rejection and its reason have been recorded." (`evid\B1-3-after-reject.png`).
- Database after the rejection (read-only check): approval request REJECTED, W2 line REJECTED with reason "Not approved by the second person: Not authorised for this duty (B1 UI check)".
- Kote JCO's Duty verification desk and Duty day-close, in the app: the rejected line is in neither the counter-check queue nor the day sheet, so it no longer blocks the close (`evid\B1-4-kj-verification-desk.png`, `evid\B1-5-kj-dayclose.png`).
- **Not done in the UI:** drawing the freed serial again through the desk (shown by automated test 1 only), and rejecting a *return* (automated test 2 only).

**Limitations of the fix:**
- Rows stuck by the old code are not repaired. IND-2026-0005 / DEMO-RFL-0003 in the disposable databases still shows "Verified, awaiting approval". W2 has not been released, so no real data is affected; nothing was repaired.
- Only the document-approval path is hooked. Other approval subjects are unchanged.
- The 5081 test API still runs the old code, as I was told not to stop it.

### 4.4 What an official exception would need (nothing implemented)

Before a W2-specific Tier-A exception can be built, the responsible authority must supply:

1. The **standing-order reference** (number and date) that grants Tier-A authority for daily duty issue.
2. **Which item classes** it covers (rifle, pistol, grenade, others) and which are excluded.
3. Whether it applies to **issue only, or issue and return**.
4. Whether the Kote JCO's counter-check is the only check required, or whether a named second person is still needed.
5. The **authority reference** to store on each record. The `authority_reference` column on the indent exists and is currently empty.
6. Confirmation that **W1 and all other controlled-item workflows stay unchanged**.

Until then the safeguard stays on. It has not been weakened for W2 or for anything else.

---

## 5. Policy configuration

Verified in `SystemSeeder`, `SettingKeys` and `DutyService`:

| Value | Setting key | Current value | Effect while empty | Needed from |
|---|---|---|---|---|
| Duty return cut-off (HH:mm local) | `DUTY_RETURN_CUTOFF_TIME` | empty | `RunOverdueCoreAsync` returns at once ("not configured"); nothing is flagged overdue; no notification is created | Commanding Officer / unit standing order |
| Escalate to Company Commander after N minutes | `DUTY_ESCALATE_TO_COMMANDER_MINUTES` | empty | Only the Kote JCO alert is possible, and only once a cut-off exists | CO / standing order |
| Escalate to Quartermaster after N minutes | `DUTY_ESCALATE_TO_QUARTERMASTER_MINUTES` | empty | No Quartermaster escalation | CO / standing order |
| Training maximum custody (days) | `TRAINING_MAX_CUSTODY_DAYS` | empty | Training lines are never forced back the same day and have no deadline; training is excluded from the overdue check | CO / Training officer |
| Nominated JCO approval of indents | none | not implemented | The only approver on the `DMD.DUTY_INDENT` rule is COY_COMMANDER. The `authority_reference` column is not written by any code | CO standing order (name, scope, validity) |
| Tier-A controlled-item exception | none | not implemented | See section 4 | CO standing order |

Confirmed: the application does **not** invent or imply an overdue or escalated state while the values are empty.

- The UI states "No return cut-off time is configured yet, so nothing can be flagged as overdue." This was seen in the Kote JCO verification desk and in the day-close summary.
- Automated tests `With_no_cutoff_configured_nothing_is_flagged_overdue_or_escalated` and `With_a_cutoff_configured_an_unreturned_item_goes_to_the_jco_then_the_commander_then_the_quartermaster` passed in the full run.
- The escalation chain itself was exercised **by automated test only**, never in the UI, because no cut-off is configured and I did not set one.

One behaviour to be aware of: once a cut-off **is** set but the two escalation minutes are not, the Kote JCO is alerted and nobody above is. That is deliberate (empty means no escalation), but the unit should be told.

Unconfigured value list with the authority needed: see the table above. I set none of them.

---

## 6. UI gaps fixed

Both changes are in the desktop project and build with 0 warnings and 0 errors.

1. **Day-close message.** What I had reported as a "misleading message after a day is already closed" turned out to be a stale refusal: "Select a closed day in the list first." is the correct answer to *Print day-close summary* with nothing selected. It was drawn above the *Close the day* button and never cleared.
   - **Fix** (`DutyViewModels.cs`): the message is cleared when a closed day is selected (`OnSelectedCloseChanged`) and at the start of every print.
   - **Retest in the UI:** clicking print with nothing selected shows the message. Selecting the closed day removes it (`evid\S03b`, `S04`). PASS.
   - **Not fixed:** the refusal still appears next to the Close button rather than the print button. It is a placement issue, not a wrong message.

2. **Lot number clipping at 900×600.** The shared `ResponsiveGrid` only wraps *flexible* (star) columns. The indent number, serial/lot and status columns of the day-close grid were fixed-width, so they clipped.
   - **Fix** (`DutyPages.xaml`): those columns are now flexible, so the text wraps.
   - **Retest in the UI at 900×600:** the indent number, "Lot LOT-AA-2611" and "DEMO-RFL-0002" are fully readable (wrapped over two lines). PASS for clipping (`evid\S02-dayclose-900x600`).
   - **Not fixed:** at 900×600 the grid still scrolls sideways. The seven columns need more than the available width and `ResponsiveGrid` enforces a 130-pixel minimum for flexible columns. Removing the sideways scroll would need fewer columns or a change to the shared grid, which I did not make.

No automated test covers either fix; both were verified in the UI only.

---

## 7. UI tests actually performed this session

Real WPF application, real role logins, disposable database, API on port 5081. Screenshots in `w2-uitest\evid\`.

| Scenario | Result | Notes |
|---|---|---|
| HAV prints the duty indent form | **PASS** | Saved `duty-indent-form-IND-2026-0003.html` (1,775 bytes) in `%TEMP%\InventoryPrint`. I read it: indent number, unit, activity, times, status, soldier/item/requested/approved/issued, the approval step with the Commander's name. The "Authority" field is blank because no standing-order reference exists. A real printer was not tried. |
| Commander approves two indents | **PASS** | Via "Waiting for approval". |
| HAV cancels an **approved** indent (IND-2026-0003) | **PASS** | Banner "cancelled … no stock moved". Status CANCELLED, reason kept, 0 issue lines (`evid\P05`). |
| Controlled rifle: NCO prepares, KJ verifies, second person approves | **PASS** | See 4.2. |
| Day-close message fix | **PASS** | See 6. |
| Day-close grid at 900×600 | **PASS for clipping, sideways scroll remains** | See 6. |
| Soldier's own login acknowledges receipt | **BLOCKED in the UI** | The only demo account linked to a soldier with a duty line is `store.clerk` (Imran Shaikh). That account has no duty or acknowledge permission, so no screen offers it an acknowledgement. The *Record receipt* button is only on the HAV screen, which the account cannot open. I did not create a soldier account or grant permissions to make a test possible. |

### Set-up done through the API (not UI tests)

- Indents IND-2026-0003 and IND-2026-0004 were raised and submitted by the HAV through the API as test set-up. Their approval, the cancel and the whole rifle chain were then done in the UI.
- The rejection test in 4.3 (IND-2026-0005, including the Commander's approval and the KJ verification) was done **entirely through the API**.

### API-only evidence for the soldier's acknowledgement (clearly not UI)

Using the demo account `store.clerk` (Imran Shaikh) against his own issue line RS-24-0105:

- an unrelated user (`coy.cdr`) was refused with HTTP 403;
- the soldier's own call returned 204, and the line then showed the acknowledgement recorded by "Store Clerk (Demo)";
- a repeat was refused with 400 `duty.ack.duplicate`.

The line was `HANDED_OVER` at that moment, which the rules allow. This confirms the backend rule only.

### Gaps that remain untested in the UI

- The soldier's own login (blocked, above).
- The overdue escalation chain (no cut-off configured).
- A real printer.
- 1920×1080 and display scaling above 100%. This PC is 1366×768 at 100%.

---

## 8. Build verification

- **Exact command:** `powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./build.ps1`, run from the repository root, with output redirected to `w2-uitest\build-gate.log`.
- **Process exit code:** **0** (captured as `PROCESS_EXIT_CODE=0` by the wrapper).
- **Steps in the script:** SDK version, tool restore, restore, `dotnet build InventorySystem.slnx`, `dotnet test --solution InventorySystem.slnx --no-build`. The script printed "Build and tests succeeded."
- **Build warnings / errors:** 0 / 0.
- **Tests:** total **602**, succeeded **602**, failed **0**, skipped **0**. Duration 7 min 46 s (integration 7 min 44 s, desktop 51 s, unit 6 s).
- **Failures:** none. No test was changed in this review to hide a failure.
- **Order of events:** both UI fixes were made before this run, so the build includes them.

The previous report relied on the script's own message because its wrapper missed the exit code. This run captured it.

### 8.1 Build after the B1 fix (17 Dec 2026)

- **Exact command:** `powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./build.ps1`, output to `w2-uitest\b1-build.log`.
- **Where it ran:** a disposable copy of the repository (`w2-uitest\b1-copy`), **not** the real repo folder. The 5081 test API holds a lock on the Application and Infrastructure DLLs in the real repo's `bin`, and I was told not to stop it. I checked with `diff -rq` that `src` and `tests` in the copy were identical to the real repo (excluding bin/obj) before the run. I did not run `build.ps1` in the real repo folder.
- **Process exit code:** **0** (`PROCESS_EXIT_CODE=0`, captured by the wrapper). The script printed "Build and tests succeeded."
- **Build warnings / errors:** 0 / 0.
- **Tests:** total **606**, succeeded **606**, failed **0**, skipped **0** (602 before + 4 new B1 cases). Duration 9 min 27 s (integration 9 min 22 s, desktop 55 s, unit 10 s).
- **Failures:** none. No existing test was changed.
- **W1 regression:** included in the 606 and passing (`PermanentIssueWorkflowTests`, `DutyWorkflowTests`, `KoteDutyDrawTests`).

---

## 9. Remaining release blockers

1. **B1 — rejection defect: FIXED** (section 4.3). No engineering blocker remains; the others are decisions.
2. **B2 — authorise the migration** and its permission side effects (section 2). Apply first to a copy.
3. **B3 — decide the ammunition role** (section 3).
4. **B5 — confirm or refuse the Tier-A exception** (section 4.4). Until confirmed, controlled items keep both the KJ check and a second approver.
5. **B4 — supply the policy values** (section 5), or accept that nothing is flagged overdue.

Non-blocking items: the Hindi text is an unreviewed machine translation; the day-close grid scrolls sideways at 900 px; there is no soldier self-service screen (the soldier cannot acknowledge in the UI); the returned-indent edit has no screen; the closed-day reopen is not implemented; the handover recipient is not validated as a Havildar.
