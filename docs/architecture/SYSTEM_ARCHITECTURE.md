# System Architecture — InventorySystem

| | |
|---|---|
| **Document status** | DRAFT v0.3 — v0.2 revised after architecture review ([ARCHITECTURE_REVIEW.md](ARCHITECTURE_REVIEW.md)); v0.3 module table aligned with the Phase 2B database design ([../database/DATABASE_DESIGN.md](../database/DATABASE_DESIGN.md)). Awaiting approval. |
| **Date** | 2026-12-07 |
| **Companion documents** | [MODULE_BOUNDARIES.md](MODULE_BOUNDARIES.md) · [ARCHITECTURE_DECISIONS.md](ARCHITECTURE_DECISIONS.md) · [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) |

---

## 0. How to read this document

Every statement in this blueprint is tagged with one of the following labels. Nothing tagged other than **CR** should be treated as a client requirement.

| Tag | Meaning |
|---|---|
| **CR-nn** | **Confirmed requirement** — stated by the client or in the project brief. Source is cited. |
| **AR** / **ADR-nn** | **Architecture recommendation** — a technical decision proposed by the architect. Detailed in ARCHITECTURE_DECISIONS.md. |
| **A-nn** | **Assumption** — the architect's working interpretation where the sources are silent or ambiguous. Must be validated. |
| **OQ-nn** | **Open question** — requires client confirmation before the affected area is designed in detail. |

### 0.1 Requirement sources inspected

| Source ID | Source | Notes |
|---|---|---|
| **[B]** | Project brief provided by the development lead in the design sessions (functional domain list and architectural constraints). | Primary written source. |
| **[M]** | Client meeting transcript (`meetingMajorVikram.txt`, located on the developer's Desktop, outside the repository). | Speech-to-text transcript, mixed Hindi/English. Several terms are garbled (see A-05). Used as evidence of business workflow. |
| — | Formal requirements document | **Not found** in `E:\Projects\InventorySystem` or nearby folders. See **OQ-01**. |

### 0.2 Repository state at the time of writing

| Item | Finding |
|---|---|
| Solution | `InventorySystem.slnx` exists and is empty (`<Solution />`). |
| Projects | None. |
| Source code | None. |
| `global.json` | **Absent.** Inside the project folder the .NET CLI currently resolves **SDK 11.0.100**, not the intended 10.0.404. Pinning is planned in Phase 3 — Solution Foundation (see ADR-03, IMPLEMENTATION_PLAN P3); it was not done now because Phase 1 forbids configuration changes. |
| Installed SDKs | 10.0.404, 11.0.100 |
| Installed runtimes | Microsoft.NETCore.App / AspNetCore.App / WindowsDesktop.App 10.0.15 and 11.0.0 |
| Source control | The folder is **not** a git repository. |

---

## 1. System objectives and scope

### 1.1 Purpose

InventorySystem is an **organizational inventory management and accountability application**. It replaces manual registers for recording, approving and auditing the holding, movement, assignment, maintenance and reconciliation of organizational equipment and stores, including **administrative accounting of ammunition stock**.

It is **not** a commercial inventory system (CR-20).

### 1.2 Confirmed requirements

| ID | Requirement | Source |
|---|---|---|
| CR-01 | Phase 1 runs **offline on a single computer** with no cloud or network dependency. Data entry is manual (no IoT/network data capture). | [B] [M] |
| CR-02 | Technology: **.NET 10 LTS**, SDK **10.0.404** pinned via `global.json`, C#, ASP.NET Core Web API, EF Core, SQLite, xUnit. | [B] |
| CR-03 | **Modular monolith**; clean separation of Domain, Application, Infrastructure and Presentation; Domain and Application independent of ASP.NET Core and WPF. | [B] |
| CR-04 | A **WPF desktop client** will follow later. It must not be implemented now. | [B] |
| CR-05 | **Configurable organizational hierarchy** (Command, Corps, Division, Battalion, Company, Platoon concepts) with **multiple locations and stores**. Operational focus is the battalion: a central store at battalion headquarters distributes to stores held by companies that are physically dispersed ("hub and spoke"). | [B] [M] |
| CR-06 | **Personnel master records**, created and maintained only by authorized users. No self-registration and no request creation by personnel. Entries are made by the responsible NCO, not by the individual soldier. | [B] [M] |
| CR-07 | **Inventory master records**; **serialized and non-serialized** items; stock records and organizational holdings. Items are identified by manually entered identifiers (e.g. serial, part or chassis number). | [B] [M] |
| CR-08 | **Physical location, custody, ownership and assignment are separate concepts.** Example from the client: an item belonging to the HQ company and issued in a person's name moves with that person to Alpha Company, where it is temporarily counted in Alpha Company's store strength while remaining HQ property. | [B] [M] |
| CR-09 | **Individual and team assignments.** A team can be created with any size and any name. An assignment has a **tenure**; when the tenure ends and the item has not been returned, the system raises a notification. | [B] [M] |
| CR-10 | **Administrative in/out transactions** recorded by authorized users; transaction history preserved. Includes a **daily duty out/in register**: issuing an item for duty reduces the store's count, the out and in **times** are recorded, an item not returned shows as a **deficit**, and the **condition on return** is recorded ("all correct" or defect reported). | [B] [M] |
| CR-11 | **Ammunition is limited to administrative stock accounting, recordkeeping, discrepancy tracking and audit.** Ammunition is **counted in rounds**, not by serial number; it is received in boxes identified by **lot number** and has an **expiry date**; categories (e.g. first-line and training) are to be codified; issued and returned counts are recorded; **spent cases** are deposited and counted. | [B] [M] |
| CR-12 | **Maintenance and inspection records** with administrative status tracking: **monthly routine maintenance**; **before-firing inspection** (including lot/expiry check of training ammunition); periodic **technical inspections** (monthly, quarterly, half-yearly, yearly) based on a **configurable checklist** of parameters plus "Others". A defective item is registered on return, marked unavailable and placed under maintenance; the armorer inspects it; **a separate approval is required when maintenance is complete**; a replacement is issued separately. | [B] [M] |
| CR-13 | **Configurable approval matrix**; **maker-checker separation**; **no silent changes to approved records**. The system records who made each entry or edit and who approved it. Corrections of erroneous entries require approval. The approval hierarchy differs between battalion HQ level and company level. | [B] [M] |
| CR-14 | **Audit and reconciliation**: before/after change history, user identity and timestamps; discrepancy tracking and correction history. A missing item raises an alert; reconciliation goes through maker-checker; the responsible person is **flagged** for the period with the issue recorded. Escalation to higher authorities happens outside the system. | [B] [M] |
| CR-15 | **Reports**: Daily **Parade State** (position of arms and ammunition as on date, printed and filed in the physical register), administrative inventory reports, maintenance and inspection reports, audit and reconciliation reports, a **weekly report** (issued, received, fired, cases deposited). **PDF and Excel export.** | [B] [M] |
| CR-16 | The **manual/paper process continues alongside** the system; manual intervention cannot be eliminated. | [M] |
| CR-17 | **Terminology (nomenclature of headings) must be configurable** by an authorized user. | [M] |
| CR-18 | The client UI is expected to offer English and Hindi, adjustable text size and themes. This is a **presentation concern** for the future client; the backend must not block it. | [M] |
| CR-19 | Later phases may consolidate data from several battalions to brigade level through reports and returns over an approved network. **Out of scope for Phase 1**; the design must not preclude it. | [M] |
| CR-20 | Do **not** introduce commercial concepts (Sales, Customers, Suppliers, Purchasing, Product SKUs) without a justified requirement. | [B] |

### 1.3 Roles named by the client (authorities not yet confirmed)

The meeting names these roles: **Commanding Officer (CO)**, **Second-in-Command (2IC)**, **Adjutant**, **Quartermaster (QM)** — described as head of the arms and ammunition inventory and responsible for requisitions, with the 2IC/Adjutant able to act in the QM's place — **Company Commander** (owns the company's inventory and answers to the CO), **JCO** (supervises maintenance management), **Course NCO** (issues items, maintains in/out entries, acts as data-entry operator / maker) and **Armorer** (technical inspection entries).

The exact **approval authority of each role per action is ambiguous in the transcript** and must be confirmed (**OQ-04**, **OQ-05**). The architecture therefore treats roles and approval rules as **configuration data**, not code (ADR-08).

### 1.4 Out of scope for Phase 1

- Any network, cloud, synchronization or multi-site operation (CR-01, CR-19).
- WPF client implementation (CR-04).
- Biometrics, IoT, barcode/RFID capture devices (pending **OQ-13**).
- Requisition workflows with higher depots (assumed out of scope, **A-08**).
- AI features (mentioned informally in the meeting as a future possibility; no requirement).
- Any ammunition function beyond administrative accounting (CR-11). In particular: no technical, ballistic, handling, storage-safety or operational planning data.
- Commercial concepts (CR-20).

### 1.5 Assumptions

| ID | Assumption | Validate via |
|---|---|---|
| A-01 | One installation serves **one battalion (unit)**. Higher echelons (Command, Corps, Division, Brigade) are configured as reference data for context and reporting headers only. | OQ-03 |
| A-02 | The computer's clock is normally correct; the system still detects obvious clock rollback (ADR-11). | OQ-21 |
| A-03 | The user base is small (tens of users, not hundreds) sharing one computer; concurrent use is rare. | OQ-03 |
| A-04 | General stores that are neither serialized nor lot-tracked are recorded by **count only**. | OQ-10 |
| A-05 | Speech-to-text terms in [M] are interpreted as: "IHC" = Integrated HQ / top level, "code" = Corps, "trigger" = Brigade, "talent" = Battalion, "kote/coat" = unit or company armoury store, "khokha" = spent cartridge case, "aalu" = a placeholder word the client used for "item". | OQ-02 |
| A-06 | Some entries will be made **after the event** from paper registers (CR-16). The system therefore records **when the event occurred** separately from **when it was recorded**. | OQ-21 |
| A-07 | Notifications (tenure expiry, missing items) are **in-application only**; there is no email/SMS in an offline environment. | OQ-19 |
| A-08 | Requisition from higher depots is recorded only as a **receipt** when stock arrives; the requisition workflow is not modelled. | OQ-04 |
| A-09 | Daily duty out/in is **high-volume** (potentially up to the unit's strength per day, given ~800–1,000 personnel mentioned in [M]). Entry must therefore support recording many persons/items in one operation. *(Added in review.)* | OQ-04 |

---

## 2. Architectural style and justification

**Style: Modular Monolith with Clean Architecture layering** (CR-03; ADR-01, ADR-02).

| Driver | Why this style fits |
|---|---|
| Offline, single computer (CR-01) | A single process and single database file is the simplest thing that can run reliably with no network. Microservices would add network hops, deployment units and failure modes with zero benefit. |
| One developer (brief) | One solution, one build, one deployable, one database. Modules give structure without operational cost. |
| Strict accountability (CR-13, CR-14) | A single database allows **every business change and its audit record to be committed in one atomic transaction**. Distributed designs cannot guarantee this cheaply. |
| Future WPF client (CR-04) | Clean Architecture keeps business rules in Domain/Application, so a second presentation layer can be added without touching them. |
| Future brigade consolidation (CR-19) | Modules with clear ownership and globally unique identifiers (ADR-11) make later export/merge feasible without redesign. |

**Explicitly rejected:** microservices, CQRS with separate read databases, event sourcing, message brokers, generic workflow engines. See ARCHITECTURE_DECISIONS.md.

---

## 3. Layers and their responsibilities

The solution uses **four layer projects**. Each layer is internally organized into **module folders** (ADR-02). The layer projects enforce the dependency direction at compile time; module boundaries inside each layer are enforced by **architecture tests** (ADR-17).

```
          ┌───────────────────────────────────────────────┐
          │  Presentation                                 │
          │  InventorySystem.Api  (ASP.NET Core Web API)  │
          │  [future] InventorySystem.Desktop (WPF)       │
          └──────────────┬───────────────────┬────────────┘
                         │ uses              │ composition only (DI registration)
                         ▼                   ▼
          ┌──────────────────────────┐   ┌──────────────────────────────┐
          │  Application             │◄──│  Infrastructure              │
          │  use cases, rules that   │   │  EF Core + SQLite, audit     │
          │  span aggregates, ports  │   │  interceptor, PDF/Excel,     │
          └──────────────┬───────────┘   │  password hashing, clock,    │
                         │               │  backup                      │
                         ▼               └──────────────┬───────────────┘
          ┌──────────────────────────┐                  │
          │  Domain                  │◄─────────────────┘
          │  entities, value objects,│
          │  invariants, domain      │
          │  events                  │
          └──────────────────────────┘
```

| Layer | Responsibility | May reference | Must NOT reference |
|---|---|---|---|
| **Domain** | Entities, value objects, aggregate invariants (e.g. "a posted transaction cannot be changed", "maker cannot approve own entry"), domain events, domain errors. Pure C#. | Nothing except the .NET base library. | EF Core, ASP.NET Core, WPF, any I/O, any NuGet package with infrastructure concerns. |
| **Application** | Use cases (commands and queries), authorization checks, orchestration across aggregates and modules, port interfaces (`ICurrentUser`, `IClock`, repositories, `IReportRenderer`), module contracts used by other modules, report data assembly. | Domain. | ASP.NET Core, WPF, EF Core, SQLite, PDF/Excel libraries. |
| **Infrastructure** | Implementations of Application ports: EF Core `DbContext`, entity mappings, repositories, migrations, the audit `SaveChanges` interceptor, PDF/Excel rendering, password hashing, system clock, backup/restore, file storage. | Application, Domain. | ASP.NET Core and WPF (kept host-agnostic so the WPF client can reuse it). |
| **Presentation (Api)** | HTTP endpoints, request/response contracts, authentication middleware, OpenAPI, error-to-HTTP mapping, composition root. Contains **no business rules**. | Application, Infrastructure (composition only). | Domain internals in endpoint logic (endpoints call Application use cases only). |

**Rule of thumb:** if a rule would still apply when the WPF client is used instead of the API, it belongs in Domain or Application, never in the Api project.

---

## 4. Modules

Twelve logical modules. Full ownership and dependency rules are in [MODULE_BOUNDARIES.md](MODULE_BOUNDARIES.md).

| Module | Purpose (summary) | Driven by |
|---|---|---|
| **Administration** | Configurable terminology, lookup/codification lists, system settings. | CR-11, CR-17 |
| **Organization** | Configurable hierarchy levels and units; locations; stores; appointments. | CR-05 |
| **Personnel** | Personnel master records, unit postings, teams, personnel flags. | CR-06, CR-09, CR-14 |
| **Identity** | User accounts, authentication, roles/permissions, organizational scope of each user, in-app notifications. | CR-06, CR-13, A-07 |
| **Inventory** | Item master, serialized item register, ammunition lots, authorized holdings, current holdings (ownership, custody, location, assignment) as a projection of the ledger, item availability status. | CR-07, CR-08, CR-11 |
| **Transactions** | Administrative transaction documents: receipt, issue, return, transfer, duty out/in, adjustment, write-off, reversal/correction; the immutable stock ledger; accounting/reporting periods. | CR-10, CR-11, CR-13 |
| **Assignments** | Individual and team assignments with tenure, overdue detection and notifications. | CR-09 |
| **Maintenance** | Maintenance records, before-firing and periodic inspections, inspection checklist templates and results, return-to-service. | CR-12 |
| **Approvals** | Configurable approval matrix, approval requests and decisions, maker-checker enforcement. | CR-13 |
| **Reconciliation** | Stock verification, discrepancies (missing items, count mismatches, spent-case mismatches), resolution by approved corrections. | CR-14 |
| **Audit** | Append-only change history (before/after values, user, timestamps) and security events. | CR-14 |
| **Reporting** | Parade State, weekly report, inventory, maintenance/inspection, audit and reconciliation reports; PDF/Excel export. | CR-15 |

**Mapping of the requested functional areas to modules**

| Functional area | Module(s) |
|---|---|
| Organization and hierarchy management | Organization |
| Personnel management | Personnel |
| Inventory and stock records | Inventory |
| Location and custody tracking | Inventory (holding facets), changed only via Transactions |
| Individual and team assignments | Assignments (+ teams in Personnel) |
| Administrative in/out transactions | Transactions |
| Maintenance and inspection records | Maintenance |
| Administrative ammunition stock accounting | Inventory (lots, counts), Transactions (issue/return/cases), Reconciliation (mismatches). **No separate module** (ADR-07). |
| Approval and maker-checker workflow | Approvals |
| Audit history | Audit |
| Reports and exports | Reporting |

---

## 5. Dependency rules

### 5.1 Layer rules (compile-time enforced by project references)

1. `Domain` → nothing.
2. `Application` → `Domain`.
3. `Infrastructure` → `Application`, `Domain`.
4. `Api` → `Application`, `Infrastructure` (Infrastructure only for DI registration in `Program.cs`).
5. Test projects may reference anything they test.

### 5.2 Module rules (enforced by architecture tests)

1. A module's **Domain** code must not reference another module's Domain types. Cross-module references are **by identifier only** (e.g. a holding stores a `PersonnelId`, never a `Personnel` object).
2. A module's **Application** code may use another module only through that module's **public contracts** (`Application/<Module>/Contracts`): query interfaces, command interfaces, DTOs and integration events.
3. A module's **Infrastructure** code may only map and query **its own tables** (verified by architecture tests on Infrastructure namespaces — MODULE_BOUNDARIES §4 rule 5).
4. The module dependency graph is **acyclic** (see MODULE_BOUNDARIES.md §3). "Upstream" notifications go through in-process events, never through a reverse dependency.
5. **Reporting** may read any module through that module's contracts **or** through dedicated read-only reporting queries/views (MODULE_BOUNDARIES §4 rule 5). It never writes, and no module may depend on Reporting.
6. **Audit** capture is cross-cutting (Infrastructure interceptor); no module calls Audit to write.

---

## 6. Data flow

### 6.1 General request flow

```
Client (API today / WPF later)
   │  HTTP request with authenticated user
   ▼
Api endpoint ── validates shape, maps to command/query
   │
   ▼
Application use case
   │ 1. Authorize: permission + organizational scope of the user
   │ 2. Load aggregates through repositories
   │ 3. Call domain methods (invariants enforced inside the domain)
   │ 4. Call other modules only via their contracts
   │ 5. Raise domain events → in-process handlers (same transaction)
   ▼
Unit of work: SaveChanges (one database transaction)
   │  Audit interceptor writes before/after rows in the SAME transaction
   ▼
SQLite file (WAL mode)
```

**Atomicity guarantee (ADR-04, ADR-09):** a business change, its effect on holdings and ledger, the triggered events and the audit records are committed together or not at all.

### 6.2 Example — daily duty out/in (CR-10, CR-11)

> Approval requirements for duty entries are **not confirmed** (OQ-04). The flow below shows where approval would plug in; it does not assume it is required.

```
Course NCO (maker) records "Duty Out" for a person:
  serialized item(s) + ammunition count per lot + out time (occurred-at)
        │
        ▼
Transactions: create document (Draft → Submitted)
        │
        ├── Approvals: evaluate matrix ──► no approval required? → auto-proceed
        │                               └► approval required? → wait for checker
        ▼
Transactions: Post
        │
        ▼
Inventory: ledger entries + holdings update
   - serialized item: physical location "Company store" → "Out on duty"
     (whether custody also moves to the person is OPEN — OQ-06)
   - ammunition lot: store count −N rounds; the N rounds are recorded
     against the person who drew them
        │
        ▼
Store strength now shows the item as OUT (deficit until return)

Course NCO records "Duty In":
  returned item(s) + condition ("all correct" / defect) + rounds returned
  + spent cases deposited + in time
        │
        ├── defect reported  → event → Maintenance opens a maintenance record,
        │                              Inventory marks item "Unavailable – under maintenance"
        ├── rounds/cases short → event → Reconciliation opens a discrepancy,
        │                              Personnel flags the person, alert raised
        ▼
Posted; holdings restored for what was returned
```

> **Review correction (ARCHITECTURE_REVIEW F-C3).** Draft v0.1 stated that duty out sets the *assignment* facet to the person. That contradicted CR-08: in the client's example the item is **already issued in the person's name** and stays issued to them while it sits in the company store. Duty out/in therefore changes **physical location** (and possibly **custody**, OPEN — OQ-06). It does not create or end an assignment.
>
> **Who the maker is is also OPEN.** This flow shows the Course NCO entering data at the store. If company stores are dispersed and Phase 1 has one computer, entries may be made later, by someone else, from paper registers (OQ-03, OQ-28).

### 6.3 Example — correcting an approved record (CR-13)

```
Posted document D1 (immutable)
   │ error discovered
   ▼
Maker creates Correction C1 referencing D1  →  Approvals (authority per OQ-05)
   │ approved by a different user (maker ≠ checker)
   ▼
C1 posts: reversal entries for D1 + corrected entries
D1 remains unchanged and visible, marked "Corrected by C1"
Audit shows both documents, both users, all timestamps
```

---

## 7. Offline-first design

| Concern | Design (AR) |
|---|---|
| No network dependency | No external HTTP calls, no telemetry, no online license checks. Libraries that phone home are prohibited (ADR-15). |
| API exposure | Kestrel bound to **loopback only** (`127.0.0.1`), never to a network interface (ADR-13). |
| Runtime | Release builds published **self-contained** for `win-x64` so the target computer needs no separately installed .NET runtime. |
| Storage | A single SQLite database file in a protected application-data folder (ADR-04). WAL journaling. |
| Write serialization | All write transactions take the SQLite write lock at start (`BEGIN IMMEDIATE`). This keeps document numbering and the audit integrity chain gap-free and correctly ordered, even if two host processes ever write (ADR-04). |
| Backup | Scheduled and on-demand online backup to a separate drive/removable media; **automatic backup before every schema migration**; documented, tested restore (ADR-16). |
| Upgrades | Delivered offline (installer/media). Schema migrations applied by a migration bundle after an automatic backup. |
| Time | All timestamps stored in UTC; the occurred-at vs recorded-at distinction supports late entry from paper (A-06); clock-rollback detection (ADR-11). Whether back-dated entries may change a period whose reports were already printed and filed is **OPEN (OQ-21, OQ-25)**. |
| Paper parallel process | Every key register and the Parade State are printable (CR-15, CR-16). Printouts show document numbers so paper and system can be cross-referenced. |
| Future consolidation | Globally unique IDs (GUID v7) and a unit identifier on all records make a later export/import to brigade possible without key collisions (CR-19). Not built in Phase 1. |

---

## 8. Future WPF integration

The WPF client is **not built** in this phase (CR-04). The architecture prepares for it as follows:

1. All business rules live in Domain/Application — nothing in the Api project would need to be duplicated.
2. Infrastructure does not reference ASP.NET Core, so it can be reused by a desktop host.
3. Dependency registration is exposed as a host-agnostic extension (e.g. one call that registers Application + Infrastructure), usable by both the API host and a WPF host.
4. `ICurrentUser` and `IClock` are abstractions; each host supplies its own implementation.

Two integration options were considered (**OQ-16**, ADR-14); **option A is accepted**:

| Option | Description | Pros | Cons |
|---|---|---|---|
| **A — WPF calls the local Web API** | WPF is an HTTP client of the API on loopback. | Single entry point and security boundary; API is exercised by everyone. | Requires the API to be running (Windows service); HTTP plumbing in the client. |
| **B — WPF hosts Application in-process** | WPF references Application + Infrastructure directly. | No web server; simplest deployment for a single PC. | Two hosts must apply the same auth/authorization; API and WPF must not run conflicting migrations. |

**Decision:** option A (ADR-14, accepted). The WPF client calls the local API only; an architecture test forbids references from the client to the server projects.

**Phase 1 user interface — OPEN (OQ-26, added in review).** The brief says there is no frontend at first and that WPF comes later. On its own, though, the Web API gives operators no usable screen: Swagger/OpenAPI is a developer tool, not an operator interface. It is unresolved which interface operators will use for daily entry and for user acceptance testing before WPF exists. Candidates include the development team's existing UI prototype consuming this API (see OQ-20), or bringing WPF forward. The answer affects the WPF integration choice (ADR-14), the API authentication mechanism (ADR-19) and the timing of acceptance testing (IMPLEMENTATION_PLAN P14). It does not affect the Domain/Application design.

---

## 9. Security and audit considerations

### 9.1 Security (AR unless tagged CR)

| Area | Design |
|---|---|
| Authentication | Local user accounts; salted, iterated password hashes (framework password hasher); account lockout; session expiry (ADR-19). Biometric login mentioned in the meeting is **pending OQ-13**. |
| Authorization | **Permission-based**, permissions grouped into roles; roles held through **appointments** in the organization (e.g. Quartermaster of a battalion). Every query and command is filtered by the user's **organizational scope** (subtree of units). |
| Separation of duties | **Maker ≠ checker enforced in the Domain** (CR-13), so it cannot be bypassed by any client. Recommended additionally: the same user may not approve two steps of the same request (pending confirmation in OQ-04). |
| No silent change | Posted/approved records are immutable; corrections are new, approved documents (CR-13; ADR-05). Database triggers reject UPDATE/DELETE on ledger and audit tables (defense in depth). |
| Data at rest | Database encryption (SQLCipher) is **pending OQ-14** (ADR-20). Independently recommended: Windows account control, NTFS permissions on the data folder, BitLocker on the drive. |
| Data in transit | Loopback only; no network traffic in Phase 1. |
| Personnel data | Store only the fields the client confirms (OQ-12); no data leaves the machine. |
| Restore as a tampering vector | Restoring an older backup silently erases later records. Proposed: every restore is logged as a security event in the restored database; a backup manifest (date, size, content hash) is kept alongside backups; restore is a privileged, two-person operation (two-person rule pending client confirmation). |
| Supply chain | Packages pinned via central package management; prefer permissive open-source licenses; no packages requiring online activation (ADR-15). |

### 9.2 Audit (CR-14)

| Aspect | Design |
|---|---|
| What is recorded | Every insert/update of business data: entity, record ID, **before and after values of changed fields**, user, appointment acted under, UTC timestamp, correlation ID of the request, reason/remarks where the action requires one. |
| Security events | Logins, failed logins, lockouts, permission and approval-matrix changes, backups and restores. |
| How | An EF Core `SaveChanges` interceptor in Infrastructure writes audit rows **in the same database transaction** as the change (ADR-09). Modules cannot forget to audit. |
| Integrity | Audit tables are append-only (application + database triggers). **Hash-chaining** of audit entries is recommended (ADR-09). **Limitation (review):** an unkeyed chain can be recomputed by anyone who edits the file and knows the algorithm, so on its own it only detects casual edits. Real tamper evidence needs an **external anchor**. Proposed, subject to client agreement: print the current chain digest on the daily Parade State, which is filed on paper (CR-15, CR-16). |
| Business history vs technical audit | Business history (document lifecycle, approvals, corrections) is first-class data in the owning modules. The technical audit trail is an independent second record. Both are reportable. |
| Retention | Indefinite by default; archival policy pending **OQ-22**. |

---

## 10. Traceability summary

| Confirmed requirement | Primary design element |
|---|---|
| CR-01 | §7 Offline-first; ADR-04, ADR-13 |
| CR-02 | ADR-03, ADR-04 |
| CR-03 | §3 Layers; ADR-01, ADR-02 |
| CR-04 | §8; ADR-14 |
| CR-05 | Organization module |
| CR-06 | Personnel + Identity modules |
| CR-07, CR-08 | Inventory module; ADR-06 |
| CR-09 | Assignments module |
| CR-10 | Transactions module; §6.2 |
| CR-11 | ADR-07; Inventory/Transactions/Reconciliation |
| CR-12 | Maintenance module (including checklist templates) |
| CR-13 | Approvals module; ADR-05, ADR-08 |
| CR-14 | Audit + Reconciliation modules; ADR-09 |
| CR-15, CR-16 | Reporting module; ADR-12 |
| CR-17 | Administration module; ADR-18 |
| CR-18 | Out of backend scope; Administration stores terminology per language (OQ-17) |
| CR-19 | ADR-11 (IDs); not implemented |
| CR-20 | §1.4; module list contains no commercial concepts |

Open questions are consolidated in [ARCHITECTURE_DECISIONS.md §3](ARCHITECTURE_DECISIONS.md#3-open-questions-requiring-client-confirmation).
