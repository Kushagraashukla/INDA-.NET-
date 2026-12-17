# W3 — Authority Review and P1 Approval Readiness Report

Prepared 17 Dec 2026 from `W3_POLICY_DECISIONS.md` Revision 4 (with `W3_PHASE_0_AUDIT.md`). **Documentation only.** No source, schema, migration, permission, seed, test, W1/W2, demo data or service was changed or started. Ports 5080 and 5081 were not touched. Nothing was committed. **No authority name, signature, date or approval is filled in anywhere. Every undecided item is PENDING.**

## 0. Three different things — do not confuse them

| Term | Meaning in this report | Who provides it | Current state |
|---|---|---|---|
| **Authority approval** | A decision or sign-off by the responsible Army/unit authority, with name, reference and date | The authority only. The software team cannot supply or infer it | **None given.** All rows PENDING |
| **Technical verification** | Evidence from code, tests or rehearsal that a design is correct and safe | The engineering team | **Partial.** Some references verified in code; the migration, hash, tests and rehearsals do not exist yet |
| **Implementation readiness** | Whether coding may start: required approvals recorded **and** the technical package final | Follows from the two above | **NOT READY** |

An approval does not prove the design is correct, and a verified design does not give permission to build it.

---

## 1. Decisions D1–D9

All nine are **PENDING**. "Proposed option" means what the document recommends as engineering advice, not Army policy; where the document gives none, it says so here.

| ID | Exact decision required | Why it matters | Blocks | Proposed option in the document | Approval status |
|---|---|---|---|---|---|
| **D1** | Is the "Company Havildar" the `COY_NCO` profile, the `SUBUNIT_HAVILDAR` profile, both, or another named profile? | The request step needs a permission granted to a profile. The wrong choice lets the wrong people raise returns; `COY_NCO` already holds broad `asg.manage` and `trx.document.create` | **P1** (hard) | No option chosen. Technical advice only: add a narrow `ret.raise` and grant it only to the profile named | PENDING |
| **D2** | Four sub-decisions. **D2a:** is independent approval required for a routine return in addition to KJ verification? **D2b:** does the KJ countersignature alone meet "Tier A"? **D2c:** does the controlled-item safeguard stay for returns? **D2d:** how is the CC informed (notification, report, printed copy, other)? | "Tier A" is not defined in the repository. Today a `RETURN` needs one approver, and controlled items need a second person. KJ verification and independent approval are different controls; neither replaces the other unless the authority says so | **P1** (hard) | Default until decided: keep independent approval for every return; KJ verification is an additional stage; the controlled-item safeguard stays on. Any replacement or exception needs an explicit decision plus an order reference (and, for controlled items, a standing-order reference and scope) | PENDING |
| **D3** | Are accessories (sling, magazine pouch) separate issued lines, linked to a rifle's serial, or mixed? If linked: which accessories, how a missing one is recorded | Step 3 compares "serial and connected stores"; special case D keeps the missing balance outstanding. The system has no parent/child item model | **P4** only. Not a P1 blocker if separate lines (option A). See note below | Option A (separate lines) needs no new schema and is the only option inside W3. Options B/C also need **D3-W1** (W1 issue-side change) and **D3-BF** (back-fill of existing records), both separate approvals | PENDING (D3-W1, D3-BF: not requested) |
| **D4** | Is UNDER-ASSESSMENT a new holding state, or the existing `UNDER_MAINTENANCE` serviceability with a mandatory separate assessment record? | A damaged or awaiting-assessment item must never be issuable. No existing code sets `UNDER_MAINTENANCE` without an open maintenance case, so the reuse option needs a new write path | **P2** only | Option B (reuse `UNDER_MAINTENANCE` + assessment record) is smaller, **only if** the authority accepts a new W3 write path; otherwise option A (needs a migration on the `inv_holding` presence CHECK, its own package) | PENDING |
| **D5** | Who may declare an item UNRETURNED, who starts recovery, what reference is needed, how the CO is informed, when a W7 discrepancy must open, which absence types exist (D5a–D5f) | The brief names the CC for recovery but gives no evidence rules or timing. The software cannot choose them | **P3** only | None chosen. Technical advice: status plus linked discrepancy; no default period; any period is configuration left empty until supplied | PENDING |
| **D6** | Which categories a clearance certificate checks (W1, W2, ammunition, private arms, team assignments, appointment handovers, open discrepancies, other), who signs, whether revocable, and **D6g** (see section 3) | A certificate must not say "nothing outstanding" unless every approved category was checked and passed. Per-person queries for ammunition, private arms and handovers do not exist yet | **P5**, and the certificate print in P6 | No categories chosen. Technical rules are fixed regardless: every included check must pass; failed or unavailable blocks; excluded categories printed as NOT CHECKED | PENDING |
| **D7** | Is the reason list closed to the six reasons? Who may add more? Does any reason need a reference? Does "Replacement" link to a new issue? | Decides what step 1 offers and which reasons need an authority reference. A link to a new issue would touch W1 | **P1 release** (soft): P1 can be built with a configurable list | Seed the six as a lookup list, extendable only if the authority says "open"; no hard-coded list | PENDING |
| **D8** | Recipients of copies 1, 2 and 3; physical signature, digital acknowledgement or both | Each copy needs a defined recipient; the system must not claim a physical signature exists | **P6** (voucher print) only | One voucher rendered three times labelled "Copy n of 3 — recipient"; blank signature lines if wanted | PENDING |
| **D9** | Which role records the Kote acknowledgement to the soldier; must it differ from the receiver and from the KJ; is a witness required; recorded at the counter or later (D9a–D9e) | Only the soldier's acknowledgement exists today. No permission fits the Kote side, and the brief names no role | **P1 step 6** (hard); P1 cannot be completed without it | No role chosen (the document deliberately does not pick one) | PENDING |

**Note on D3 and P1.** Revision 4 does not list D3 as a P1 blocker, because under option A P1 compares serials and returns separate accessory lines as separate lines. That means P1's "connected stores" comparison in step 3 covers separate lines **only**. If the authority intends accessories to be linked to the rifle, P1 will not do that and P4 plus two W1 approvals are required. The authority should confirm option A (or state B/C) before relying on P1 for connected stores.

---

## 2. T1-P1 and T2-P1

Both are **PENDING**. Neither package is final: there is no migration file, no hash, no test and no rehearsal yet.

### 2.1 T1-P1 — schema package for P1

| Item | Content |
|---|---|
| **Exact scope** | Two new tables only: `ret_return_request` and `ret_return_line` |
| **Request table** | `id`, `return_number` (`RET-yyyy-nnnn`, unique), `unit_id`, `person_id`, `assignment_id`, `reason_code`, `reason_reference`, `status_code` (REQUESTED, PRESENTED, RECEIVED, VERIFIED, ACKNOWLEDGED, ACCOUNTED, CLOSED, CANCELLED), requested / presented / received / verified / accounted user and time columns, soldier acknowledgement link and time, Kote acknowledgement columns **[depend on D9]**, `return_document_id`, `cc_informed_at` **[depends on D2d]**, `remarks`, `cancel_reason`, `row_version` |
| **Line table** | `id`, `request_id`, `issue_line_id`, `item_type_id`, serial or lot, `expected_quantity`, `received_quantity`, `received_serial_number`, `line_status_code` (EXPECTED, RECEIVED), `condition_code` (existing `RETURN_CONDITION` list), `row_version` |
| **Constraints proposed** | KN≠KJ CHECK; no Kote acknowledgement before verification; `received_quantity <= expected_quantity`; unique (`request_id`, `issue_line_id`); one open return per issue line; indexes as in 6C of the decision document |
| **Deliberately not included** | Statuses ASSESSED, UNRETURNED, DAMAGED, MISSING, WRONG_SERIAL; `defect_id`, `discrepancy_id`, recovery columns; the assessment table; certificate tables. A wrong serial is refused as the generic return refuses it today |
| **Changes to existing tables** | None intended |
| **Migration and rollback evidence required** | One migration for the two tables (name and content hash still PENDING); expected pinned table count 88 → 90; backup before applying (SQLite backup API); rehearsal on a disposable copy; row counts of every existing table equal before and after; `Down()` exercised on a second copy; restore of the backup on a third copy; note that `Down()` does not remove seeded permissions or settings, so restoring the backup is the real rollback |
| **Tests required** | Per-step integration tests; KN≠KJ refused in the service and by the database; acknowledgement before verification refused; duplicate and over-return refused; a line declared DEFECT_REPORTED refused at posting (fail closed); W1 closure and the W2 suite still pass; `./build.ps1` with the real exit code |
| **Technical verification still outstanding** | (1) Record-number series for `RET-…`: `IRecordNumbers` exists but no W3 series is defined. (2) Whether a new permission module code such as RET is accepted by the catalogue check. (3) The live `TRX.RETURN` rule: only the seeded default (one `APPROVER` step) was read, and an administrator may have changed it. (4) `BEGIN IMMEDIATE` behaviour is stated in a source comment only and needs the P8 concurrency test. (5) Whether the CC notice may use the existing `GENERAL` type without a migration (a new type might need one). (6) How the project's migrations widen a CHECK list later (affects P2/P3, not P1's own tables) |
| **Approval status** | PENDING |

### 2.2 T2-P1 — permission package for P1

| Item | Content |
|---|---|
| **Exact scope** | Five new permission strings and their grants. Nothing is created, seeded or granted by the documents |
| **Permissions and operations** | `ret.raise`: create, correct, submit, cancel a request in the user's unit. `ret.receive`: record presentation, receive and compare serials, create the voucher draft. `ret.verify`: verify and countersign; refused for the receiver; **not** an approval. `ret.acknowledge`: record the Kote acknowledgement. `ret.account`: record the QM account entry |
| **Proposed grants (each needs the authority's confirmation)** | `ret.raise` → the profile D1 names; `ret.receive` → `KOTE_NCO`; `ret.verify` → `KOTE_JCO`; `ret.acknowledge` → the role D9a names, **nobody until D9 is recorded**; `ret.account` → `QUARTERMASTER` |
| **Must not be reused or widened** | `asg.manage`, `trx.document.create`, `dmd.raise`, `duty.*`, `hnd.*`, `apr.decide`, `trx.document.post`, `amm.account` |
| **Not granted to** | `SOLDIER`, or any role the authority has not named |
| **Migration and rollback evidence required** | Permissions come from the startup seeder, which also grants to existing profiles on upgrade (as happened with W2), so every grant must be recorded before release. Rollback is restoring the backup, since `Down()` does not remove seeded permissions |
| **Tests required** | For each permission, an account without it is refused in the backend; a profile outside the grants holds none; maker-checker enforced in the backend, not by hidden buttons; the grant list recorded against the package |
| **Technical verification still outstanding** | Exact strings of the existing permissions are verified. Outstanding: whether a new module code is allowed; the least-privilege check of each grant once D1 and D9 are known; which existing permission the P6 voucher print would need (not P1) |
| **Approval status** | PENDING |

---

## 3. Three unresolved matters

None is decided in the documents. Each needs the authority's attention before P1 is released.

### 3.1 P1 released before P2, and undeclared damage

- **What the code does.** A posted return moves the item to unassigned `IN_STORE` and does not touch serviceability. An item still marked SERVICEABLE is therefore issuable.
- **What P1 does about it.** P1 refuses to send a voucher for posting while any line is declared DEFECT_REPORTED (fail closed, no D4 decision needed). The item then stays with the soldier. If the posting handler fails, the whole posting rolls back.
- **What P1 cannot do.** Software cannot detect damage nobody declared or saw. Until P2 (Armourer assessment) exists, such a return behaves exactly as the generic return does today.
- **Authority decision needed.** Whether P1 may be released to use before P2 exists, accepting that residual risk, or whether release waits for P2.

### 3.2 The generic "Return equipment" page may bypass W3

- **What exists.** `POST /api/assignments/{id}/returns` and the WPF "Return equipment" page (`ReturnViewModel`) create a standard `RETURN` and close the W1 permanent issue. They do not pass through the W3 request, KJ verification, Kote acknowledgement, assessment or clearance.
- **Consequence.** A user with the existing permissions can return a W1 item without W3, including a damaged item returned to serviceable stock, as today. W3 cannot control this unless the path is restricted.
- **Why it is not decided.** Restricting it would change W1 behaviour, which this work is not allowed to do, and could break the W1 scenario that uses that page.
- **Authority decision needed.** Whether the generic page stays available for W3-covered items, is restricted, or is retired once W3 is in use. A restriction would be a separate, separately approved change.

### 3.3 D6g — clearance certificate validity after later custody changes

- **What the design guarantees.** Issuance is one write transaction, so the checks and the certificate are consistent at that moment (the concurrency test is still required).
- **What it cannot guarantee.** After commit, custody can change: a new issue to the soldier, or an item later found missing.
- **Default until decided.** The certificate is an "as of" statement with its issue time printed; it is not revoked automatically.
- **Authority decision needed (D6g).** Revoke automatically, block new issues to a cleared soldier, treat as an as-of statement only, or another rule. This blocks P5, **not P1**.

---

## 4. P1 readiness

| Dimension | Status | Detail |
|---|---|---|
| **Authority approval** | **NOT GIVEN** | D1, D2 (a to d), D9 (a to e), T1-P1, T2-P1 all PENDING; D7 pending (soft) |
| **Technical verification** | **PARTIAL** | Posting transaction, permission strings, seeded grants, notification pattern, audit exclusions and the existing table names are verified in code. Outstanding: the list in 2.1 and 2.2; no migration, hash, tests or rehearsal exist |
| **Implementation readiness** | **NOT READY** | Coding must not start until the approvals below are recorded against a final package version |

### P1 readiness verdict: **NOT READY**

Reasons: no authority approval has been given for any item P1 depends on, and the T1-P1 and T2-P1 packages are drafts without migration, hash, tests or rehearsal evidence. The dependency design itself is consistent: P1 waits only for D1, D2, D9, T1-P1 and T2-P1, with D7 soft, and does not wait for D4, D5 or D6. The path to **READY** is purely the approvals and package finalisation below.

### Exact approvals still required before P1 can start

1. **D1** — the Company Havildar profile(s), with authority name, reference and date.
2. **D2a, D2b, D2c, D2d** — approval/verification model, Tier A meaning, controlled-item safeguard (an exception needs a decision **and** a standing-order reference), and the CC notification method.
3. **D9a–D9e** — the Kote acknowledgement role, separation from receiver and KJ, witness, and timing.
4. **T1-P1** — approval of the final schema package, against a named migration and hash, after it is finalised with tests and rollback evidence.
5. **T2-P1** — approval of each of the five permissions and its role grant.

### Required before P1 is released to users (not before it is built)

6. **D7** — the reason list rules (soft dependency).
7. A decision on **3.1** (P1 before P2) and **3.2** (generic return page).
8. Confirmation of **D3 option A**, or notice that B/C is wanted and P4 plus **D3-W1** and **D3-BF** will be needed.

### Not required for P1

D4, D5, D6 (including D6g), D8, T1-P2, T1-P3, T1-P5, T1-P6, T2-P2, T2-P3, T2-P5.

**No authority name, signature, date or approval has been entered. W3 implementation has not started and will not start until the items above are recorded and an explicit instruction to begin is given.**
