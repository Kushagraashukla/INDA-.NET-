# W2 — Daily Duty Issue & Return: Existing System Audit

Scope: compare the existing Kote Management System with the seven-step W2 workflow (Tier A, standing authority from the CO's order, no per-item CO approval).
Nothing was implemented, no source was changed, no table or migration was created, and the API on port 5080 and the shipped demo database were not touched.

## How this audit was done (and what "tested" means here)

- **Method:** code reading (domain, application, infrastructure, API, WPF), the project's own documents (`docs/kote/TRACEABILITY.md`, `GAP_REPORT.md`), the existing automated tests, and one read-only look at the disposable W1 test copy of the database (`w1-uitest/inventory.db`) for configuration values.
- **No W2 scenario was executed at runtime**, either through the API or the WPF app. Every finding below is therefore **code-derived** unless it names an existing automated test. Where a behaviour matters but I could not prove it, the status is **NOT VERIFIED**.
- **WPF UI testing: none.** There is no W2 screen to test (see section 6). Nothing in this report is UI-verified.
- **Naming caveat:** the repository defines only workflow W1 (`MODULE_BOUNDARIES.md`, `DATABASE_DESIGN.md` §16). W3, W4, W7 and W13 are not defined anywhere in the repo. I mapped them by function: W3 = return of issued items, W4 = defect/repair handling, W7 = discrepancy handling, W13 = day-close/reconciliation. If those workflows have different content in your documents, sections 4 and 9 need re-checking.

---

## 1. Executive summary

**W2 does not exist as a workflow.** There is no indent, no indent approval, no Company Havildar duty screen, no daily-issue record entity, no cut-off or escalation logic and no day-close.

What does exist is the accounting core W2 would sit on: `DUTY_OUT` and `DUTY_IN` document kinds. They post serial-level stock movements (IN_STORE ↔ OUT_ON_DUTY), reject a return of a different serial or an over-return, keep an append-only ledger, and feed a "Duty out/in register" report. These are API/backend-only: no WPF screen creates them.

The seeded configuration also works against W2 in three places:

1. **Role gap:** the Kote NCO can create documents but does not hold `doc.post`. Duty documents carry no approval, so submitting one requires `doc.post`, which only the Quartermaster holds.
2. **Tier A is broken for rifles and pistols:** for controlled items the safeguard `CONTROLLED_ITEM_SAFEGUARDS` (on) forces a second-person approval by the default `APPROVER` role on both the duty issue and the duty return.
3. **Duty movements skip acknowledgement and references:** the soldier's acknowledgement is not required for `DUTY_OUT`/`DUTY_IN` (only Receipt, Issue and Return), and no authority or voucher reference is required.

Overall: roughly 2 of the 7 steps have a usable backend core (steps 3 and 6, partially), 0 of 7 are available in the UI, and the special cases are mostly missing.

---

## 2. Existing W2 functionality

| Capability | Where | Tested how |
|---|---|---|
| Duty-out and duty-in documents with serial/lot lines, person drawing the items, related-line link from return to issue | `DocumentService`, `PostingEngine`, `DocumentKinds.DutyOut/DutyIn` | Backend: `TransactionWorkflowTests.Duty_out_and_in_account_for_expended_rounds_and_flag_missing_cases`, `KoteTrainingTests` (ammunition/lot only) |
| Presence change IN_STORE → OUT_ON_DUTY → IN_STORE | `PostingEngine` (`DutyOut`, `DutyIn` cases) | Backend (lot item only) |
| Wrong item/serial on return refused (`trx.line.related_item`), over-return refused (`trx.related.exceeds_outstanding`) | `DocumentService.FillReturnLineAsync`, `PostingEngine.CheckOutstandingAsync` | Code-derived; no duty-specific test for serials |
| Serialized timeline replay rejects impossible histories | `PostingEngine.CheckSerializedTimelinesAsync` | Existing core tests |
| Cases short on a duty return raises a `CASES_SHORT` discrepancy (ammunition only) | `DutyReturnDiscrepancyHandler` | Backend test above |
| Append-only ledger, reversal not deletion | `SchemaSql` triggers | `CoreConstraintTests` |
| Duty out/in register report and the SOP register mapping "Daily issue/return record" (Kote NCO) | `ReportBuilder.InOutRegisterAsync`, `REGISTER_MAP` entry 2 | Report tests (`KoteRecordControlsTests`); not W2-specific |
| Defect can cite a duty-in or return line as its source | `MaintenanceService.ReportDefectAsync` (`DefectSources.DutyReturn`) | Backend |
| Approver leave delegation | `ApprovalService` + `dmd_delegation` (W1 roster) | W1 tests and UI |
| Generic acknowledgement table | `trx_document_acknowledgement`, `DocumentService.AcknowledgeAsync` | Backend; Issue/Return only |
| Notification tables | `Notification`, `NotificationRecipient` | Used only by W1 urgent marking |

Not found anywhere: the strings "indent" and "day close" in code, any duty cut-off setting, any duty escalation.

---

## 3. Exact seven-step mapping

| W2 Step | Required behaviour | Existing implementation | Status | Gap |
|---|---|---|---|---|
| 1 | Company Havildar submits an indent from the duty roster / training programme | Nothing named indent. The Havildar holds `dmd.raise`, which feeds the generic **Demand** (requisition chain up to Brigade) and W1 permanent-issue demand, not a daily duty indent. The Havildar holds no `doc.create`. No indent entity, number (IND-…), roster link or printable form | MISSING | New indent record with lines (item type, quantity, soldier, duty), numbering `IND-…`, HAV screen, indent print |
| 2 | Company Commander approves (or nominated JCO under standing order) | Approval engine supports any rule with any role, and absence delegation via the leave roster. No `DMD`/indent rule exists. "Standing order" nomination (a JCO acting without the CC being absent) is not modelled; delegation only covers recorded absence | MISSING (engine reusable; PARTIAL for nomination) | Approval rule for an indent action with CC step (and COY_JCO as alternative holder); decision whether standing nomination = second eligible role in the rule |
| 3 | Kote NCO issues by serial against the approved indent; entry in the daily issue record | `DUTY_OUT` posts by serial/lot. It is **not linked to any indent**, so issue is not constrained to an approved indent. Kote NCO can create a draft (`doc.create`) but cannot post (no `doc.post`; duty rule has no approval step, so submit posts directly and demands `doc.post`). For controlled items the safeguard forces an approver step. Item serviceability is not checked (see 5) | PARTIALLY IMPLEMENTED | Link `DUTY_OUT` lines to an approved indent; permission/flow for the Kote NCO to complete the issue; no UI |
| 4 | Kote JCO counter-checks serials against the indent | Nothing for duty. The Kote JCO's `hnd.verify` and approver role exist but only for W1 vouchers. Duty documents have no checker unless controlled | MISSING | A counter-check record/status per issue line by a different person than the NCO |
| 5 | Soldier acknowledges receipt | `RequiresAcknowledgement` covers Receipt, Issue, Return only. `DUTY_OUT` is not acknowledged; the acknowledge call refuses it (`trx.acknowledge.not_applicable`) | MISSING | Acknowledgement for duty issue/return by the soldier named on the line (mechanism and table exist) |
| 6 | Soldier returns; Kote NCO checks serial vs issue line; Kote JCO verifies the return; item back IN-KOTE | `DUTY_IN` references the duty-out line, rejects a different serial, over-return and double return, and restores IN_STORE on posting. No JCO verification step (no approval unless controlled), no acknowledgement, return condition is stored but has no effect (see 5) | PARTIALLY IMPLEMENTED | JCO verification; acknowledgement; condition-driven routing |
| 7 | Kote JCO end-of-day: every issue line has a return line or a reason (day-close, W13) | No day-close. `DocumentClosureService` reconciles/closes **one document** and only checks for open discrepancies, not for unreturned lines. "Out on duty" is visible in stock position and parade state; the duty register shows both movements. Nothing forces a reason, and nothing prevents closing a duty-out whose items are still out | MISSING (closure of a document: INCORRECT for this purpose) | Day-close record, per-line return-or-reason rule, block on open lines |

---

## 4. Special-case coverage

| Special case | Status | Finding |
|---|---|---|
| Not returned by cut-off → alert KJ, then CC, then QM; unexplained becomes W7 discrepancy | MISSING | No cut-off setting exists (and none may be assumed). `DutyOutstanding` is a defined notification code that nothing creates. `ESCALATE_AFTER_DAYS` (3) and `ESCALATE_TO_CO_AFTER_DAYS` (7) are day-based and apply only to the pending-tracker report. No code raises a discrepancy for an unreturned item; discrepancies are created only by stock-count completion, firing mismatch and cases-short. The Discrepancy entity itself (`rec_discrepancy`, notes, responsible person, resolution, audit) is reusable |
| Wrong serial returned: reject and flag immediately | PARTIALLY IMPLEMENTED | Refused with a business-rule error (`trx.line.related_item`; or insufficient stock at posting). Nothing is flagged: no discrepancy, no notification, no record of the attempt except the generic error/audit handling (NOT VERIFIED whether refused attempts are audited) |
| Soldier transferred / sick mid-duty: interim handover to HAV with recorded trail | MISSING | `HandoverService` is an appointment handover (Annex A), not custody of items. `CUSTODY_CHANGE` is an approved document that changes custodian but needs approval and does not target OUT_ON_DUTY presence explicitly; the duty line stores only the original person. No interim-handover record |
| Damaged item returned → goes to W4 before shown serviceable | MISSING | A return line can carry condition `DEFECT_REPORTED` (a stored lookup) but nothing reads it. Posting returns the item to IN_STORE and leaves serviceability untouched. A defect and a repair case are separate manual steps (`ReportDefect`, `OpenCase`); only opening a case marks the item UNDER_MAINTENANCE |
| Cancelled duty / soldier no-show | MISSING | No indent to cancel. A duty-out draft can be cancelled (`DocumentService.CancelAsync`); a posted one can only be reversed. Nothing for an approved indent that was never drawn |
| Partial issue and partial return | PARTIALLY IMPLEMENTED | Backend: a `DUTY_IN` line may return part of a lot quantity and the outstanding quantity is derived and enforced (`trx.related.exceeds_outstanding`). Not tied to an indent (no indent exists). Serialized lines are one item each |
| Duplicate indent and quantity validation | MISSING | No indent. For stock, the generic checks (insufficient stock, positive quantity) apply |
| Multiple soldiers/items in one indent | PARTIALLY IMPLEMENTED | A document can have many lines, each with its own person (`trx.line.drawn_by`). No indent header |
| Missing or invalid serial numbers | IMPLEMENTED (backend) | Serial required for serialized items, must belong to the item type, no duplicates on a document (`trx.line.serial*`); unknown serial refused. Not duty-specific tests |

---

## 5. Critical validation (requested checks)

| Check | Result | Evidence |
|---|---|---|
| Approval alone never changes physical stock | IMPLEMENTED, code-derived | Stock moves only in `PostingEngine.PostAsync`; approval handlers post the document, never an indent. Not applicable to W2 until an indent exists, and the future indent approval must not post anything |
| Items are issued against an approved indent | MISSING | `DUTY_OUT` needs no indent |
| Serial numbers recorded accurately | IMPLEMENTED (backend, code-derived) | Serial on the line, replayed against the serial ledger; no duty-serial test |
| Issue and return acknowledgements by the correct person | MISSING for duty | Not required or enforced; for Issue/Return only the named soldier may acknowledge (`trx.acknowledge.wrong_person`), which is the mechanism to reuse |
| Wrong-serial returns cannot silently complete | PARTIALLY IMPLEMENTED | Cannot complete (refused), but is not flagged |
| Damaged returns do not become serviceable stock | INCORRECT | Return restores IN_STORE and leaves serviceability as it was; condition has no effect. An item with an open defect that has no repair case yet stays drawable |
| Open issues cannot disappear during day-close | MISSING / INCORRECT | No day-close; `DocumentClosureService.CloseAsync` never checks for unreturned lines, so a duty-out document can be reconciled and closed while items are still out |
| Every discrepancy keeps its audit history | IMPLEMENTED | Append-only notes, resolution via approval, no delete (`rec_discrepancy_note`, ledger triggers). Applies to existing discrepancy sources only |
| Permissions prevent unauthorised action | PARTIALLY IMPLEMENTED | Unit-scoped permission checks exist; but the role set does not fit W2 (section 7), and the duty issue has no counter-check |
| Maker-checker separation where required | PARTIALLY IMPLEMENTED | Enforced by the approval engine when an approval exists. Duty documents (non-controlled) have none, so the same person can create and post if they hold both permissions. NCO/JCO counter-check is not modelled |

Additional code-derived observations (NOT VERIFIED at runtime):

- **A duty-out is not restricted to unassigned items.** `PostingEngine` draws `DUTY_OUT` stock with the default `AssigneeMatch.Any` (only IN_STORE presence), whereas a permanent `ISSUE` draws `Unassigned` items. An item permanently issued to one soldier (assignee set, presence unchanged) therefore looks drawable on a duty-out.
- **W1 reservation is not consulted** by duty-out: a serial reserved for a permanent issue can be drawn on duty.
- **No serviceability check** on issue or duty-out posting anywhere outside maintenance/reports/W1 (searched for `Serviceabilities` and `ServiceabilityCode`).
- **Technical-acceptance gate** (`TechnicalAcceptanceGate`) does cover `DUTY_OUT` for items received against a dispatch; it is about acceptance inspection, not serviceability.

---

## 6. Backend, API and WPF findings

**Backend / API**
- Generic document API (`/api/documents`, kind in the body) can create `DUTY_OUT`/`DUTY_IN` drafts (`ISSUE` is blocked there; it must go through assignments). There is no indent, daily-issue-record, counter-check or day-close endpoint.
- Related reusable routes: `/api/approvals/{id}/decision`, `/api/delegations`, `/api/rec/discrepancies*`, `/api/rec/document-closures/*`, `/api/mnt/*` (defects, cases), `/api/rec/verifications` (stock count).
- No duty-specific test of: serialized duty out/in, wrong-serial return, duplicate return, controlled-item duty approval, Kote NCO permissions. Existing duty tests use ammunition (lots).

**WPF**
- No screen creates a `DUTY_OUT` or `DUTY_IN`. They appear only as labels ("Drawn for duty", "Back from duty"), as filters in the Transactions and register pages, and inside the Firing flow (which links already-posted duty documents).
- Present and reusable: Stock position / Workspace "Out on duty" figures, Transactions list and document detail, Reports (Duty register, Parade state, Daily summary), Approvals page, Maintenance and Report-defect pages, Reconciliation/stock count page, Leave roster, Close-document page.
- W1 provides patterns for a role-scoped desk (`IssueDeskViewModel`), a Havildar portal (`HavPortalViewModel`) and print documents (`PermanentIssueDocuments`).
- **UI-tested for W2: nothing.**

---

## 7. Role and permission findings

Seeded roles (`SystemSeeder`):

| Role | Relevant permissions | W2 problem |
|---|---|---|
| Company Havildar (`SUBUNIT_HAVILDAR`) | `stk.view`, `dmd.raise`, `hnd.witness` | Cannot create documents; `dmd.raise` is a demand, not an indent |
| Company Commander (`COY_COMMANDER`) | `apr.decide`, `stk.view` | Fine for approving, but no indent rule exists |
| Company JCO (`COY_JCO`) | `apr.decide`, `stk.view` | Could be the "nominated JCO" if the rule allows it |
| Kote NCO (`KOTE_NCO`) | `stk.view`, `doc.create`, `asg.manage`, `per.manage`, `hnd.prepare`, `hnd.acknowledge` | **No `doc.post`**. A duty document with no approval step is posted at submit and needs `doc.post` (`DocumentService.SubmitAsync`), so the NCO's duty issue would be refused. Not verified at runtime |
| Kote JCO (`KOTE_JCO`) | `apr.decide`, `stk.view`, `rec.record`, `dmd.reserve`, `hnd.verify` | Can approve and reconcile a document, but has no duty counter-check permission; `hnd.verify` is W1-only |
| Quartermaster | `doc.create`, `doc.post`, `apr.decide`, `rec.record`, … | Only role able to post a non-approved duty document |

The `DUTY_OUT`/`DUTY_IN` approval rules are seeded with `requires_approval = 0` (also in the demo database). For controlled items the safeguard overrides this with a default-role approver, which is a per-item second-person approval (against Tier A).

Delegation: the leave roster covers an approver being absent. It does not cover a standing nomination.

---

## 8. Database and ledger findings

- Tables in use for duty movements: `trx_document`, `trx_document_line` (person, related line, returned/expended/cases, return condition), `trx_ledger_entry` (append-only), holdings projection with presence `IN_STORE | OUT_ON_DUTY | AWAY_FOR_MAINTENANCE`, `trx_document_acknowledgement`, `trx_document_closure`.
- Related tables: `rec_discrepancy` / `rec_discrepancy_note`, `mnt_defect`, `mnt_case`, `dmd_delegation`, `apr_rule` / `apr_rule_step`, notification tables, `adm_setting`.
- **No table exists for:** an indent and its lines, a daily issue record, an issue-line counter-check, an interim handover, a day-close record, a duty cut-off or escalation policy. Per the project rules, any of these needs a reported and approved schema change before a migration; some may be avoidable (see section 11).
- Settings that exist and could be relevant: `REQUIRE_ACKNOWLEDGEMENT`, `REQUIRE_REFERENCES`, `CONTROLLED_ITEM_SAFEGUARDS`, `APPROVAL_DEFAULT_ROLE_CODE`, `ESCALATE_AFTER_DAYS`, `ESCALATE_TO_CO_AFTER_DAYS`. **No duty cut-off time, no hour-based escalation intervals**; I did not assume any. The CO's standing order itself (the Tier A authority) is marked [CONFIRM] in the brief and is not recorded in the system.
- Ledger: audit and ledger side is sound for the movements that exist (append-only, reversal only, timelines checked).
- The demo database copy holds no duty documents.

---

## 9. Reusable existing modules

| Need | Reuse |
|---|---|
| Serial-level movement, presence, ledger, partial/over-return checks | `DocumentService`, `PostingEngine`, `DocumentKinds.DutyOut/DutyIn` — do not mix with W3's `ISSUE`/`RETURN`, which are long-term custody with approval and a mandatory soldier acknowledgement |
| Approval of an indent, standing nomination, absence delegation | `ApprovalService`, approval rules/steps, leave roster |
| Acknowledgement by the right person | `DocumentService.AcknowledgeAsync` / `trx_document_acknowledgement` (extend the applicable kinds) |
| Unreturned item → discrepancy with notes, owner, resolution | `ReconciliationService` / `rec_discrepancy` (W7 equivalent) |
| Damaged return → defect and repair case | `MaintenanceService.ReportDefectAsync`, `OpenCaseAsync`, serviceability on the item (W4 equivalent) |
| Per-document reconciliation/closure | `DocumentClosureService` (needs the unreturned-line rule) |
| Alerts | `Notification` / `NotificationRecipient`, `NotificationTypes.DutyOutstanding` (defined, unused), W1 urgent-alert code as the pattern |
| Role desk and HAV screen, printing | `IssueDeskViewModel`, `HavPortalViewModel`, `PermanentIssueDocuments`, report engine (`InOutRegister`) |
| Day totals and open items | `ParadeState`, `DailySummary`, `InOutRegister` reports |

---

## 10. Gaps by priority

**Critical (W2 cannot run as specified)**
1. No indent (entity, numbering, lines, approval, HAV screen, print).
2. Duty issue is not linked to an approved indent.
3. No WPF screen for duty issue/return, counter-check, acknowledgement or day-close.
4. Kote NCO cannot complete a duty issue under the seeded roles (no `doc.post`; not verified at runtime).
5. Controlled items (rifles, pistols) force a second-person approval on every duty issue and return, contradicting Tier A.
6. No day-close; open issue lines can be reconciled/closed without a return or reason.

**High**
7. No soldier acknowledgement on duty issue/return.
8. No Kote JCO counter-check of serials (issue) or verification (return).
9. Damaged returns are not routed to maintenance; the item goes back to IN_STORE with its serviceability unchanged, and nothing blocks drawing an item with an open defect.
10. No handling of an item not returned (no alert chain, no discrepancy).
11. Wrong-serial return is refused but not flagged.

**Medium**
12. Duty-out can draw an item that is permanently assigned or reserved for a permanent issue (code-derived; verify).
13. No interim handover for a soldier transferred or sick mid-duty.
14. No cancellation/no-show handling for an approved indent.
15. No duty-specific backend tests for serialized items, wrong serial, controlled items or permissions.

**Low**
16. The standing-order nomination (nominated JCO) is configuration-only; no record of the CO's standing order in the system.
17. Duty register report does not show items still out or the reason for non-return.

---

## 11. Recommended minimal changes (no policy invented)

1. **Indent:** reuse the existing demand/approval machinery rather than a parallel module. A new, small indent record is the only genuinely new entity; confirm with the project owner whether a schema addition is acceptable (rule 2 requires approval first). If not, an indent could be carried as a `Demand`-style record with an `IND-` series; that choice needs a decision.
2. **Link duty issue to the indent:** add an optional/required indent reference on duty-out lines, checked at post (approved, quantity not exceeded, soldier and serial match).
3. **Roles/permissions:** decide who posts a duty issue. Options: add `doc.post` to the Kote NCO profile, or add a new narrower duty permission, plus a counter-check permission for the Kote JCO. This is a policy decision to confirm; do not assume.
4. **Controlled items under Tier A:** decide whether the safeguard applies to duty kinds, or whether the Kote JCO's counter-check counts as the second person. Needs the CO's order [CONFIRM].
5. **Acknowledgement:** extend `RequiresAcknowledgement` and `AcknowledgeAsync` to `DUTY_OUT`/`DUTY_IN` (soldier named on the line must acknowledge).
6. **Damaged return:** on a duty return with condition `DEFECT_REPORTED`, require a defect and open a case before the item is shown serviceable (reusing maintenance), and refuse issue of items with an open case.
7. **Not returned / wrong serial:** raise a discrepancy through the existing discrepancy service (new source code, no new table needed) and a notification through the existing tables. The cut-off time and escalation intervals must come from new settings that the unit confirms; none exist and none should be assumed.
8. **Day-close:** a Kote JCO action that lists every duty-out line without a return line and requires a recorded reason or a discrepancy for each, and blocks `DocumentClosureService.CloseAsync` while lines are open. Whether it needs its own record or can use the closure record's remarks is to be decided with the schema owner.
9. **Interim handover:** model as a custody change recorded against the open line to the HAV, reusing `CUSTODY_CHANGE` if its approval cost is acceptable; otherwise needs a decision.
10. **WPF:** one HAV indent screen, one Kote desk screen for issue/counter-check/return/verify, and a day-close page, following the W1 portal and desk patterns; print the indent form and the daily register page (the register report already exists).
11. **Tests first:** add backend tests for serialized duty out/in, wrong serial, controlled-item approval, NCO permissions and duplicate return, then UI-test after implementation.

---

## 12. Files and classes that would need modification

Existing:
- `Application/Modules/Transactions/DocumentService.cs` (acknowledgement rules, controlled safeguard, posting permission, indent link) and `Domain/Modules/Transactions/TransactionCodes.cs` (`RequiresAcknowledgement`)
- `Application/Modules/Transactions/PostingEngine.cs` (assignee/reservation/serviceability checks on duty-out, indent quantity check)
- `Application/Modules/Transactions/DocumentClosureService.cs` (unreturned-line check) or a new day-close service beside it
- `Application/Modules/Reconciliation/ReconciliationService.cs` (new discrepancy source for unreturned/wrong serial), `Domain/Modules/Reconciliation/ReconciliationEntities.cs` (codes)
- `Application/Modules/Maintenance/MaintenanceService.cs` (defect/case from a damaged duty return)
- `Application/Installation/SystemSeeder.cs` (roles, approval rule for the indent, settings), `Common/Security/PermissionCatalog.cs`
- `Application/Modules/Demands/*` or a new `Application/Modules/Duty/*` (indent), `Domain/Modules/Identity/IdentityCodes.cs` (`DutyOutstanding` use)
- `Api/Endpoints/ApiEndpoints.cs`
- `Desktop/ViewModels/Pages/PageRegistry.cs`, new view-models and `Views/Pages/*.xaml`, `Services/Capability*.cs`, `Localization/Strings.en.json` and `Strings.hi.json`
- `Application/Modules/Reporting/ReportBuilder.cs` (register: show items still out and reasons)
- `docs/database/DATABASE_DESIGN.md`, `ER_DIAGRAM.md`, `MODULE_BOUNDARIES.md` (if a schema addition is approved)

New tests: `tests/Inventory.IntegrationTests` (duty serialized flows, permissions, wrong serial, day-close) and a Desktop test set for the new view-models.

---

## 13. Open questions for the owner (not assumed)

- Is the CO's standing order the authority reference, and how is it recorded?
- Who may post a duty issue (Kote NCO alone, with the Kote JCO counter-check)?
- Do controlled items under Tier A still need a separate approver?
- Cut-off time and the KJ → CC → QM escalation intervals.
- Are W3, W4, W7 and W13 as mapped in this audit (see the naming caveat)?
- Is a schema addition for the indent acceptable, or must it reuse the existing demand tables?

---

## Summary

**Already works (backend, mostly lots/ammunition in tests):** duty-out/duty-in documents with serial/lot lines, presence change, refusal of a wrong item or serial and of over-returns, an append-only ledger, a duty out/in register report, the discrepancy, defect/repair and approval-delegation engines, notification tables, and a document-closure record.

**Remains to be done:** the indent (record, approval, HAV screen, print); linking duty issue to an approved indent; the Kote NCO/JCO flow and permissions; soldier acknowledgement; handling of controlled items under Tier A; routing damaged returns to maintenance; unreturned/wrong-serial alerts and discrepancies (after the unit confirms cut-off and escalation); interim handover; day-close that cannot lose open lines; all WPF screens; and duty-specific automated tests. No W2 behaviour has been UI-tested.
