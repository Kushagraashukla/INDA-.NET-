# W3 Phase 0 — Return / Take-back: Existing System Audit

Audit date: 17 Dec 2026 (system clock). **Audit only.** No source, migration, table, permission, seed, demo data or W1/W2 behaviour was changed. Nothing was committed or pushed. Ports 5080 and 5081 were not touched. No test was run for this audit (see section 8: every "tested" statement refers to tests that already exist and that I read, not to a run I did).

Method: code reading (file/class/method evidence below). I did not launch the WPF app or call any API for this audit, so **nothing here is UI-verified by me in this phase.** Statuses describe what the code does, not what I observed running.

Naming: the repo defines only W1 (permanent issue), W2 (duty) and a generic `RETURN` document. "W3" in the existing code and reports means the generic return of an assigned item (`PermanentIssueHandlers.cs:193`, `IssueHandoverService.cs:234`, `W1_REMAINING_IMPLEMENTATION_REPORT.md` scenario 8). I use W3 for the 8-step workflow in the brief. W4 is taken as defect/maintenance and W7 as discrepancy, as in the W2 audit; please confirm.

---

## 1. Executive summary

**Current W3 status: a basic return exists; the W3 workflow does not.**

What exists is the generic `RETURN` document kind, created from an assignment (`AssignmentService.CreateReturnAsync`, `POST /api/assignments/{id}/returns`, WPF page "Return equipment" = `ReturnViewModel`). It references the issue line, allows partial returns by quantity, requires soldier acknowledgement, goes through the approval engine (`TRX.RETURN`), posts through `PostingEngine`, and closes the assignment and the W1 permanent issue (`RETURNED_W3` event) when nothing is outstanding. That is the useful core to reuse.

What is missing against the 8 steps and the special cases:

| Area | Finding |
|---|---|
| Return request `RET-…` by Company Havildar (step 1) | **Not implemented.** No request entity, number, reason, or HAV permission. The return starts at the Kote counter. |
| Reasons (posting out, leave, discharge, replacement, role change, order recalled) | **Not implemented.** No reason field or lookup on a return. |
| Soldier presents item (step 2) | Not recorded (no entity). |
| Armourer condition check and serviceability tag (step 4) | **Not implemented.** `RETURN_CONDITION` has only SERVICEABLE / DEFECT_REPORTED and is stored on the line; it changes nothing. Armourer role has `mnt.record`/`mnt.certify` but no hook to a return. |
| KJ verify + countersign (step 5) | **Not implemented for returns.** Kote JCO holds no `doc.*`, no `asg.manage`. Approval is by the generic `APPROVER` role, not a KJ verification state. |
| Kote acknowledges to soldier (step 6) | **Not implemented.** Only the soldier's acknowledgement exists (`DocumentService.AcknowledgeAsync`). |
| QM updates primary account, IN-KOTE / UNDER-ASSESSMENT (step 7) | **Partly.** Posting sets the holding unassigned and `IN_STORE`. There is **no UNDER-ASSESSMENT state** and no QM account entry for returns (the W1 account entry exists only for issues, `IssueHandoverService`). |
| Clearance certificate (step 8 and print 2) | **Not implemented anywhere.** No code, table, report or screen. |
| Return voucher in 3 copies | **Not implemented.** No single-voucher print with copies for RETURN; only registers (`VOUCHER_REGISTER`). |
| Connected stores (sling, pouch, magazine) | **Not modelled.** No parent/child item relationship in the Domain. Returns are per item line. |
| Wrong serial (case B) | Refused by `FillReturnLineAsync` (`trx.line.related_item`). **Not recorded, not flagged, no W7.** |
| Missing item / absent / deserter / deceased (case A) | **No UNRETURNED status**, no recovery initiation, no CO notification. |
| Damaged item (case C) | **Not routed to W4.** Defect creation is manual and separate (`MaintenanceService.ReportDefectAsync` already accepts a `RETURN` line as source). |
| Posting out check (case E) | **Not implemented.** No outstanding-items check and no block. |

**Verdict: NOT READY for implementation as specified; READY WITH CLARIFICATIONS is reachable** once the schema and policy questions in sections 6 and 10 are answered. The infrastructure (posting, approvals, audit, discrepancy and defect services, W1 closure) is sound and reusable, so this is mostly additive work, but it needs at least four new tables, new permissions, and a decision on connected stores that the repo cannot answer.

**Largest risks:** (a) connected stores have no data model, so partial-return of accessories cannot be built without a schema change; (b) the existing return approval is not "Tier A"; it needs a second `APPROVER`, and controlled items add a second person on top; (c) nothing records a refused/wrong-serial return today; (d) the clearance certificate has no definition of "everything outstanding" across W1, W2, and ammunition.

---

## 2. Requirement vs existing system matrix

| W3 requirement | Existing implementation | Evidence | Status | Gap |
|---|---|---|---|---|
| Trigger reasons (posting out, leave beyond limit, discharge, replacement, role change, order recalled) | Free-text `Remarks` on the document only | `CreateDocument.Remarks` (`AssignmentService.cs:131`) | NOT IMPLEMENTED | No reason code, lookup or storage. `ReplaceViewModel` (`ReturnViewModel.cs:222`) is a "replace" page, not a reason. |
| Step 1: HAV raises return request `RET-…` | None | No entity, no `ret.*` permission; `SUBUNIT_HAVILDAR` has `demand.raise`, `duty.*` only (`SystemSeeder.cs`) | NOT IMPLEMENTED | New request entity, number, reason, permission. |
| Step 2: soldier presents item | None | – | NOT IMPLEMENTED | Record of physical presentation (timestamp, who). |
| Step 3: KN receives and compares serial and connected stores to the issue record; voucher DRAFT | Return draft against an assignment's issue lines; item/serial must equal the referenced issue line | `DocumentService.FillReturnLineAsync` (`trx.line.related`, `trx.line.related_item`); `AssignmentService.CreateReturnAsync` | PARTIALLY IMPLEMENTED | Serial compare exists; connected stores do not. Needs `doc.create` + `asg.manage` (Kote NCO has both). |
| Step 4: Armourer checks condition; serviceability tag | `ReturnConditionValueId` stored on the line; Armourer holds `mnt.record`/`mnt.certify` | `DocumentLine.ReturnConditionValueId`; lookup `RETURN_CONDITION` (`SystemSeeder.cs:83`) | NOT IMPLEMENTED | Condition is advisory. No armourer step, no tag, no effect on stock/serviceability. |
| Step 5: KJ verifies and countersigns; VERIFIED | Generic `TRX.RETURN` approval step by default `APPROVER` role | `ApprovalService`, seeded `TRX.RETURN` rule | PARTIALLY IMPLEMENTED | KJ has no return permission or step; no `VERIFIED` state; controlled items add a second approver (`CheckControlledAsync`). |
| Step 6: soldier acknowledges; Kote acknowledges to soldier | Soldier acknowledgement required for RETURN before submit | `DocumentKinds.RequiresAcknowledgement`; `DocumentService.AcknowledgeAsync` (`trx.acknowledge.wrong_person`) | PARTIALLY IMPLEMENTED | Soldier ack exists and is person-checked. Kote-side acknowledgement and an `ACKNOWLEDGED` voucher status do not exist. The soldier has no UI (SOLDIER role has no permissions). |
| Step 7: QM updates account; IN-KOTE or UNDER-ASSESSMENT | Posting: `TakeAsync(... WithAssignee(null,null))` to unassigned, `IN_STORE` | `PostingEngine.cs:191` | PARTIALLY IMPLEMENTED | No UNDER-ASSESSMENT value (`HoldingPresences` = IN_STORE, OUT_ON_DUTY, AWAY_FOR_MAINTENANCE, IN_TRANSIT). Posting is done by the system after approval, not a QM account step. |
| Step 8: system removes from outstanding; clearance certificate available | Assignment becomes CLOSED when every line is returned; W1 issue becomes CLOSED with event `RETURNED_W3` | `AssignmentDocumentHandler.RefreshAsync`; `PermanentIssueHandlers.cs:193–219` | PARTIALLY IMPLEMENTED | Closure works. No clearance certificate or eligibility rule. |
| Print: Return Voucher ×3 | None | Reports: `VOUCHER_REGISTER` only (`ReportBuilder.cs:1057`) | NOT IMPLEMENTED | Single-voucher print with 3 copies. |
| Print: Soldier Clearance Certificate | None | grep "clearance" finds only `PersonnelFlag.ClearanceRemarks` (unrelated) | NOT IMPLEMENTED | Entire certificate. |
| Tier A routine return, CC informed | Return always needs a second person via `APPROVER` | audit `PERMANENT_ISSUE_WORKFLOW_AUDIT.md` section 9 records `TRX.RETURN` as seeded with the single `APPROVER` step (not re-verified in code in this phase) | POLICY CONFIRMATION REQUIRED | "Tier A" is not defined in the repo, and the 'CC informed' notice has no mechanism. |
| Case A: absent/deserter/deceased: CC initiates recovery, UNRETURNED, W7, CO informed | None | – | NOT IMPLEMENTED | No status, no recovery record, no automatic discrepancy, no CO notification. |
| Case B: wrong serial/missing item: refuse, record mismatch, link W7, never substitute | Refused at draft | `FillReturnLineAsync` `trx.line.related_item` | PARTIALLY IMPLEMENTED | Refusal only. Not recorded, no W7 link. `DiscrepancyTypes.IdentifierMismatch` and `MissingItem` exist and could be used. |
| Case C: damaged → W4, keep cause and condition, never mark serviceable | Condition stored; defect is a manual separate action; item returns `IN_STORE` | `MaintenanceService.ReportDefectAsync` accepts `DocumentKinds.Return` lines; `DefectSources` has only `DUTY_RETURN` | PARTIALLY IMPLEMENTED | No automatic routing; a defective return still lands as serviceable `IN_STORE` stock until someone reports a defect. Test `Defective_return_records_condition_and_defect…` confirms the manual pattern. |
| Case D: missing connected stores → partial return, balance stays outstanding | Partial return by quantity per issue line | `CheckOutstandingAsync`, `RefreshAsync` | NOT IMPLEMENTED (for connected stores) | No parent/child model. Quantity partials work only for items issued as their own lines. |
| Case E: posting out: block clearance, show what is pending | None | – | NOT IMPLEMENTED | No cross-workflow outstanding query by person. |
| Duplicate return prevention | Return line must reference a posted issue line; quantity capped at outstanding | `DocumentService`, `CheckOutstandingAsync`, test `…cannot_exceed_what_is_outstanding` | IMPLEMENTED | For generic returns. W2 has its own guard. |
| W1 record closed correctly | `PermanentIssueReturnHandler` closes the permanent issue; handles return-before-account ordering | `PermanentIssueHandlers.cs:193–225`; fix in `IssueHandoverService.cs:234` | IMPLEMENTED | Covered by W1 scenarios 8 and the regression test added in the W1 quality gate. |
| Append-only audit | `AuditInterceptor` + append-only ledger | `aud_entry`, `trx_*` | IMPLEMENTED | Applies to anything new built on the same context. |

---

## 3. Existing architecture relevant to W3

**Documents and posting (Transactions module)**
- `TransactionDocument` / `DocumentLine` with `DocumentKinds.Return`, `RelatedLineId` (the issue line), `ReturnConditionValueId`, `PersonId`/`TeamId`. Statuses: DRAFT, SUBMITTED, APPROVED, REJECTED, POSTED, CANCELLED (`TransactionCodes.cs:57`).
- `DocumentService`: `CreateAsync`, `FillReturnLineAsync` (reference must be a posted ISSUE line, same item type, serial and lot), `AcknowledgeAsync` (soldier only, `HolderOfIssueAsync`), `SubmitForPostingAsync`, `CheckControlledAsync`.
- `PostingEngine` case `DocumentKinds.Return` (`:191`): takes the holding currently assigned to the person/team from the issue line, sets assignee to null, presence stays `IN_STORE`. Posts as `SystemActor`. Append-only ledger.
- `IDocumentEventHandler` (now with `OnRejectedAsync`): `AssignmentDocumentHandler` (closes the assignment), `PermanentIssueReturnHandler` (closes the permanent issue), `DutyDocumentHandler` (W2).
- `DocumentKinds.RequiresAcknowledgement(RETURN)` is true; submission refuses without the soldier's acknowledgement unless the setting `RequireAcknowledgement` is off.

**Assignments:** `Assignment` (`asg_assignment`): PENDING/ACTIVE/CLOSED/CANCELLED; `IssueDocumentId` 1:1; overdue derived. `AssignmentService.CreateReturnAsync` builds the RETURN draft, inheriting the issue authority and citing it.

**API:** `POST /api/assignments/{id}/returns` (`ApiEndpoints.cs:401`), document endpoints for acknowledge/submit, `/api/approvals/{id}/decision`.

**WPF:** `ReturnViewModel` (`PageKey.Return`, capability `RecordStock`, "Return equipment"): choose assignment, tick lines, create draft, acknowledge, send. W1 items are returned here (W1 scenario 8 was driven through this page by `store.clerk`, approved by `qm.officer`).

**Defects and maintenance (W4):** `MaintenanceService.ReportDefectAsync` (needs `mnt.record` in the owning unit, or installation-wide), `OpenCaseAsync`, `RequestReturnToServiceAsync`, `CloseNotRectifiableAsync`; `Serviceabilities` = SERVICEABLE / UNSERVICEABLE / UNDER_MAINTENANCE. `DutyDrawGuard` keeps non-serviceable serials out of duty issue.

**Discrepancies (W7):** `Discrepancy` entity with types MISSING_ITEM, QUANTITY_SHORT, QUANTITY_EXCESS, CASES_SHORT, IDENTIFIER_MISMATCH, OTHER and statuses OPEN → UNDER_INVESTIGATION → PENDING_APPROVAL → RESOLVED / CANCELLED; notes, responsible person and resolution endpoints under `/api/reconciliation/discrepancies`. W2 already opens them through `DutyService.OpenDiscrepancyAsync` (`DutyService.cs:805`).

**Personnel:** `Person` ACTIVE/INACTIVE; `PersonnelFlag` (with unrelated `ClearanceRemarks`); `per_posting` with `PostingTypes`. No "posting out" workflow ties to custody.

**Reports:** `ReportBuilder` registers, `WEEKLY_RETURN`, `VOUCHER_REGISTER`, `ASSIGNMENT_REGISTER`, `DISCREPANCY`. Permanent-issue documents (`PermanentIssueDocuments.cs`) and duty documents (`DutyDocuments.cs`) show the existing pattern for single-document prints.

**Permissions seeded (profiles in `SystemSeeder.PortalProfiles`)**

| Role | Relevant permissions |
|---|---|
| Company NCO (HAV-like) / Sub-unit Havildar | `COY_NCO`: `doc.create`, `asg.manage`, `demand.raise`, `per.manage`. `SUBUNIT_HAVILDAR`: `demand.raise`, `handover.witness`, `duty.raise`, `duty.acknowledge` |
| Kote NCO | `doc.create`, `asg.manage`, `per.manage`, `handover.*`, `duty.issue` (no `doc.post`) |
| Armourer | `mnt.record`, `mnt.certify` |
| Kote JCO | `apr.decide`, `rec.record`, `demand.reserve`, `handover.verify`, `duty.verify` (no `doc.*`, no `asg.manage`) |
| Quartermaster | `apr.decide`, `doc.create`, `doc.post`, `asg.manage`, `rec.record`, `handover.account` |
| Company Commander | `apr.decide`, `stock.view` |
| Commanding Officer (`BN_CO`, `KOTE_CO`) | `apr.decide`, `stock.view`, `report.generate` |
| Soldier | none |

---

## 4. W1 / W2 integration analysis

**W1 (permanent issue).** The link already works: W1 issue = `ISSUE` document on an assignment; `PermanentIssueReturnHandler` closes the permanent issue when a posted RETURN covers the item (`PermanentIssueHandlers.cs:193–225`), with the "return before QM account entry" ordering fixed in the W1 quality gate (`IssueHandoverService.cs:234`). A W3 implementation must keep creating a standard `RETURN` document referencing the issue line, or this closure and the `RETURNED_W3` event stop working. **Do not invent a parallel return/stock path.**

**W2 (duty).** W2 uses `DUTY_OUT` / `DUTY_IN` and its own `dmd_duty_*` tables, day-close and permissions. Returns of daily-duty items must stay on W2. W3 must not touch `DutyService`, `DUTY_IN` posting or the day-close. The only shared pieces are: the approval engine, `DocumentService` acknowledgement, `PostingEngine`, `ReconciliationService` / `DutyService.OpenDiscrepancyAsync`, `MaintenanceService.ReportDefectAsync`, notifications. The `DutyDrawGuard` already prevents a W1-reserved, permanently assigned or unserviceable serial being drawn for duty, so a W3 return that leaves an item unserviceable stays out of duty issue as long as its serviceability is actually updated (today it is not, see case C).

**Where they must stay separate:** custody state (W1 assignment vs W2 `OUT_ON_DUTY`), document kinds, day-close, and the unreturned handling (W2 cut-off setting vs W3 UNRETURNED recovery). An item `OUT_ON_DUTY` must not be accepted by a W3 return (the posting `Return` case requires `IN_STORE`, which already enforces this).

**Shared infrastructure that can be reused as is:** `Discrepancy` + `ReconciliationService`, `MaintenanceService.ReportDefectAsync` / `OpenCaseAsync`, approval engine, acknowledgement, `AuditInterceptor`, report builder, the unit access scope.

---

## 5. Special cases

| Case | What the code does today | Status |
|---|---|---|
| **A. Soldier absent / deserter / deceased** | Nothing. The assignment stays ACTIVE and shows "overdue" only if an end date is set (`IsOverdueOn`). No UNRETURNED, no CC-initiated recovery, no W7 link, no CO notification. | NOT IMPLEMENTED |
| **B. Missing item or wrong serial** | Draft creation fails with `trx.line.related_item`. Nothing is stored, nothing flagged, W7 not opened. A different physical serial cannot be silently substituted, because the line must name the issued serial (good). | PARTIALLY IMPLEMENTED (refusal only) |
| **C. Damaged item** | `ReturnConditionValueId` = DEFECT_REPORTED is stored. Posting still sends the item to `IN_STORE`. `MaintenanceService.ReportDefectAsync` can already take a RETURN line as its source, but it is a separate, manual, permission-gated action, so a damaged return is serviceable stock until someone reports. No cause/responsibility fields. | PARTIALLY IMPLEMENTED (manual only) |
| **D. Missing connected stores** | Not modelled. If a rifle and its sling were issued as separate lines, each is returned by line quantity and the balance stays outstanding. If they were issued as one serial item, there is no way to say a component is missing. No data says which accessories belong to which item. | NOT IMPLEMENTED |
| **E. Posting out** | No outstanding-items query across W1, W2 and ammunition for a person; no block; no certificate. "Who holds what" lists holdings but is not a clearance. | NOT IMPLEMENTED |

---

## 6. Database gap analysis

**Reuse as is:** `trx_document` / `trx_document_line` (RETURN, `related_line_id`, `return_condition_value_id`), `asg_assignment`, `trx_document_acknowledgement`, `trx_ledger` and holdings, `rec_discrepancy` and notes, `mnt_defect` / `mnt_case`, approval tables, `aud_entry`, `per_person`.

**Missing data (no existing column can hold it):**
1. Return request: number `RET-…`, soldier, unit, reason code, requested by, requested at, status, link to the assignment/issue lines.
2. Return voucher stage data for steps 2, 3, 4, 5, 6: presented at, received by/at, armourer assessment (condition, serviceability tag, cause, who/when), KJ verification and countersignature (who/when), Kote acknowledgement (who/when).
3. UNDER-ASSESSMENT state for a returned item (not representable by `HoldingPresences`).
4. UNRETURNED status and its recovery record (who initiated, reason, linked discrepancy, CO informed).
5. Connected stores: which item types are accessories of which item type/serial, and per-component received/missing.
6. Clearance certificate: number, person, issued at/by, snapshot of what was checked.
7. Reason lookup values for the six triggers.

**Minimum proposed schema (proposal only, nothing created; each needs approval per CLAUDE.md rule 2):**
- `ret_return_request` (header: RET number, person, unit, reason code, status, requester, dates, `assignment_id`).
- `ret_return_line` (request line → issue line/serial, expected, received quantity, condition, armourer tag and cause, line status RECEIVED / MISSING / WRONG_SERIAL / DAMAGED / UNRETURNED, linked discrepancy and defect ids).
- `ret_clearance_certificate` (number, person, issued by/at, outstanding-count snapshot).
- Connected-stores relationship (`inv_item_type_component`-style table), **only if** the unit confirms accessories are tracked per serial rather than as separate issued lines (see question 3).
- Lookup values (reason, assessment tag) go in the existing `adm_lookup` tables, no schema change.
- No new stock table: stock must keep moving through `PostingEngine` and a `RETURN` document.

I would try to keep the number of tables at three (four with connected stores) and put the stage timestamps on the return line, following the W2 approach.

---

## 7. Role and permission gap analysis

| Step / role | Needed | Exists today | Gap |
|---|---|---|---|
| 1. Company Havildar raises request | a narrow `ret.raise` | `SUBUNIT_HAVILDAR` has none; `COY_NCO` has `asg.manage` + `doc.create` (broad) | New permission, grant to HAV profile (needs authorisation). Which of `COY_NCO` / `SUBUNIT_HAVILDAR` is "the Company Havildar" is not confirmed. |
| 2. Soldier presents | record only | – | none needed beyond KN recording |
| 3. Kote NCO receives, voucher DRAFT | `ret.receive` (or reuse `asg.manage` + `doc.create`) | KN has `asg.manage`, `doc.create` | Reuse possible; a narrow permission is cleaner. |
| 4. Armourer assesses | `ret.assess` | has `mnt.record` / `mnt.certify` only | New or reuse `mnt.record`; decision needed. |
| 5. KJ verifies and countersigns | `ret.verify` | KJ has `duty.verify`, `apr.decide`; no return permission | New permission. Maker-checker KN ≠ KJ must be enforced in the service and database as W2 did. |
| 6. Soldier acknowledges | `doc.acknowledge`-style at counter | `AcknowledgeAsync` is recorded by the maker (`DemandMakerAsync`, a user who can create documents in the unit) on behalf of the named soldier, who is checked against the issue holder | Soldier has no login/screen (SOLDIER profile is empty). Same limitation as W1/W2. |
| 7. QM updates account | `ret.account` | QM has `doc.post`, `asg.manage`; no W3 account step | Define; today the system posts after approval. |
| CC informed / recovery | recovery initiation, notification | CC has `apr.decide`, `stock.view` | New recovery permission, notification mechanism. |
| CO informed, responsibility | notification, decision | CO has `apr.decide`, `report.generate` | Notification only; the W7 resolution step already exists. |

Incorrect or risky today: **Kote JCO cannot take part in a return at all**; the person who can approve a return is whoever holds `APPROVER` in scope, not a KJ. A QM holding `doc.post` and `asg.manage` can both create and approve a return (separation relies on the generic maker-checker rule). Nothing was changed.

---

## 8. Test coverage matrix

Legend: **A** = automated test that exists (read, not run by me in this audit); **U** = real WPF UI test (only where a prior report says it was performed); **P** = print-file; **HW** = physical printer. "–" = no coverage.

| # | Scenario | Coverage | Evidence |
|---|---|---|---|
| 1 | Normal permanent-item return | A (API/integration); U for the W1 return (W1 scenario 8) | `TransactionWorkflowTests` `Issue_then_partial_returns_close_the_assignment…`; `ApiEndToEndTests.cs:158`; `W1_REMAINING_IMPLEMENTATION_REPORT.md` #8 |
| 2 | Each return reason | – | no reasons exist |
| 3 | Wrong serial rejected | A, partial | `FillReturnLineAsync` rule; no dedicated W3 test seen; W2 has its own |
| 4 | Missing item → W7 | – | |
| 5 | Absent / recovery | – | |
| 6 | Damaged → W4 | A (manual defect pattern) | `Defective_return_records_condition_and_defect_and_the_replacement_is_a_separate_issue` |
| 7 | Armourer assessment | – | |
| 8 | KJ verification | – | |
| 9 | Soldier acknowledgement | A (generic document ack); U only for W1 acknowledgement | `DocumentService.AcknowledgeAsync` rules |
| 10 | QM account update | – (W1 issue account only) | |
| 11 | Partial connected-store return | – (quantity partial only) | |
| 12 | Outstanding balance after partial | A | `…cannot_exceed_what_is_outstanding`, `Reversing_a_return_reopens_the_assignment` |
| 13 | Clearance blocked | – | |
| 14 | Clearance generated | – | |
| 15 | Duplicate return prevention | A | outstanding-quantity tests |
| 16 | Unauthorised roles | A (generic permission tests) | not W3 specific |
| 17 | W1 outstanding closed | A + U | `PermanentIssueWorkflowTests` (return after issue; return before account entry); W1 scenario 8 |
| 18 | W2 unaffected | A (full 602/606-test suite; W2 tests) | `DutyWorkflowTests` |
| 19 | No duplicate or incorrect posting | A | ledger assertions in the above |
| 20 | Return voucher ×3 prints | – | no feature |
| 21 | Clearance certificate prints | – | no feature |
| – | Physical printer | none, for anything in W1, W2 or W3 | |

No W3-specific UI test exists. The only UI evidence for returns is W1 scenario 8 through the generic "Return equipment" page.

---

## 9. Implementation plan (for approval; nothing started)

1. **P0, decisions and schema approval.** Answer section 10; approve the proposed tables/permissions. (blocks everything)
2. **P1, return request and voucher stages.** Request entity, RET number, reason lookup, HAV permission, KN receive (reusing `CreateReturnAsync`), KJ verify (maker≠checker), Kote acknowledgement, QM account step. Keep posting on `RETURN` via `PostingEngine`. Depends on P0.
3. **P2, condition, W4.** Armourer assessment, serviceability tag, UNDER-ASSESSMENT (needs a decision on how it is represented), automatic defect/case creation using `MaintenanceService` under its own permissions; item stays out of serviceable stock until cleared. Depends on P1.
4. **P3, wrong serial / missing / UNRETURNED.** Record the mismatch, open a W7 discrepancy through the existing service, UNRETURNED status, recovery initiation by CC, CO notification. Depends on P1.
5. **P4, connected stores** (only if confirmed). Component model, partial return by component. Depends on P0 decision.
6. **P5, outstanding query + clearance.** One query across W1 assignments, W2 duty lines and ammunition; posting-out check; certificate with eligibility rule. Depends on P1–P4.
7. **P6, prints.** Return voucher with 3 copies; clearance certificate. Reuse the W1/W2 document pattern. Depends on P1, P5.
8. **P7, WPF screens** for HAV request, KN/KJ/Armourer/QM desks, clearance. Depends on the backend phases.
9. **P8, tests and real UI testing** per section 8, with the build script and W1/W2 regression.

---

## 10. Policy questions (only items that need an authority)

1. Is the "Company Havildar" the `COY_NCO` or the `SUBUNIT_HAVILDAR` profile?
2. What does "Tier A, CC informed" mean in this system? Is a second-person approval still required for a routine return (today the `APPROVER` step plus the controlled-item second person are enforced), and how is the CC to be informed (a notification, a printed copy, a report)?
3. Are connected stores (sling, pouch, magazine) separate item types issued as separate lines, or accessories that belong to a rifle's serial? Which accessories belong to which item?
4. What exactly is UNDER-ASSESSMENT: a new holding state, or the existing UNDER_MAINTENANCE serviceability?
5. Who may mark an item UNRETURNED and start recovery, and under what authority; how is the CO informed?
6. What must a clearance certificate cover (W1, W2, ammunition, private arms, handover/appointment items, flags) and who signs it?
7. Are the six trigger reasons a closed list, and is any reason subject to extra authority (e.g. "leave beyond authorised limit")?
8. Number of voucher copies is stated as 3: who gets each copy?

I have not assumed answers to any of these.

---

## 11. Risks and release blockers

- **B-1 Schema:** at least three new tables needed (four with connected stores); not allowed without approval (CLAUDE.md rule 2).
- **B-2 Connected stores:** no model; the special case D and the "compare connected stores" in step 3 cannot be built without a decision.
- **B-3 Permissions:** new permissions and grants to existing profiles need explicit authorisation.
- **B-4 Tier A:** unresolved against the existing second-person and controlled-item safeguards, which must not be weakened.
- **B-5 UNDER-ASSESSMENT / serviceability:** a damaged return currently becomes serviceable stock; this is a stock-integrity risk to fix in P2, not to patch now.
- **B-6 Clearance definition:** cannot be implemented without the scope in question 6.
- Risk: the soldier has no login or screen; soldier acknowledgement remains a counter-recorded action (same limitation as W1/W2).
- Risk: regression of the W1 closure if returns stop using the standard `RETURN` document.
- Risk: the generic return page is used by W1 today; changing it risks W1 scenario 8.
- Limitation of this audit: code-reading only. I did not run the application or the tests for this phase.

---

## 12. Final recommendation

**NOT READY for implementation as it stands; READY WITH CLARIFICATIONS once section 10 is answered and the schema in section 6 is approved.**

Evidence: in the matrix in section 2, the request, reasons, armourer step, UNDER-ASSESSMENT, clearance certificate and both prints are NOT IMPLEMENTED; KJ verification and Kote acknowledgement are missing for returns; special cases A, D and E have no implementation and B and C are only partially covered. The reusable core (generic `RETURN` + assignment closure + W1 closure + discrepancy and defect services + approvals + audit) is working and tested, so the work is additive and low-risk to W1/W2 if it keeps using the standard `RETURN` document.

**I will wait for explicit approval before starting any W3 implementation.**
