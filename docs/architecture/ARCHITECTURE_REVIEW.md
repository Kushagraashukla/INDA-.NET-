# Architecture Review — InventorySystem

| | |
|---|---|
| **Document status** | Review v1.1 — v1.0 independent critical review of Phase 1 architecture before database design; v1.1 adds the Phase 2B addendum (§10). Sections 1–9 are preserved as originally written. |
| **Date** | 2026-12-07 |
| **Documents reviewed** | [SYSTEM_ARCHITECTURE.md](SYSTEM_ARCHITECTURE.md) · [MODULE_BOUNDARIES.md](MODULE_BOUNDARIES.md) · [ARCHITECTURE_DECISIONS.md](ARCHITECTURE_DECISIONS.md) · [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) — all reviewed at v0.1 and corrected to v0.2 |
| **Evidence used** | The written brief [B]; the client meeting transcript [M]; repository state (empty `.slnx`, no `global.json`, CLI resolves SDK 11.0.100) |

**Method.** Each document was re-read in full and checked against [B] and [M], against the other documents, and against the known behaviour of .NET 10, EF Core and SQLite. Statements not traceable to a source were treated as suspect. **Nothing in this review answers a client question.** Unresolved matters are marked **OPEN**.

**Finding severity**

| Severity | Meaning |
|---|---|
| **Critical (F-C)** | Contradiction or gap that would cause a wrong data model or an unworkable plan if database design started now |
| **Major (F-M)** | Missing responsibility, unjustified rule, or technical risk that would cause rework or a weak control if not corrected |
| **Minor (F-m)** | Clarity, consistency or implementation-level issue |

---

## 1. Executive assessment

The **overall shape is sound and proportionate**: a modular monolith on one SQLite file, four layer projects with module folders, in-process communication, immutable posted records, a ledger with separated holding facets, and automatic audit capture. No microservices, brokers, CQRS stores, workflow engines or mediator libraries were introduced, and none are needed.

The review did find real defects in v0.1:

1. **A modelling contradiction.** The duty-out flow set the *assignment* facet, which contradicts the client's own example (CR-08).
2. **A planning contradiction.** The plan reached user acceptance testing and deployment with **no operator interface**.
3. **A missing rule with data-model consequences.** Nothing said whether back-dated entries may change **reports that were already printed and filed**.
4. **A plan that could not start.** The Phase 2 definition violated the plan's own gate rule.
5. **Unconfirmed rules.** Two business rules had been **invented** (approval conditions, a supervisor-acknowledgement procedure), and tamper evidence was overstated.

All of these are now corrected in the v0.2 documents (§5). They also show that the most important open matters are **client decisions, not technical ones**. Fourteen open questions block database design (§6).

**Verdict: NOT READY for Phase 2b (Database Design). READY for Phase 2a (Requirements Clarification).** See §9.

### 1.1 Architecture validation scorecard

| Criterion | Assessment | Notes |
|---|---|---|
| Clean Architecture dependency direction | ✅ Valid | Domain → nothing; Application → Domain; Infrastructure → Application/Domain; Api → Application (+ Infrastructure for composition only). Enforced by project references. |
| Modular monolith boundaries | ✅ Valid after correction | Acyclic level graph; events go up, calls go down. Rule 5 ("own tables only") was convention-only; now test-enforced (F-M10). |
| Separation of Domain / Application / Infrastructure / API | ✅ Valid | No business rule is placed in Api. Infrastructure is kept free of ASP.NET Core so it can be reused by WPF. |
| Future WPF compatibility | ✅ Valid, with one open dependency | Both integration options remain possible. The premature preference for in-process was withdrawn (F-C2). WPF on `net10.0-windows` can reference `net10.0` Application/Infrastructure libraries. |
| Offline-first operation | ✅ Valid | Loopback only, no outbound calls, self-contained runtime, local backups. Recovery-point loss on restore is now acknowledged (ADR-16). |
| SQLite + EF Core suitability | ✅ Suitable at this scale, with constraints | Known constraints (decimal, DateTimeOffset, no rowversion, table-rebuild migrations) are documented. Two gaps were added: write serialization (F-M5) and trigger loss during table rebuilds (F-M6). |
| Single-computer Phase 1 constraints | ⚠️ **Not resolved** | Dispersed company stores vs. one computer (OQ-03) is the most consequential open matter (F-C1). |
| Maintainability for a solo developer | ✅ Valid | 4 source + 5 test projects. Twelve modules are folders, not projects. |
| Extensibility without premature complexity | ✅ Valid after correction | GUID v7 is cheap insurance for CR-19. Invented approval conditions were removed (F-M4). The hash chain was demoted to a P4 decision. |

### 1.2 Over-engineering and unnecessary abstraction check

| Item | Verdict | Reason |
|---|---|---|
| 12 modules | **Keep** | Folders cost nothing. Each maps to a client-stated area. *Watch:* if Assignments turns out to be only tenure plus alerts after P2b, merge it into Transactions. |
| Generic Approvals engine | **Keep, bounded** | The client said approval authorities must be configurable and differ by level. Rule conditions beyond action + scope are removed until confirmed (F-M4). |
| Hash-chained audit | **Demote to an option** | Its value without an external anchor is limited (F-M8). Decide in P4. |
| In-house event dispatcher | **Keep** | Tens of lines; avoids a library dependency. |
| Repositories | **Keep, aggregate-specific only** | Needed because Application must not reference EF Core. **No generic repository** layer. |
| Generated-report log | **Keep** (recommendation, not requirement) | Cheap; supports the paper cross-reference (CR-16). |
| Separate DbContexts, outbox, MediatR, CQRS read store | **Correctly rejected** | No benefit in one process with one database file. |
| Audit "Domain" folder | **Remove** | Audit has no domain behaviour (F-m1). |

---

## 2. Critical findings

### F-C1 — Dispersed company stores vs. a single computer is unresolved and changes the data model

- **Evidence.** [M]: a battalion's six companies are "segregated at different places", each needs its own store, HQ acts as hub. [B]/CR-01: Phase 1 is a single computer. A-01 assumes one installation per battalion.
- **Problem.** The two statements are only compatible if **company-store events are entered somewhere other than where they happen, and later than they happen**. Three outcomes are possible, and each produces a different design:

  | If… | Then the design needs… |
  |---|---|
  | One computer at HQ; company registers are entered later | Back-dating as the **normal** case, not the exception; a distinction between the user who keys the entry and the person responsible for it; source-register references; batch entry |
  | One installation per company | Multiple independent databases. Moving an HQ-owned item between companies then requires **synchronization**, which is out of scope (CR-19) |
  | Company stores are recorded in the system only as aggregate positions | A different granularity for Transactions |
- **Status.** **OPEN (OQ-03), BLOCKER.** Supporting questions OQ-21, OQ-25 and OQ-28 were added or re-classified because of it. The §6.2 flow in SYSTEM_ARCHITECTURE now states that the maker's identity depends on this.

### F-C2 — The plan reaches acceptance testing and deployment with no operator interface

- **Evidence.** [B]: "No frontend initially"; WPF later. IMPLEMENTATION_PLAN v0.1: P14 includes "user acceptance testing with the client" and operator guides; WPF is P15. [M]: the development team already demonstrated a UI prototype.
- **Problem.** A Web API alone cannot be operated by storekeepers, and Swagger is not an operator interface. Either acceptance testing moves after WPF, or some other UI is used in Phase 1. That choice also decides the API authentication style (cookie vs token; CSRF if browser-based) and makes the v0.1 lean towards in-process WPF premature.
- **Status.** Corrected: OQ-26 added; ADR-14 preference withdrawn; P4 and P14 now depend on OQ-26. The decision itself is **OPEN**. It is classified as an implementation-time question because it does not change the data model.

### F-C3 — The holding-facet model contradicted the client's own example

- **Evidence.** CR-08 / [M]: a weapon issued in a soldier's name moves with the soldier to Alpha Company, is deposited in the Alpha store, and goes out and in for daily duty, **while remaining issued to that soldier**. SYSTEM_ARCHITECTURE v0.1 §6.2: duty out sets "assignment → person".
- **Problem.**
  - Duty out was conflating **assignment** (long-lived) with **location** (and possibly custody). Built that way, the database would lose the personal issue each time an item was deposited.
  - v0.1 also left the *assignment* concept with **two potential owners**: the Inventory holding facet and the Assignments module's lifecycle. That invites two sources of truth.
  - "Custody", "ownership level" and "store strength" were not operationally defined.
- **Status.**
  - Corrected: the flow no longer sets assignment; a single source of truth is declared (Inventory holding); Assignments keeps no copy (MODULE_BOUNDARIES §1.7, §2; ADR-06).
  - Still **OPEN**: the remaining semantics (OQ-06 extended; OQ-23 extended with team accountability). Both are blockers.

### F-C4 — Back-dated entries vs. printed and filed reports: no rule, and data-model consequences

- **Evidence.** CR-15/CR-16: the Parade State is printed daily and filed in the physical register. A-06/ADR-11: late entry from paper is expected. F-C1 may make it routine.
- **Problem.**
  - Current balances are unaffected by entry order. **Point-in-time positions are affected:** a back-dated entry silently changes a day whose Parade State is already filed.
  - For serialized items, inserting a past movement can create an **impossible history** (an item out on duty twice without a return in between).
  - The design must know whether past periods can be **closed** and how late corrections are dated. Inventing that rule would violate the brief.
- **Status.** OQ-25 added (blocker) alongside OQ-21. ADR-06 now records the timeline-validation requirement. A timeline-validity test theme was added. Rules are **OPEN**.

### F-C5 — Phase 2 as defined could never start

- **Evidence.** IMPLEMENTATION_PLAN v0.1 gate rule: "blocking questions … must be answered before that phase starts". The same document's P2 listed ten blocking questions, none answered.
- **Status.** Corrected: P2 is split into **P2a Requirements Clarification** and **P2b Database Design**. Later phase numbers are unchanged. P2b may proceed **per module** once that module's blockers are answered (readiness in §8).

---

## 3. Major findings

| ID | Finding | Evidence | Correction / status |
|---|---|---|---|
| **F-M1** | **Maker-checker scope for master data is missing.** v0.1 applied approvals only to transactions, maintenance and reconciliation. The client asked that edits to manually entered data (e.g. identifying numbers) show who edited and who approved. | [M] | OQ-27 added (**blocker**: if master-data changes must be approved before taking effect, owning modules must store *pending* versions). Noted in MODULE_BOUNDARIES §1.9. **OPEN.** |
| **F-M2** | **No distinction between "recorded by" and "responsible person", and no source-register reference.** It is needed for paper cross-reference (CR-16) and for the likely HQ-entry scenario (F-C1). | [M], CR-16 | OQ-28 added (**blocker**: affects fields on every operational record). **OPEN.** |
| **F-M3** | **Authorized holdings (the "static" inventory) had no owning module**, only a question. | [M] "how many weapons are authorized" | Provisional ownership recorded *if confirmed*: Inventory, separate from actual holdings, compared only in Reporting (MODULE_BOUNDARIES §1.5). OQ-24 stays a **blocker**. |
| **F-M4** | **Invented business rule:** ADR-08 proposed approval conditions "such as controlled items or quantity threshold". No source states this. | — | Removed. Rule shape is now action type + organizational scope → steps. Further conditions OPEN (OQ-04). |
| **F-M5** | **Concurrent-write ordering not addressed.** EF Core SQLite transactions are deferred by default, so two writers can read the same last document number or last audit hash, giving duplicate numbers or a forked chain. This becomes real if a second host process (API service + WPF in-process) exists. | SQLite locking semantics | ADR-04: all write transactions use `BEGIN IMMEDIATE`. SYSTEM_ARCHITECTURE §7 row added. Test theme 10 added. |
| **F-M6** | **Append-only triggers can silently disappear.** EF Core implements many SQLite schema changes by rebuilding the table, which drops its triggers. | EF Core SQLite migration behaviour | ADR-04: migrations recreate triggers; automated test verifies triggers after all migrations (test theme 9). |
| **F-M7** | **Migration execution host unspecified.** Applying migrations at host start-up risks concurrent migration by two hosts and migration without backup. | ADR-04/16 v0.1 | ADR-16: an explicit installer/upgrade step applies migrations after a backup; hosts refuse to start on schema mismatch. |
| **F-M8** | **Tamper evidence overstated; restore not considered as a tampering vector.** An unkeyed hash chain can be recomputed by whoever edits the file. Restoring an old backup erases later records unnoticed. | ADR-09 v0.1 | ADR-09/16 and SYSTEM_ARCHITECTURE §9 amended: limitation stated. *Proposed* external anchor: chain digest printed on the filed Parade State (needs client agreement). Restores logged; backup manifests; restore as a privileged operation (two-person rule pending client confirmation). |
| **F-M9** | **Checklist templates were misplaced in Administration**, used only by Maintenance. Administration was becoming a catch-all. | MODULE_BOUNDARIES v0.1 §1.1 | Moved to Maintenance. "Junk drawer" guard rule added to Administration. P4 → P11 scope moved. |
| **F-M10** | **"Own tables only" was enforced only by convention**, the weak point of the single-DbContext decision. | MODULE_BOUNDARIES v0.1 §4 rule 6 | Now test-enforced: namespace dependency rules on `Infrastructure.<Module>`, plus a table-prefix test. |

---

## 4. Minor findings

| ID | Finding | Action |
|---|---|---|
| **F-m1** | Audit was given a Domain folder despite having no domain behaviour. | Removed from the Domain folder list; MODULE_BOUNDARIES §1.11 states the layers Audit uses. |
| **F-m2** | Inconsistency: SYSTEM_ARCHITECTURE §5.2 said Reporting reads "contracts"; MODULE_BOUNDARIES said "read views/queries". | Aligned: contracts **or** read-only reporting queries/views. |
| **F-m3** | ADR-11 invented a procedure ("require supervisor acknowledgement" on clock rollback). | Reworded to: detect, warn, log a security event. Any acknowledgement procedure is OPEN. |
| **F-m4** | Background checks had no defined audit actor and could run twice with two hosts. | System actor; single-host scheduling (MODULE_BOUNDARIES §5; P4 scope). |
| **F-m5** | Parade State "as on date" uses a local-date boundary while storage is UTC; the as-on time was undefined. | OQ-07 extended; ADR-11 note. |
| **F-m6** | SQLite `NOCASE` and `LIKE` case-insensitivity are ASCII-only. Searching or sorting non-ASCII text (e.g. Hindi names, if OQ-17 requires stored Hindi data) needs explicit handling. | No document change. **Carried as an input to P2b** (e.g. normalized search fields if required). |
| **F-m7** | EF Core stores `Guid` as TEXT in SQLite by default; larger indexes than BLOB. GUID v7 text still sorts in time order. | No document change. **Decide TEXT vs BLOB once in P2b** and apply uniformly. |
| **F-m8** | If the Phase 1 UI is browser-based (OQ-26), cookie authentication on loopback needs CSRF protection and Host-header validation. | No document change. **Carried to P4** with OQ-26. |
| **F-m9** | Spent cases might be accountable stock rather than only a count. | OQ-10 extended. |
| **F-m10** | xUnit has a current major version (v3) and an older one (v2). | No document change. Choose v3 in P3 — a version choice, not a new technology. |
| **F-m11** | Duty out/in volume (potentially hundreds of entries a day) was not considered. Per-entry approval or single-item entry would be unusable. | A-09 added (validate via OQ-04). P2b must support multi-person/multi-item entry. |

---

## 5. Recommended corrections — applied

All corrections below were **applied** to the v0.2 documents. Original content was preserved wherever still valid. No section, decision or question was deleted or renumbered. Every change is listed here.

### 5.1 SYSTEM_ARCHITECTURE.md

| # | Location | Change | Reason |
|---|---|---|---|
| S1 | Header | Status → v0.2 revised after review | Traceability |
| S2 | §1.5 | Added **A-09** (duty out/in is high-volume) | F-m11 |
| S3 | §4 module table | Administration: removed checklist templates; drivers CR-11, CR-17, A-07 | F-M9 |
| S4 | §4 module table | Maintenance: now includes checklist templates | F-M9 |
| S5 | §5.2 rule 3 | "Own tables only" is now test-verified | F-M10 |
| S6 | §5.2 rule 5 | Reporting may use contracts **or** read-only reporting queries/views | F-m2 |
| S7 | §6.2 | Duty out no longer sets *assignment*; custody marked OPEN; correction note added; maker identity marked OPEN (OQ-03, OQ-28) | F-C3, F-C1 |
| S8 | §7 | New row: write serialization (`BEGIN IMMEDIATE`) | F-M5 |
| S9 | §7 Time row | Back-dating vs filed reports marked OPEN (OQ-21, OQ-25) | F-C4 |
| S10 | §8 | New paragraph: Phase 1 user interface OPEN (OQ-26) | F-C2 |
| S11 | §9.1 | New row: restore as a tampering vector | F-M8 |
| S12 | §9.2 Integrity | Hash-chain limitation and proposed external anchor | F-M8 |
| S13 | §10 | CR-12 traceability → Maintenance (including checklist templates) | F-M9 |

### 5.2 MODULE_BOUNDARIES.md

| # | Location | Change | Reason |
|---|---|---|---|
| M1 | Header | Status → v0.2 | Traceability |
| M2 | §1.1 Administration | Checklist templates removed; "junk drawer" guard added | F-M9 |
| M3 | §1.5 Inventory | Authorized holdings: OPEN, provisional owner if confirmed | F-M3 |
| M4 | §1.7 Assignments | Single source of truth for the assignment facet | F-C3 |
| M5 | §1.8 Maintenance | Owns checklist templates; "two statuses, two owners" clarified | F-M9 |
| M6 | §1.9 Approvals | Scope of approvable subjects (master data) OPEN (OQ-27) | F-M1 |
| M7 | §1.11 Audit | No Domain-layer code | F-m1 |
| M8 | §2 | Facet rules clarified; remaining blocking semantics listed (OQ-06, OQ-23) | F-C3 |
| M9 | §4 rule 6 | Rule 5 now test-enforced (namespace rules + table prefix test) | F-M10 |
| M10 | §5 | Background checks: System actor, single host | F-m4 |

### 5.3 ARCHITECTURE_DECISIONS.md

| # | Location | Change | Reason |
|---|---|---|---|
| D1 | Header | Status → v0.2 | Traceability |
| D2 | §1 index | ADR-14 status → Pending (OQ-16, OQ-26) | F-C2 |
| D3 | ADR-04 | Added write serialization and trigger-survival rules | F-M5, F-M6 |
| D4 | ADR-06 | Single source of truth; duty out ≠ assignment; back-dating timeline issue | F-C3, F-C4 |
| D5 | ADR-08 | Removed invented rule conditions; conditions OPEN | F-M4 |
| D6 | ADR-09 | Limitation, proposed external anchor, restore events, decision point P4 | F-M8 |
| D7 | ADR-11 | Clock-rollback wording corrected; day-boundary note | F-m3, F-m5 |
| D8 | ADR-14 | Provisional in-process preference withdrawn pending OQ-26 | F-C2 |
| D9 | ADR-16 | Explicit migration step; schema-mismatch refusal; backup manifest; restore logging; recovery-point note | F-M7, F-M8 |
| D10 | ADR-18 | Checklist parameters owned by Maintenance | F-M9 |
| D11 | §3 intro | Note pointing to this review's classification; numbering preserved | Traceability |
| D12 | OQ-06, OQ-07, OQ-10, OQ-23 | Text **appended** (marked *[review]*); original wording kept | F-C3, F-m5, F-m9, F-C3 |
| D13 | §3 | **New** OQ-25, OQ-26, OQ-27, OQ-28 | F-C4, F-C2, F-M1, F-M2 |
| D14 | §4 pending table | Added rows for period closing, master-data approval, recorded-by/source reference, Phase 1 UI; hash-chain row extended | Consistency |

### 5.4 IMPLEMENTATION_PLAN.md

| # | Location | Change | Reason |
|---|---|---|---|
| I1 | Header | Status → v0.2 | Traceability |
| I2 | §1 structure | Audit removed from the Domain folder list (Audit and Reporting have no Domain code) | F-m1 |
| I3 | §2 overview diagram | P2 → P2a Clarification + P2b Database design | F-C5 |
| I4 | P1 | Outputs include this review; DoD includes completed review | Traceability |
| I5 | P2 | Split into P2a (answers) and P2b (design, per-module readiness); blocker list aligned with §6 of this review | F-C5 |
| I6 | P3 | Depends on P2b | F-C5 |
| I7 | P4 | Checklist templates moved out; write serialization, System actor, explicit migration step added; OQ-26 added as blocking | F-M9, F-M5, F-m4, F-M7, F-C2 |
| I8 | P11 | Checklist templates added | F-M9 |
| I9 | P14 | Depends on OQ-26 (acceptance testing needs an operator UI) | F-C2 |
| I10 | §3.2 | New test themes 9 (migration safety), 10 (write serialization), 11 (timeline validity) | F-M6, F-M5, F-C4 |

---

## 6. Open questions classified by priority

**Categories:**
- **BLOCKER** — must be answered before the database design of the affected module(s), because the answer changes tables, keys or relationships.
- **IMPL** — can be decided during implementation, because the answer changes configuration, logic or layout but not the data model, or the model already absorbs any answer.
- **FUTURE** — belongs to a later phase.

| ID | Topic | Category | Why |
|---|---|---|---|
| **OQ-01** | Requirements baseline document | **BLOCKER** | Without an agreed baseline, every table's traceability (P2b DoD) rests on a speech-to-text transcript. A formal document could contradict it. |
| **OQ-02** | Hierarchy levels and names | **IMPL** | Levels are already configuration data (dated parent links, configurable level types). Names, skipped levels or extra levels such as Section or Brigade are seed data. *One check should still be asked in P2a because it is cheap:* that each unit has exactly one parent at a time. If the client says otherwise (e.g. a unit simultaneously under two parents), this becomes a blocker. |
| **OQ-03** | Dispersed company stores vs one computer | **BLOCKER (critical)** | Decides granularity, timing and authorship of every operational record, and whether multiple databases exist (F-C1). |
| **OQ-04** | Approval matrix, transaction types, duty approval, numbering | **BLOCKER** (for the *transaction type list* and *whether duty out/in is an approvable document or a register entry*) | The document types and the duty-register model shape Transactions' structure. *Who* approves each step is configuration and could be settled later, but it is cheapest to collect in the same session. |
| **OQ-05** | Who approves corrections | **IMPL** | The correction mechanism (ADR-05) is the same whoever approves; the authority is an approval-matrix entry. |
| **OQ-06** | Custody holder, ownership level, store strength, custody on duty out | **BLOCKER** | Directly defines the holding facets, the core of the Inventory model (F-C3). |
| **OQ-07** | Parade State format, as-on time, states counted | **BLOCKER** (sample format only) | The Parade State is the primary daily output. A sample is needed to confirm the model **captures** every state it must count. Layout itself is IMPL. |
| **OQ-08** | Weekly report format | **IMPL** | Its stated contents (issued, received, fired, cases deposited) are already captured by confirmed transaction data; only layout remains. |
| **OQ-09** | Inspection checklist parameters | **IMPL** | Checklist templates are configuration; the model stores arbitrary parameters plus "Others". |
| **OQ-10** | Ammunition codification, spent-case rule, expired lots, plain-count stores, cases as stock | **BLOCKER** | Whether spent cases are stock items, and whether a plain-count tracking mode exists, determine Inventory and Reconciliation structures. |
| **OQ-11** | Meaning of a personnel flag | **IMPL** | The flag record exists either way; blocking further issues is a rule check. |
| **OQ-12** | Personnel record fields | **BLOCKER** | Defines the Personnel record and its natural key (e.g. service number uniqueness). |
| **OQ-13** | Passwords vs biometrics | **IMPL** (before P4) | Isolated in Identity; does not affect other modules' data. |
| **OQ-14** | Encryption at rest | **IMPL** (before first production data) | Changes the SQLite package and key handling, not the schema. |
| **OQ-15** | Library licensing policy | **IMPL** (before P13) | Affects the PDF library only. |
| **OQ-16** | WPF integration | **FUTURE** | Needed only before the WPF phase. Both options are supported. |
| **OQ-17** | Language of stored data and reports | **IMPL** — *but ask together with OQ-12* | Terminology storage is language-neutral. **If** names must be stored in two scripts, Personnel fields change; asking alongside OQ-12 avoids rework (see F-m6). |
| **OQ-18** | Backup media, frequency, retention | **IMPL** (before P14) | Operational configuration. |
| **OQ-19** | Notification delivery and recipients | **IMPL** | Notification storage is generic; recipients are configuration. |
| **OQ-20** | Prototype field definitions | **BLOCKER** | Fields such as *custody type* and *authorization reference* would add attributes and possibly concepts (authorization documents). Cheap to answer; costly to discover later. Also linked to OQ-26. |
| **OQ-21** | Back-dated entries allowed? limits? approval? | **BLOCKER** | Determines timeline validation, ordering keys and whether occurred-at is editable (F-C4). |
| **OQ-22** | Retention and archival | **IMPL** (before P14) | Archival can be added without changing the operational model. |
| **OQ-23** | Team permanence; team accountability | **BLOCKER** (because of the accountability part added in review) | Who is accountable for team-assigned items affects the assignment facet. Permanence alone would be IMPL. |
| **OQ-24** | Authorized holdings | **BLOCKER** | Adds a distinct concept with its own history; reports depend on it (F-M3). |
| **OQ-25** | Period closing / changes after reports are filed | **BLOCKER (critical)** | Determines how corrections are dated and whether past positions may change (F-C4). |
| **OQ-26** | Phase 1 user interface | **IMPL** (before P4) — *critical for the plan* | Does not change the data model, but decides API authentication, the WPF route and when acceptance testing can happen (F-C2). |
| **OQ-27** | Maker-checker for master data | **BLOCKER** | If yes, owning modules must hold pending versions of records (F-M1). |
| **OQ-28** | Recorded-by vs responsible person; source-register reference | **BLOCKER** | Adds fields to every operational record; tied to OQ-03 (F-M2). |

**Totals:** 14 BLOCKER (OQ-01, 03, 04, 06, 07, 10, 12, 20, 21, 23, 24, 25, 27, 28) · 13 IMPL (OQ-02, 05, 08, 09, 11, 13, 14, 15, 17, 18, 19, 22, 26) · 1 FUTURE (OQ-16).

**Recommended agenda for the P2a client session:** OQ-03 first, since it reframes OQ-21, OQ-25 and OQ-28; then OQ-06/OQ-23 (facets), OQ-04 (transaction types), OQ-27, OQ-24, OQ-10, OQ-12 + OQ-17, OQ-07 (bring paper samples), OQ-20, OQ-01. OQ-02 and OQ-26 should be asked in the same session because they are cheap to answer.

---

## 7. Architecture risks and mitigations

| ID | Risk | Likelihood / impact | Mitigation | Status |
|---|---|---|---|---|
| R-01 | Design built on a wrong deployment assumption (OQ-03) | High / High | Treat as the first P2a question; P2b blocked for Transactions and Organization stores until answered | OPEN |
| R-02 | Back-dated or late entries make filed reports disagree with the system | High / High | Occurred-at vs recorded-at (ADR-11); timeline validation (ADR-06); period-closing rule once confirmed (OQ-25); report log shows when a report was generated | OPEN (rule) |
| R-03 | Maker-checker unusable for high-volume duty entries, or bypassed in practice | Medium / High | A-09; confirm which actions need a checker (OQ-04); batch entry; maker ≠ checker enforced in Domain | OPEN (scope) |
| R-04 | Approval authorities misconfigured, blocking or loosening control | Medium / High | Matrix as audited data; fail-safe default; "who can approve what" report; tests for the seed rule set | Mitigated by design |
| R-05 | Approved history silently altered | Low / Critical | Immutable posted records (ADR-05); append-only triggers that survive migrations (F-M6); audit in the same transaction | Mitigated by design |
| R-06 | Direct editing of the database file | Medium / High | OS permissions, BitLocker; encryption at rest (OQ-14); hash chain + printed anchor (proposed, F-M8). **Residual:** a privileged local administrator cannot be fully prevented from tampering on a single offline PC; the goal is detection | Partially mitigated; residual accepted pending client view |
| R-07 | Restore of an old backup erases records | Medium / High | Restore logging, backup manifests, privileged restore; paper registers as recovery source | Mitigated by design; two-person rule OPEN |
| R-08 | Data loss from disk failure or theft of the single PC | Medium / Critical | Scheduled backups to separate media; tested restore; recovery-point awareness (ADR-16); media/frequency OPEN (OQ-18) | Partially mitigated |
| R-09 | Concurrent writes produce duplicate numbers or a broken chain | Low / Medium | `BEGIN IMMEDIATE` (ADR-04); test theme 10 | Mitigated by design |
| R-10 | No operator interface for Phase 1 acceptance testing | High / High | OQ-26 before P4; P14 depends on it | OPEN |
| R-11 | Module boundaries erode inside the shared projects and DbContext | Medium / Medium | Architecture tests including the own-tables rule (F-M10) | Mitigated by design |
| R-12 | Report formats change after implementation | Medium / Medium | Samples collected in P2a (OQ-07, OQ-08); report data assembly separated from rendering (ADR-12) | Partially mitigated |
| R-13 | Scope creep in ammunition functionality beyond administrative accounting | Low / High | No ammunition module (ADR-07); scope statement in SYSTEM_ARCHITECTURE §1.4; reviewer checks against CR-11 | Mitigated by design |
| R-14 | Wrong SDK used (11.0.100 currently resolves) | High / Low | `global.json` in P3 (ADR-03); P3 DoD checks `dotnet --version` | Planned |
| R-15 | Solo-developer bandwidth | Medium / Medium | Four projects; phases gated; P10–P13 parallelisable; merge Assignments into Transactions if it proves thin | Managed |

---

## 8. Database-design readiness assessment

### 8.1 Domain concept separation

| Concept | Owner | Separated correctly? | Ready for DB design? |
|---|---|---|---|
| Organizational ownership | Inventory (holding facet) | Yes | **No** — ownership level OPEN (OQ-06) |
| Physical location | Inventory (holding facet); stores/locations in Organization | Yes | **Partly** — store topology depends on OQ-03 |
| Custody | Inventory (holding facet) | Yes, after F-C3 | **No** — custodian type OPEN (OQ-06) |
| Individual / team assignment | Inventory facet (single source of truth); lifecycle in Assignments; teams in Personnel | Yes, after F-C3 | **No** — team accountability OPEN (OQ-23) |
| Serialized inventory | Inventory (register, tracking mode 1) | Yes | Yes, subject to OQ-27 (approval of register corrections) |
| Quantity-based inventory | Inventory (lot-tracked and plain count) | Yes | **No** — plain-count mode and spent cases OPEN (OQ-10) |
| Authorized holdings | Inventory, *if confirmed* | Yes (provisional) | **No** — OQ-24 |
| Administrative transactions | Transactions | Yes | **No** — types, duty model, back-dating, source reference (OQ-04, OQ-21, OQ-25, OQ-28) |
| Maintenance history | Maintenance (including checklist templates); availability in Inventory | Yes, after F-M9 | **Mostly** — source reference (OQ-28) |
| Approval workflows | Approvals (generic) | Yes | **Mostly** — generic requests/decisions ready; subject scope depends on OQ-27 |
| Reconciliation | Reconciliation | Yes | **No** — spent-case and stock rules (OQ-10), source reference (OQ-28) |
| Audit history | Audit (Infrastructure capture) | Yes | Yes — leave room for a chain hash |

**No module was found owning data that belongs elsewhere**, apart from checklist templates (corrected, F-M9). The duplicate-ownership risk for assignment was removed (F-C3).

### 8.2 Readiness per module

| Module | Readiness | Outstanding blockers |
|---|---|---|
| Administration | ✅ READY | — |
| Audit | ✅ READY | — (chain hash decided in P4; reserve the field) |
| Identity | ✅ READY (basic accounts, roles, permissions) | Biometrics is IMPL (OQ-13) |
| Organization | ⚠️ PARTIAL | Store/location topology (OQ-03); single-parent check (OQ-02) |
| Approvals | ⚠️ PARTIAL | Subject scope (OQ-27); duty approval (OQ-04) |
| Maintenance | ⚠️ PARTIAL | Source reference (OQ-28) |
| Personnel | ❌ NOT READY | OQ-12, OQ-27 (+ OQ-17 names) |
| Inventory | ❌ NOT READY | OQ-06, OQ-10, OQ-24, OQ-27, OQ-21/25 |
| Transactions | ❌ NOT READY | OQ-03, OQ-04, OQ-21, OQ-25, OQ-28 |
| Assignments | ❌ NOT READY | OQ-06, OQ-23 |
| Reconciliation | ❌ NOT READY | OQ-10, OQ-28 |
| Reporting | n/a (owns no business data) | OQ-07 sample needed to validate other modules |
| Cross-cutting conventions | ✅ READY | Naming, prefixes, UTC, integer quantities, version columns, GUID storage (F-m7) |

The six modules marked NOT READY hold the core accountability data. Designing the ready modules first saves little, and their designs would need re-checking once the core is known.

---

## 9. Final recommendation

### **NOT READY for Phase 2b — Database Design.**

### **READY for Phase 2a — Requirements Clarification.**

**Rationale.**
- The architecture itself is sound and, after the v0.2 corrections, internally consistent.
- The blockers are **client decisions** that determine the shape of the core records: deployment topology, holding-facet semantics, back-dating and period closing, master-data approval, and authorship of entries.
- Designing tables now would either guess those answers, which the brief forbids, or produce a model that is rewritten after the client session.

**Conditions for READY (Phase 2b):**
1. OQ-03, OQ-06, OQ-21, OQ-25 and OQ-27 answered and recorded, as a minimum for the core.
2. Remaining blockers (OQ-01, OQ-04, OQ-07, OQ-10, OQ-12, OQ-20, OQ-23, OQ-24, OQ-28) answered, **or** explicitly deferred by the development lead with the affected modules excluded from P2b.
3. Answers promoted to CR entries, and affected ADRs updated.

**Optional, at the development lead's discretion:** Phase 2b may start for the modules marked ✅ READY in §8.2 (Administration, Audit, basic Identity, cross-cutting conventions) while clarification proceeds. The architect recommends this only if the client session is delayed.

---

## 10. Phase 2B addendum (2026-12-08)

### 10.1 What changed since the recommendation in §9

§9 recommended **NOT READY for Phase 2b** until the client answered 14 blocking questions. The development lead then **directed** that Phase 2B proceed without waiting for client answers: ambiguities are to be resolved by practical, reversible, configurable **provisional architectural decisions**, documented and never presented as client requirements. That direction replaces the §9 gate for this phase. §9 is left unchanged as the record of the review's original recommendation.

### 10.2 Blocking questions and their provisional decisions

| Blocker (§6) | Provisional decision | Kind of decision |
|---|---|---|
| OQ-01 baseline | PD-17 | Brief + transcript + PD register |
| OQ-03 dispersed stores vs one computer | PD-01 | **Directed** by the development lead |
| OQ-04 transaction kinds, duty approval | PD-02 | Architect, configurable |
| OQ-06 custody, ownership level, store strength | PD-04 | **Directed** principle; relational design by architect |
| OQ-07 Parade State content | PD-05 | Architect, labels and as-on time configurable |
| OQ-10 ammunition accounting, spent cases | PD-06 | **Directed** scope; design by architect |
| OQ-12 personnel fields | PD-08 | **Directed** (minimal data) |
| OQ-20 prototype fields | PD-10 | Architect |
| OQ-21 back-dating | PD-11 | Architect, configurable window |
| OQ-23 team accountability | PD-12 | Architect, reversible |
| OQ-24 authorized holdings | PD-13 | **Directed** |
| OQ-25 period closing / filed reports | PD-14 | **Directed** principle; design by architect |
| OQ-27 master-data approval | PD-15 | Architect |
| OQ-28 recorded-by vs responsible person | PD-16 | Architect |

Non-blocking questions with provisional decisions: OQ-02 (PD-18), OQ-05 (PD-03), OQ-09 (PD-22), OQ-11 (PD-07), OQ-13 (PD-19), OQ-17 (PD-09), OQ-18 (PD-24, partial), OQ-19 (PD-21), OQ-22 (PD-23).
**Still open:** OQ-08 (weekly report layout), OQ-14 (encryption at rest), OQ-15 (library licensing), OQ-16 (WPF integration), OQ-26 (Phase 1 UI). None affects the schema.

All question IDs and wording are preserved; status per question is in ARCHITECTURE_DECISIONS §5.

### 10.3 Architecture changes made during database design

The design surfaced five places where the v0.2 module ownership would have needed **upward** foreign keys. Each was fixed by moving ownership, never by dropping referential integrity (ADR-21):

| ID | Change | Documents updated |
|---|---|---|
| V-01 | Appointment holders: Organization → Personnel | MODULE_BOUNDARIES §1.2, §1.3; IMPLEMENTATION_PLAN P6 |
| V-02 | Notifications: Administration → Identity | MODULE_BOUNDARIES §1.1, §1.4, §5; SYSTEM_ARCHITECTURE §4; IMPLEMENTATION_PLAN P4 |
| V-03 | Stock ledger: Inventory → Transactions (Inventory keeps the holdings projection) | MODULE_BOUNDARIES §1.5, §1.6, §2; SYSTEM_ARCHITECTURE §4; ADR-06; IMPLEMENTATION_PLAN P7, P9 |
| V-04 | Accounting/reporting periods owned by Transactions | MODULE_BOUNDARIES §1.6; IMPLEMENTATION_PLAN P9 |
| V-05 | No generic created-by columns; audit trail is the source of who/when | ADR-21 |
| V-17 | Added downward dependencies (Transactions/Assignments/Maintenance/Reconciliation → Identity; Assignments/Maintenance/Reconciliation → Organization) | MODULE_BOUNDARIES §1.6–§1.10, §3 |

The dependency graph remains **acyclic**; the layer rules are unchanged.

### 10.4 Updated risks

| ID | Risk | Mitigation |
|---|---|---|
| R-01 *(updated)* | Design built on a wrong deployment assumption | Now **provisionally decided** (PD-01). The store model already holds per-store data, so a later multi-device approach would add synchronization rather than redesign business tables. Residual risk remains until the client confirms. |
| R-02 *(updated)* | Late entries disagree with filed reports | PD-11 + PD-14: back-dating window, closed periods, stored reports with watermarks, affected-report detection |
| **R-16** *(new)* | Provisional decisions differ from what the client later says | Every PD is configuration or additive (DATABASE_DESIGN §12, reversibility column). Client answers are recorded in P2a when they arrive and promoted or amended |
| **R-17** *(new)* | Some integrity rules are domain-enforced (lookup list membership, kind-specific requirements) | Domain tests per rule (DATABASE_DESIGN RR-02, RR-03) |

### 10.5 Readiness after Phase 2B

| Area | Status |
|---|---|
| Database design for all 12 modules | **Complete** (60 tables), built on provisional decisions |
| Remaining open items affecting implementation | OQ-26 (before P4), OQ-14 (before production data), OQ-15 (before P13), OQ-16 (before WPF) |
| Recommendation | Database design is **complete and internally consistent**. Ready for the development lead's approval, after which P3 (Solution Foundation) can start. Client confirmation of the PD register remains advisable at the earliest opportunity. |

---

## Appendix A — Consistency verification (v0.2)

Checked across all five documents after the corrections:

| Check | Result |
|---|---|
| Every ADR-nn referenced is defined (ADR-01 … ADR-20) | Pass |
| Every OQ-nn referenced is defined (OQ-01 … OQ-28); none renumbered or removed | Pass |
| Every CR-nn referenced is defined (CR-01 … CR-20) | Pass |
| Every A-nn referenced is defined (A-01 … A-09) | Pass |
| Checklist template ownership is Maintenance everywhere (SYSTEM_ARCHITECTURE §4/§10, MODULE_BOUNDARIES §1.1/§1.8, ADR-18, P4/P11) | Pass |
| Phase numbering (P1, P2a, P2b, P3–P15) is consistent | Pass |
| Blocker list in IMPLEMENTATION_PLAN P2b matches §6 of this review | Pass |
| The duty out/in description no longer sets the assignment facet anywhere | Pass |
| No document contains database tables, ER diagrams, entities, DTOs or migrations | Pass |
