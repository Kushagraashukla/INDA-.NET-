# PERMANENT ISSUE WORKFLOW (W1) — AUDIT

Audit of the existing Kote Management System (`INDA--ANIKET-VERSION`) against the 14-step Permanent Issue reference workflow.
**Audit only: no source, schema, migration or permission was changed.**

- Method: code reading of Domain, Application, Infrastructure, Api and Desktop layers, plus the seeded approval rules read from the running demo API
  (`GET /api/approvals/rules`). No end-to-end issue was executed, so run-time behaviour is inferred from code and marked **CANNOT VERIFY** where it depends on data.
- `[CONFIRM]` = the reference or the repo is unclear and a business owner must decide. No military policy has been assumed.
- Classification legend: FI = FULLY IMPLEMENTED, PI = PARTIALLY IMPLEMENTED, NI = NOT IMPLEMENTED, II = INCORRECTLY IMPLEMENTED,
  INC = IMPLEMENTED BUT NOT CONNECTED, CV = CANNOT VERIFY.

---

## 1. Executive summary

The system does **not** contain W1 as one chain. It contains two separate mechanisms that are never connected:

| Mechanism | What it is | Where |
|---|---|---|
| **A. Demand** (`DMD.DEMAND`) | A *unit-level* request for item **types and quantities**. No soldier, no serial, no entitlement basis. 7-step seeded chain (Coy Cdr → QM → SM → Adjt → 2IC → CO → Brigade). Ends in APPROVED; a posted **store-to-store dispatch** can be linked to it. It never creates an issue to a soldier. | `DemandService.cs`, `Demand` entities, `SystemSeeder.DemandChain` |
| **B. Issue on assignment** (`TRX.ISSUE`) | The Kote NCO creates an assignment + ISSUE document naming a person and chosen serials. The soldier's acknowledgement is recorded **on the draft, before approval**. Default approval = **one step by role `APPROVER`**. Final approval **posts the issue automatically** (stock moves, assignment ACTIVE). | `AssignmentService.cs`, `DocumentService.cs`, `DocumentApprovalHandler` |

Consequences:

1. There is no DEM → reserve → order → voucher → handover chain. Steps 1–3 exist only on mechanism A (and for the wrong subject); steps 4–14 are either missing or compressed into mechanism B.
2. **CRITICAL:** approval of the issue document **is** the issue. `DocumentApprovalHandler.OnApprovedAsync` posts it as the system user. This directly breaks the rule "Approval of an order must not automatically mark an item as issued".
3. **CRITICAL:** the soldier's acknowledgement is captured *before* approval and *before* the item is physically handed over, by the maker (Kote NCO), not by the soldier. No witness, no Armourer confirmation, no independent Kote JCO verification.
4. **CRITICAL:** there is no serial reservation of any kind. Two drafts can name the same serial; only the first to post wins.
5. **HIGH:** entitlement (`inv_authorization`) exists but is not checked on demand or issue. Unserviceable serials are not blocked from issue.
6. **HIGH:** no delegation roster, no urgent lane, no notifications, no reservation expiry, no duplicate-item warning.
7. Strengths worth keeping: append-only ledger and audit tables, maker-checker enforced in service **and** database triggers, distinct approvers per request, reversal-only corrections, outstanding-quantity control on returns, assignment lifecycle PENDING → ACTIVE → CLOSED tied to W3 returns.

Totals (14 steps): FI 0 · PI 7 (steps 1, 3, 7, 9, 12, 13, 14; steps 1 and 12 are also partly incorrect) · II 1 (step 8, approval auto-posts the issue) · NI 4 (steps 2, 4, 10, 11) · INC 2 (steps 5, 6). See §3 for per-step detail.

---

## 2. Existing implementation architecture relevant to W1

| Concern | Location | Notes |
|---|---|---|
| Demand header/lines/events | `Domain/Modules/Demands/DemandEntities.cs` (`dmd_demand`, `dmd_demand_line`, `dmd_demand_event`) | Header has `UnitId`, `Purpose`, `RequiredBy`, `Remarks`. Lines = item type + quantity. **No** person, serial, entitlement, urgency. |
| Demand service | `Application/Modules/Demands/DemandService.cs` | Create/Update/Submit/Cancel/RecordDispatch/ForwardExternal. Outcome handler maps approval result to DRAFT/SUBMITTED/RETURNED/APPROVED/REJECTED. |
| Demand chain | `SystemSeeder.DemandChain` (live rule `DMD.DEMAND`) | COY_COMMANDER(APPROVE) → QUARTERMASTER(VERIFY) → BN_SUB_MAJOR(VERIFY) → BN_ADJUTANT(PREPARE) → BN_2IC(REVIEW) → BN_CO(APPROVE) → BDE_AUTHORITY(AUTHORISE). Flagged "provisional; pending unit confirmation". |
| Approval engine | `ApprovalService.cs`, `ApprovalEntities.cs`, `apr_*` tables | Rule per action/unit scope, step snapshot, role or appointment per step, decisions APPROVED/REJECTED/RETURNED, `AllowPriorStepApprover`. |
| Issue | `AssignmentService.IssueAsync` → `DocumentService.CreateDraftAsync` (kind `ISSUE`) | Assignment is 1:1 with the issue document. `DocumentService.CreateAsync` refuses ISSUE ("via assignment"). |
| Posting | `PostingEngine.PostAsync/PlanAsync` | Issue = take an unassigned IN_STORE holding, rewrite with assignee. Ledger append-only. |
| Acknowledgement | `DocumentService.AcknowledgeAsync`, `trx_document_acknowledgement` | Required before submit when `REQUIRE_ACKNOWLEDGEMENT` on. |
| Serial register | `inv_serialized_item` (`ChargeStatusCode`, `ServiceabilityCode`), `inv_holding` | No reservation column/table. |
| Entitlement | `inv_authorization` (`ItemAuthorization`) | Per **unit** + item type + period. Not per soldier; not read by demand/issue code. |
| Maintenance / defects | `MaintenanceService`, `mnt_*` | Defect → case → return-to-service (needs `mnt.certify`). Not called from issue/return. |
| Return (W3) | `AssignmentService.CreateReturnAsync`, `AssignmentDocumentHandler` | Return draft references issue lines; partial returns; assignment CLOSED when nothing outstanding. |
| Audit | `AuditInterceptor`, `aud_entry`, `aud_security_event`, `dmd_demand_event`, approval step rows | Append-only tables with triggers. |
| Notifications | `Notification`, `NotificationRecipient` entities and tables | **No code writes them.** `docs/kote/TRACEABILITY.md` REQ-00-04 states this explicitly. |
| UI | `DemandViewModels.cs` + `PortalPages.xaml` (demand), `IssueViewModel.cs` (issue), `ApprovalsViewModel.cs` | Issue screen: pick store, person, serials; acknowledge; submit. No demand picker, no reservation view. |
| Seeded roles | `SystemSeeder.PortalProfiles` | `SUBUNIT_HAVILDAR`, `COY_NCO`, `COY_JCO`, `COY_COMMANDER`, `KOTE_JCO`, `KOTE_NCO`, `ARMOURER`, `QUARTERMASTER`, `BN_SUB_MAJOR`, `BN_2IC`, `BN_CO`, `BN_ADJUTANT`. Provisional profiles "pending unit confirmation". |

Live rule check (demo API): `TRX.ISSUE` = single step `APPROVER` (`APPROVE`); `TRX.RETURN` the same; `DMD.DEMAND` = the seven steps above.

---

## 3. Step-by-step comparison (14 steps)

| # | Reference step | Status | Evidence | Gap |
|---|---|---|---|---|
| 1 | Company Havildar raises demand for named soldier, item type, purpose, entitlement basis → `DEM-yyyy-nnnn` RAISED | **PI / II** | `DemandService.CreateAsync`; `DemandLine` has only `ItemTypeId`, `Quantity`, `Remarks`; roles `SUBUNIT_HAVILDAR`, `COY_NCO` hold `dmd.raise`. Numbering via `RecordSeries.Demand` (format not verified against `DEM-yyyy-nnnn`, **CV**). | Demand is for a **unit**, not a named soldier. No entitlement-basis field. Purpose is free text. Status is `DRAFT`→`SUBMITTED`, not `RAISED`. |
| 2 | Company JCO/NCO verifies soldier, entitlement, existing holdings → VERIFIED-COY / RETURNED | **NI** (RETURNED path **PI**) | Seeded chain has no Company JCO/NCO step; step 1 is Company Commander. Decision `RETURNED` exists in `ApprovalService.DecideAsync` and demand returns to maker (`DemandApprovalHandler.OnReturnedAsync`). Soldier verification exists only as `PER.REGISTRATION` (COY_JCO → COY_COMMANDER) for registering a soldier, not for a demand. | No verification of soldier/entitlement/existing holdings in the demand. No `VERIFIED-COY` status. |
| 3 | Company Commander approves and forwards → COY-APPROVED | **PI** | Step 1 of `DMD.DEMAND` = COY_COMMANDER. | Present as a chain step; no named status `COY-APPROVED` (demand stays `SUBMITTED`; stage is derived from steps). Acceptable if stage labels are derived — **[CONFIRM]**. |
| 4 | Kote JCO checks availability and reserves a serviceable free serial → RESERVED against DEM | **NI** | No reservation anywhere (`grep reserv` finds nothing in Domain/Application/Api). `IssueViewModel.LoadStockAsync` lists `IN_STORE`, unassigned holdings only. `PostingEngine.CheckSerialStatusAsync` checks `ChargeStatus == ON_CHARGE` only. | No reserve action, no `RESERVED` state, no serial↔demand link, no serviceability filter. `KOTE_JCO` has no permission for this. |
| 5 | Quartermaster checks entitlement vs authorised holdings, forwards → QM-CLEARED | **INC** | QM is demand step 2 (VERIFY). `inv_authorization` exists (`ItemAuthorization`) but no service reads it (grep over Transactions/Assignments/Demands: none). | Entitlement check is manual; nothing compares requested quantity/holdings with authorised quantity. No `QM-CLEARED` status. |
| 6 | Subedar Major verifies, marks URGENT, creates order draft → SM-VERIFIED | **INC** | SM is demand step 3 (VERIFY). | No urgent flag/lane, no order-draft object. |
| 7 | 2IC reviews compliance/continuity → 2IC-REVIEWED | **PI** | Demand step 5 `BN_2IC` (REVIEW). Chain order puts **Adjutant PREPARE** before 2IC, which the reference does not have. | Step exists in the demand chain only; no review checklist/record beyond remarks; no named status. Extra Adjutant and Brigade steps differ from reference — **[CONFIRM]**. |
| 8 | CO approves/rejects → CO-APPROVED/REJECTED; **Issue Order generated** | **II** | Demand step 6 `BN_CO`. Issue document approval (`TRX.ISSUE`) is one `APPROVER` step; its approval calls `engine.PostAsync` (`TransactionSupportServices.cs:22-28`). | **No Issue Order object.** Approval of the issue document posts the issue — breaks the key rule. Demand approval itself does not issue (correct), but demand and issue are not linked. |
| 9 | Kote NCO prepares issue voucher against reserved serial → ISV-DRAFT | **PI** | Kote NCO (`asg.manage`, `trx.document.create`) creates assignment + ISSUE draft with chosen serial. The ISSUE document carries `AuthorityReference` and `SourceReference`. | Not tied to a demand, order or reservation. The draft is both voucher and ledger document. No `ISV-DRAFT` state distinct from `DRAFT`. |
| 10 | Armourer confirms technical serviceability → recorded on voucher | **NI** | No serviceability confirmation field/step on the issue document. `ServiceabilityCode` is on the serial (`SerializedItem`); `mnt.certify` governs return-to-service only. Issue code never reads `ServiceabilityCode`. | An `UNSERVICEABLE` / `UNDER_MAINTENANCE` serial can be issued if it is `ON_CHARGE` and in store. **CV** at run time but code shows no check. |
| 11 | Kote JCO physically verifies item, serial, voucher, order → VOUCHER-VERIFIED | **NI** | No JCO verification step. Maker-checker is satisfied by the generic approval. | No independent physical-verification record. |
| 12 | Soldier receives, checks serial, acknowledges; HAV witnesses → ACKNOWLEDGED / ISSUED | **PI / II** | `DocumentService.AcknowledgeAsync`: only the person issued to may be named (`trx.acknowledge.wrong_person`), but it is recorded by the **logged-in maker** (`AcknowledgedByUserId` = user). Required before submit. Soldier self-service portal has no "acknowledge on device". | Acknowledgement occurs on the **draft, before approval and before handover**. No witness field. The recording user can be the maker (not enforced to differ — TRACEABILITY REQ-03-02 says so). No `ACKNOWLEDGED` state separate from POSTED. |
| 13 | QM updates primary account; company ledger updates automatically → account entry with voucher reference | **PI** | Posting writes a single append-only ledger (`trx_ledger_entry`) and holdings; entry references document and line. Assignment becomes ACTIVE (`AssignmentDocumentHandler`). | No separate primary (QM) vs subsidiary (company) account, nor a QM-performed update step. Posting is automatic on approval. Single ledger is by design (`TRACEABILITY` REQ-05-05). Duplicate prevention: a document can post only from DRAFT/APPROVED, and holdings are consumed (`TakeAsync`) — see §8. |
| 14 | System keeps item on Outstanding list until return via W3 → PENDING-RETURN | **PI** | `AssignmentStatuses.Active`; `RefreshAsync` closes when all lines returned; overdue is derived (`IsOverdueOn`). Outstanding quantity enforced (`CheckOutstandingAsync`). | No status literally named `PENDING-RETURN`; behaviour is equivalent. Permanent vs temporary issue is not distinguished (`ExpectedEndDate` optional). |

---

## 4. Role-wise functionality comparison

| Reference role | Seeded role / permissions (from `PortalProfiles`) | What it can do in W1 today | Gap |
|---|---|---|---|
| Company Havildar | `SUBUNIT_HAVILDAR`: `inv.stock.view`, `dmd.raise` | Raise/submit/cancel a unit demand | Cannot name a soldier or entitlement basis. Cannot witness issue (no such field). |
| Company JCO | `COY_JCO`: `apr.decide`, stock view | Decide whichever step its role is configured for; **not in the demand chain** | No verification step; soldier registration only. |
| Company NCO | `COY_NCO`: stock view, doc create, `asg.manage`, `dmd.raise`, `per.manage` | Raise demand **and** create issues | Can both raise the demand and create the issue (different documents, so maker-checker does not trip). **[CONFIRM]** intended. |
| Company Commander | `COY_COMMANDER`: `apr.decide` | Demand step 1 | OK as a step; forwards implicitly. |
| Kote JCO | `KOTE_JCO`: `apr.decide`, stock view, `rec.record` | Decide a configured step | No reserve action; no voucher-verification step. |
| Quartermaster | `QUARTERMASTER`: decide, stock, doc create/post, `asg.manage`, `rec.record`, report, period | Demand step 2; can create/post documents | No entitlement check; posts nothing in W1 (system posts). Also holds `trx.document.post`, so could post a no-approval draft **[CONFIRM]**. |
| Subedar Major | `BN_SUB_MAJOR`: decide, stock | Demand step 3 | No urgent flag or order draft. |
| 2IC | `BN_2IC`: decide, stock, report | Demand step 5 | No dedicated review record. |
| CO | `BN_CO`: decide, stock, report, `rec.board.order` | Demand step 6 | No Issue Order generation. |
| Kote NCO | `KOTE_NCO`: stock, doc create, `asg.manage`, `per.manage` | Creates assignment + issue draft; records acknowledgement | Prepares voucher but not "against a reserved serial". |
| Armourer | `ARMOURER`: stock, `mnt.record`, `mnt.certify`, `trn.record` | Certify return to service | No step in issue; no serviceability confirmation on voucher. |
| Soldier | `SOLDIER`: no permissions; own-holdings page needs a linked person | View own charge | Cannot acknowledge in the system. |
| Adjutant (delegation roster) | `BN_ADJUTANT`: decide, stock; also demand step 4 PREPARE | Demand step | No leave roster, no delegation. |

---

## 5. Approval-chain audit

| Check | Result | Evidence |
|---|---|---|
| Chain configurable (matrix with scope, role or appointment per step) | **FI** | `ApprovalRule`, `ApprovalRuleStep`, `CreateRuleAsync` |
| Demand chain vs reference | **II** | Live rule has 7 steps (adds Adjutant PREPARE and Brigade AUTHORISE; no Company JCO/NCO verify, no Kote JCO reserve step). Remark: "pending unit confirmation". |
| Issue chain vs reference | **II** | `TRX.ISSUE` = single `APPROVER` step. 14-step chain is not represented. |
| Chain steps carry named status (RAISED, VERIFIED-COY, COY-APPROVED, …) | **NI** | Only demand `StatusCode` and step `StepActionCode` (VERIFY/PREPARE/REVIEW/APPROVE/AUTHORISE). |
| Rejection returns to HAV with reason, history retained | **PI** | `REJECTED` and `RETURNED` both need a reason (`apr.reject.reason`). RETURNED → demand `RETURNED`, maker edits and resubmits with a new request; older requests and `dmd_demand_event` rows remain. **REJECTED is terminal** for the demand (no revise path). For ISSUE documents `REJECTED` → `ReviseAsync` back to DRAFT. |
| Maker-checker in backend | **FI** | `ApprovalService.DecideAsync` (`apr.maker_checker`), DB trigger `trg_apr_step_not_maker`, distinct-approver trigger/`apr.distinct_approvers`; `DemandService.SubmitAsync` refuses when no independent approver exists. |
| Same person cannot raise and approve | **FI** | as above |
| Same person cannot prepare and verify the same voucher | **NI** | No voucher-prepare vs voucher-verify roles; the maker of the issue draft is the only "preparer", the approver the only "checker". |
| Approver on leave → Adjutant roster delegation | **NI** | No leave/roster/delegate concept (grep: none). |
| No delegate → request waits and is flagged | **NI** | Request just stays `PENDING`. Pending tracker report shows age and escalation text (`PENDING_TRACKER`, `ESCALATE_AFTER_DAYS`), but only as a report. |
| Urgent lane (SM marks; 2IC/CO alerts + short timer) | **NI** | No urgent flag, alert, or timer. |
| Approval actions history retained | **FI** | `apr_request_step` rows (decider, time, remarks, acting appointment) frozen by trigger; `dmd_demand_event`. |

---

## 6. Inventory and serial-reservation audit

| Rule | Result | Evidence / gap |
|---|---|---|
| A serial is reserved against a demand | **NI** | No reservation entity, column or API. |
| A reserved serial cannot be allocated to another demand | **NI** | Not applicable as nothing is reserved. Two issue drafts naming one serial are both accepted; `ValidateAsync` runs at **submit** and `PlanAsync` at post, so the first to post wins and the second fails later (`trx.serial...` / holding not found). |
| Serviceable serial only | **NI** | `LoadStockAsync` filters by presence and assignee only; `CheckSerialStatusAsync` checks charge status only. |
| Rejected/cancelled demand releases reservation | **NI** | No reservation. |
| Expired uncollected order releases reservation | **NI** | No order, expiry or timer. |
| Faulty reserved serial → alternative serial and W4 routing | **NI** | No path; draft lines are fixed for ISSUE documents (`trx.document.lines_fixed`), so replacing a serial means cancel and recreate. |
| Soldier-held serial cannot be issued twice | **FI** | `TakeAsync` consumes only an unassigned IN_STORE holding (`Assignee = Unassigned`); serial timeline check (`SerializedTimeline`). |
| Existing identical item warning + required CC remark | **NI** | No check of the soldier's current holdings at demand or issue (`BLOCK_ISSUE_TO_FLAGGED` only checks open personnel flags). |
| Entitlement vs authorised holdings | **INC** | `inv_authorization` exists and is administered (`AuthorizationManage`), but no code compares it with demand or issue. |

---

## 7. Voucher and physical-handover audit

| Requirement | Result | Evidence / gap |
|---|---|---|
| Voucher links to demand | **NI** | `TransactionDocument` has no demand reference; `DemandEvent.DocumentId` links only dispatch/receipt documents. |
| Voucher links to Issue Order | **NI** | No Issue Order entity. `AuthorityReference` is a free-text field. |
| Voucher links to exact serial | **FI** | `DocumentLine.SerializedItemId`; serialized items require quantity 1 and a serial (`trx.line.serial`). |
| Authority and voucher reference mandatory before send | **FI** | `DocumentService.SubmitAsync` (`trx.references.required`, setting `REQUIRE_REFERENCES`). Free text, not validated against a real order/demand. |
| Armourer serviceability confirmation recorded | **NI** | See step 10. |
| Kote JCO verification recorded independently | **NI** | See step 11. |
| Physical handover requires actual soldier acknowledgement | **PI / II** | Acknowledgement is required, but recorded by the maker on the draft before approval; no soldier login/PIN/signature; recording user may equal maker. |
| Approval must not mark item as issued | **II (CRITICAL)** | `DocumentApprovalHandler.OnApprovedAsync` → `PostAsync` (ledger, holdings, assignment ACTIVE). |
| Handover witness (HAV) | **NI** | No field or record. |
| Receipt after handover updates the voucher status | **NI** | Voucher is POSTED the moment it is approved; no ISSUED-after-acknowledge transition. |

---

## 8. Accounting integration audit

| Requirement | Result | Evidence |
|---|---|---|
| Posting creates account entries with voucher reference | **FI** | `LedgerEntry.DocumentId/DocumentLineId`; document number is the voucher number. |
| Company ledger updates automatically | **PI** | Single ledger with assignee facets; no separate company subsidiary ledger. `ACCOUNT_RECONCILIATION` report compares ledger, store, custody and assignment register (REQ-01-04). |
| QM updates primary account (an actor step) | **NI** | System user posts; no QM action. |
| No duplicate transactions | **FI (code level)** | `PostAsync` only from DRAFT/APPROVED; status becomes POSTED; document frozen by trigger; holdings consumed once; `IdempotencyMiddleware` for duplicate submits; `Demand` resubmit blocked (`dmd.demand.not_editable`). Race on a draft submitted twice is guarded by transaction. **CV** under concurrent load. |
| Corrections by reversal only | **FI** | `CreateReversalAsync`; a reversed issue cancels the assignment (`AssignmentDocumentHandler`). |
| Back-dating control | **FI** | `BACKDATE_MAX_DAYS`. Late-entry flag only reported (D-04 deferred). |
| Accounting period control | **FI** | `FindOpenPeriodAsync`. |

---

## 9. W3 and W4 integration audit

| Item | Result | Evidence / gap |
|---|---|---|
| W3: assignment stays outstanding until a valid return | **FI** | `RefreshAsync`, `CheckOutstandingAsync`, `AssignmentStatuses`. |
| W3: partial returns, return references issue voucher | **FI** | `CreateReturnAsync` inherits authority and cites issue number; `RelatedLineId` links. |
| W3: return needs acknowledgement | **FI** | `RequiresAcknowledgement` includes RETURN. |
| W3: return approval | **PI** | `TRX.RETURN` seeded with the single `APPROVER` step; same auto-post-on-approval behaviour. |
| W3: link demand → issue → return chain | **NI** | Demand is not on the issue. |
| W4: defect on a returned item opens a case | **INC** | `RETURN_CONDITION` lookup has `DEFECT_REPORTED`, but no code creates a defect or case from it (grep: seeder only). Defects are raised separately in Maintenance. |
| W4: defect on a reserved serial routes to alternative serial | **NI** | No reservation. |
| W4: serviceability blocks issue | **NI** | `ServiceabilityCode` never read in issue/post path. |
| W4: return to service by armourer only | **FI** | `mnt.certify` (REQ-03-05). |

---

## 10. Special-case and exception audit

| Special case | Result | Notes |
|---|---|---|
| Rejection returns demand to HAV with reason + retained history | **PI** | RETURNED does; REJECTED ends the demand permanently (status `REJECTED`, no revise). **[CONFIRM]** whether REJECTED should also reopen. |
| Approver on leave → delegation via Adjutant roster | **NI** | |
| No delegate → waits and flagged | **PI** | Waits (PENDING). Flag only through the pending-tracker report, not an alert; no notification rows are ever created. |
| Expired uncollected order releases reservation | **NI** | |
| Faulty reserved serial → alternative + W4 | **NI** | |
| Maker-checker (raise vs approve) | **FI** | Backend + DB triggers. |
| Maker-checker (prepare vs verify voucher) | **NI** | |
| Existing identical item → warning + CC remark | **NI** | |
| Urgent lane | **NI** | |
| Escalation | **PI** | `ESCALATE_AFTER_DAYS` (3) and `ESCALATE_TO_CO_AFTER_DAYS` (7) shown only as a column on `PENDING_TRACKER`. |

---

## 11. Missing database fields and relationships

(No change has been made; list is for later approval, per `CLAUDE.md` rule 2.)

| # | Needed | Why |
|---|---|---|
| D1 | `dmd_demand.person_id` (or a per-line `person_id`) and an issue-type flag (permanent) | Demand for a named soldier |
| D2 | `dmd_demand_line.entitlement_basis` / `authorization_id` | Step 1 and 5 |
| D3 | `dmd_demand.is_urgent`, `urgent_marked_by`, `urgent_marked_at`, due-by | Urgent lane |
| D4 | Reservation table (e.g. `dmd_reservation`: demand line, serialized item, reserved by/at, expires at, state, release reason) with a unique constraint allowing one live reservation per serial | Steps 4, reservation rules |
| D5 | Issue order table (order no., demand, approver, issued-at, valid-until, status) | Step 8 |
| D6 | Link `trx_document` (ISSUE) → demand and → issue order; voucher state fields | Voucher traceability |
| D7 | Voucher control records: serviceability confirmation (armourer, time, result), physical verification (JCO, time), witness (person) | Steps 10, 11, 12 |
| D8 | Separate handover event/state (document `APPROVED` ≠ `ISSUED`) and acknowledgement timestamp after approval | Rule: approval ≠ issued |
| D9 | Delegation / leave roster table (delegator, delegate, period, set by Adjutant) | Special case |
| D10 | Notification producers (rows in existing `Notification`/`NotificationRecipient`) | Alerts, timers |
| D11 | Rule/status vocabulary (RAISED, VERIFIED-COY, COY-APPROVED, RESERVED, QM-CLEARED, SM-VERIFIED, 2IC-REVIEWED, CO-APPROVED, ISV-DRAFT, VOUCHER-VERIFIED, PENDING-RETURN) | Named statuses |

---

## 12. Missing frontend and backend functionality

**Backend**

- Demand for a named soldier with entitlement basis and existing-holdings check.
- Reservation service (reserve, release, expire, replace) and serviceability filter.
- Issue Order generation on CO approval; issue draft created **from** an order.
- Armourer confirmation and Kote JCO verification actions with role checks and maker-checker (prepare ≠ verify).
- Change so approval of the order does **not** post; posting after acknowledgement.
- Soldier-side acknowledgement (separate from the maker) and witness record.
- Entitlement check against `inv_authorization`.
- Duplicate-item warning with mandatory remark.
- Delegation roster, urgent lane, alerts and timers, notification writer.
- W4 hook: defect on return / faulty serial opens a maintenance case.

**Frontend (WPF)**

- Demand screen: soldier picker, entitlement basis, urgent toggle.
- Kote JCO reservation screen and reserved-serial list.
- Order inbox for Kote NCO; voucher screen showing armourer / JCO / soldier / witness status.
- Soldier acknowledge-on-device (needs soldier login, `GAP_REPORT` §8.5 open question).
- Dashboards remain "task list per account" (`IMPLEMENTATION_STATUS.md`), no per-appointment layouts.

Backend vs frontend: the items above are **backend-and-frontend** gaps; no case was found where the backend exists but only the screen is missing, except entitlement (`inv_authorization` backend exists without a use in workflow) and notifications (tables exist, no producer).

---

## 13. Prioritised bug and gap list

| ID | Priority | Step | Finding |
|---|---|---|---|
| G-01 | **CRITICAL** | 8, 12 | Approval of the ISSUE document automatically posts the issue (`DocumentApprovalHandler`). Item becomes issued without physical handover or order. |
| G-02 | **CRITICAL** | 12 | Soldier acknowledgement is recorded on the draft before approval, by the maker, with no witness and no check that the recorder differs from the maker. |
| G-03 | **CRITICAL** | 4 | No serial reservation; duplicate draft allocation is possible; no release on reject/cancel/expiry. |
| G-04 | **CRITICAL** | 1–14 | Demand and issue are not linked; there is no end-to-end W1 chain, order or voucher traceability to the demand. |
| G-05 | **HIGH** | 10 | No Armourer serviceability confirmation; issue code never checks serial `ServiceabilityCode`. |
| G-06 | **HIGH** | 11 | No independent Kote JCO physical verification; no prepare/verify separation on the voucher. |
| G-07 | **HIGH** | 8 | No Issue Order entity. |
| G-08 | **HIGH** | 2, 5 | Entitlement and existing holdings are not checked at demand or issue; `inv_authorization` unused. |
| G-09 | **HIGH** | all | Issue approval chain is one `APPROVER` step; demand chain differs from reference (extra Adjutant/Brigade steps; no Coy JCO/NCO verify, no Kote JCO). All labelled provisional. |
| G-10 | **HIGH** | special | No delegation roster; no leave handling. |
| G-11 | **HIGH** | special | No notifications, alerts or timers (tables exist, no producer). |
| G-12 | **MEDIUM** | 1 | Demand is unit-level, not for a named soldier. |
| G-13 | **MEDIUM** | special | No urgent lane. |
| G-14 | **MEDIUM** | special | No duplicate-item warning/remark. |
| G-15 | **MEDIUM** | 13 | No separate QM account update step nor company subsidiary ledger. |
| G-16 | **MEDIUM** | W4 | Return condition `DEFECT_REPORTED` creates no defect case; no routing for faulty reserved serial. |
| G-17 | **MEDIUM** | 14 | Permanent vs temporary issue not distinguished; no `PENDING-RETURN` label. |
| G-18 | **MEDIUM** | special | Demand `REJECTED` is terminal (no revise); the reference says a rejection returns to HAV. **[CONFIRM]** |
| G-19 | **LOW** | 1–11 | Named statuses (RAISED … VOUCHER-VERIFIED) not present; stage is derived from steps. |
| G-20 | **LOW** | 1 | Demand number format vs `DEM-yyyy-nnnn` not verified. **CV** |
| G-21 | **LOW** | role | `QUARTERMASTER` and `COY_NCO` hold both raise/create and post rights; check overlap against maker-checker intent. **[CONFIRM]** |

---

## 14. Final implementation checklist (for later; nothing done now)

- [ ] Decide whether demand and issue become one chain or whether the demand keeps its unit scope. **[CONFIRM]**
- [ ] Approve schema additions D1–D11 (needs product-owner approval under `CLAUDE.md`).
- [ ] Stop auto-post on issue approval; add order → voucher → verified → acknowledged → issued states.
- [ ] Reservation entity, rules, expiry, release on reject/cancel, alternative serial.
- [ ] Armourer serviceability confirmation on the voucher; block unserviceable serials.
- [ ] Kote JCO verification, prepare ≠ verify enforcement in backend and tests.
- [ ] Soldier acknowledgement independent of the maker; witness field.
- [ ] Entitlement and existing-holdings checks; duplicate-item warning with remark.
- [ ] Urgent lane, alerts and timers; notification writer.
- [ ] Delegation roster (Adjutant) and "no delegate" flag.
- [ ] W3: order/demand reference on return; W4: defect case from return and faulty-serial routing.
- [ ] Reconfirm approval chains with the unit; replace "provisional" rules.
- [ ] Tests for each of the Section 4 business rules (backend, not UI-only).

---

### Limitations of this audit

- No issue was executed end to end; findings are from code, schema entities and the seeded rules.
- Demo grants (which user holds `APPROVER` for `TRX.ISSUE`) were not checked, so who can approve an issue in the demo database is **CV**.
- Migrations and `SchemaSql.cs` triggers were read only for the maker-checker triggers; other triggers were not enumerated.
- `docs/kote/TRACEABILITY.md` and `GAP_REPORT.md` are the repo's own statements; where this audit relies on them it says so.
