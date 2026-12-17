# W3 Return / Take-back — Policy Decisions and Technical Approval

**Status: DRAFT FOR AUTHORITY REVIEW (revision 5). All decisions and approvals are PENDING. Nothing here is approved. NOT READY FOR IMPLEMENTATION.**

Revision 5 (17 Dec 2026, documentation only): corrects the T1-P1 package in section 6D using the findings of `W3_P1_TECHNICAL_READINESS.md` (the RETURN document link moves to each line; no request-level assignment or acknowledgement id; P1 line statuses are exactly EXPECTED, RECEIVED, POSTED, CANCELLED); adds pending decisions R-A to R-E (section 6F); classifies every decision as P1 mandatory, P1 release, future-phase or optional connected-stores (section 7A). The authority sheet is `W3_P1_AUTHORITY_APPROVAL_SHEET.md`; changes are listed in `W3_REVISION_5_CHANGELOG.md`. It is **not** implementation approval. Where revision 5 text conflicts with an older section (4, 6C, 8A), section 6D and 6F win and the older text is stale until amended.

Revision 3 adds decision D9, records the remaining code verification (section 8A), adds a conditional T1 design package (section 6C), revalidates the T2 permissions against the code (section 6B) and updates the dependency tables. It is **not** implementation approval.

Revision 4 splits the technical approvals by phase: T1 into T1-P1, T1-P2, T1-P3, T1-P5 (and T1-P6 only if print tracking needs schema), and T2 into T2-P1, T2-P2, T2-P3, T2-P5. P1 now waits only for D1, D2, D9, T1-P1 and T2-P1 (D7 soft), not for D4, D5 or D6. It also adds the transaction analysis for D4 (section 6E.1) and the concurrency strategy for D6 (section 6E.2). It is **not** implementation approval.

Prepared 17 Dec 2026 from `W3_PHASE_0_AUDIT.md`, `W2_RELEASE_READINESS_REVIEW.md` and `W2_IMPLEMENTATION_REPORT.md`. Documentation only: no source, schema, migration, permission, seed, test, W1/W2 behaviour or demo-data change; nothing committed or pushed; ports 5080/5081 untouched.

How to read the recommendations: "recommended technical approach" means how the software could carry a decision. It is engineering advice, **not Army policy**, and the authority may choose any option, including one not listed. The software implements only what is recorded as APPROVED in section 6.

Reference rule: every class, service, permission and table named here is marked in section 8 as VERIFIED (found in code or in the audit) or REQUIRES CODE VERIFICATION. A name marked as requiring verification must be confirmed in code before it is relied on.

"W4" means defect/maintenance and "W7" means discrepancy, as in the earlier audits (please confirm).

---

## 1. Workflow summary

W3 is the return of an item at the end of custody: posting out, leave beyond the authorised limit, discharge, replacement, role change, or an order recalled. The routine return is specified as **Tier A, with the Company Commander (CC) informed**. The meaning of "Tier A" in this system is not defined in the repository (see D2).

| Step | Role | Action | Record / status |
|---|---|---|---|
| 1 | Company Havildar | Raises the return request, with a reason | Return request `RET-…` |
| 2 | Soldier | Brings the item to the Kote | Physical presentation |
| 3 | Kote NCO | Receives it; compares serial and connected stores against the original issue record | Return voucher DRAFT |
| 4 | Armourer | Checks condition where a defect or damage is reported or visible | Serviceability tag |
| 5 | Kote JCO | Verifies and countersigns | Voucher VERIFIED |
| 6 | Soldier, Kote | Soldier acknowledges the return; Kote acknowledges to the soldier | Voucher ACKNOWLEDGED |
| 7 | Quartermaster | Updates the primary account; item becomes IN-KOTE or UNDER-ASSESSMENT | Account entry |
| 8 | System | Removes the item from the outstanding list; clearance certificate becomes available | Pending entry CLOSED |

Prints: Return Voucher (3 copies) and Soldier Clearance Certificate.

Special cases: soldier absent / deserter / deceased (UNRETURNED, W7, CO informed); missing item or wrong serial (refuse, record, W7); damaged item (W4, never directly serviceable); missing connected stores (partial return, balance stays outstanding, no full certificate); posting out (block the certificate while anything is outstanding).

**What exists today (from the audit):** a generic `RETURN` document created from an assignment (`AssignmentService.CreateReturnAsync`, `POST /api/assignments/{id}/returns`, WPF "Return equipment" = `ReturnViewModel`). It supports partial returns by quantity, soldier acknowledgement, approval through the approval engine, posting through `PostingEngine`, and closure of the assignment and the W1 permanent issue (`PermanentIssueReturnHandler`, event `RETURNED_W3`). The request, reasons, Armourer step, KJ stage, Kote acknowledgement, QM account step, UNDER-ASSESSMENT, UNRETURNED, connected stores, clearance certificate and both prints do not exist. W3 should keep using a standard `RETURN` document so W1 closure keeps working.

---

## 2. The nine policy decisions

Each block ends with a decision field. Leave it blank until the responsible authority decides. The software team will not fill any of them in.

### D1. Who is the "Company Havildar"?

**Existing behaviour.** Two seeded profiles could be read as the Company Havildar (`SystemSeeder.PortalProfiles`):
- `COY_NCO` ("Company NCO"): `inv.stock.view`, `trx.document.create`, `asg.manage`, `dmd.raise`, `per.manage` (exact permission strings: see section 8).
- `SUBUNIT_HAVILDAR` ("Sub-unit Havildar"): stock view, `dmd.raise`, `hnd.witness`, `duty.raise`, `duty.acknowledge`. W2 uses this profile as its Company Havildar.

Which profile the W1 Havildar screens are scoped to was **not verified in this review** (REQUIRES CODE VERIFICATION; an earlier draft stated it without evidence and the statement has been removed). Neither profile has any return-request permission.

**Why a decision is needed.** The request step needs a permission granted to a profile. The wrong profile gives the wrong people the right to raise return requests, and `COY_NCO` already holds the broad `trx.document.create` and `asg.manage`.

**Options.** A. `COY_NCO` only. B. `SUBUNIT_HAVILDAR` only. C. Both. D. Another authorised profile named by the authority (a new profile needs its own approval).

**Recommended technical approach.** A new narrow permission (working name `ret.raise`, see T2-P1) granted only to the profile(s) the authority names. Do not reuse `asg.manage` or `trx.document.create` for the request step.

**What changes technically.** A/B/C: one seeded permission and one profile grant per named profile; no schema change. D: a new role row and grant. Aligning W1 or W2 with the choice is a separate decision and is not part of W3.

**Authority decision:** ☐ A ☐ B ☐ C ☐ D (specify): ____________________
Authority name / designation: ____________________ Reference no.: ____________ Date: ____________

---

### D2. Tier A, KJ verification, independent approval, CC notification

**Two different controls — keep them separate.** The brief names a Kote JCO "verify and countersign" step. The system also has an independent approval step. They are not the same control and neither is assumed to replace the other.

| | KJ verification and countersignature | Independent approval |
|---|---|---|
| What it is | A counter-check by the Kote JCO that the item and serial presented match the voucher and issue record | A decision by a user who is neither the maker (Kote NCO) nor the verifier (KJ), through the approval engine |
| Who | Kote JCO | Holder of the approving role in scope (today the default `APPROVER` role) |
| Exists for returns today | **No.** The Kote JCO holds no return permission | **Yes.** A generic `RETURN` goes through the approval engine. `TRX.RETURN` is seeded with `RequiresApproval = true` and one step for the `APPROVER` role (VERIFIED, section 8A item 1); an administrator may change the rule, so the live rule must be read before design |
| Exists for W2 | Yes (`duty.verify`) | Only for controlled items (the second person) |

**Existing behaviour.**
- Controlled items (rifles, pistols): `DocumentService.CheckControlledAsync` refuses to post without a second person's approval and requires an authority reference while the setting `CONTROLLED_ITEM_SAFEGUARDS` is on (default on). This applies to a generic `RETURN` today.
- W2 precedent (not a W3 decision): routine duty returns are posted after the KJ's counter-check; controlled duty returns additionally need a second person.
- No CC notification exists for returns. The W2 notification settings concern the duty cut-off only and are unset.
- The soldier's acknowledgement is required before a return is submitted (`DocumentKinds.RequiresAcknowledgement`).

**Why a decision is needed.** "Tier A" is not defined in the repository. The authority must say which controls apply to a routine return. The software must not infer that the KJ's countersignature removes the independent approval.

**Decisions inside D2 (answer each separately).**

| # | Question | Options |
|---|---|---|
| D2a | For a routine (non-controlled) return, is independent approval required in addition to KJ verification? | Yes, both required; or No, the KJ verification and countersignature alone (only on the authority's explicit decision, with reference) |
| D2b | Does the KJ countersignature, on its own, meet the Tier A requirement? | Yes / No. If yes, quote the order |
| D2c | Controlled items: does the existing safeguard stay? | **Remains mandatory (default, current behaviour)**; or an exception, which needs **both** an explicit authority decision **and** a standing-order reference with its scope |
| D2d | How is the CC informed? | System notification; report or list; the printed voucher copy; another method; or a combination |

**Defaults until the authority decides.**
- Independent approval is kept for every return, including routine ones, exactly as the generic return works today.
- KJ verification is added as an additional, recorded stage; it never replaces the approval.
- The controlled-item safeguard stays on for all W3 returns. It is not disabled, bypassed or narrowed for any item category, and the software will not ship a switch that does so without the recorded authority decision and standing-order reference (`CONTROLLED_ITEM_SAFEGUARDS` is untouched in every option).

**Recommended technical approach.**
- A recorded KJ verification stage with maker≠checker (KN ≠ KJ) enforced in the service and by a database check, as W2 does.
- D2a "Yes": the approval step stays after KJ verification. D2a "No": a W3 posting path without the approver step, available only when the authority's reference is recorded in configuration, and limited to non-controlled items.
- D2c exception: implemented only for the item categories and the standing order the authority names; the reference is stored and shown on the voucher; full audit retained; no effect on W1, W2 or other controlled-item workflows.
- D2d: notification and report line need no schema change; a printed copy depends on D8.

**What changes technically.** D2a "Yes": none to approval rules. "No": a W3-specific posting path, with the seeded `TRX.RETURN` rule left as it is for other uses. D2b/KJ stage: a `VERIFIED` state and the `ret.verify` permission. D2c "Remains mandatory": nothing. D2c exception: a new configuration key and a W3-only branch in the controlled check. D2d: a notification record or report line.

**Authority decision:** D2a ☐ Both required ☐ KJ only (order ref: ______)   D2b ☐ Yes (order ref: ______) ☐ No   D2c ☐ Remains mandatory ☐ Exception (decision ref ______ and standing-order ref ______, scope ______)   D2d: ____________________
Authority name / designation: ____________________ Reference no.: ____________ Date: ____________

---

### D3. Connected stores (sling, magazine pouch, other accessories)

**Existing behaviour.** The Domain has no parent/child relationship between items. A return line must name exactly one issue line with the same item type and serial (`DocumentService.FillReturnLineAsync`, rules `trx.line.related` and `trx.line.related_item`). Partial returns work by quantity on separate issue lines. The system can know a sling is outstanding only if it was issued as its own line; it cannot know that a rifle "came with" a sling.

**Why a decision is needed.** Step 3 requires comparing "serial and connected stores", and special case D requires the missing balance to stay outstanding. Both depend on how accessories were recorded at issue.

**Options.** A. Separate issued item lines (each accessory its own item type and line). B. Components linked to a particular rifle/serial. C. Mixed (the authority names which).

**If B or C, the authority must also specify:** which accessories are tracked per serial and whether the set is fixed per item type or varies per serial; whether each has its own serial or is counted by quantity; how a missing component is recorded (reason, who confirms, whether W7 opens); and how items already issued are treated.

#### Scope separation (important)

The work under D3 is split into two scopes that are approved and implemented **separately**. Approval of W3 does **not** include the second scope, by implication or otherwise.

| Scope | Content | Touches W1? | Approval row | Implemented as |
|---|---|---|---|---|
| **W3-CS** (inside W3) | Showing all of a soldier's outstanding lines together at the counter; returning separate accessory lines individually; blocking the certificate while any line is outstanding | No | D3 (option A) | part of W3 P1 and P5 |
| **W1-X** (separate scope) | Any change to the **W1 issue side**: recording components at issue, component data on issue lines, changes to `IssueHandoverService`, `PermanentIssueService`, the W1 issue documents, or W1 screens | **Yes** | **D3-W1** (own approval) | its own task, own tests, own W1 regression run |
| **W1-BF** (separate scope) | **Back-fill of existing records**: adding component data to W1 issues that are already posted, closed or outstanding | **Yes, historical records** | **D3-BF** (own approval) | its own task, run first on a copy of the database; existing issue, return and posting records are never overwritten, only supplemented with an auditable addition |

Consequences:
- Option A needs only W3-CS. No W1 change, no back-fill.
- Options B and C cannot be implemented until D3-W1 and D3-BF are separately decided and approved. Until then W3 operates on separate lines only.
- The optional `ret_item_component` table (section 4.4) belongs to W1-X/W1-BF planning and is not covered by any T1 package unless one is explicitly defined for it.
- W1 behaviour and its 14-step workflow stay unchanged by W3 approval.

**Authority decision:** ☐ A ☐ B ☐ C   Accessories tracked (if B/C): ____________________   Missing-component handling: ____________________
D3-W1 (W1 issue-side change): ☐ Not requested ☐ Requested, decision ref ______
D3-BF (back-fill of existing records): ☐ Not requested ☐ Requested, decision ref ______
Authority name / designation: ____________________ Reference no.: ____________ Date: ____________

---

### D4. UNDER-ASSESSMENT versus maintenance

**Existing behaviour.**
- Holdings carry a presence (`HoldingPresences`: IN_STORE, OUT_ON_DUTY, AWAY_FOR_MAINTENANCE, IN_TRANSIT) and a serviceability (`Serviceabilities`: SERVICEABLE, UNSERVICEABLE, UNDER_MAINTENANCE).
- `inv_holding.presence_code` is protected by a database CHECK built from `HoldingPresences.All` (`HoldingConfiguration`), so a new presence value needs a migration. **VERIFIED in this review.**
- After a posted return the item is unassigned and IN_STORE. The return condition (SERVICEABLE or DEFECT_REPORTED) is stored on the line and changes nothing. Today a defective return becomes serviceable stock until a defect is reported by hand.
- `DutyDrawGuard` refuses serials that are UNSERVICEABLE or UNDER_MAINTENANCE.
- `MaintenanceService.ReportDefectAsync` and `OpenCaseAsync` already accept returns as the source and run under maintenance permissions.

**Why a decision is needed.** Step 7 says the item becomes IN-KOTE or UNDER-ASSESSMENT. An item waiting for the Armourer is not the same as an item in a repair case. The system must tell them apart and must never let a possibly damaged item be issued as serviceable.

**Options.**
- A. A new, separate holding state for "awaiting assessment".
- B. Reuse the `UNDER_MAINTENANCE` serviceability, **plus a separate auditable assessment record**.
- C. Another representation chosen by the authority.

**How the system tells "awaiting assessment" from "undergoing maintenance".**

| | A. New holding state | B. Reuse `UNDER_MAINTENANCE` + assessment record |
|---|---|---|
| Awaiting assessment | Own holding state value | `UNDER_MAINTENANCE` serviceability **and** an assessment record with status AWAITING_ASSESSMENT and no linked defect or case |
| Undergoing maintenance | `AWAY_FOR_MAINTENANCE` presence / open `mnt_case` | `UNDER_MAINTENANCE` **and** an open maintenance case or defect linked to the line |
| Cleared as serviceable | Assessment record ASSESSED_SERVICEABLE by the Armourer; item becomes IN_STORE serviceable | Same, and serviceability returns to SERVICEABLE only through that recorded assessment |
| Damaged | Assessment ASSESSED_DEFECTIVE; defect and case opened under maintenance permissions | Same |
| Schema | Migration to widen the presence CHECK on `inv_holding` | None for the state; the assessment fields are on `ret_return_line` |
| Risk | Every availability and guard query must learn the new value | `UNDER_MAINTENANCE` counts and reports will also include awaiting-assessment items unless they join the assessment record |

**Rules that apply to every option (not optional).**
1. A separate, auditable assessment state/record exists for every returned line that needs assessment: `AWAITING_ASSESSMENT`, `ASSESSED_SERVICEABLE`, `ASSESSED_DEFECTIVE`, with the assessor, timestamp, condition, serviceability tag and cause. It is append-only in effect: a reassessment adds a new record; the earlier one is kept.
2. A damaged or possibly damaged item never enters serviceable stock. It becomes available for issue only after an Armourer assessment of ASSESSED_SERVICEABLE (or, after repair, maintenance clearance through the existing return-to-service approval).
3. The return posting itself never marks an item serviceable. `RETURN` posting moves custody; serviceability is changed only through the assessment record or maintenance.
4. The Armourer assessment does not bypass maintenance authorisation: any defect or case is created through `MaintenanceService` under the permissions it already requires.
5. Until the item is assessed it must be excluded from duty issue (`DutyDrawGuard`) and from W1 reservation.

**Code verification result (section 8A item 3).** In the code searched, `ServiceabilityCode` is written in only three places: `MaintenanceService.OpenCaseAsync` sets `UNDER_MAINTENANCE` when a case is opened (`MaintenanceService.cs:396`); `CaseApprovalHandler.CloseAsync` sets the outcome when a case closes (`:593`); and the W2 handler `DutyDocumentHandler` sets `UNSERVICEABLE` when a duty return posted as DEFECT_REPORTED (`DutyHandlers.cs:93`). **No existing path sets `UNDER_MAINTENANCE` without an open case**, and the generic `RETURN` posting does not touch serviceability. Every issue guard tests `== SERVICEABLE` (`DutyDrawGuard`, `PermanentIssueService.cs:196`, `IssueHandoverService.cs:106,150`, `DutyData.cs:285`, `PermanentIssueData.cs:202`), so any non-serviceable value keeps the item out of issue.

Consequence for the options:
- Option B as drafted ("set `UNDER_MAINTENANCE` at receipt") needs a **new write path** in W3, because none exists. An `UNDER_MAINTENANCE` item with no case would be unlike anything the maintenance module creates; `CaseApprovalHandler.CloseAsync` and the return-to-service flow assume a case. That path would need review under maintenance-authorisation rules.
- A smaller variant exists, with a W2 precedent: set `UNSERVICEABLE` at receipt, as W2 does for defect-reported returns. The cost is that `UNSERVICEABLE` also feeds condemnation (`mnt.condemn.serviceable`, `MaintenanceService.cs:464`) and reports, so the assessment record must distinguish "awaiting assessment" from "found unserviceable".
- Whatever value is used, the separate assessment record is what carries the meaning; the serviceability code only keeps the item out of issue.

**Recommended technical approach.** Option B with the assessment record is the smaller change and keeps existing guards effective, **provided** the authority accepts a new W3 write path for the non-issuable state (see the consequence above). If it does not, or the authority needs awaiting-assessment reported separately from repair, choose A.

**What changes technically.** B: the assessment record, a new W3 write path that sets a non-serviceable code at receipt (to be reviewed), and reports that count `UNDER_MAINTENANCE` get an assessment-record join. A: also a migration for the presence CHECK, `PostingEngine` cases, `DutyDrawGuard` and every holdings query.

**Transaction boundaries and failure handling** for keeping a returned item out of serviceable stock, even for an instant, are in section 6E.1. They hold for every option below.

**Authority decision:** ☐ A ☐ B ☐ C (specify): ____________________
Authority name / designation: ____________________ Reference no.: ____________ Date: ____________

---

### D5. UNRETURNED status and recovery authority

**Existing behaviour.** No UNRETURNED status exists. An unreturned item stays on an ACTIVE assignment ("overdue" is derived only if an end date was set, `Assignment.IsOverdueOn`). No recovery record and no CO notification exist. W7 discrepancies exist (types MISSING_ITEM, IDENTIFIER_MISMATCH and others; statuses OPEN → UNDER_INVESTIGATION → PENDING_APPROVAL → RESOLVED / CANCELLED) and are opened through the reconciliation module as W2 does (`DutyService.OpenDiscrepancyAsync`). The CC holds `apr.decide` and stock view; the CO holds `apr.decide`, stock view, `rpt.generate`.

**Why a decision is needed.** The brief says the CC initiates recovery for an absent, deserter or deceased soldier, the item becomes UNRETURNED, W7 is linked and the CO is informed. The software cannot choose who declares that, what evidence is required, or when the discrepancy must exist.

| # | Question |
|---|---|
| D5a | Who may declare an item UNRETURNED (CC only, or others)? |
| D5b | Who initiates recovery, and may a deputy act? |
| D5c | What authority or reference is required (order, report, certificate), and is it mandatory or optional? |
| D5d | How is the CO informed (system notification, report, printed copy, other)? |
| D5e | When must a W7 discrepancy be opened: on declaration, after a stated period, or only on a further instruction? |
| D5f | Which absence types are recognised (absent, deserter, deceased, other), and does each need a different reference? |

**Recommended technical approach.** An UNRETURNED line status with the absence type, reference, declaring user and time; a linked W7 discrepancy opened through the existing service at the moment the authority specifies; the CO notice through the D5d channel. The original issue record is never changed or deleted. No default time period is set; any period is configuration that stays empty until supplied.

**What changes technically.** A new `ret.recover` permission (see T2-P3); UNRETURNED fields on `ret_return_line`; a link to `rec_discrepancy`; a notification; a setting only if D5e uses a period. No change to W1 or W2.

**Authority decision:** D5a ____________  D5b ____________  D5c ____________  D5d ____________  D5e ____________  D5f ____________
Authority name / designation: ____________________ Reference no.: ____________ Date: ____________

---

### D6. Clearance certificate scope, eligibility and signatory

**Existing behaviour.** No clearance certificate, outstanding-items check or posting-out check exists. For a person the system can already compute: W1 permanent issues not yet closed (assignment ACTIVE, permanent issue PENDING-RETURN), W2 duty lines not RETURNED (`dmd_duty_issue_line`), and holdings by person. Ammunition accounts, private arms and appointment handovers belong to separate modules with their own records. `PersonnelFlag.ClearanceRemarks` is unrelated.

**Why a decision is needed.** The certificate says nothing remains outstanding. It may only say so for the categories actually checked, and only when every check succeeded.

**Categories to decide (tick INCLUDED or EXCLUDED for each).**
- ☐ W1 permanent issues  ☐ W2 daily duty issues  ☐ Ammunition accounts  ☐ Private arms deposits
- ☐ Team assignments where the soldier is the responsible person  ☐ Appointment handovers held by the soldier
- ☐ Open discrepancies or recovery cases against the soldier  ☐ Other: ____________________

**Also decide:** who signs or authorises the certificate (name the role) and whether a second signatory is needed; whether a certificate may be revoked if something is later found outstanding.

**Additional question D6g.** If custody changes after a certificate is issued (a new issue to the soldier, a recovered item found missing), must the certificate be revoked automatically, must new issues to that soldier be blocked, or is the certificate only a statement "as of" its issue time? ☐ Revoke ☐ Block new issues ☐ As-of statement only ☐ Other: ____________ (Default until decided: as-of statement only, with the issue time printed.) The concurrency strategy for issuance itself is in section 6E.2.

**Eligibility rules (these are requirements for any option, not options).**
1. **Every included category must be checked successfully.** A category is successful only when its check ran to completion and returned zero outstanding items.
2. **Any failed or unavailable check blocks issuance.** If a check cannot run (data missing, module error, person or record not found, timeout) the result is UNAVAILABLE and the certificate is not issued. The block message names the category and the reason. Nothing is assumed to be clear.
3. **Outstanding items block issuance.** The block lists exactly what remains pending (category, item, serial, status), including UNRETURNED lines and open W7 cases if those categories are included.
4. **Excluded categories are disclosed.** The printed certificate and the stored record list every excluded category as "NOT CHECKED — excluded by <decision reference>". The certificate never uses a general statement such as "nothing outstanding" unless every category the authority approved was checked and passed; its wording is limited to the approved scope.
5. **Checks run at issuance time.** The certificate is evaluated inside the issuing transaction, not reused from an earlier screen, so a stale result cannot be issued.
6. **Snapshot preserves each check.** For every category the record keeps the result (PASSED, FAILED, UNAVAILABLE, EXCLUDED), the outstanding count, the timestamp of the check, who or what ran it, and the detail. This is stored as one row per category, not as free text.
7. **No partial clearance document.** There is no issuing "with exceptions". If the authority wants a conditional document it must be a different, clearly labelled document that never carries the clearance wording; the recommended default is to have none.
8. **Dependency on D5.** UNRETURNED lines and open recovery cases count as outstanding if that category is included.

**Recommended technical approach.** One read-only check per included category, a certificate record with one check row per category, a hard block while any included check is not PASSED, and a revoke action with reason if D6 allows it.

**What changes technically.** `ret_clearance_certificate` and `ret_clearance_check` (section 4.3 and 4.4); one read-only query per included category (no data changes to those modules); new `ret.clear` permission (T2-P5); the certificate print. Excluded categories need no query.

**Authority decision:** categories as ticked above   Signatory: ____________________   Second signatory: ☐ No ☐ Yes: ______   Revocable: ☐ Yes ☐ No
Authority name / designation: ____________________ Reference no.: ____________ Date: ____________

---

### D7. Return reasons

**Existing behaviour.** A return has no reason code; `Remarks` is free text on the document. Lookup lists exist and are administrator-managed in `adm_lookup_list` / `adm_lookup_value` (for example `RETURN_CONDITION`), so a reason list needs no schema change.

**Decisions.**
- D7a. Is the list closed to the six reasons: Posting out, Leave beyond authorised limit, Discharge, Replacement, Role change, Order recalled? ☐ Closed ☐ Open
- D7b. If open, who may add a reason? ____________________
- D7c. Does any reason need extra authority or a reference (for example the posting order)? List: ____________________
- D7d. Does "Replacement" link to a new issue, or is it only recorded as a reason? (A link would touch W1 and needs its own approval.)

**Recommended technical approach.** Seed the six as a lookup list, extendable only if D7a is "Open"; store the reason on the request; make the reference mandatory only for the reasons D7c names. No hard-coded list in code.

**What changes technically.** Lookup values plus a reason column and a reference rule on the request. D7d "link" would touch W1 (separate approval).

**Authority decision:** D7a ☐ Closed ☐ Open  D7b ____________  D7c ____________  D7d ____________
Authority name / designation: ____________________ Reference no.: ____________ Date: ____________

---

### D8. Three-copy return voucher

**Existing behaviour.** No single-voucher print for a return exists. Existing prints are registers (`VOUCHER_REGISTER`, `ASSIGNMENT_REGISTER`) and the document prints for W1 and W2 (`PermanentIssueDocuments`, `DutyDocuments`). No existing print numbers copies or defines recipients. Acknowledgement is recorded digitally (who and when); there is no signature capture, and the soldier has no login or screen.

**Decisions.**
- Copy 1 recipient: ____________________  Copy 2 recipient: ____________________  Copy 3 recipient: ____________________
- Signatures: ☐ Physical signature on paper ☐ Digital acknowledgement in the system ☐ Both (state which is the legal record)
- Whether each copy is labelled by recipient, and whether a reprint is allowed and logged.

**Recommended technical approach.** One return-voucher document rendered three times with "Copy n of 3 — recipient" on each, using the existing document-print pattern. The digital acknowledgements stay the system record; blank signature lines are printed if the authority wants a paper trail. The system will not claim a physical signature exists. Physical-printer behaviour is not covered by any current test and would be tested separately.

**What changes technically.** A print template and, if copies must be tracked, a print-count field. No stock or posting change.

**Authority decision:** (recipients and signature rule above)
Authority name / designation: ____________________ Reference no.: ____________ Date: ____________

---

### D9. Kote acknowledgement authority

**Question.** Who is authorised to record the Kote acknowledgement to the soldier after physical receipt (step 6)? The brief says "Kote acknowledges to soldier" but names no role.

**Two different acknowledgements.**

| | Soldier acknowledgement | Kote acknowledgement |
|---|---|---|
| Meaning | The soldier confirms what they handed back | The Kote confirms to the soldier what it received, and gives the soldier that assurance |
| Direction | Soldier to Kote | Kote to soldier |
| Exists today | **Yes.** `DocumentService.AcknowledgeAsync` is required before a `RETURN` is submitted. It is recorded by the user who made the draft (`DemandMakerAsync`), names the soldier, and refuses anyone but the person the items were issued to (`trx.acknowledge.wrong_person`). Stored in `trx_document_acknowledgement` (who, which person, when) | **No.** Nothing records a Kote-side acknowledgement on any document |
| Audit today | Stored row plus `aud_entry` | Would need the same |

**Existing roles and permissions (VERIFIED, section 8A).** Seeded Kote-side profiles: Kote NCO (`KOTE_NCO`), Kote JCO (`KOTE_JCO`), Armourer, Quartermaster, Kote CO (`KOTE_CO`). There is **no permission** for a Kote acknowledgement of a return. The nearest existing permissions belong to other workflows and are not reused: `hnd.acknowledge` (W1: "the soldier's acknowledgement of custody at the counter", held by `KOTE_NCO`), `hnd.witness` (W1 Havildar witness), `duty.acknowledge` (W2 Havildar).

**What the authority must decide.**
- D9a. Which role records the Kote acknowledgement: ☐ the receiving person (Kote NCO) ☐ the verifier (Kote JCO) ☐ a different named Kote person ☐ the Quartermaster ☐ other: ____________
- D9b. Must it be a different person from the one who received the item, or is the receiver allowed? (This is the maker-checker question for this step.)
- D9c. Must it be a different person from the KJ who verified?
- D9d. Is a separate witness required (for example the Company Havildar)? If yes, who, and is the witness recorded in the system?
- D9e. Is the acknowledgement recorded on the voucher at the counter in the soldier's presence, or may it be recorded later?

**Audit requirements that apply to any choice (not options).** Record the acknowledging user, the soldier it was given to, the voucher, the time, and the witness if D9d requires one; keep it append-only through `aud_entry`; refuse it before the voucher is VERIFIED (the sequence in the brief); refuse a second acknowledgement of the same voucher.

**Technical approach (not a role choice).** A narrow `ret.acknowledge` permission (T2-P1) granted only to the role the authority names, with the maker-checker rules from D9b and D9c enforced in the service and by a database check. Nothing is assumed until D9 is recorded. This decision **blocks P1 step 6**.

**Authority decision:** D9a ____________  D9b ____________  D9c ____________  D9d ____________  D9e ____________
Authority name / designation: ____________________ Reference no.: ____________ Date: ____________

---

## 3. Technical impact matrix

"Required" means W3 cannot be built as specified without it. "Optional" is a choice the authority may make that adds or removes work. Names marked in section 8 as REQUIRES CODE VERIFICATION are repeated here with the same caveat.

| Decision | Existing code affected | Possible schema impact | Permission impact | Workflow impact |
|---|---|---|---|---|
| **D1** | `SystemSeeder.PortalProfiles` (`COY_NCO`, `SUBUNIT_HAVILDAR`) | None (required: seed one permission) | **Required:** `ret.raise` to the named profile(s); explicit authorisation | Who can start step 1 |
| **D2** | `DocumentService.CheckControlledAsync`, the `TRX.RETURN` approval rule and `ApprovalService` (rule steps: verify in code), notification code (verify in code) | None for the choice; a configuration key only for an authorised controlled-item exception (optional) | **Required:** `ret.verify` for Kote JCO. **Not** `apr.decide` as a substitute. KN≠KJ in service and database | Whether independent approval stays, and how CC is informed. Default: approval kept |
| **D3** | W3-CS: `FillReturnLineAsync`, `AssignmentService.CreateReturnAsync`. **W1-X / W1-BF (separate scope):** `IssueHandoverService`, `PermanentIssueService` | W3-CS: none. W1-X/BF: optional `ret_item_component`, component data, back-fill | None | Option A is inside W3. B/C needs D3-W1 and D3-BF approvals first |
| **D4** | `HoldingPresences`, `inv_holding` presence CHECK, `PostingEngine`, `DutyDrawGuard`, `MaintenanceService`, availability queries | A: migration on the presence CHECK (verified to exist). B: none for state; assessment fields on `ret_return_line` | **Required:** `ret.assess` (Armourer) | Whether damaged returns are automatically unavailable |
| **D5** | `Assignment` / `PermanentIssueReturnHandler` (unchanged), reconciliation module, `DutyService.OpenDiscrepancyAsync` pattern | **Required:** UNRETURNED fields on `ret_return_line`; optional setting | **Required:** `ret.recover` | Special case A; W7 link; CO notice |
| **D6** | W1 permanent-issue records (`PermanentIssueService`, `PermanentIssueData`), `dmd_duty_issue_line` (W2), ammunition, private arms, handover modules (read only; code to verify per category), `ReportBuilder` | **Required:** `ret_clearance_certificate` and `ret_clearance_check` | **Required:** `ret.clear` | Step 8, special case E, certificate print |
| **D7** | Lookup lists (`adm_lookup_list`, `adm_lookup_value`), request entity | None (lookup values); reason columns on the request | None | What step 1 offers |
| **D9** | `DocumentService.AcknowledgeAsync` pattern (soldier side), `trx_document_acknowledgement` | Acknowledgement columns on `ret_return_request` (or a child row if a witness is recorded); conditional on D9 | **Required:** `ret.acknowledge` for the role D9a names | Step 6; blocks P1 step 6 |
| **D8** | Document print pattern (`PermanentIssueDocuments`, `DutyDocuments`), `ReportBuilder` | Optional: print-count field | None | Print only |

Required whatever is decided, and phase by phase: P1 needs `ret_return_request`, `ret_return_line`, the W3 service on top of the standard `RETURN` document, KJ verification with KN≠KJ, the QM account step, audit through `AuditInterceptor`, and W3 tests. Assessment (P2), UNRETURNED/W7 (P3) and clearance (P5) add their own tables or columns only in their own approved packages (section 6D). `PostingEngine` movement logic for the plain return is not changed. W2 (`DutyService`, `DUTY_IN`, day-close) is not touched.

---

## 4. Proposed database design

**PROPOSED — NOT APPROVED. No migration or table exists.** Section 4 is a conceptual proposal. It cannot be approved as T1. Technical approval is given per phase, on the final schema packages defined in sections 6A and 6D, each produced only after the decisions that phase depends on are recorded. Conventions follow the existing schema: snake_case, guid ids, UTC timestamps, `row_version`, CHECK constraints, foreign keys pointing downward only (these conventions come from `CLAUDE.md` and the earlier audits; only the table names and the presence CHECK were re-checked against code in this review, see section 8).

### 4.1 `ret_return_request`
- **Purpose:** the HAV's request `RET-yyyy-nnnn` and the voucher stage data for one soldier's return.
- **Key fields:** `id`, `return_number`, `unit_id`, `person_id`, `reason_code`, `reason_reference`, `status_code`, requested/presented/received/verified/acknowledged/accounted users and times, soldier and Kote acknowledgement, `return_document_id`, `cc_informed_at`, `remarks`, `row_version`.
- **Relationships:** `person_id` → `per_person`; `return_document_id` → `trx_document` (nullable until a voucher exists).
- **Constraints (to be finalised):** unique `return_number`; CHECK `verified_by_user_id <> received_by_user_id`.

### 4.2 `ret_return_line`
- **Purpose:** one expected item per request line, with what was actually received, the assessment and the exception outcome.
- **Key fields:** `request_id`, `issue_line_id`, item type, serial or lot, expected and received quantity, `received_serial_number` as presented, `line_status_code` (EXPECTED, RECEIVED, MISSING, WRONG_SERIAL, DAMAGED, UNRETURNED), assessment fields (D4 rule 1: status, assessor, time, condition, tag, cause), `discrepancy_id`, `defect_id`, recovery fields (D5).
- **Relationships:** `request_id` → `ret_return_request`; `issue_line_id` → `trx_document_line`; `discrepancy_id` → `rec_discrepancy`; `defect_id` → `mnt_defect`.
- **Constraints (to be finalised):** unique (`request_id`, `issue_line_id`); one open return per issue line; `received_quantity <= expected_quantity`; a wrong-serial attempt is kept as a status and note, never deleted.
- **Assessment history:** if reassessment must keep every earlier record (D4 rule 1), the assessment moves to its own child table instead of columns; this is a T1 detail.

### 4.3 `ret_clearance_certificate`
- **Purpose:** the certificate header.
- **Key fields:** `id`, `certificate_number`, `person_id`, `unit_id`, `issued_by_user_id`, `issued_at`, `status_code` (ISSUED, REVOKED), revocation fields, `scope_decision_reference` (the D6 reference the scope came from).
- **Constraints (to be finalised):** issuance only through the service after all included checks PASSED; no "outstanding" count stored as a claim without the check rows below.

### 4.4 `ret_clearance_check`
- **Purpose:** the snapshot, one row per category per certificate (D6 rule 6).
- **Key fields:** `certificate_id`, `category_code`, `included` (bool), `result_code` (PASSED, FAILED, UNAVAILABLE, EXCLUDED), `outstanding_count`, `checked_at`, `checked_by`, `detail`.
- **Constraints (to be finalised):** unique (`certificate_id`, `category_code`); CHECK that an ISSUED certificate has no included row with a result other than PASSED (enforced in the service and, where possible, by database check).

### 4.5 `ret_item_component` (OPTIONAL, outside every T1 package unless defined)
- **Purpose:** defines which accessories belong to which item type, and records component receipt.
- **Scope:** belongs to W1-X / W1-BF (D3); not part of W3 approval.

### 4.6 What the design deliberately does not add
No new stock or ledger table (stock moves only through `PostingEngine` on a `RETURN` document); no change to `asg_assignment`, W1 tables or `dmd_duty_*`; reasons and tags are lookup values; audit uses `aud_entry`. D4 option A additionally needs a migration for the `inv_holding` presence CHECK.

---

## 5. Implementation phases

Scope is as in `W3_PHASE_0_AUDIT.md` section 9. Revision 4 makes each phase wait only for the decisions and technical approvals that its own code needs. A later phase's decision (D4, D5, D6) is **not** a dependency of P1 unless P1 code actually uses it; where P1 touches the same subject it is made safe without that decision (see the fail-closed rule in 6E.1).

| Phase | Scope | Depends on (phases) | Waits for (decisions and technical approvals) | Expected verification |
|---|---|---|---|---|
| **P0** | Decisions recorded; packages prepared per phase; each migration reviewed before any apply | – | the decisions of the phase being started | Register rows complete with evidence |
| **P1** | Return request and voucher stages: request, RET number, reason list, HAV permission, KN receive (reusing `CreateReturnAsync`), KJ verify (KN≠KJ), Kote acknowledgement, QM account step. Lines declared DEFECT_REPORTED are refused at posting until P2 exists (fail closed) | P0 | **D1, D2, D9, T1-P1, T2-P1.** D7 is **soft** (a configurable reason list can be used; D7 must be recorded before release). **Not** D4, D5, D6, T1-P2/P3/P5, T2-P2/P3/P5 | Automated API tests per step, maker-checker, duplicate return, fail-closed damaged line; W1 closure and W2 regression; real WPF test of request→voucher |
| **P2** | Armourer assessment record, serviceability tag, automatic defect/case through `MaintenanceService` | P1 | **D4, T1-P2, T2-P2** | A damaged or awaiting-assessment return never visible as serviceable (6E.1); UI test |
| **P3** | Wrong serial and missing item recorded, UNRETURNED, W7 link, recovery, CO notice | P1 | **D5, T1-P3, T2-P3** | Tests for cases A and B; W7 link and history; UI test |
| **P4 (conditional)** | Connected-store components. **Only if D3 = B or C**, and only after D3-W1 and D3-BF are separately approved and implemented | P1 and the separate W1-X/W1-BF tasks | D3, D3-W1, D3-BF; its own technical packages if required (not defined: see 6D) | Component partial return keeps the balance outstanding; W1 regression |
| **P5** | Outstanding query and clearance: per-category checks, posting-out check, certificate with check snapshot | P1. P2 and P3 **only for** the categories that include assessed lines and UNRETURNED lines. P4 **only if** P4 is required | **D6, T1-P5, T2-P5** (and D5 if UNRETURNED is an included category) | Blocked on any outstanding, failed or unavailable check; issued only when all included pass; stale-result test (6E.2) |
| **P6** | Prints: return voucher ×3; clearance certificate | Voucher: P1. Certificate: P5 | **D8** (voucher), **D6** (certificate). **T1-P6 only if** D8 needs stored print tracking | Print-file verification; physical printer only if hardware exists, reported separately |
| **P7** | WPF screens | the backend phase each screen needs | none beyond that phase | Real WPF test with separate role logins; screenshots |
| **P8** | Full tests, real UI testing, `./build.ps1` with captured exit code, W1/W2 regression | all built phases | none | Matrix in `W3_PHASE_0_AUDIT.md` section 8, with automated, UI, print-file and printer results kept separate |

---

## 6. Approval register

All rows are **PENDING**. Nothing is approved until the authority completes a row with a reference and date. The software team does not mark a row approved on its own. Each T1 or T2 row is approved against one named package version (section 6D), not against a concept.

| ID | Decision / approval | Needed by | Authority decision | Approved by | Reference | Date | Status |
|---|---|---|---|---|---|---|---|
| D1 | Company Havildar identity | P1 | | | | | PENDING |
| D2a | Routine return: independent approval in addition to KJ verification | P1 | | | | | PENDING |
| D2b | Whether the KJ countersignature alone meets Tier A | P1 | | | | | PENDING |
| D2c | Controlled-item safeguard stays mandatory (exception needs decision and standing-order ref) | P1 | | | | | PENDING |
| D2d | How the CC is informed | P1 | | | | | PENDING |
| D9 | Kote acknowledgement authority (D9a–D9e) | P1 | | | | | PENDING |
| D7 | Return reasons | P1 release (soft) | | | | | PENDING |
| D4 | UNDER-ASSESSMENT representation (with the assessment record rules) | P2 | | | | | PENDING |
| D5 | UNRETURNED and recovery authority (D5a–D5f) | P3 | | | | | PENDING |
| D3 | Connected stores: separate lines / serial-linked / mixed | P4 (option A: none) | | | | | PENDING |
| D3-W1 | **Separate approval:** W1 issue-side change for components | P4 | | | | | PENDING (not requested unless D3 = B/C) |
| D3-BF | **Separate approval:** back-fill of existing records | P4 | | | | | PENDING (not requested unless D3 = B/C) |
| D6 | Clearance scope, signatory, eligibility rules (incl. D6g) | P5, P6 | | | | | PENDING |
| D8 | Three-copy voucher recipients and signature rule | P6 | | | | | PENDING |
| T1-P1 | Final schema package for P1 (6D) | P1 | | | | | PENDING (package hash not computed) |
| T2-P1 | Permissions and grants for P1 (6D) | P1 | | | | | PENDING |
| R-A | Release of P1 before P2 assessment exists (6F) | P1 release | | | | | PENDING |
| R-B | Generic RETURN coexistence or open-request guard (6F) | P1 release | | | | | PENDING |
| R-C | Sequence of QM accounting, approval and stock posting (6F) | P1 | | | | | PENDING |
| R-D | Soldier acknowledgement permission: existing `trx.document.create` or `ret.receive` (6F) | P1 (T2-P1 content) | | | | | PENDING |
| R-E | D3 connected-stores Option A confirmation (6F) | P1 release | | | | | PENDING (left open unless the authority confirms) |
| T1-P2 | Final schema package for P2 (6D) | P2 | | | | | PENDING (conditional on D4) |
| T2-P2 | Permission and grant for P2 (6D) | P2 | | | | | PENDING |
| T1-P3 | Final schema package for P3 (6D) | P3 | | | | | PENDING (conditional on D5) |
| T2-P3 | Permission and grants for P3 (6D) | P3 | | | | | PENDING |
| T1-P5 | Final schema package for P5 (6D) | P5 | | | | | PENDING (conditional on D6) |
| T2-P5 | Permission and grant for P5 (6D) | P5 | | | | | PENDING |
| T1-P6 | Schema for print tracking, **only if** D8 requires it (6D) | P6 | | | | | PENDING (not defined; may not be needed) |
| T1-P4 / T2-P4 | Technical packages for connected stores, **only if** D3 = B/C | P4 | | | | | NOT DEFINED (conditional) |

### 6A. T1 — what "schema approval" means (per phase)

A T1 approval is **not** an approval of the table list in section 4 and **not** one approval for all of W3. It is an approval of one **phase-specific final schema package**, produced after the decisions that phase depends on are recorded. For every table or column the package adds, it must contain:

1. Full column list with data type, nullability, default and the lookup list it draws from.
2. Primary key, every foreign key (with the delete/update rule), every unique and CHECK constraint, written out.
3. Every index, with the query it serves and its uniqueness or partial filter.
4. Relationships to existing tables, and a statement of which existing tables and columns are **unchanged** (any change, such as the presence CHECK under D4 option A, is listed and approved as its own package).
5. The migration file, including `Up()` and `Down()`, and the seeded data it adds (lookup values, permissions, profile grants), listed explicitly.
6. A rollback plan: what `Down()` removes and does not remove, the pre-migration backup and the restore procedure.
7. A data-impact and data-loss statement, confirmation that existing issue, return, posting and audit records are not modified, and compatibility with a database at the current migration (including the previously approved W3 packages, if any).
8. Evidence of a rehearsal on a disposable copy, the updated pinned table count, and the W1/W2 regression result.
9. An identifier (migration name and content hash) so the approval refers to exactly one version. A changed package needs a new approval.

Rules that follow from the split:
- **One migration per package, applied in phase order.** A later package is never applied, or approved, as a condition of an earlier one.
- A package contains only what its own phase's code uses. A column or status that only a later phase needs belongs to that phase's package (6D lists the exact scope).
- No migration is applied to any persistent database before the matching T1 row is recorded against that package version.
- The design in 6C is the combined **reference** design. It is not an approval unit.

### 6B. T2 — permission revalidation (approved per phase, see 6D)

No permission is created, seeded or granted by this document. Each row needs explicit authorisation; the startup seeder grants seeded permissions to existing profiles on upgrade (it did for W2), so grants must be recorded here first and **must not be applied automatically**.

**Verification performed (this revision), against `PermissionCatalog` and `SystemSeeder.PortalProfiles`:**
- No existing permission starts with `ret.`; none of the proposed strings collides with an existing one. The catalogue is a list of `(Code, Module, Description)`; a W3 permission needs a module code (existing codes in use include ADM, ORG, PER, IDN, INV, TRX, APR, ASG, MNT, REC, AUD, DMD, TRN, PVT). Whether a new module code such as RET is allowed is a T1/T2 detail: REQUIRES FURTHER VERIFICATION.
- Existing strings are exactly: `inv.stock.view`, `trx.document.create`, `trx.document.post`, `apr.decide`, `rpt.generate`, `asg.manage`, `mnt.record`, `mnt.certify`, `rec.record`, `dmd.raise`, `hnd.prepare`, `hnd.verify`, `hnd.acknowledge`, `hnd.witness`, `hnd.account`, `amm.account`, `duty.raise`, `duty.issue`, `duty.verify`, `duty.acknowledge`. Earlier drafts wrote `demand.raise` and `report.generate`; both were wrong and are corrected.

**Seeded holders today (VERIFIED):**

| Profile | Relevant seeded permissions |
|---|---|
| `COY_NCO` | `inv.stock.view`, `trx.document.create`, `asg.manage`, `dmd.raise`, personnel manage |
| `SUBUNIT_HAVILDAR` | `inv.stock.view`, `dmd.raise`, `hnd.witness`, `duty.raise`, `duty.acknowledge` |
| `KOTE_NCO` | `inv.stock.view`, `trx.document.create`, `asg.manage`, personnel manage, `hnd.prepare`, `hnd.acknowledge`, `duty.issue` |
| `KOTE_JCO` | `apr.decide`, `inv.stock.view`, `rec.record`, `dmd.reserve`, `hnd.verify`, `duty.verify` |
| `ARMOURER` | `inv.stock.view`, `mnt.record`, `mnt.certify`, `trn.record` |
| `QUARTERMASTER` | `apr.decide`, `inv.stock.view`, `trx.document.create`, `trx.document.post`, `asg.manage`, `rec.record`, `rpt.generate`, `hnd.account`, period manage |
| `COY_COMMANDER` | `apr.decide`, `inv.stock.view` |
| `BN_CO`, `KOTE_CO` | `apr.decide`, `inv.stock.view`, `rpt.generate` (`BN_CO` also `rec.board.order`) |
| `SOLDIER` | none |

**Proposed W3 permissions (working names; the authority decides final names and grants). Each belongs to one T2 package: `ret.raise`, `ret.receive`, `ret.verify`, `ret.acknowledge`, `ret.account` to T2-P1; `ret.assess` to T2-P2; `ret.recover` to T2-P3; `ret.clear` to T2-P5.**

| Proposed string | Intended role | Exact operation authorised | Existing permissions that must NOT be reused or widened | Least-privilege recommendation |
|---|---|---|---|---|
| `ret.raise` | Company Havildar profile per D1 | Create, correct, submit and cancel a return request for a soldier in the user's own unit, with a reason. No receiving, verifying, assessing or accounting | `asg.manage` (also creates issues and returns), `trx.document.create`, `dmd.raise` (demands) | Grant only to the profile D1 names; scope to the user's unit |
| `ret.receive` | Kote NCO | Record presentation; receive the item; compare serials against the issue record; create the return voucher draft. Refused on a voucher the same user verifies | `asg.manage`, `trx.document.create` (generic), `duty.issue` (W2) | Narrow permission. Reusing `asg.manage` + `trx.document.create` (already held by `KOTE_NCO`) would work technically but keeps the broad rights; **not recommended** |
| `ret.assess` | Armourer | Record a condition assessment and tag on a returned line. Creating a defect or case still needs `mnt.record` through `MaintenanceService` | `mnt.certify` (certifies maintenance outcomes), `mnt.record` as a stand-in for the assessment itself | Separate permission, so assessment does not imply rights over maintenance cases |
| `ret.verify` | Kote JCO | Verify and countersign a return voucher; refused if the user received or raised it. Does **not** satisfy the independent approval (D2) | `apr.decide` (generic approval), `duty.verify` (W2), `hnd.verify` (W1) | Separate permission; KN≠KJ enforced in the service and by a database check |
| `ret.acknowledge` | **The role named in D9a** | Record the Kote acknowledgement on a verified voucher, with the witness if D9d requires one | `hnd.acknowledge` (W1; held by `KOTE_NCO`), `hnd.witness`, `duty.acknowledge` | Not granted to anyone until D9 is recorded |
| `ret.account` | Quartermaster | Record the primary account entry for a return | **`trx.document.post`** (must not be granted to any W3 role beyond where it already exists), `hnd.account` (W1), `amm.account` | Separate permission; does not widen posting rights |
| `ret.recover` | Company Commander, and any role D5a names | Declare an item UNRETURNED and initiate recovery with the required reference | `rec.record`, `apr.decide` | Separate permission; no stock effect |
| `ret.clear` | Signatory named under D6 | Issue (and, if allowed, revoke) a clearance certificate; refused while any included check is not PASSED | `rpt.generate`, `apr.decide` | Separate permission |

Further rules:
- None of these is added to `SOLDIER` or to any role the authority has not named.
- "CC informed" and "CO informed" (D2d, D5d) are notifications, which the existing mechanism sends to role holders in a unit (section 8A item 2) and need no new operation permission.
- Maker-checker (KN≠KJ, independent approver ≠ both, and D9b/D9c) is enforced in the backend and by database CHECKs, not by hidden buttons.
- Approval of T2 grants nothing to a role the authority has not named.
- Status: **VERIFIED** for the existing strings and seeded grants; the new `ret.*` rows are **PROPOSED, PENDING**.

### 6C. Combined conditional reference design — NOT AN APPROVAL UNIT, NOT APPROVED

**Design only. No migration has been created or applied.** This section is the combined reference design. It is split into approvable packages in 6D, where each table, column and status is assigned to the phase whose code needs it. Hashes are placeholders: `T1-PACKAGE-HASH: PENDING` for every package, to be computed over that package's migration file and model snapshot. Parts that depend on a pending decision are marked **[COND: Dn]**; if the decision removes the feature, that part is dropped.

**Conventions (VERIFIED from `SchemaConventions` and `DutyConfigurations`):** guid primary key stored as text via `HasGuidPrimaryKey`; text via `HasTextColumn`; UTC timestamps via `HasUtcTimestampColumn`; booleans via `HasBooleanColumn`; `HasRowVersion`; code lists by `HasCodeCheck`; free CHECKs by `HasCheck`; foreign keys by `HasRestrictedReference` (restrict on delete); index names `ix_<table>_<cols>` and `ux_<table>_<cols>`. Types below are logical: guid = text, ts = UTC timestamp text, int = integer.

**Table 1: `ret_return_request`**

| Column | Type | Null | Notes |
|---|---|---|---|
| id | guid | no | PK |
| return_number | text | no | `RET-yyyy-nnnn`; UNIQUE `ux_ret_return_request_return_number`; number series via the record-number service (REQUIRES FURTHER VERIFICATION) |
| unit_id | guid | no | FK → organisation unit |
| person_id | guid | no | FK → `per_person` |
| assignment_id | guid | yes | FK → `asg_assignment` |
| reason_code | text | no | lookup **[COND: D7]** |
| reason_reference | text | yes | mandatory per reason **[COND: D7c]** |
| status_code | text | no | CHECK list: REQUESTED, PRESENTED, RECEIVED, ASSESSED, VERIFIED, ACKNOWLEDGED, ACCOUNTED, CLOSED, CANCELLED, UNRETURNED (final list depends on D4, D5, D9) |
| requested_by_user_id, requested_at | guid, ts | no | FK → user |
| presented_at | ts | yes | step 2 |
| received_by_user_id, received_at | guid, ts | yes | step 3 |
| verified_by_user_id, verified_at | guid, ts | yes | step 5 **[COND: D2]** |
| soldier_acknowledgement_id, soldier_acknowledged_at | guid, ts | yes | links to the existing `trx_document_acknowledgement` row |
| kote_acknowledged_by_user_id, kote_acknowledged_at | guid, ts | yes | **[COND: D9]**; witness columns only if D9d requires |
| accounted_by_user_id, accounted_at | guid, ts | yes | step 7 |
| return_document_id | guid | yes | FK → `trx_document` (the standard `RETURN`) |
| cc_informed_at | ts | yes | **[COND: D2d]** |
| remarks, cancel_reason | text | yes | |
| row_version | int | no | concurrency token |

CHECKs: status list; `verified_by_user_id IS NULL OR verified_by_user_id <> received_by_user_id` (KN≠KJ); `kote_acknowledged_at IS NULL OR verified_at IS NOT NULL`; D9b/D9c CHECKs **[COND: D9]**. Indexes: `ix_ret_return_request_unit_id_status_code`, `ix_ret_return_request_person_id`; an open-request uniqueness rule per assignment, to be finalised.

**Table 2: `ret_return_line`**

| Column | Type | Null | Notes |
|---|---|---|---|
| id | guid | no | PK |
| request_id | guid | no | FK → `ret_return_request` |
| issue_line_id | guid | no | FK → `trx_document_line` (the original issue line) |
| item_type_id | guid | no | FK → item type |
| serialized_item_id / lot_id | guid | yes | exactly one set; CHECK |
| expected_quantity, received_quantity | int | no | CHECK `received_quantity <= expected_quantity` |
| received_serial_number | text | yes | as presented, kept even when wrong |
| line_status_code | text | no | CHECK: EXPECTED, RECEIVED, MISSING, WRONG_SERIAL, DAMAGED, UNRETURNED |
| condition_code | text | yes | existing lookup `RETURN_CONDITION` |
| discrepancy_id | guid | yes | FK → `rec_discrepancy` **[COND: D5]** |
| defect_id | guid | yes | FK → `mnt_defect` **[COND: D4]** |
| unreturned reason type, reference, declared by, declared at | text, text, guid, ts | yes | **[COND: D5]** |
| row_version | int | no | |

Constraints and indexes: UNIQUE (`request_id`, `issue_line_id`); a partial unique index on `issue_line_id` where the request is open, so one issue line has at most one open return; `ix_ret_return_line_request_id`. A wrong-serial attempt is kept as a status and note and never deleted.

**Table 3: `ret_return_assessment` [COND: D4]** — append-only history, one row per assessment of a returned line.

| Column | Type | Null | Notes |
|---|---|---|---|
| id | guid | no | PK |
| return_line_id | guid | no | FK → `ret_return_line` |
| assessment_status_code | text | no | CHECK: AWAITING_ASSESSMENT, ASSESSED_SERVICEABLE, ASSESSED_DEFECTIVE |
| assessed_by_user_id, assessed_at | guid, ts | yes (null while awaiting) | FK → user |
| condition_code, serviceability_tag, damage_cause | text | yes | cause preserved for responsibility determination |
| defect_id | guid | yes | FK → `mnt_defect` |
| created_at | ts | no | |

Immutability: BEFORE UPDATE and BEFORE DELETE triggers raise an error, in a separate `SchemaObjects` migration part following the existing pattern (VERIFIED for `trx_ledger_entry`: `trg_trx_ledger_entry_no_update` and `_no_delete`). A reassessment adds a row. Index `ix_ret_return_assessment_return_line_id_created_at`.

**Table 4: `ret_clearance_certificate` [COND: D6]**

| Column | Type | Null | Notes |
|---|---|---|---|
| id | guid | no | PK |
| certificate_number | text | no | UNIQUE |
| person_id | guid | no | FK → `per_person` |
| unit_id | guid | no | FK |
| request_id | guid | yes | FK → `ret_return_request` |
| scope_decision_reference | text | no | the D6 authority reference the scope came from |
| issued_by_user_id, issued_at | guid, ts | no | |
| status_code | text | no | CHECK: ISSUED, REVOKED |
| revoked_by_user_id, revoked_at, revocation_reason | guid, ts, text | yes | only if D6 allows revocation; CHECK that all three are set together |
| row_version | int | no | |

After issue only the revocation columns and `row_version` may change (trigger or service rule, to be finalised).

**Table 5: `ret_clearance_check` [COND: D6]** — append-only snapshot, one row per category per certificate.

| Column | Type | Null | Notes |
|---|---|---|---|
| id | guid | no | PK |
| certificate_id | guid | no | FK → `ret_clearance_certificate` |
| category_code | text | no | CHECK against the categories the authority approved |
| included | boolean | no | |
| result_code | text | no | CHECK: PASSED, FAILED, UNAVAILABLE, EXCLUDED |
| outstanding_count | int | no | CHECK `>= 0` |
| checked_at | ts | no | |
| checked_by_user_id | guid | no | |
| detail | text | yes | what was checked and what is outstanding |

Constraints: UNIQUE (`certificate_id`, `category_code`); `included = 0` if and only if `result_code = 'EXCLUDED'`; an ISSUED certificate may not have an included row with a result other than PASSED (service rule plus trigger where possible). Immutable by BEFORE UPDATE/DELETE triggers.

**Relationships:** `ret_return_request` 1—n `ret_return_line` 1—n `ret_return_assessment`; `ret_clearance_certificate` 1—n `ret_clearance_check`; references go downward to `per_person`, units, users, `trx_document`, `trx_document_line`, `asg_assignment`, `rec_discrepancy`, `mnt_defect`. No existing table gains a column or constraint. (D4 option A would change the presence CHECK on `inv_holding`; excluded here and needing its own approval.)

**Audit and immutability.** `AuditInterceptor` audits every entity except `LedgerEntry`, `Holding`, `AuditEntry`, `SecurityEvent`, `GeneratedReport`, `GeneratedReportContent` (VERIFIED, `AuditInterceptor.cs:34`), so all `ret_*` tables are audited with before/after values by default. Append-only tables use triggers as above.

**Migration `Up()` design (per package).** One migration per approved package, created with the project's `dotnet ef migrations add` convention: `CreateTable` for the approved tables in dependency order (request, line, assessment, certificate, check), their indexes and CHECKs, and the triggers in a `SchemaObjects` part. Lookup values, permissions, settings and profile grants come from the startup seeder, not the migration (as W2 did), and only for rows recorded as approved in T2.

**Migration `Down()` design.** Drop in reverse dependency order: `ret_clearance_check`, `ret_clearance_certificate`, `ret_return_assessment`, `ret_return_line`, `ret_return_request`. `Down()` does **not** remove seeded permissions, lookup values or settings (the W2 migration behaves the same). Nobody should rely on `Down()` as a complete undo.

**Rollback and backup plan.**
1. Stop the application and take a consistent copy of the database with the SQLite backup API (not a raw copy of an open file); record its size and hash.
2. Apply the migration only after the matching T1 package is recorded against the package hash.
3. If anything fails, restore the backup copy over the database file. Restoring the pre-migration backup is the real rollback; `Down()` is for a development database.
4. Rows created by the startup seeder are removed by restoring the backup, not by `Down()`.

**Data-impact analysis (design intent, to be re-confirmed in the package).** The new tables are empty. No existing row, table, column, index or constraint changes. Existing issues, returns, postings, assignments, W1 and W2 records and audit history are untouched, and the `RETURN` posting logic in `PostingEngine` is not modified. The pinned table count in `MigrationTests` (88, VERIFIED at `tests/Inventory.IntegrationTests/Persistence/MigrationTests.cs:32`) rises with each approved package (see 6D), up to 93 if all five tables are approved.

**Disposable-database rehearsal procedure (only after the matching T1 package is approved; never against ports 5080 or 5081):**
1. Make a backup copy of a database at the current migration.
2. Start a separate API instance on another port against the copy with automatic migration enabled.
3. Check `PRAGMA integrity_check` and `PRAGMA foreign_key_check`; list tables and indexes and compare them to the package.
4. Record row counts of every existing table before and after; they must be equal.
5. Run the full `./build.ps1` test suite on a source copy with the updated pinned table count, including W1 and W2 regression, and capture the exit code.
6. Exercise `Down()` on a second copy; confirm the new tables are gone and old data unchanged.
7. Restore the backup over a third copy to prove the restore procedure.
8. Record every result in the package.

**Status:** reference design drafted, conditional, **PENDING**. Approval happens per package in 6D.

---

### 6D. Phase-specific approval packages

Every package below is **PENDING**. "Hash" is a placeholder until the package is finalised; "Tests / rollback evidence" is what must exist before the row can be approved, none of which has been produced. Tables or columns not listed in a package are not in that migration.

**T1-P1 — core return request and voucher stages (needs D1, D2, D9; D7 soft)**
- **Revision 5 correction (supersedes the revision 4 text of this package).** Verified in code (`W3_P1_TECHNICAL_READINESS.md` sections 1 and 2.1): `AssignmentService.CreateReturnAsync` works per assignment; a soldier normally holds several W1 assignments; ammunition must be on its own RETURN document; and soldier acknowledgement is stored per document in `trx_document_acknowledgement`. Therefore one request can need **several** RETURN documents.
- **Exact schema scope:** new tables `ret_return_request` and `ret_return_line` (nothing else). Types are SQLite types: guid, text and UTC timestamps are TEXT; quantities, `row_version` INTEGER.
  - **`ret_return_request` columns:** `id` (PK); `return_number` (unique, `RET-yyyy-nnnn`); `unit_id` (FK `org_unit`); `person_id` (FK `per_person`); `reason_value_id` (FK `adm_lookup_value`, list per D7 **[D7 soft]**); `reason_reference` (nullable); `status_code` (default REQUESTED; CHECK: REQUESTED, PRESENTED, RECEIVED, VERIFIED, ACKNOWLEDGED, ACCOUNTED, CLOSED, CANCELLED); `requested_by_user_id`/`requested_at`; `presented_at`; `received_by_user_id`/`received_at`; `verified_by_user_id`/`verified_at`; `soldier_acknowledged_at` (summary only, set when every RETURN document of the request is acknowledged); Kote acknowledgement columns `kote_acknowledged_by_user_id`/`kote_acknowledged_at` **[COND: D9]** (witness columns only if D9d requires); `accounted_by_user_id`/`accounted_at`; `cc_informed_at` **[COND: D2d]**; `closed_at`; `remarks`; `cancel_reason`; `row_version`. All `*_by_user_id` are FKs to `idn_user` (restrict).
  - **Removed from the request (not in P1):** `assignment_id` (derivable from the issue line's document; a request may span assignments), `return_document_id` (moved to the line), `soldier_acknowledgement_id` (the per-document record in `trx_document_acknowledgement` is the evidence; the request keeps only the summary time).
  - **`ret_return_line` columns:** `id` (PK); `request_id` (FK `ret_return_request`); `issue_line_id` (FK `trx_document_line`, the original issue line); `item_type_id` (FK `inv_item_type`); `serialized_item_id` (FK `inv_serialized_item`, nullable); `lot_id` (FK `inv_lot`, nullable); `expected_quantity` (INTEGER); `received_quantity` (INTEGER, default 0); `received_serial_number` (nullable); `line_status_code` (default EXPECTED; CHECK: **EXPECTED, RECEIVED, POSTED, CANCELLED** only); `condition_value_id` (FK `adm_lookup_value`, list `RETURN_CONDITION`, nullable until receipt/verification); **`return_document_id`** (FK `trx_document`, nullable until the RETURN draft exists); **`return_document_line_id`** (FK `trx_document_line`, nullable); `row_version`. Each line therefore points independently at its own RETURN document and document line; several lines of one request may point at different documents.
  - **Line status meaning (P1 only):** EXPECTED = awaiting presentation; RECEIVED = received and serial compared at the Kote, not yet posted; POSTED = its RETURN document is posted; CANCELLED = released without return through W3 (request cancelled, RETURN document rejected or cancelled, or the item was returned through the generic path first). No other status exists in P1.
  - **CHECK constraints:** request status list; line status list; `expected_quantity > 0`; `received_quantity >= 0 AND received_quantity <= expected_quantity`; `serialized_item_id IS NULL OR lot_id IS NULL`; line `POSTED` requires `return_document_id` and `return_document_line_id` NOT NULL; request `CANCELLED` requires `cancel_reason`; user/time columns are set together (received, verified, Kote acknowledgement, accounted); **KN≠KJ:** `verified_by_user_id IS NULL OR received_by_user_id IS NULL OR verified_by_user_id <> received_by_user_id`; sequence: `verified_at` requires `received_at`, `kote_acknowledged_at` requires `verified_at`, `accounted_at` requires both acknowledgements **[COND: D9]**; D9b/D9c separation checks **[COND: D9]** only as the authority decides.
  - **Keys and indexes:** unique `return_number`; unique (`request_id`, `issue_line_id`); **partial unique** `issue_line_id` WHERE `line_status_code IN ('EXPECTED','RECEIVED')` (one open W3 line per issue line; a POSTED or CANCELLED line does not block a later request); indexes on request (`unit_id`, `status_code`), request (`person_id`, `status_code`), line `request_id`, line `return_document_id`. Foreign keys are all restrict; no cascade delete. No triggers in P1.
  - **Concurrency:** `row_version` on both tables; state changes happen in one write transaction; the stock movement itself stays in `PostingEngine` (single transaction, outstanding-quantity check), so two postings of the same issue line cannot both succeed; the partial unique index stops two open W3 lines for one issue line. A W3 line whose item was returned through the generic path first is moved to CANCELLED by the W3 posted/rejected/cancelled handler (design in technical readiness 4.6, 4.8). **Behaviour of `BEGIN IMMEDIATE` under concurrent writers is a code comment only; a concurrency test is required before release.**
  - Constraints summary kept for reference: KN≠KJ CHECK, acknowledgement-after-verification CHECK, quantity CHECKs, unique (`request_id`, `issue_line_id`), one open return per issue line.
- **Not in this package (P2/P3 statuses stay outside P1):** `ASSESSED` and `UNRETURNED` request statuses; `DAMAGED` (P2) and `MISSING`, `WRONG_SERIAL`, `UNRETURNED` (P3) line statuses; `defect_id`, `discrepancy_id` and all recovery columns; `ret_return_assessment`; any certificate table. A wrong serial in P1 is refused exactly as the generic return refuses it today (`trx.line.related_item`); recording the attempt is P3.
- **Trade-off the authority should know:** widening a CHECK list later (P2, P3) means rebuilding the table in SQLite. Verified in technical readiness 2.5: earlier migrations (`PortalsDemandsDispatch`, `KotePortalsAndRoles`, `KoteInspectionObservation`) widen CHECKs with `DropCheckConstraint`/`AddCheckConstraint`; P1 tables have no triggers, so widening is the plain route. The alternative is to approve a wider status vocabulary now, unused until later phases; that carries later-phase decisions into P1 and is **not** assumed.
- **Notification:** the CC notice uses an existing type (`GENERAL`) so P1 needs no notification-type migration; a new type would be a separate, explicit item in this package.
- **Migration:** `<migration name: PENDING>`; **Hash:** PENDING. Expected pinned table count 88 → 90.
- **Tests / rollback evidence required:** integration tests per step; KN≠KJ refused in service and by database; acknowledgement before verification refused; duplicate and over-return refused; damaged line refused at posting (6E.1); W1 closure and W2 regression; `./build.ps1` exit code; rehearsal on a disposable copy (row counts of existing tables unchanged, `Down()` on a second copy, restore on a third).
- **Status:** PENDING.

**T2-P1 — permissions for P1**
- **Permissions and operations:** `ret.raise` (create, correct, submit, cancel a request in the user's unit); `ret.receive` (record presentation, receive and compare, create the voucher draft); `ret.verify` (verify and countersign; refused for the receiver; not an approval); `ret.acknowledge` (record the Kote acknowledgement); `ret.account` (record the QM account entry). Exact operation wording is in 6B.
- **Role grants (proposed, each needs the authority's confirmation):** `ret.raise` → the profile D1 names; `ret.receive` → `KOTE_NCO`; `ret.verify` → `KOTE_JCO`; `ret.acknowledge` → the role D9a names (nobody until D9 is recorded); `ret.account` → `QUARTERMASTER`.
- **Must not be reused:** `asg.manage`, `trx.document.create`, `dmd.raise`, `duty.*`, `hnd.*`, `apr.decide`, `trx.document.post`, as listed in 6B.
- **Tests / rollback evidence required:** a backend test for each permission that an account without it is refused; a test that a profile outside the grants has none; the grant list recorded against the migration; rollback is restoring the backup, because `Down()` does not remove seeded permissions.
- **Status:** PENDING.

**T1-P2 — assessment (needs D4)** **[COND: D4]**
- **Exact schema scope:** new table `ret_return_assessment` (append-only, triggers as in 6C); `ret_return_line.defect_id`; line status `DAMAGED` added; request status `ASSESSED` added.
- **If D4 = option A:** the presence CHECK on `inv_holding` and the holdings logic are a **separate** package, `T1-P2A`, not covered by this row.
- **Migration / hash:** PENDING / PENDING. Expected pinned count +1.
- **Tests / rollback evidence required:** assessment rows cannot be updated or deleted; a reassessment adds a row; the 6E.1 tests; defect and case created only under maintenance permissions; table-rebuild rehearsal for the widened CHECK lists; W1/W2 regression.
- **Status:** PENDING.

**T2-P2:** `ret.assess` → `ARMOURER` (proposed). Creating a defect or case still needs `mnt.record`. Must not reuse `mnt.certify` or `mnt.record` as a stand-in. Tests: refused without the permission; assessment does not itself change maintenance cases. **Status:** PENDING.

**T1-P3 — wrong serial, missing, UNRETURNED (needs D5)** **[COND: D5]**
- **Exact schema scope:** `ret_return_line.discrepancy_id`, the UNRETURNED columns (reason type, reference, declared by, declared at); line statuses `MISSING`, `WRONG_SERIAL`, `UNRETURNED` added; request status `UNRETURNED` added. A new notification type only if the authority wants one (separate explicit item).
- **Migration / hash:** PENDING / PENDING. Pinned table count unchanged.
- **Tests / rollback evidence required:** a wrong-serial attempt is stored and never deleted; the W7 discrepancy is opened through the existing service; the original issue record is unchanged; CO notice recorded; table-rebuild rehearsal; W1/W2 regression.
- **Status:** PENDING.

**T2-P3:** `ret.recover` → `COY_COMMANDER` and any role D5a names. Must not reuse `rec.record` or `apr.decide`. Tests: refused without the permission; no stock effect. **Status:** PENDING.

**T1-P5 — clearance (needs D6)** **[COND: D6]**
- **Exact schema scope:** new tables `ret_clearance_certificate` and `ret_clearance_check` (the latter append-only, triggers as in 6C), including the `scope_decision_reference` column and, if D6 allows revocation, the revocation columns.
- **Migration / hash:** PENDING / PENDING. Expected pinned count +2.
- **Tests / rollback evidence required:** issuance refused when any included check is FAILED or UNAVAILABLE; excluded categories stored as EXCLUDED and printed as not checked; the stale-result test from 6E.2 (two concurrent operations); check rows immutable; W1/W2 regression.
- **Status:** PENDING.

**T2-P5:** `ret.clear` → the signatory D6 names. Must not reuse `rpt.generate` or `apr.decide`. Tests: refused without the permission; refused while any included check is not PASSED. **Status:** PENDING.

**T1-P6 — print tracking, only if D8 requires it** **[COND: D8]**
- Not designed. If D8 asks for numbered copies or a reprint log, the scope will be a print-count column or small log table, defined only after D8. If D8 needs no stored tracking, there is **no T1-P6**. A voucher print needs no T2 package if it uses an existing view permission (REQUIRES FURTHER VERIFICATION of which).
- **Status:** NOT DEFINED.

**P4 packages:** `ret_item_component` and the W1 issue-side and back-fill changes belong to W1-X/W1-BF and are outside every package above. They are defined only if D3 = B/C.

### 6E. Additional technical checks

**6E.1 — D4: a damaged or awaiting-assessment item must never appear serviceable, even briefly.**

*What the code does (VERIFIED, `PostingEngine.PostAsync` and `EfUnitOfWork.ExecuteInTransactionAsync`):* a posting runs inside one write transaction. In order, it writes the ledger entries, updates the holdings (the item becomes unassigned, IN_STORE), marks the document POSTED, **then calls every `IDocumentEventHandler.OnPostedAsync`**, then saves once more, then commits. Any exception rolls the whole transaction back and clears the change tracker. A nested `ExecuteInTransactionAsync` joins the open transaction. The source comment says the transaction starts with `BEGIN IMMEDIATE`, so the write lock is taken before any read (stated in the code comment; not independently tested in this review). The database runs in WAL mode with a 5-second busy timeout (`SqlitePragmaInterceptor`). W2 already uses this hook: `DutyDocumentHandler.OnPostedAsync` sets `UNSERVICEABLE` for a defect-reported duty return (`DutyHandlers.cs:93`).

*Where the exposure would be:* the generic return posting does not touch serviceability, so an item that is unassigned and IN_STORE is issuable if its serviceability is still SERVICEABLE.

*Design (applies to every D4 option):*
1. **Before posting, nothing is exposed.** The item stays assigned to the soldier until the posting commits, so no issue path can draw it.
2. **At posting, in the same transaction.** A W3 handler on `OnPostedAsync` sets a non-issuable serviceability code for every line whose condition is DEFECT_REPORTED or whose latest assessment is not ASSESSED_SERVICEABLE (where an assessment applies). Because the holding change and this write are one commit, no other transaction can read the item as unassigned and SERVICEABLE.
3. **Fail closed.** If the handler throws, or if the non-issuable write path does not exist yet (D4 undecided), the whole posting rolls back: the document stays APPROVED, no ledger entry is written, the item stays with the soldier. P1 therefore refuses to send a voucher for posting while any line is DEFECT_REPORTED, with a message, until P2 exists. P1 needs no D4 decision for this.
4. **Restoring serviceability is separate and safe in the failing direction.** Only a recorded ASSESSED_SERVICEABLE by a holder of `ret.assess`, or maintenance clearance, sets SERVICEABLE again, in its own transaction; if it fails the item simply stays non-issuable.
5. **D4 option A** (a new holding state) is written in the same transaction by `PostingEngine`, so the same reasoning applies.

*Residual risks the authority should know:*
- Damage that nobody declared or saw cannot be detected by software. Until P2 exists, an undeclared-damage return behaves exactly as the generic return does today. Releasing P1 before P2 is therefore a release decision for the authority.
- The existing generic return (`POST /api/assignments/{id}/returns`, "Return equipment") stays available and does not pass through W3, so it can still return a damaged item to serviceable stock as it does now. Whether that path should be restricted for W3-covered items is an open question for the authority; it is not decided here and W1 is not changed.

**6E.2 — D6: certificate issuance must not use stale results.**

*What the code gives (same VERIFIED facts):* `ExecuteInTransactionAsync` opens a write transaction (`BEGIN IMMEDIATE` per the source comment) before work reads anything, so concurrent writers are serialized; reads inside see the latest committed state; a nested call joins the transaction; a failure rolls back. WAL mode and a 5-second busy timeout apply.

*Design:*
1. Issuance is **one** `ExecuteInTransactionAsync` call. The write lock is held from the first read to the commit, so no assignment, holding, duty line or W3 return can change between the category checks and the certificate insert.
2. Inside that transaction it re-reads the soldier and the approved scope reference, runs **every** included category check through the same database context, writes the certificate and one check row per category, and commits. Results from an earlier screen or report are never reused; a pre-issue view is a labelled preview and issuance recomputes.
3. A category check that cannot run, an exception, or a lock timeout (over 5 seconds) writes nothing; the user sees which category failed and why.
4. The category queries must run in the same transaction. A check built on the report builder's separate scope would not be consistent with it; the per-person queries for ammunition, private arms and handovers do not exist yet (8A items 4–6), so this is a requirement on their design.
5. **Test required before approval:** two concurrent operations (a certificate issuance and a new issue to the same soldier) must end in a consistent state: either the issue commits first and the certificate is blocked or lists it, or the certificate commits first with an as-of time earlier than the issue.

*Residual risk:* after commit, custody can change again. By default the certificate is an **as-of statement** with its issue time printed, and the authority decides under D6g whether anything beyond that is needed.

---

### 6F. Pending decisions R-A to R-E (revision 5)

None is decided here. Engineering advice is not authority approval. Each has the same evidence fields: **Authority name: ______ · Reference/document: ______ · Date: ______ · Status: PENDING.**

**R-A. May P1 release before P2 damage assessment exists?**
- Options: (1) release P1 only together with P2; (2) release P1 alone, accepting the exposure that undeclared damage returns to serviceable stock as the generic return does today, with a mandatory auditable condition declaration; (3) release P1 alone with a per-line "condition checked" attestation by receiver and verifier (wording to come from the authority).
- Consequences: (1) removes the exposure for assessed items, delays P1 use; (2) matches today's behaviour with better accountability, cannot detect undeclared damage; (3) adds a P1 rule and wording that does not exist yet.
- Depends on: D4/P2 timeline (option 1); T1-P1 `condition_value_id` (options 2, 3).
- Approving authority: **the authority that owns the Kote custody policy (to be named by the authority)**.

**R-B. May generic RETURN coexist with W3, or is an open-request guard needed?**
- Options: (A) coexist unchanged; (B) guard: refuse generic submission of a RETURN touching an issue line that has an open W3 line, and refuse a W3-linked draft outside W3; (C) restrict generic returns of W1-issued items; (D) remove `trx.document.create` from Kote roles (found not viable).
- Consequences: A has no W1 change and leaves the bypass open; B changes shared submit code in `DocumentService` (needs code-owner and authority approval, must not change behaviour when no W3 request exists) and does not stop a return with no request; C closes the bypass but changes W1 behaviour, including the W1 scenario 8 path, and needs its own approval; D breaks receipts, transfers and W3.
- Depends on: none for A; code-owner approval for B/C.
- Approving authority: **to be named by the authority** (plus the code owner for B and C).

**R-C. Exact sequence between QM accounting, approval and stock posting.**
- Options: V1 (assuming D2a = Yes): KJ verifies, both acknowledgements, QM account step, submit through `DocumentService.SubmitAsync`, independent approver approves, system posts. V2 (assuming D2a = No): QM account step followed by system posting through a W3 posting path (needs a shared helper, because the controlled-item check would otherwise be duplicated a third time). Another order named by the authority.
- Consequences: V1 reuses the existing flow with no duplication and fails closed if the live rule needs no approval; V2 touches shared code or duplicates logic and, for controlled items, must keep the second-person rule (D2c). The brief does not mention approval in the step list.
- Depends on: D2a, D2c. Whether the QM must differ from receiver/verifier is **not specified** and is part of this decision.
- Approving authority: **to be named by the authority**.

**R-D. Soldier acknowledgement permission.**
- Options: (1) keep the existing `trx.document.create` check inside `DocumentService.AcknowledgeAsync` (held by `KOTE_NCO`), no new permission; (2) require `ret.receive` as an additional W3 check before calling `AcknowledgeAsync`, which still demands `trx.document.create`.
- Consequences: (1) no new permission, anyone with `trx.document.create` could record it on a generic return anyway; (2) W3 acknowledgement is attributable to the W3 receive right, at the cost of a second check. Neither changes the rule that only the issue holder can be the acknowledging person.
- Depends on: T2-P1.
- Approving authority: **to be named by the authority**.

**R-E. D3 connected-stores Option A.**
- Options: confirm Option A (P1 compares serial and separate lines only; no component linkage, no W1 change, no back-fill) or leave D3 pending.
- Consequences: confirming keeps P1 free of D3-W1 and D3-BF; leaving it pending does not block P1 start but the release scope of the step "compare connected stores" is then unclear. Options B/C and their separate approvals remain outside P1.
- Depends on: none.
- Approving authority: **to be named by the authority**.

---

## 7. Which decisions block implementation

Consistent with the phase table in section 5 and the register in section 6 (checked line by line in section 9).

| Item | Blocks | Level |
|---|---|---|
| **D1, D2, D9, R-C, T1-P1, T2-P1** (R-D inside T2-P1) | P1 (D9 specifically P1 step 6) | Hard block (R-C added in revision 5; see 7A) |
| **D7** | Release of P1, not its start | Soft: a configurable reason list can be used while pending |
| **D4, T1-P2, T2-P2** | P2 | Hard block for P2 only; does not block P1 |
| **D5, T1-P3, T2-P3** | P3 | Hard block for P3 only; does not block P1 or P2 |
| **D6, T1-P5, T2-P5** | P5 and the certificate print in P6 | Hard block for those only; does not block P1 to P3 |
| **D8** | The voucher print in P6 | Hard block for the print |
| **T1-P6** | Print tracking only | Only if D8 requires stored tracking; otherwise it does not exist |
| **D3 option A** | Nothing beyond W3-CS (inside P1 and P5) | No separate block |
| **D3 option B/C, D3-W1, D3-BF** | P4 only, and any component comparison in step 3 | Hard block, and separate from W3 approval |

**First phase that can start:** P1, after D1, D2, D9, T1-P1 and T2-P1 are recorded (D7 soft). **P1 does not wait for D4, D5, D6 or any T1/T2 package of a later phase.** D4, D5, D6 and D8 each block only their own phase.

**Open items outside D1–D9 that the authority should see:**
- Releasing P1 before P2 (6E.1 residual risk).
- Whether the generic return page stays usable for W3-covered items (6E.1 residual risk).
- D6g: behaviour of a certificate after later custody changes.

### 7A. Dependency classification (revision 5)

| Class | Items | Effect |
|---|---|---|
| **P1 mandatory approvals** (hard block to start P1) | D1; D2a, D2b, D2c, D2d; D9a–D9e; R-C (sequence); T1-P1 (6D, revision 5 text); T2-P1 (with R-D settled) | P1 cannot start until all are recorded |
| **P1 release decisions** (do not block building, block release to users) | D7 (reasons); R-A (before P2); R-B (generic RETURN); R-E (D3 option A) | P1 may be built but not released until recorded |
| **P2 future** | D4, T1-P2, T2-P2 | Block P2 only |
| **P3 future** | D5, T1-P3, T2-P3 | Block P3 only |
| **P5/P6 future** | D6 (incl. D6g), T1-P5, T2-P5, D8, T1-P6 | Block only their phases |
| **Optional connected-stores** | D3 option B/C, D3-W1, D3-BF, T1-P4/T2-P4 | Block P4 only; not requested under option A |

D4, D5, D6 and D8 do **not** appear in the P1 mandatory or release rows and block nothing in P1. P1 deliberately contains no P2/P3 status, column or table, so none of those decisions can be needed to approve T1-P1. Which of R-A to R-E belongs to "mandatory" versus "release" is itself engineering's classification; the authority may reclassify it.

## 8. Reference verification

"VERIFIED" means found in code in this review or in the audit evidence. "REQUIRES FURTHER VERIFICATION" means not fully confirmed.

| Reference | Status | Basis |
|---|---|---|
| `AssignmentService.CreateReturnAsync`, `POST /api/assignments/{id}/returns`, `ReturnViewModel` | VERIFIED | Audit and code read |
| `PermanentIssueReturnHandler`, event `RETURNED_W3` | VERIFIED | `PermanentIssueHandlers.cs` |
| `DocumentService.FillReturnLineAsync`, `CheckControlledAsync`, `AcknowledgeAsync` | VERIFIED | Code read |
| `PostingEngine` RETURN case | VERIFIED | Code read |
| `HoldingPresences`, `Serviceabilities`, `DiscrepancyTypes`, `DiscrepancyStatuses` | VERIFIED | `InventoryCodes.cs`, `ReconciliationEntities.cs` |
| `inv_holding.presence_code` CHECK from `HoldingPresences.All` | VERIFIED | `HoldingConfiguration.cs` |
| Table names `trx_document`, `trx_document_line`, `trx_document_acknowledgement`, `trx_ledger_entry`, `inv_holding`, `per_person`, `asg_assignment`, `rec_discrepancy`, `mnt_defect`, `mnt_case`, `aud_entry`, `dmd_duty_issue_line`, `adm_lookup_list`, `adm_lookup_value`, `apr_request`, `apr_request_step` | VERIFIED | Persistence configurations |
| All existing permission strings (6B) and seeded profile grants | VERIFIED | `PermissionCatalog.cs`, `SystemSeeder.PortalProfiles` |
| `TRX.RETURN` approval sequence | VERIFIED (seed); the live rule can differ | 8A item 1 |
| Notification infrastructure | VERIFIED | 8A item 2 |
| How serviceability becomes `UNDER_MAINTENANCE` | VERIFIED: only when a case opens | 8A item 3 |
| Ammunition-account queries | VERIFIED at unit/store level; no per-person query | 8A item 4 |
| Private-arms queries | VERIFIED at unit level; no per-person query | 8A item 5 |
| Handover queries | VERIFIED at unit/date level; no per-person query | 8A item 6 |
| `AuditInterceptor` exclusions; `trx_ledger_entry` append-only triggers; `MigrationTests` count of 88 | VERIFIED | Code read |
| Which profile the W1 Havildar screens use | REQUIRES FURTHER VERIFICATION | Not inspected |
| Record-number series for `RET-…` | REQUIRES FURTHER VERIFICATION | `IRecordNumbers` exists; no W3 series defined |
| Whether a new permission module code (e.g. RET) is allowed | REQUIRES FURTHER VERIFICATION | 6B |
| Whether a new notification type needs a migration (CHECK on `idn_notification.notification_type_code`) | REQUIRES FURTHER VERIFICATION | 8A item 2 |
| `PostingEngine.PostAsync` runs the ledger write, holdings update, status change and every `OnPostedAsync` handler in one transaction; failure rolls back | VERIFIED | `PostingEngine.cs:35–78`, `EfUnitOfWork.cs` |
| Transaction starts with `BEGIN IMMEDIATE` | Stated in a source comment; not independently tested | `EfUnitOfWork.cs` doc comment. To be proven by the concurrency test in P8 |
| WAL mode and 5000 ms busy timeout | VERIFIED | `SqlitePragmaInterceptor.cs` |
| How project migrations widen a CHECK list on an existing SQLite table | REQUIRES FURTHER VERIFICATION | Needed by T1-P2/T1-P3 |
| Proposed `ret_*` tables, `ret.*` permissions, W3 statuses | PROPOSED | Do not exist |

### 8A. Remaining code verification (completed in revision 3)

**1. `TRX.RETURN` approval sequence — VERIFIED (seed); the live rule can differ.**
- File: `src/Inventory.Application/Installation/SystemSeeder.cs`, the rule-seeding method (around lines 205–236). For every action from `DocumentKinds.All.Select(DocumentKinds.ActionCode)` that has no rule it adds an `ApprovalRule` with `RequiresApproval = !noApproval`, where `noApproval` is true **only** for DUTY_OUT and DUTY_IN. For approval rules it adds one `ApprovalRuleStep { StepNo = 1, RequiredRoleId = roleId }`, where `roleId` is the `APPROVER` role (created with permission `apr.decide`).
- Resolution: `ApprovalService.ResolveAsync` (`ApprovalService.cs` ~100–135) picks the best-matching rule by unit scope, requires steps when approval is required (`apr.rule.steps`), and falls back to the default role setting (`ApprovalDefaultRoleCode`) when no rule applies. `SubmitAsync` with `Mandatory = true` forces one default-approver step even where the rule says none (the controlled-item case).
- Behaviour: a `RETURN` needs **one** approval by a holder of `APPROVER`; routine returns are not exempt. An administrator can change rules (`apr.rule.manage`), so the live rule must be read before design.
- Consequence for W3: the independent approval exists today and sits outside any Kote stage. D2a/D2b decide whether it stays; the default keeps it.

**2. Notification infrastructure — VERIFIED; CC notification can use it.**
- Entities: `Notification` (`idn_notification`: type, severity, unit, title, message, subject type/id, `DedupeKey`, created/resolved) and `NotificationRecipient` (`idn_notification_recipient`: notification, user, read time), in `Inventory.Domain/Modules/Identity`.
- Pattern: `DutyService.NotifyAsync` (`DutyService.cs` ~907–935) adds a notification once per `dedupeKey`, resolves recipients as the holders of given **role codes** in a unit (`data.GetRoleHolderUserIdsAsync(role, unitId, today)`), and adds one recipient row each. W2 notifies `KOTE_JCO`, `COY_COMMANDER` and `QUARTERMASTER` this way (`DutyService.cs:50–52, 706–718`). `PermanentIssueService` (~line 262) creates notifications the same way.
- Limits: notification types are a closed list (`NotificationTypes`: APPROVAL_PENDING, ASSIGNMENT_OVERDUE, DISCREPANCY_RAISED, INSPECTION_DUE, LOT_EXPIRY, DUTY_OUTSTANDING, GENERAL). A W3 type would need adding, and if the column has a CHECK it needs a migration (REQUIRES FURTHER VERIFICATION); `GENERAL` can be used meanwhile. It is in-app only: no print, e-mail or push.
- Consequence for W3: "CC informed" by system notification is feasible with the existing mechanism (role `COY_COMMANDER` in the soldier's unit). Whether it satisfies D2d is the authority's decision; a printed copy or report line is separate (D8).

**3. Serviceability becomes `UNDER_MAINTENANCE` — VERIFIED: only by opening a case.**
- Writers of `SerializedItem.ServiceabilityCode` in the whole `src` tree: `MaintenanceService.OpenCaseAsync` (`MaintenanceService.cs:396`, sets `UNDER_MAINTENANCE` after creating a `MaintenanceCase`), `CaseApprovalHandler.CloseAsync` (`:593`, sets the case outcome), and `DutyDocumentHandler` (`DutyHandlers.cs:93`, sets `UNSERVICEABLE` for a DEFECT_REPORTED duty return). No other writer exists.
- Consequence: there is no existing way to mark an item awaiting assessment without a case (see the D4 consequence). Readers that exclude non-serviceable items: `DutyDrawGuard.cs:33`, `PermanentIssueService.cs:196`, `IssueHandoverService.cs:106,150`, `DutyData.cs:285`, `PermanentIssueData.cs:202`, and report filters in `ReportBuilder.cs` (lines 294, 436, 787).

**4. Ammunition-account queries — VERIFIED at unit/store level; no per-person query.**
- `ReportBuilder.AmmunitionAccountAsync` (`ReportBuilder.cs:905`): a store balance (item, lot, presence, custodian, quantity) via `PositionsAsync`/`InStores`, plus movements from `GetPostedLinesAsync(unitIds, from, to)` filtered to ammunition. `DocumentService.CheckAmmunitionAccountAsync` (`DocumentService.cs:302`) enforces that ammunition is on its own document and posted by the custodian (`amm.account`, setting `SEPARATE_AMMUNITION_ACCOUNT`).
- Behaviour: it answers "what the ammunition account holds by store and lot", not "what ammunition this soldier holds". Lots issued on assignment carry the assignee on the holding, and W2 duty lines store the soldier and lot, so a per-person read looks feasible, but no such query exists.
- Consequence for W3 (D6): an ammunition category check needs a new read-only query by person. What counts as outstanding ammunition (issued minus expended minus returned, and cases deposited) is REQUIRES FURTHER VERIFICATION once D6 includes it.

**5. Private-arms queries — VERIFIED at unit level; no per-person outstanding query.**
- `PrivateArmsService` (`Reconciliation/PrivateArmsService.cs`): `RegisterAsync`, `DepositAsync`, `WithdrawAsync`. Data port: `FindPrivateArmAsync`, `LastPrivateArmMovementAsync` (latest DEPOSIT or WITHDRAW, null if never deposited). Report data: `GetPrivateArmRowsAsync(unitIds)` (`ReportingContracts.cs:263`). Entity `PrivateArm` has `OwnerPersonId` and status AWAITING_APPROVAL / AUTHORISED / REJECTED.
- Behaviour: the arm belongs to the soldier; "deposit" means the Kote holds it. A deposited private arm is the **soldier's** property in the Kote's care, which matters at posting out (it may need to be handed back, not returned).
- Consequence for W3 (D6): whether private arms belong in a clearance check, and in which direction, is for the authority. A per-person read could be composed from `OwnerPersonId` and the last movement, but none exists. REQUIRES FURTHER VERIFICATION.

**6. Handover queries — VERIFIED at unit/date level; no per-person outstanding query.**
- `HandoverService` (`Reconciliation/HandoverService.cs`): `InitiateAsync(unit, appointment, outgoingPerson, incomingPerson, authorityReference)`, `AcceptAsync`, `DisputeAsync`, `LinkVerificationAsync`. Entity `Handover` has `OutgoingPersonId`, `IncomingPersonId` and status INITIATED / COUNTED / ACCEPTED / DISPUTED. Report data: `GetHandoverRowsAsync(unitIds, from, to)` (`ReportingContracts.cs:272`); open handovers are counted as `Initiated or Counted` at `ReportBuilder.cs:795`. Appointment holdings are stored in `per_appointment_holding`.
- Behaviour: these are **appointment** handovers between an outgoing and an incoming person, not personal custody of stores. They are a different concept from W1 issue custody.
- Consequence for W3 (D6): "handovers held by the soldier" would mean open handovers where the soldier is the outgoing or incoming person, and appointment holdings the soldier still has. No per-person query exists. The intended meaning is REQUIRES FURTHER VERIFICATION with the authority.

**Overall:** the verification does not change the need for the proposed schema. Items 3 to 6 show that the assessment and clearance designs each need **new read or write paths** that do not exist today.

---

## 9. Consistency review

**Revision 2 contradictions (resolved earlier):** D7 hard vs soft; P5 depending on optional P4; P4 independent of P1; D3 option A vs the step-3 comparison; D2 wording; D4 option B; D6 count-only snapshot; T1 scope; naming errors.

**Revision 3 changes:**
1. (Superseded in revision 4: see below.) **D9 added.** P1 now waits for D1, D2, D9, T1, T2 (D7 soft). D9 blocks P1 step 6 in sections 5 and 7 consistently.
2. **Contradiction fixed:** revision 2 listed `ret.acknowledge` for a "role to be named" while the open item sat outside the register. D9 is now a register row and `ret.acknowledge` points to D9a.
3. **Permission strings corrected again:** `dmd.raise` (not `demand.raise`) and `rpt.generate` (not `report.generate`).
4. **D4 option B corrected:** revision 2 assumed `UNDER_MAINTENANCE` could be set at receipt; verification shows it cannot without a new write path (8A item 3).
5. (Superseded in revision 4.) **Phase table check:** P1 lists D1, D2, D9, T1, T2 with D7 soft; P4 is conditional on D3 = B/C and depends on P1; P5 depends on P4 only when P4 is required; the other dependencies are unchanged. Section 7 matches.
6. **Schema:** a conditional `ret_return_assessment` table was added in 6C, because the D4 assessment history is append-only. The pinned table count therefore rises by up to five.

**Revision 4 changes:**
1. **Contradiction found and fixed:** revision 3 made P1 wait for a single T1 and a single T2, but those packages included tables, statuses and permissions for P2, P3 and P5, whose decisions (D4, D5, D6) were pending. P1 therefore could not have been approved without them. T1 and T2 are now split per phase (6D) and P1 waits only for D1, D2, D9, T1-P1, T2-P1 (D7 soft).
2. **Statuses split by phase:** request status `ASSESSED`, `UNRETURNED`, and line statuses `DAMAGED`, `MISSING`, `WRONG_SERIAL`, `UNRETURNED` moved out of T1-P1 into T1-P2 and T1-P3. The cost (table rebuild to widen CHECK lists in SQLite) is stated in 6D.
3. **P1 made safe without D4:** damaged lines are refused at posting (fail closed) rather than depending on D4 (6E.1).
4. **D4 transaction analysis and D6 concurrency strategy added** (6E), from the verified posting and unit-of-work code. The `BEGIN IMMEDIATE` claim comes from a source comment and is flagged for a concurrency test.
5. **Register, phase table and blocking section re-checked row by row:** register rows and phase-table waits agree (P1: D1, D2, D9, D7 soft, T1-P1, T2-P1; P2: D4, T1-P2, T2-P2; P3: D5, T1-P3, T2-P3; P5: D6, T1-P5, T2-P5; P6: D8, D6, T1-P6 only if needed; P4: D3, D3-W1, D3-BF). The earlier "up to five new tables / one migration" wording in 6C was changed to per-package.
6. **Two release-level risks surfaced** and listed as open items, not decided: releasing P1 before P2, and the generic return page staying available.

No contradiction between sections 3, 5, 6, 6D and 7 remains.


---

*No implementation code will be written until the relevant rows above are marked APPROVED with evidence and an explicit instruction to begin is given.*
