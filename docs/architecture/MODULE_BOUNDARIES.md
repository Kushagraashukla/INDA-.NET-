# Module Boundaries — InventorySystem

| | |
|---|---|
| **Document status** | DRAFT v0.3 — v0.2 revised after architecture review ([ARCHITECTURE_REVIEW.md](ARCHITECTURE_REVIEW.md)); v0.3 aligned with the Phase 2B database design ([../database/DATABASE_DESIGN.md](../database/DATABASE_DESIGN.md), V-01…V-04, V-17). Awaiting approval. |
| **Date** | 2026-12-07 |
| **Related** | [SYSTEM_ARCHITECTURE.md](SYSTEM_ARCHITECTURE.md) · [ARCHITECTURE_DECISIONS.md](ARCHITECTURE_DECISIONS.md) · [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) |

Tags (CR / ADR / A / OQ) have the same meaning as in SYSTEM_ARCHITECTURE.md §0.

> **Scope note:** this document describes **business concepts** each module owns. It deliberately does not define C# entities, DTOs or database tables. Those are produced in the database design phase after approval.

---

## 1. Module catalogue

### 1.1 Administration

| | |
|---|---|
| **Responsibility** | System-wide configuration that other modules consume: **configurable terminology** (labels/nomenclature of headings, per language) (CR-17, CR-18); **generic lookup and codification lists** (e.g. ammunition categories such as first-line and training, item conditions, defect codes) (CR-11); system settings. *(In-app notifications moved to Identity in Phase 2B, V-02.)* |
| **Owns** | Terminology entries · Lookup lists and codes · System settings. *(Phase 2B, V-02: notifications moved to Identity, because they reference users and units, which Administration may not depend on.)* |
| **Does not own** | Any operational record. Inspection checklist templates **and** results belong to Maintenance (moved by review, F-M9). |
| **Depends on** | — (foundation module) |
| **Public contracts (examples)** | Look up a code list · Resolve a term · Read a setting. |
| **Guard against "junk drawer" growth** | Configuration used by a single module belongs to that module. Only configuration used by several modules belongs here. |

### 1.2 Organization

| | |
|---|---|
| **Responsibility** | The **configurable organizational hierarchy** (level types such as Command, Corps, Division, Brigade?, Battalion, Company, Platoon — level list per OQ-02) and the units within it; **locations**; **stores** (e.g. battalion HQ central store, company stores) (CR-05); **appointments** (e.g. Commanding Officer, Quartermaster, Company Commander of A Company) and which person holds each appointment over time. |
| **Owns** | Hierarchy level types and allowed parent/child rules · Organizational units and their parent links · Locations · Stores (including each store's default custodian appointment) · Appointments. *(Phase 2B, V-01: appointment **holders** moved to Personnel, because they reference persons and Organization may not depend on Personnel.)* |
| **Does not own** | Personnel details (only references to them by ID), user accounts, items. |
| **Depends on** | Administration |
| **Public contracts (examples)** | Get unit and its subtree · Is unit A within unit B? · Get stores of a unit and their default custodian appointment. *("Who holds appointment X on date D?" moved to Personnel in Phase 2B, V-01.)* |

### 1.3 Personnel

| | |
|---|---|
| **Responsibility** | **Personnel master records** maintained only by authorized users (CR-06); posting/attachment of a person to units over time; **teams** (named groups of personnel of any size) (CR-09); **personnel flags** (e.g. "flagged for missing items, period X, issue Y") (CR-14). |
| **Owns** | Personnel records · Posting history · Teams and team membership · Flags · **Appointment holdings** (who holds which appointment, dated; moved from Organization in Phase 2B, V-01). |
| **Does not own** | User accounts (Identity); items held by a person (Inventory holdings). |
| **Depends on** | Organization, Administration |
| **Public contracts (examples)** | Get person summary · Is person posted to unit U on date D? · Get team members · Raise/clear flag on a person · Who holds appointment X on date D? |
| **Rule** | No self-service: there is no use case by which a person creates or edits their own record or raises requests (CR-06). |

### 1.4 Identity

| | |
|---|---|
| **Responsibility** | **User accounts** for authorized operators; authentication; **roles and permissions**; each user's **organizational scope**; optional link from a user to a Personnel record. |
| **Owns** | User accounts (including the System actor) · Credentials (hashed) · Roles · Permissions · Role grants with organizational scope · Lockout state · **In-app notifications and their recipients/read state** (moved from Administration in Phase 2B, V-02). |
| **Does not own** | Personnel data; appointments (Organization). |
| **Depends on** | Organization, Personnel |
| **Public contracts (examples)** | Current user's permissions and scope · Users holding permission P within unit U · Raise a notification for the users holding a permission within a unit (deduplicated). |
| **Note** | The *current user* is supplied to every module through the cross-cutting `ICurrentUser` abstraction, not by a module dependency on Identity. |

### 1.5 Inventory

| | |
|---|---|
| **Responsibility** | The **item master** (what kinds of items exist; tracking mode: serialized, lot-tracked count, plain count — ADR-07); the **serialized item register** (each individual item with its identifying number(s)) (CR-07); **ammunition lots** with lot number, expiry date and category (CR-11, administrative only); **holdings** — the current position of every item/quantity expressed through the four independent facets **ownership, custody, physical location, assignment** (CR-08; ADR-06), maintained as a projection of the stock ledger owned by Transactions; **authorized holdings** (Phase 2B, PD-13); the **availability status** of items (e.g. serviceable, unavailable–under maintenance). |
| **Owns** | Item categories · Item master · Serialized items and their identifiers · Lots · Authorized holdings · **Holdings projection** · Item availability status. *(Phase 2B, V-03: the immutable **ledger** moved to Transactions, because each entry must reference its transaction line and Inventory may not depend on Transactions. Holdings still change only when Transactions posts.)* |
| **Does not own** | Transaction documents and their lifecycle (Transactions); maintenance records (Maintenance). |
| **Depends on** | Organization, Personnel, Administration |
| **Public contracts (examples)** | Apply posted ledger movements to the holdings projection (called only by Transactions, in the same database transaction) · Register pending serialized items / apply identifier corrections (called only by Transactions) · Get holdings by unit/store/person/team · Set availability status (called by Maintenance) · Get lots near or past expiry. |
| **Rule** | Holdings change **only** by posting ledger movements. No module (including Inventory's own use cases) edits a balance directly. |
| **Authorized holdings (entitlement) — OPEN (OQ-24)** | The client described "static" inventory: the number of items a unit is authorized to hold. Whether the system must record it is unconfirmed. **If confirmed**, it is owned by Inventory (authorization per unit per item type, dated), kept separate from actual holdings, and only compared with them in Reporting. *(Added in review, F-M3.)* |

### 1.6 Transactions

| | |
|---|---|
| **Responsibility** | **Administrative transaction documents** and their lifecycle (Draft → Submitted → Approved/Rejected → Posted; Posted documents are immutable) (CR-10, CR-13; ADR-05). Document types (to be confirmed in OQ-04): receipt, issue, return, internal transfer, **duty out / duty in**, custody change, location change, adjustment, write-off, **reversal/correction**. Records returned condition, rounds issued/returned and **spent cases deposited** (CR-11). |
| **Owns** | Transaction documents and lines · Identifier-correction lines · Document numbering · Lifecycle state · Occurred-at / recorded-at timestamps · Correction and reversal links · **The immutable stock ledger** (moved from Inventory in Phase 2B, V-03) · **Accounting/reporting periods and their status** (Phase 2B, V-04). |
| **Does not own** | The holdings projection and the item register (Inventory, updated via its contract at posting); approval rules and decisions (Approvals). |
| **Depends on** | Inventory, Personnel, Organization, Approvals, Identity, Administration |
| **Publishes events** | Document posted · Item returned defective · Return short (items/rounds/cases) · Document rejected. |
| **Subscribes to** | Approval completed / rejected (from Approvals). |

### 1.7 Assignments

| | |
|---|---|
| **Responsibility** | **Individual and team assignments** of items with a **tenure** (start, expected end) (CR-09); detection of **overdue** assignments and raising notifications (CR-09, A-07). The physical issue/return is performed through Transactions; Assignments manages the assignment's lifecycle around it. |
| **Owns** | Assignments (to a person or a team) · Tenure · Assignment status (active, returned, overdue). |
| **Single source of truth (review, F-C3)** | The **current assignment facet** of a holding is stored **only** in Inventory. Assignments owns tenure and lifecycle metadata and refers to the holding; it never keeps its own copy of "who holds what". An assignment's status is derived from posted Transactions, so the two cannot disagree. |
| **Does not own** | Teams (Personnel); holdings (Inventory). |
| **Depends on** | Transactions, Inventory, Identity, Personnel, Organization, Administration |
| **Subscribes to** | Document posted (from Transactions) — to activate/close assignments when the related issue/return posts. |
| **Open** | Relationship between long-term personal issue (on posting) and daily duty out/in is to be confirmed (OQ-04). |

### 1.8 Maintenance

| | |
|---|---|
| **Responsibility** | **Maintenance records** (including monthly routine maintenance) and **inspection records**: before-firing inspection, periodic technical inspections (monthly, quarterly, half-yearly, yearly) with **checklist results** against configured templates (CR-12); defect intake from returns; **return-to-service** requiring a separate approval (CR-12). |
| **Owns** | Maintenance records · Inspection records and checklist results · **Inspection checklist templates** (parameters, periodicity; moved from Administration by review, F-M9) · Inspection schedules/due dates · Maintenance status of an item's case. |
| **Does not own** | Item availability status (Inventory — set via its contract). |
| **Two statuses, two owners** | *Availability* ("can this item be issued?") belongs to Inventory. *Maintenance case status* ("where is this repair/inspection in its process?") belongs to Maintenance. Maintenance changes availability only through the Inventory contract. |
| **Depends on** | Inventory, Transactions, Approvals, Identity, Personnel, Organization, Administration |
| **Subscribes to** | Item returned defective (Transactions); Approval completed (Approvals). |

### 1.9 Approvals

| | |
|---|---|
| **Responsibility** | The **configurable approval matrix** (which action, in which organizational scope, under which conditions, needs which approval steps by which role/appointment) (CR-13); **approval requests** and their **decisions**; enforcement of **maker ≠ checker**. Generic: it approves "subjects" submitted by other modules without knowing their internals. |
| **Owns** | Approval matrix rules · Approval requests · Steps · Decisions with user, appointment, time, remarks. |
| **Does not own** | The subject being approved (documents, maintenance completions, reconciliations). |
| **Depends on** | Identity, Organization, Administration |
| **Publishes events** | Approval completed · Approval rejected. |
| **Rule** | Approvals never calls back into the requesting module; it only publishes events. This keeps the dependency graph acyclic. |
| **Scope of approvable subjects — OPEN (OQ-27)** | Confirmed: transactions, corrections, return-to-service and reconciliation resolutions. **Unconfirmed:** whether changes to **master data** (personnel records, the serialized item register such as serial-number corrections, organizational structure, approval matrix) must also pass maker-checker before taking effect. The client's remark about tracking who edited and who approved manually entered identifiers suggests it, but this is not confirmed. If confirmed, the owning modules must hold pending changes until approved, which is a significant data-model impact. *(Added in review, F-M1.)* |

### 1.10 Reconciliation

| | |
|---|---|
| **Responsibility** | **Stock verification** (book vs physical count); **discrepancies** — missing items, round-count and spent-case mismatches, unexplained differences — with alert, investigation notes and **resolution through maker-checker** (CR-14); requesting a **flag** on the responsible person (CR-14); creating **correction/adjustment documents** via Transactions once approved. |
| **Owns** | Verification sessions and counts · Discrepancies and their lifecycle · Resolution history. |
| **Does not own** | Ledger or balances (changed only through approved Transactions); flags (Personnel). |
| **Depends on** | Inventory, Transactions, Approvals, Identity, Personnel, Organization, Administration |
| **Subscribes to** | Return short (Transactions); Approval completed (Approvals). |

### 1.11 Audit

| | |
|---|---|
| **Responsibility** | **Append-only technical audit trail** of every change: before/after values, user, appointment, UTC time, correlation ID (CR-14); security events; integrity verification (ADR-09). Read/query side for audit reports. |
| **Owns** | Audit entries · Security event entries · Integrity chain. |
| **Depends on** | — (capture is done by the Infrastructure interceptor; no module calls Audit to write) |
| **Layers** | Audit has **no Domain-layer code**: audit entries are records, not behaviour. It exists in Application (query contracts) and Infrastructure (capture, storage, integrity check) only. *(Review, F-m1.)* |
| **Public contracts** | Query audit history by record, user, period. |

### 1.12 Reporting

| | |
|---|---|
| **Responsibility** | **Daily Parade State** (arms and ammunition position as on date), **weekly report**, administrative inventory reports, maintenance/inspection reports, audit and reconciliation reports (CR-15); rendering to **PDF and Excel** through an Application port implemented in Infrastructure (ADR-12). |
| **Owns** | Report definitions/parameters · Generated-report log (who printed what, when). It owns **no business data**. |
| **Depends on** | Read-only contracts of every module. |
| **Rule** | Reporting never writes to another module and no module depends on Reporting. |

---

## 2. Ownership of the four holding facets (CR-08)

To prevent the four concepts from collapsing into one field, ownership of each facet is explicit:

| Facet | Question answered | Refers to | Changed by | Owner of the facet value |
|---|---|---|---|---|
| **Ownership** | On whose books/accounts is the item? | Organizational unit | Transfer of ownership document (Transactions) | Inventory (holding) |
| **Custody** | Who is accountable for it right now? | Custodian — person or appointment (**OQ-06**) | Custody change / issue / return documents | Inventory (holding) |
| **Physical location** | Where is it physically? | Store / location, or "out on duty" | Location change, duty out/in, transfer | Inventory (holding) |
| **Assignment** | To whom is it issued for use? | Person or team (optional) | Issue / return via Assignments + Transactions | Inventory (holding); lifecycle in Assignments |

Client example (CR-08) expressed in facets: *Owned by* HQ Company · *Custody* Alpha Company store in-charge (or the person — OQ-06) · *Location* Alpha Company store · *Assigned to* the individual soldier.

**Facet rules clarified in review (F-C3):**
1. **Assignment is long-lived; location changes often.** In the client example, the item stays assigned to the soldier when it moves from HQ to Alpha Company, is deposited in the Alpha store, goes out on duty and comes back. Duty out/in changes **location** (and possibly **custody**, OQ-06), not **assignment**.
2. **Each facet has one source of truth**, the Inventory holding. Assignments, Maintenance and Reconciliation refer to holdings; they never copy facet values. *(Phase 2B: the holding is the **current** state and a projection of the Transactions ledger, which holds the immutable history of every facet value. See DATABASE_DESIGN §5.5.)*
3. **Still OPEN, and blocking for the database design:** the custodian type (person or appointment), the organizational level at which ownership is recorded, the definition of "store strength" (all OQ-06), and what a **team** assignment means for individual accountability (OQ-23).

---

## 3. Module dependency graph

Arrows mean "depends on (uses the public contracts of)". The graph is **acyclic** and organized in levels; a module may only depend on modules at a **lower** level.

```
Level 7  Reporting       ──► read-only contracts of ALL modules
─────────────────────────────────────────────────────────────────────────────
Level 6  Assignments     ──► Transactions, Inventory, Identity, Personnel, Organization, Administration
         Maintenance     ──► Transactions, Approvals, Inventory, Identity, Personnel, Organization, Administration
         Reconciliation  ──► Transactions, Approvals, Inventory, Identity, Personnel, Organization, Administration
─────────────────────────────────────────────────────────────────────────────
Level 5  Transactions    ──► Approvals, Inventory, Identity, Personnel, Organization, Administration
─────────────────────────────────────────────────────────────────────────────
Level 4  Approvals       ──► Identity, Organization, Administration
─────────────────────────────────────────────────────────────────────────────
Level 3  Identity        ──► Personnel, Organization, Administration
         Inventory       ──► Personnel, Organization, Administration
─────────────────────────────────────────────────────────────────────────────
Level 2  Personnel       ──► Organization, Administration
─────────────────────────────────────────────────────────────────────────────
Level 1  Organization    ──► Administration
─────────────────────────────────────────────────────────────────────────────
Level 0  Administration  (no dependencies)
         Audit           (no dependencies; written by the Infrastructure interceptor)

Upward notifications (events, NOT dependencies):
  Approvals    ─ "approval completed/rejected" ─►  Transactions, Maintenance, Reconciliation
  Transactions ─ "document posted"             ─►  Assignments
  Transactions ─ "item returned defective"     ─►  Maintenance
  Transactions ─ "return short"                ─►  Reconciliation
```

**Explicit dependency table** (✔ = allowed dependency; everything else is forbidden):

| Module ↓ depends on → | Admin | Org | Pers | Ident | Inv | Appr | Trans | Assign | Maint | Recon | Audit | Report |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Administration | | | | | | | | | | | | |
| Organization | ✔ | | | | | | | | | | | |
| Personnel | ✔ | ✔ | | | | | | | | | | |
| Identity | ✔ | ✔ | ✔ | | | | | | | | | |
| Inventory | ✔ | ✔ | ✔ | | | | | | | | | |
| Approvals | ✔ | ✔ | | ✔ | | | | | | | | |
| Transactions | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | | | | | | |
| Assignments | ✔ | ✔ | ✔ | ✔ | ✔ | | ✔ | | | | | |
| Maintenance | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | | | | | |
| Reconciliation | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | | | | | |

*Phase 2B (V-17):* the database design added the Identity dependency to Transactions, Assignments, Maintenance and Reconciliation (maker/recorder actor columns), and the Organization dependency to Assignments, Maintenance and Reconciliation (scope units). All of these point to lower levels, so the graph remains acyclic. Notifications are now raised through Identity's contracts.
| Audit | | | | | | | | | | | | |
| Reporting | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | |

---

## 4. Rules preventing circular dependencies

1. **Levels rule.** A module may depend only on modules at a lower level (§3). Adding a dependency that points upward or sideways requires an ADR.
2. **Events go up, calls go down.** When a lower-level module must cause something in a higher-level module (e.g. Approvals → Transactions "approval completed", Transactions → Maintenance "item returned defective"), the lower module **publishes an event defined in its own contracts**, and the higher module **subscribes**. The lower module never references the higher one.
3. **Reference by identifier.** Domain objects never hold object references to another module's domain objects — only IDs. This removes the most common source of hidden coupling.
4. **Contracts only.** Cross-module code may only use types in `Application/<Module>/Contracts`. Domain, internal Application and Infrastructure types of another module are off-limits.
5. **Own tables only.** A module's persistence code reads and writes only its own tables. Joins across modules are performed in Reporting read queries only, and only through approved read views/queries (ADR-12).
6. **Automated enforcement.** Rules 1, 3, 4 **and 5** are verified by architecture tests on every build (ADR-17). For rule 5, types in `Infrastructure.<Module>` may only depend on `Domain.<Module>` and `Domain.SharedKernel` entity types, plus a test that every table name carries its owning module's prefix. *(Strengthened in review, F-M10. v0.1 relied on convention and code review.)*
7. **Cross-cutting concerns are not modules.** Current user, clock, unit of work and audit capture are shared abstractions in the Application/Infrastructure common areas, so modules do not acquire dependencies on Identity or Audit just to obtain them.

---

## 5. Cross-module communication approach

All communication is **in-process and synchronous within one database transaction** (ADR-04, ADR-10). There is no message broker, no outbox and no background bus in Phase 1.

| Mechanism | When used | Example |
|---|---|---|
| **Contract query** | A module needs read-only data owned by a lower module. | Transactions asks Organization "is store S within unit U?" |
| **Contract command** | A module needs a lower module to change its own data. | Transactions asks Inventory to post ledger movements; Maintenance asks Inventory to set an item "unavailable". |
| **In-process event** | A lower module must notify a higher module without depending on it. | Approvals publishes "approval completed"; Transactions posts the document. Transactions publishes "return short"; Reconciliation opens a discrepancy. |
| **Background check (scheduled, in-process)** | Time-based conditions. | Assignments detects tenure expiry; Maintenance detects inspections due and lots near or past expiry (via the Inventory contract); Transactions detects outstanding duty-out lines. All raise notifications through **Identity** (Phase 2B, V-02). Inventory raises none itself, because it sits at the same level as Identity. Background work runs as a defined **System actor** (so it can be audited) and in **one host process only**, so checks do not run twice if a second host such as WPF in-process ever exists. *(Review, F-m4.)* |

**Transactional behaviour.** Event handlers run **before the unit of work commits**, inside the same SQLite transaction. If any handler fails, the whole operation rolls back, including audit rows. This is deliberate: in an accountability system, partially applied changes are worse than a rejected operation.

**Event discipline.** Events carry identifiers and the minimum facts needed; handlers re-read what they need through contracts. Events are named in the past tense and are owned by the publishing module's contracts.

## Registration (added 2026-12)
`Application/Modules/Registration` (soldier records with verification) sits above Personnel and Approvals, because Personnel
(level 2) must not depend on Approvals (level 4). It owns no tables.

## Permanent issue workflow W1 (added 2026-12)
`Application/Modules/Demands` (existing module, level above Transactions, Assignments and Approvals) now also owns the six W1 tables
`dmd_permanent_issue`, `dmd_issue_reservation`, `dmd_issue_order`, `dmd_issue_handover`, `dmd_issue_event` and `dmd_delegation`.
No new module and no new dependency direction were added.

- **Calls go downward only:** Demands calls Approvals (the 7-step chain), Transactions (the issue voucher and its posting),
  Assignments (the charge record), Inventory (serial state), Identity (permissions, notifications) and Personnel/Organization (reads).
- **Events go up:** `PermanentIssueApprovalHandler` reacts to approval events published by Approvals. It must not depend on
  `IssueHandoverService`, because that service reaches `DocumentService` → `ApprovalService` and would form a cycle; the handler
  therefore only sets the stage and the Issue Order, and the physical handover is a separate, explicit user step.
- **Approval never posts stock.** Approving the chain advances the stage; posting happens only at the witness step, through the
  existing posting engine, so no module other than Transactions writes the ledger.
- **Ammunition** reads (portal) use the Inventory and Transactions projections and need `amm.account`; they are separate from the
  W1 permissions (`dmd.reserve`, `hnd.*`, `dmd.urgent`, `dmd.roster.manage`) and from the HAV portal.
- Desktop clients reach all of this only through `/api` endpoints (`/api/permanent-issues`, `/api/issue-handovers`, `/api/delegations`,
  `/api/portals/hav|issue-desk|ammunition`); the generic demand endpoints refuse permanent demands (`dmd.permanent.controlled`).
