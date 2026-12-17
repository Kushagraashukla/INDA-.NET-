# W3 P1 — Authority Approval Sheet

Companion to `W3_POLICY_DECISIONS.md` Revision 5 (section 6, 6D, 6F). **Every item is PENDING. Authority name, reference and date are blank on purpose; the software team does not fill them.** "Proposed technical interpretation" is how the software would carry a decision if approved; it is engineering advice, not policy. The authority may choose another option. Until the mandatory items are recorded, implementation is **NOT READY**.

Each item ends with the same block:

> Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

## A. Mandatory for P1

### D1 — Company Havildar identity
- **Decision requested:** which seeded role profile (or new profile) is "Company Havildar" and may raise return requests.
- **Proposed interpretation:** `ret.raise` is granted to that one profile, scoped to its own unit's soldiers.
- **Alternatives / consequences:** an existing profile (for example `COY_NCO`, `SUBUNIT_HAVILDAR`) — no new profile, but its other rights are inherited; a new profile — needs a seeder change after approval; another role — the authority names it.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### D2a — Independent approval in addition to KJ verification (routine return)
- **Decision requested:** required, or KJ verification and countersignature alone.
- **Proposed interpretation:** Yes (the current default): the return voucher goes through the existing approval engine with one independent approver; the approver cannot be the maker.
- **Alternatives / consequences:** No — needs a W3 system-posting path (see R-C) and an explicit reference; removes the second person for routine returns.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### D2b — Does the KJ countersignature alone meet "Tier A"?
- **Decision requested:** Yes (quote the order) or No.
- **Proposed interpretation:** no assumption; "Tier A" is not defined in the repository. If No, D2a = Yes is required.
- **Alternatives / consequences:** Yes — KJ alone could suffice for routine items if D2a = No; No — the independent approval stays.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### D2c — Controlled-item safeguard
- **Decision requested:** confirm the existing second-person safeguard stays.
- **Proposed interpretation:** it stays mandatory (`CONTROLLED_ITEM_SAFEGUARDS`, default on); W3 reuses `DocumentService.SubmitAsync` so the rule is not re-implemented.
- **Alternatives / consequences:** an exception needs an explicit decision **and** a standing-order reference with scope; it would weaken a safeguard.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### D2d — How the CC is informed
- **Decision requested:** system notification, report/list, printed voucher copy, another method, or a combination.
- **Proposed interpretation:** if notification: a `GENERAL` notification to the CC role in the unit and a `cc_informed_at` time (no new notification type, so no migration).
- **Alternatives / consequences:** report or printed copy — no `cc_informed_at` column needed; a new notification type — needs a CHECK-widening migration, a separate item.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### D9a — Which role records the Kote acknowledgement
- **Decision requested:** Kote NCO, Kote JCO, another named Kote person, the Quartermaster, or other.
- **Proposed interpretation:** `ret.acknowledge` is granted only to the named role; nobody until named.
- **Alternatives / consequences:** the receiver or verifier reduces separation of duties (see D9b/D9c); the QM mixes acknowledgement with accounting.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### D9b — Must the acknowledger differ from the receiving person (KN)?
- **Decision requested:** Yes / No.
- **Proposed interpretation:** if Yes, enforced in the service and by a CHECK on the request.
- **Alternatives / consequences:** No — one person can receive and acknowledge.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### D9c — Must the acknowledger differ from the verifying KJ?
- **Decision requested:** Yes / No.
- **Proposed interpretation:** if Yes, same enforcement as D9b.
- **Alternatives / consequences:** No — KJ may acknowledge after verifying.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### D9d — Separate witness
- **Decision requested:** required or not; who; recorded in the system or not.
- **Proposed interpretation:** if required and recorded, witness columns are added to T1-P1 (a schema change to the package before approval).
- **Alternatives / consequences:** not required — no extra columns.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### D9e — When the acknowledgement is recorded
- **Decision requested:** at the counter in the soldier's presence, or later.
- **Proposed interpretation:** whichever is chosen, it is refused before the voucher is VERIFIED and refused a second time.
- **Alternatives / consequences:** at the counter — the voucher stays DRAFT until both acknowledgements are done; later — a longer window with the item already received.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### R-C — Sequence of QM accounting, approval and stock posting
- **Decision requested:** the exact order of steps 5–9.
- **Proposed interpretation (if D2a = Yes):** KJ verification → soldier acknowledgement → Kote acknowledgement → QM account step → submit → independent approval → system posting of each RETURN document. Whether the QM must differ from receiver/verifier is **not specified**; authority to state.
- **Alternatives / consequences:** (V2) post right after the QM step with no approver (needs D2a = No and a W3 posting path); another order named by the authority.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### T1-P1 — Schema package
- **Decision requested:** approve the package in `W3_POLICY_DECISIONS.md` section 6D (revision 5).
- **Proposed interpretation:** two tables, `ret_return_request` and `ret_return_line`. One request has many lines; each line carries its own `return_document_id` and `return_document_line_id`; no request-level assignment or acknowledgement id; line statuses exactly EXPECTED, RECEIVED, POSTED, CANCELLED; request statuses REQUESTED, PRESENTED, RECEIVED, VERIFIED, ACKNOWLEDGED, ACCOUNTED, CLOSED, CANCELLED; KN≠KJ CHECK; partial unique index for one open line per issue line; restrict foreign keys; no triggers. Columns tied to D2d/D9/D7 are finalised after those decisions. Migration name and hash: PENDING (no migration exists).
- **Alternatives / consequences:** a wider status list now carries P2/P3 decisions into P1 (not assumed); a narrower design (single document per request) fails for soldiers with several assignments or ammunition.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### T2-P1 — Permissions and role grants (approve each line separately)
Module code `DMD` for all. Nothing is granted until each grant below is approved and the seeder is changed after approval.

| Permission | Operation | Proposed grant | Approved? |
|---|---|---|---|
| `ret.raise` | create, correct, submit, cancel a request | profile named in D1 | PENDING |
| `ret.receive` | presentation, receive, serial comparison, create RETURN draft(s) | `KOTE_NCO` | PENDING |
| `ret.verify` | verify and countersign; refused for the receiver | `KOTE_JCO` | PENDING |
| `ret.acknowledge` | Kote acknowledgement | role named in D9a | PENDING |
| `ret.account` | QM account entry and send for posting | `QUARTERMASTER` | PENDING |

- **Not reused:** `asg.manage`, `trx.document.create` (except as R-D decides), `dmd.raise`, `duty.*`, `hnd.*`, `apr.decide`, `trx.document.post`.
- **Alternatives / consequences:** a different role per row; a new module code `RET` would need a CHECK-widening migration and is not proposed.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### R-D — Soldier acknowledgement permission
- **Decision requested:** existing `trx.document.create` only, or additionally require `ret.receive`.
- **Proposed interpretation:** no assumption; both fit the code. Affects T2-P1.
- **Alternatives / consequences:** (1) no new rule, less attributable; (2) W3-specific check added.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

## B. P1 release decisions (block release, not building)

### D7 — Return reasons
- **Decision requested:** the list of reasons and which need a reference.
- **Proposed interpretation:** an administrator-managed lookup `RETURN_REASON`; a placeholder list may be used while pending but is not a policy value.
- **Alternatives / consequences:** fixed list in code (change needs a release).
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### R-A — Release P1 before P2 damage assessment
- **Decision requested:** may P1 be used before P2 exists.
- **Proposed interpretation:** none chosen. Options: (1) release only with P2; (2) release alone with mandatory auditable condition declaration; (3) option 2 plus per-line attestation.
- **Consequences:** undeclared damage can return to serviceable stock as it does today in options 2 and 3; option 1 delays use.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### R-B — Generic RETURN coexistence
- **Decision requested:** coexist, or add a guard.
- **Proposed interpretation:** none chosen. Options: A coexist; B open-request guard (shared code change); C restrict generic returns for W1-issued items (changes W1).
- **Consequences:** see `W3_POLICY_DECISIONS.md` 6F. Only the option the authority approves is implemented.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

### R-E — D3 connected-stores Option A
- **Decision requested:** confirm Option A or leave D3 pending.
- **Proposed interpretation:** Option A = separate lines only, no component linkage, no W1 change, no back-fill.
- **Alternatives / consequences:** B/C need D3-W1 and D3-BF separate approvals and affect P4 only.
- Authority name: ____________  Approval reference/document: ____________  Approval date: ____________  **Status: PENDING**

## C. Not requested for P1

D4, D5, D6 (including D6g), D8, T1/T2 for P2, P3, P5, P6, and D3 options B/C with D3-W1 and D3-BF. They block only their own phases and are not on this sheet.

## D. Result

Mandatory P1 items recorded: **0 of 14** (D1, D2a–d, D9a–e, R-C, T1-P1, T2-P1; R-D inside T2-P1). Verdict: **NOT READY FOR IMPLEMENTATION.**
