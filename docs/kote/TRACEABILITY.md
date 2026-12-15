# Kote SOP — requirement traceability matrix

Baseline: 2026-12-12 (Phase 0). Status: Exists / Partial / Missing. "Tests" lists existing evidence; new tests are **Not written**
until their phase. 495 tests passed at baseline; 534+ now. Updated at the end of every phase.

| REQ | Requirement (short) | Status | Where it lives / what is missing | Tests |
|---|---|---|---|---|
| REQ-00-01 | SOP metadata (owner, unit, version, dates) | Done | settings `SOP_OWNER/APPROVED_BY/VERSION/EFFECTIVE_DATE/REVIEW_DATE` | KoteRecordControlsTests |
| REQ-00-02 | "Controlled document" label on exports | Done | every report header carries the document-control lines | KoteRecordControlsTests |
| REQ-00-03 | Names/intervals are configurable master data | Done | settings, lookups, terminology (report titles renameable), approval rules; `REGISTER_MAP` maps every SOP register to its report; inspection intervals are left unset until set from orders | KoteSopStarterTests |
| REQ-00-04 | Review-date reminder | Done | computed `SOP_REVIEW` workspace task (no notification rows are created anywhere in the system) | KoteRecordControlsTests |
| REQ-01-01 | Every item has ID, status, custodian | Done (control point) | control point "Items with no custodian" lists exceptions | KoteRecordControlsTests |
| REQ-01-02 | Authority + voucher before send | **Done (Phase 1)** | `DocumentService.SubmitAsync` refuses receipt/transfer/issue/return/adjustment/write-off without both (`trx.references.required`); setting `REQUIRE_REFERENCES`; returns inherit the issue voucher; Receive/Issue screens require both | `KoteRecordControlsTests` |
| REQ-01-03 | Custody chain stamped with person + appointment | Done (read side) | vouchers register shows the maker with the appointment held on the posting date; ledger unchanged (append-only) | KoteRecordControlsTests |
| REQ-01-04 | Primary + subsidiary records reconcile | Done (report) | `ACCOUNT_RECONCILIATION` compares the ledger with store, custody and the assignment register | KoteRecordControlsTests |
| REQ-01-05 | Maintenance coordination | Done | defects, cases, repair demands, technical acceptance, inspections, condemnation, pending tracker | `MaintenanceReconciliationTests` |
| REQ-01-06 | Discrepancy w/o concealment | Done | append-only ledger, reversal documents, write-off basis, documents under review cannot be reversed, Annex D | `MaintenanceReconciliationTests`, KoteLossTests |
| REQ-01-07 | Inspection, verification, audit, handover | Done | inspections, stock count, audit log, handovers with appointment-role move, review actions | KoteHandoverTests, KoteReviewActionTests |
| REQ-01-08 | Orders/legal library | Done | controlled document library with versions and review dates; "Propose a document" form | KoteDocumentLibraryTests |
| REQ-03-00 | Permissions attach to appointment; switcher; audit records both | **Partial (D-07)** | table `rec_appointment_role` says which roles go with an appointment; accepting a handover ends the outgoing holder's grants of those roles and grants them to the incoming holder (security events recorded). No in-session appointment switcher, by the repo owner's earlier decision | `KoteHandoverTests` |
| REQ-03-01 | Raiser cannot approve own | Done | `apr.maker_checker`, `dmd.demand.not_maker`; no override path exists, so none is logged | `ApprovalWorkflowTests` |
| REQ-03-02 | Only receiving authority acknowledges | Partial (Phase 1) | receipt: a named receiving-authority person must acknowledge; issue/return: only the soldier the items are issued to (`trx.acknowledge.wrong_person`); dispatch receipt: the receiving user. Not yet enforced: that the acknowledging person differs from the maker's own person record | `KoteRecordControlsTests`, `PortalWorkflowTests` |
| REQ-03-03 | Only designated appointment posts to primary | **Done for ammunition** | sending a document of ammunition needs `amm.account` (ammunition custodian). Arms primary account (QM) not separately restricted | `KoteRecordControlsTests` |
| REQ-03-04 | Verification by a different authorised appointment | Done | approval steps by role, reviewer differs from recorder (Annex C), handover accepted by the incoming holder | `ApprovalWorkflowTests`, KoteReviewActionTests |
| REQ-03-05 | Serviceability only by armourer/technical authority | **Done (Phase 1)** | new permission `mnt.certify` required to ask for return to service and to close a case as not rectifiable; seeded on the Armourer profile (added once to existing installations) | `KoteRecordControlsTests` |
| REQ-03-06 | Boards only on CO order | Done | `rec_board`, permission `rec.board.order` (BN_CO) | KoteBoardTests |
| REQ-03-07 | Orderly Officer / Duty JCO / Duty NCO verify-only | **Done (Phase 1)** | roles seeded with view/audit permissions only | `InstallationTests` (first-start seeding) |
| REQ-05-01 | Append-only ledgers, corrections by reversal | Exists | triggers in `SchemaSql`; `REVERSAL`, `IDENTIFIER_CORRECTION`; no delete route | `CoreConstraintTests`, `TransactionWorkflowTests` |
| REQ-05-02 | Authority-first | **Done (Phase 1)** | see REQ-01-02 | `KoteRecordControlsTests` |
| REQ-05-03 | Contemporaneous entries flagged | **Defect D-04** | both timestamps stored; no flag | — |
| REQ-05-04 | Acknowledgement on issue/return/receipt/transfer | **Done (Phase 1)** | table `trx_document_acknowledgement` (append-only); `DocumentService.AcknowledgeAsync`; submit refused until acknowledged (`trx.acknowledge.required`); setting `REQUIRE_ACKNOWLEDGEMENT`; Receive/Issue/Return screens acknowledge before sending; a transfer is acknowledged by the receipt against its dispatch | `KoteRecordControlsTests`, `PortalWorkflowTests` |
| REQ-05-05 | One primary account per class | Done (account level) | ammunition account rule (`trx.account.mixed`, `amm.account`) and `ACCOUNT_RECONCILIATION`; one physical ledger | KoteRecordControlsTests |
| REQ-05-06 | Ammunition separate | **Done (account level)** | ammunition (`ItemType.IsAmmunition`: lot-tracked, consumable, by quantity) can never share a document with arms or other stores (`trx.account.mixed`); own account report `AMMUNITION_ACCOUNT`; own permission. Stored in the one ledger table, separated by item class — not a second physical table, to keep one posting engine | `KoteRecordControlsTests` |
| REQ-05-07 | Prescribed classification lists, admin-only | Done | lookup lists are administrator-managed; the SOP forbids inventing ammunition categories, so none are seeded | `AdministrationDataTests` |
| REQ-05-08 | Pending tracker with age/owner | **Done (report)** | report `PENDING_TRACKER`: discrepancies, losses, condemnations, handovers, defects, open cases with owner and days waiting; plus Workspace tasks | `KoteRecordControlsTests` |
| REQ-05-09 | Preserve records on discrepancy | **Done for discrepancies raised from a document line** | `IsUnderReviewAsync`: a document with an open discrepancy cannot be reversed (`trx.under_review`); ammunition mismatch at firing close raises such a discrepancy automatically | `KoteTrainingTests` |
| REQ-05-10 | Full audit log incl. print/export/switch | Partial | export is recorded in the append-only report register and audit entries; no in-session appointment switch exists, so none is logged | `AuditSecurityTests` |
| REQ-05-11 | Notifications + escalation | Done (report) | pending tracker shows an Escalation column (`ESCALATE_AFTER_DAYS`, `ESCALATE_TO_CO_AFTER_DAYS`) | KoteRecordControlsTests |
| REQ-05-12 | Offline multi-dashboard sync | **Not applicable to current architecture** (GAP §8.4) | | — |
| REQ-07-01 | Date + reference number | Exists | `DocumentNumber`, `EffectiveAt` | `TransactionWorkflowTests` |
| REQ-07-02 | Description + official ID particulars | Exists | item type + serial/identifiers | `InventoryServiceTests` |
| REQ-07-03 | Quantity | Exists | | `TransactionWorkflowTests` |
| REQ-07-04 | Source/destination + purpose/category | Done | stores plus `trx_document.purpose` | KoteDocumentClosureTests |
| REQ-07-05 | Authority | **Done (Phase 1)** | mandatory before send | `KoteRecordControlsTests` |
| REQ-07-06 | Name, rank, appointment of responsible persons | Done | vouchers register shows responsible person with rank and current appointment, plus maker | KoteRecordControlsTests |
| REQ-07-07 | Acknowledgement | **Done (Phase 1)** | see REQ-05-04 | `KoteRecordControlsTests` |
| REQ-07-08 | Voucher reference | **Done (Phase 1)** | mandatory before send | `KoteRecordControlsTests` |
| REQ-07-09 | Status, remarks, reconciliation/closure date | Done | `trx_document_closure`, `DocumentClosureService` | KoteDocumentClosureTests |
| REQ-08-01 | Registers switchable/renamable | **Done (reports)** | terms `report.<CODE>.title` rename; `report.<CODE>.not_applicable` = true refuses generation (`rpt.not_applicable`) | `KoteRecordControlsTests` |
| REG-22 | Orders / document library | **Done (Phase 10, backend + report)** | `rec_controlled_document`, `DOCUMENT_LIBRARY`, approval `REC.SOP_REVISION` | `KoteDocumentLibraryTests` |
| ANX-B | Daily summary | **Done (Phase 9, report)** | `DAILY_SUMMARY` | `KoteRecordControlsTests` |
| REG-03 | Handover register / Annex A | **Done (Phase 8)** | `rec_handover`, report `HANDOVER_REGISTER` | `KoteHandoverTests` |
| REG-14/15 | Private arms register and movements | **Done (Phase 8)** | `rec_private_arm`, `rec_private_arm_movement` (append-only), two reports | `KotePrivateArmsTests` |
| AUD-CHK | Automated audit checks + audit pack | **Done (Phase 7)** | reports `AUDIT_CHECKS`, `AUDIT_PACK` | `KoteRecordControlsTests` |
| REG-18 | Loss and damage register | **Done (Phase 6)** | table `rec_loss_report`, report `LOSS_REGISTER`, approval `REC.LOSS_INQUIRY` | `KoteLossTests` |
| REG-17 | Condemnation register | **Done (Phase 4)** | table `mnt_condemnation`, report `CONDEMNATION_REGISTER`, approval `MNT.CONDEMNATION` | `KoteRecordControlsTests` |
| REG-24 | Supporting vouchers register | **Done (Phase 3)** | report `VOUCHER_REGISTER`: references, acknowledgement, late-entry flag | `KoteRecordControlsTests` |

## Workflow / register / portal / role roll-up
See `GAP_REPORT.md` §3–§6 (portals 0 Exists, 9 Partial, 2 Missing; roles 10 Exists, 2 Partial, 11 Missing; registers 2/11/11; additional
records 1/5/8; workflows 0 Exists, 11 Partial, 11 Missing). Per-workflow step tracking will be added as each phase starts.

## Test cases from the prompt
| Range | Topic | Status |
|---|---|---|
| T-01…T-07 | Roles & permissions | T-04 covered by the first-start seeding test; T-05 covered (`Only_a_holder_of_the_certify_permission_…`); T-06 partly by existing maker-checker tests; rest not written |
| T-10…T-13 | Receipt | T-10 covered (`A_receipt_cannot_be_sent_without_its_authority_and_voucher_references`); T-11…T-13 not written |
| T-20…T-23 | Issue | T-22 covered (`An_issue_is_acknowledged_by_the_person_it_is_issued_to_…`); others not written |
| T-30…T-34 | Return | Return inherits the issue voucher and needs acknowledgement (same test); others not written |
| T-40…T-45 | Repair / condemnation | Condemnation proposal, maker-checker decision and register covered (`KoteRecordControlsTests`); certify-only return to service covered (T-05). Repair-cost and agency-return cases not written |
| T-50…T-55 | Training firing | Covered by `KoteTrainingTests`: order required, inspection before issue, inspection after return, balance of rounds, mismatch, list |
| T-60…T-65 | Ammunition / explosives | Ammunition account report and the mismatch discrepancy covered (`KoteRecordControlsTests`, `KoteTrainingTests`); a separate ammunition ledger is not built (GAP D-05) |
| T-70…T-74 | Discrepancy / loss | Covered by `KoteLossTests` (report, inquiry by another person, closing with findings, write-off basis), `KoteTrainingTests` (voucher preserved), `MaintenanceReconciliationTests` |
| T-80…T-85 | Inspection / verification | Existing `MaintenanceReconciliationTests`; audit checks and audit pack covered; sub-unit verification has no separate test |
| T-90…T-93 | Immutability | Triggers covered by `CoreConstraintTests`, `MigrationTests` and the append-only checks in `KotePrivateArmsTests`; no explicit one-test-per-case yet |
| T-100…T-104 | Daily / periodic | Daily summary, calendar, control points, monthly dashboard, pending tracker generate (`KoteRecordControlsTests`); review actions covered (`KoteReviewActionTests`) |
| T-110…T-113 | Handover | Covered by `KoteHandoverTests` (verification first, incoming holder only, access moves with the appointment, list) |
| T-120…T-122 | Private arms | Covered by `KotePrivateArmsTests` |
| T-130…T-132 | Admin | Register rename / switch-off and new settings covered (`KoteRecordControlsTests`, `KoteLossTests`); document revision (`KoteDocumentLibraryTests`) |
| T-140 | Offline sync conflict | Not applicable (GAP §8.4) |

## Where this stands (end of the local build)
534+ tests pass. Requirements marked **Missing** or **Partial** above are open, not hidden: the register is **not** at 100%. The main
remaining gaps are the separate ammunition ledger and primary/subsidiary account split (REQ-01-04, REQ-05-05, REQ-05-06), boards ordered by the
CO (REQ-03-06), notification escalation (REQ-05-11), export/print logging (REQ-05-10), and document-control labels (REQ-00-01, REQ-00-02, REQ-00-04).

| ANNEX-C | Inspection observation and corrective action form | Done | `rec_review_action` kind OBSERVATION, report `ANNEX_C`, form "Record an inspection observation" | KoteReviewActionTests |
