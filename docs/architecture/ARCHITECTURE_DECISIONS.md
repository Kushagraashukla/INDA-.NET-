# Architecture Decisions — InventorySystem

| | |
|---|---|
| **Document status** | DRAFT v0.3 — v0.2 revised after architecture review ([ARCHITECTURE_REVIEW.md](ARCHITECTURE_REVIEW.md)); v0.3 adds ADR-21 and the Phase 2B provisional decisions (§5) from the database design ([../database/DATABASE_DESIGN.md](../database/DATABASE_DESIGN.md)). Awaiting approval. |
| **Date** | 2026-12-07 |
| **Related** | [SYSTEM_ARCHITECTURE.md](SYSTEM_ARCHITECTURE.md) · [MODULE_BOUNDARIES.md](MODULE_BOUNDARIES.md) · [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) |

Tags (CR / ADR / A / OQ) have the same meaning as in SYSTEM_ARCHITECTURE.md §0.

**Status values:** `Confirmed` — fixed by a client/brief requirement · `Proposed` — architect's recommendation awaiting approval · `Pending` — cannot be decided until an open question is answered.

---

## 1. Decision index

| ADR | Title | Status |
|---|---|---|
| ADR-01 | Modular monolith, single process, single deployable | Confirmed (CR-03) |
| ADR-02 | Four layer projects with module folders | Proposed |
| ADR-03 | .NET 10 LTS, SDK pinned to 10.0.404 | Confirmed (CR-02) — pin not yet applied |
| ADR-04 | One SQLite database, one EF Core DbContext, per-module table ownership | Proposed |
| ADR-05 | Posted/approved records are immutable; corrections are new documents | Proposed (implements CR-13) |
| ADR-06 | Holdings with four independent facets, backed by an immutable ledger | Proposed (implements CR-08) |
| ADR-07 | Three item tracking modes; ammunition is not a separate module | Proposed |
| ADR-08 | Approval matrix as configuration data; maker-checker enforced in Domain | Proposed (implements CR-13) |
| ADR-09 | Automatic audit capture via EF interceptor; append-only; hash-chained | Proposed (hash chain optional) |
| ADR-10 | In-process synchronous cross-module communication; no mediator library | Proposed |
| ADR-11 | GUID v7 identifiers; integer quantities; UTC time; occurred-at vs recorded-at | Proposed |
| ADR-12 | Reporting via read queries and a renderer port; PDF/Excel library choice | Proposed / library Pending (OQ-15) |
| ADR-13 | API bound to loopback only; no outbound network | Proposed |
| ADR-14 | WPF integration approach | **Accepted** — option A, WPF → local API (OQ-16 closed) |
| ADR-15 | Third-party library policy | Proposed / Pending (OQ-15) |
| ADR-16 | Backup, restore and offline upgrades | Proposed |
| ADR-17 | Testing strategy and automated architecture tests | Proposed |
| ADR-18 | Configurable terminology and lookup lists as data | Proposed (implements CR-17) |
| ADR-19 | Authentication and authorization model | Proposed / biometrics Pending (OQ-13) |
| ADR-20 | Database encryption at rest | Pending (OQ-14) |
| ADR-21 | Database design conventions and Phase 2B ownership adjustments | Proposed (Phase 2B) |

---

## 2. Decisions

### ADR-01 — Modular monolith, single process, single deployable

- **Context:** offline single computer (CR-01); one developer; strict atomic audit (CR-13, CR-14); modular monolith mandated (CR-03).
- **Decision:** one ASP.NET Core process hosting all modules; one database; modules separated logically with enforced boundaries.
- **Alternatives considered:**
  - *Microservices* — rejected: requires network, service discovery, distributed transactions; no benefit on one PC.
  - *Unstructured layered monolith* — rejected: modules would erode into a "big ball of mud" as 12 functional areas grow.
- **Trade-offs:** modules cannot be deployed or scaled independently (not needed). Discipline is enforced by tests rather than by process boundaries.

### ADR-02 — Four layer projects with module folders

- **Context:** CR-03 requires Domain/Application/Infrastructure/Presentation separation with Domain and Application independent of ASP.NET Core/WPF. The brief requires a solution understandable by one developer and warns against over-engineering.
- **Decision:**
  ```
  src/InventorySystem.Domain          (module folders + SharedKernel folder)
  src/InventorySystem.Application     (module folders + Common folder)
  src/InventorySystem.Infrastructure  (Persistence, Audit, Reporting renderers, Security, module persistence folders)
  src/InventorySystem.Api             (Program.cs + module endpoint folders)
  ```
  Layer direction is enforced by **project references** (compiler). Module boundaries inside a layer are enforced by **namespaces + architecture tests** (ADR-17).
- **Alternatives considered:**

  | Option | Projects (src) | Verdict |
  |---|---|---|
  | A. One project per module per layer (+ contracts) | ≈ 60 | Rejected: strongest isolation, but far too heavy for a solo developer; slows builds and navigation. |
  | B. One project per module (layers as folders) | ≈ 13 | Rejected: Domain/Application independence from EF/ASP.NET could not be compiler-enforced. |
  | **C. Four layer projects, module folders** | **4** | **Selected**: CR-03 enforced by the compiler; module boundaries by tests; minimal ceremony. |

- **Trade-offs:** module boundaries are enforced by tests, not by the compiler; a violation is caught at test time rather than build time. Extracting a module into its own service later would need restructuring — acceptable because it is not a goal.

### ADR-03 — .NET 10 LTS, SDK pinned to 10.0.404

- **Context:** CR-02. Inspection found **no `global.json`**; the CLI in the project folder resolves **SDK 11.0.100** (also installed).
- **Decision:** add `global.json` pinning `10.0.404` with `rollForward: latestPatch`; target `net10.0` for all projects via `Directory.Build.props`. To be applied in Phase 3 — Solution Foundation (IMPLEMENTATION_PLAN P3); Phase 1 forbids configuration changes.
- **Alternatives:** target .NET 11 — rejected: STS (shorter support), contradicts CR-02.
- **Trade-offs:** `latestPatch` allows 10.0.4xx security patches but not a feature-band jump. Visual Studio must be a version that supports SDK 10.0.404.

### ADR-04 — One SQLite database, one EF Core DbContext, per-module table ownership

- **Context:** CR-01, CR-02; atomic writes across modules (e.g. posting a document updates Transactions, Inventory, Personnel flags and Audit).
- **Decision:**
  - One SQLite database file.
  - **One `DbContext`** in Infrastructure; entity configurations organized **per module folder**; tables **prefixed by module** (SQLite has no schemas).
  - One unit of work per use case → one `SaveChanges` → one database transaction.
  - SQLite configured with WAL journaling, foreign keys on, busy timeout.
  - Migrations: one migration history; migrations applied only after an automatic backup (ADR-16).
  - **Write serialization (added in review, F-M5):** every write transaction starts with `BEGIN IMMEDIATE`, taking the SQLite write lock up front. SQLite's default deferred transactions let two writers read the same "last document number" or "last audit hash" before either writes, which would cause duplicate numbers or a forked integrity chain. This applies within one process and across processes (e.g. API service + a future in-process WPF host).
  - **Triggers survive migrations (added in review, F-M6):** EF Core rebuilds SQLite tables for many schema changes (create new table → copy → drop old), and dropping the old table drops its triggers. Every migration that touches an append-only table must recreate its triggers, and an automated test verifies, after applying all migrations, that every required trigger exists.
- **Alternatives considered:**
  - *One DbContext per module sharing a connection/transaction* — more isolation, but multiple migration histories and explicit transaction sharing add complexity for a solo developer. Rejected for Phase 1; can be adopted later if needed.
  - *Separate database file per module* — rejected: loses atomic cross-module commits.
- **Trade-offs:** a single DbContext makes it *technically possible* to query another module's tables; prevented by convention, code review and checks (MODULE_BOUNDARIES §4 rule 5). SQLite permits a single writer at a time — acceptable for A-03.
- **SQLite constraints to respect (design-phase inputs):** `decimal` is stored as text and cannot be aggregated reliably in SQL; `DateTimeOffset` cannot be ordered/compared in queries; no `rowversion` (use an explicit version column for optimistic concurrency); limited `ALTER TABLE` (EF rebuilds tables for some migrations).

### ADR-05 — Posted/approved records are immutable; corrections are new documents

- **Context:** CR-13 "no silent changes to approved records"; CR-14 "correction history".
- **Decision:** documents follow Draft → Submitted → Approved/Rejected → Posted. **Drafts** are editable by their maker (all edits audited). **Posted** documents are never updated or deleted. Errors are fixed by a **correction document** that reverses the original's effect and records the corrected one, links to the original, and requires approval (authority: OQ-05). Ledger and audit tables additionally reject UPDATE/DELETE via database triggers.
- **Alternatives:** editing approved records with audit logging only — rejected: a change would be "logged" but still silent in the register; contradicts CR-13.
- **Trade-offs:** more documents and more steps for users when correcting errors; reports must present "original + correction" clearly.

### ADR-06 — Holdings with four independent facets, backed by an immutable ledger

- **Context:** CR-07, CR-08, CR-10.
- **Decision:** every holding records **ownership** (unit), **custody** (custodian), **physical location** (store/location or "out on duty") and **assignment** (person/team, optional) independently (MODULE_BOUNDARIES §2). Every change is a **ledger movement** produced by posting a transaction. Current holdings are a maintained projection of the ledger; the ledger is the source of truth; a consistency check can rebuild/verify holdings from the ledger.
- **Alternatives:** single "current location/holder" field per item — rejected: cannot express the client's own example (CR-08). Pure event sourcing — rejected: over-engineered.
- **Trade-offs:** more fields per movement; the "store strength" of a company must be defined precisely (by location? by custody?) — depends on OQ-06 and OQ-07.
- **Review amendments (F-C3, F-C4):**
  - Each facet has **one source of truth**, the Inventory holding. Assignments refers to holdings and keeps no copy (MODULE_BOUNDARIES §2).
  - Duty out/in changes location (and possibly custody), **not** assignment.
  - **Back-dated entries and the ledger.** Current balances are unaffected by entry order. *Point-in-time* positions (e.g. a Parade State "as on" a past date) and the state history of a serialized item are affected: inserting an event in the past can make an earlier-printed report wrong, or produce an impossible history (an item "out" twice). Validation must therefore check a back-dated movement against the item's timeline at its occurred-at time. Whether back-dating is allowed, how far, and whether a period can be closed are **OPEN (OQ-21, OQ-25)**.
- **Phase 2B amendment (ADR-21, V-03):** the immutable ledger is owned by **Transactions** (`trx_ledger_entry`); Inventory owns the holdings **projection** (`inv_holding`), written only in the same transaction as posting. Store strength = holdings in a store, broken down by presence. Back-dating and periods are provisionally decided (PD-11, PD-14).

### ADR-07 — Three item tracking modes; ammunition is not a separate module

- **Context:** CR-07 (serialized and non-serialized); CR-11 (ammunition counted in rounds, by lot, with expiry; administrative only).
- **Decision:** the item master defines a tracking mode:
  1. **Serialized** — each unit individually identified (e.g. weapons; identifier entered manually).
  2. **Lot-tracked count** — quantities per lot, with lot number and expiry (ammunition; possibly others).
  3. **Plain count** — quantities only (general stores; A-04).

  Ammunition is handled as items with mode 2 plus a **controlled** classification, using the same Inventory, Transactions and Reconciliation mechanisms. Spent-case deposits are recorded on duty-in/return documents and reconciled against rounds expended. No ammunition-specific module exists, which keeps its functionality restricted to administrative accounting (CR-11).
- **Alternatives:** dedicated Ammunition module — rejected: duplicates ledger/transaction logic and invites scope creep beyond CR-11.
- **Trade-offs:** spent-case reconciliation rules need confirmation (OQ-10) and may add ammunition-specific validation inside Transactions/Reconciliation.

### ADR-08 — Approval matrix as configuration data; maker-checker enforced in Domain

- **Context:** CR-13; approval authorities are ambiguous in the meeting (SYSTEM_ARCHITECTURE §1.3); hierarchy differs at HQ vs company level.
- **Decision:** approval rules are **data** maintained by an authorized administrator: *(action/document type, organizational level/scope) → ordered steps, each requiring a role/appointment*. **Review correction (F-M4):** v0.1 also proposed rule conditions "such as controlled items or quantity threshold". No source requires them, so they are removed. Additional rule conditions are **OPEN (OQ-04)** and will be added only if the client confirms them. Actions with no matching rule follow a configurable default (fail-safe recommended: "approval required"). **Maker ≠ checker** is enforced inside the domain model of approval requests, so no client can bypass it. Changes to the matrix itself are audited and should themselves require approval (recommended; OQ-04).
- **Alternatives:** hard-coded approval chains — rejected: the client's authorities are not yet confirmed and differ by level. Generic BPM/workflow engine — rejected: over-engineered.
- **Trade-offs:** configuration errors can block or loosen approvals → a read-only "who can approve what" report and tests for the default rule set.
- **Phase 2B amendment:** steps require a role (scoped) **or** a specific appointment. The fail-safe default for unmatched actions uses the role in setting `APPROVAL_DEFAULT_ROLE_CODE` (V-18). The seed matrix (PD-02): duty out/in post without a checker; everything else needs one step by a configurable `APPROVER` role. The maker ≠ checker rule is also enforced by a database trigger.

### ADR-09 — Automatic audit capture via EF interceptor; append-only; hash-chained

- **Context:** CR-14 (before/after, user, timestamps); offline PC where the database file is physically accessible.
- **Decision:** a `SaveChanges` interceptor writes one audit entry per changed record with changed fields' before/after values, user, appointment, UTC time and correlation ID, **in the same transaction**. Audit tables are append-only (application + triggers). **Proposed:** each entry includes a hash of the previous entry (hash chain) so direct edits to the file are detectable by an integrity check.
- **Alternatives:** manual audit calls in each use case — rejected: easy to forget. SQLite triggers only — rejected: cannot know the application user.
- **Trade-offs:** audit volume grows with every change (store only changed fields; index by record and time). Bulk operations that bypass the change tracker would bypass audit — prohibited by convention and tests. Hash chain detects but cannot prevent tampering; prevention needs encryption/OS controls (ADR-20).
- **Review amendment (F-M8):**
  - **Limitation.** An unkeyed hash chain can be **recomputed** by someone who edits the database and knows the algorithm. A key stored on the same machine helps only against users who cannot read that key; a Windows administrator usually can. On its own, the chain is therefore tamper-evidence against casual edits only.
  - **External anchor.** Proposed, subject to client agreement: print the current chain digest (a short code) on the daily Parade State, which is filed on paper (CR-15, CR-16). Any later rewrite of history then disagrees with the filed paper.
  - **Restore events.** Restoring an older backup silently erases later records. Every restore is recorded as a security event, and backups carry a manifest (ADR-16).
  - **Status.** Whether to implement the chain and the anchor is decided in P4 (Platform) with the client's security expectations; it is not a database-design blocker. The audit storage design must leave room for a chain hash.

### ADR-10 — In-process synchronous cross-module communication; no mediator library

- **Context:** single process, single database (ADR-01, ADR-04).
- **Decision:** modules call each other through **plain C# interfaces** in their `Contracts` namespace (resolved by DI) and publish **in-process events** handled before commit (MODULE_BOUNDARIES §5). A small in-house dispatcher (tens of lines) is sufficient.
- **Alternatives:** message broker/outbox — rejected: no distribution. Mediator library (e.g. MediatR) — rejected: adds indirection for little benefit, and recent versions are commercially licensed (ADR-15).
- **Trade-offs:** synchronous handlers lengthen a transaction; acceptable at this scale. Long-running work (report rendering, backups) runs outside business transactions.

### ADR-11 — GUID v7 identifiers; integer quantities; UTC time; occurred-at vs recorded-at

- **Decision:**
  - **Identifiers:** GUID v7 (time-ordered, generated in-process) for all records — collision-free if data from several battalions is ever consolidated (CR-19). **Human-readable document numbers** (per unit/type/year) are separate and configurable in format (OQ-04).
  - **Quantities:** whole numbers (rounds, pieces). No `decimal` columns (ADR-04 constraint). If any fractional unit of measure is confirmed, use scaled integers.
  - **Time:** all timestamps stored as UTC; displayed in local time.
  - **Two timestamps on events:** *occurred-at* (when the event happened, e.g. duty-out time) and *recorded-at* (system time of entry) — supports late entry from paper registers (A-06, CR-16). Back-dating limits pending OQ-21.
  - **Clock-rollback detection:** detect when the system clock is earlier than the latest recorded timestamp, warn the user and record a security event. *(Review correction, F-m3: v0.1 said "require supervisor acknowledgement", which is a business procedure the client never stated. Any required acknowledgement procedure is OPEN.)*
  - **Day boundary:** "as on date" reports use **local** dates while storage is UTC. The day boundary and the as-on time of the Parade State are OPEN (OQ-07).
- **Trade-offs:** GUIDs are not user-friendly → never shown as primary references; document numbers are.

### ADR-12 — Reporting via read queries and a renderer port

- **Decision:** report **data** is assembled in Application (read-only queries, may span modules' read contracts/read views). **Rendering** to PDF/Excel is behind an `IReportRenderer`-style port implemented in Infrastructure. Every generated report is logged (who, what, when, parameters) because printouts are filed in physical registers (CR-15, CR-16). Parade State reflects a specific **as-on date/time**.
- **Library choice (Pending OQ-15):**

  | Purpose | Candidate | License note |
  |---|---|---|
  | Excel | ClosedXML | MIT |
  | PDF | PDFsharp/MigraDoc | MIT |
  | PDF | QuestPDF | Community license depends on organization's revenue/type; commercial otherwise |

- **Trade-offs:** report layouts depend on client formats (OQ-07, OQ-08); building them before formats are confirmed risks rework.

### ADR-13 — API bound to loopback only; no outbound network

- **Decision:** Kestrel listens on `127.0.0.1` only (HTTP on loopback; HTTPS optional on loopback). No outbound calls, no telemetry, no update checks. OpenAPI/Swagger UI enabled only in Development.
- **Trade-offs:** no access from other computers — consistent with CR-01. Revisit when CR-19 is in scope.

### ADR-14 — WPF integration approach (Accepted: option A)

- **Decision (accepted with the desktop-client phase):** the WPF client ("Command Ledger", `src/Inventory.Desktop`) is an HTTP client of the local API on loopback only. It has no project reference to Domain, Application or Infrastructure and no EF Core, SQLite or ASP.NET Core package; `ProjectReferenceRulesTests` enforces this. All authorization, scope and maker-checker rules stay in Application and are reached only through the API. The client reads the signed-in user's roles, permissions and scope from `GET /api/session/me` to show or hide screens; the API still decides every request.
- **Consequences:** the API (Windows service) must be running for the client; only the installer/upgrade step applies migrations (ADR-16); background work runs only in the API host.
- History:

- Options A (WPF → local API) and B (WPF hosts Application in-process) are described in SYSTEM_ARCHITECTURE §8. The architecture supports both. **Must be decided before the WPF phase.**
- **Review correction (F-C2):** v0.1 stated a provisional preference for B. That preference is **withdrawn** until OQ-26 (Phase 1 user interface) is answered. If an API-based UI (e.g. the existing prototype) is used in Phase 1, the API becomes the established security boundary and Option A becomes the natural continuation. Either way: Application enforces all authorization; only the installer/upgrade step applies migrations (ADR-16); scheduled background work runs in exactly one host (MODULE_BOUNDARIES §5).

### ADR-15 — Third-party library policy

- **Decision:** prefer Microsoft and permissively licensed (MIT/Apache-2.0/BSD) packages; avoid packages requiring license keys, online activation or telemetry; pin versions centrally (`Directory.Packages.props`); minimize package count. **No packages are installed in Phase 1.**
- **Pending:** client/organization licensing and software-approval policy (OQ-15).

### ADR-16 — Backup, restore and offline upgrades

- **Decision:** online SQLite backup (safe while running) on a schedule and on demand to a configurable target (second drive/removable media); automatic backup before every migration; restore procedure documented and tested; upgrades delivered as offline packages with a self-contained build.
- **Pending:** backup media, frequency and retention (OQ-18).
- **Review amendments (F-M7, F-M8):**
  - **Migrations are applied by an explicit installer/upgrade step** (migration bundle, after an automatic backup), never automatically at host start-up. A host that finds the schema version does not match refuses to start with a clear message. This stops two hosts migrating concurrently and stops an accidental migration without a backup.
  - **Backup manifest:** every backup records date/time, source schema version, file size and content hash.
  - **Restores are logged** as security events in the restored database.
  - **Recovery point:** data entered after the last backup is lost on restore and must be re-entered from paper registers. This is another reason the back-dating rules (OQ-21, OQ-25) are needed.

### ADR-17 — Testing strategy and automated architecture tests

- **Decision:** xUnit for all tests (CR-02). Test pyramid described in IMPLEMENTATION_PLAN §3. Tests touching persistence use **real SQLite** (in-memory or temp file), not the EF in-memory provider, to catch SQLite-specific behaviour. **Architecture tests** enforce layer and module rules (MODULE_BOUNDARIES §4) on every build; candidate libraries: NetArchTest.eNhancedEdition or ArchUnitNET (both permissive licenses).

### ADR-18 — Configurable terminology and lookup lists as data

- **Context:** CR-17 (nomenclature changeable by an authority), CR-18 (English/Hindi), CR-11 (ammunition codification).
- **Decision:** headings/labels and lookup lists (categories, conditions, defect codes) are stored as data with stable internal **codes**; inspection checklist parameters follow the same principle but are owned by Maintenance (review, F-M9). Business logic uses codes only; display text is resolved per language and can be changed by an authorized user (audited). Reports use the same terminology source.
- **Trade-offs:** labels can no longer be assumed in code or tests; seeding a sensible default set is required.

### ADR-19 — Authentication and authorization model

- **Decision:** local accounts with framework-grade password hashing, lockout and session expiry. Authorization = permissions → roles → granted to users, optionally bound to an **appointment** within an organizational unit; every operation is checked against permission **and** organizational scope in Application. API authentication mechanism (cookie vs bearer token on loopback) decided in Phase 4 — Platform (IMPLEMENTATION_PLAN P4); it does not affect Application.
- **Pending:** biometric authentication mentioned in [M] (OQ-13); number of users and role list (OQ-04).

### ADR-20 — Database encryption at rest (Pending OQ-14)

- **Options:** (a) SQLCipher via an encrypted SQLite bundle with a key protected by Windows DPAPI; (b) rely on BitLocker + NTFS permissions; (c) both.
- **Impact:** (a) changes the SQLite native package and backup handling; key loss = data loss. Must be decided **before** the first production data is entered.
- **Phase 2B note:** the database schema is identical under all three options (DATABASE_DESIGN §10.6). **Still unresolved.**

### ADR-21 — Database design conventions and Phase 2B ownership adjustments

- **Context:** Phase 2B database design (DATABASE_DESIGN.md), carried out under the development lead's authorization to take provisional decisions instead of waiting for client answers.
- **Decisions:**
  1. **Keys:** GUID v7 stored as 36-character `TEXT` (resolves review F-m7). `INTEGER AUTOINCREMENT` only for `trx_ledger_entry`, `aud_entry` and `aud_security_event`, whose order is itself data.
  2. **Foreign keys only downward** in the module dependency graph. Four deliberate FK-free references (audit actor/record, approval subject, notification subject) are documented.
  3. **Ownership adjustments** made to keep FKs downward:
     - appointment **holders** → Personnel (V-01);
     - **notifications** → Identity (V-02);
     - the **stock ledger** → Transactions, with Inventory keeping the holdings projection (V-03; amends ADR-06);
     - **accounting/reporting periods** → Transactions (V-04).
  4. **No generic `created_by` columns.** Actor columns exist only where they are business facts; all other who/when information comes from the audit trail (V-05).
  5. **Custody and assignment as exclusive typed FK pairs** (appointment xor person; person or team) with `CHECK`s, never polymorphic `(type, id)` columns.
  6. **Fixed codes for logic** (`CHECK`-constrained, labels via terminology); **lookup lists for classifications** (ADR-18).
  7. **Database-level defence in depth:** immutability, maker ≠ checker, one-location-per-serialized-item and draft-only-edit rules are also enforced by triggers and partial unique indexes.
  8. `inv_holding` and `trx_ledger_entry` are **excluded from row-level audit**, because they are derived from or already form an immutable record (V-15).
- **Alternatives considered:** keeping the ledger in Inventory with an FK-free document reference (rejected: loses referential integrity on the most important table); generic created/updated-by columns (rejected: upward FKs and duplication of the audit trail); polymorphic custodian columns (rejected: no FK enforcement).
- **Trade-offs:** lookup-list membership and kind-specific document requirements are enforced by the domain, not the database (DATABASE_DESIGN RR-02, RR-03).

---

## 3. Open questions requiring client confirmation

> **Priority classification** (blocker before database design / can be decided during implementation / future phase) for every question is in [ARCHITECTURE_REVIEW.md §6](ARCHITECTURE_REVIEW.md#6-open-questions-classified-by-priority). OQ-01 to OQ-24 keep their original numbers and wording; text added during the review is marked *[review]*. OQ-25 to OQ-28 are new.
>
> **Phase 2B:** most questions now have a **provisional architectural decision** (§5 below; full rationale in DATABASE_DESIGN §12). These decisions are **not client answers**. The questions stay listed here, unchanged, so they can still be confirmed or corrected by the client.

| ID | Question | Blocks |
|---|---|---|
| **OQ-01** | The brief refers to a prepared requirements document, but none was found in the project folder or nearby locations; only the meeting transcript was found. Please provide the requirements document, or confirm the transcript plus the written brief are the baseline. | All design phases |
| **OQ-02** | Exact hierarchy levels and names (top level, Command, Corps, Division, **Brigade**, Battalion, Company, Platoon, others such as Section?). Can levels be skipped? Are the transcript terms interpreted correctly (A-05)? | Organization design |
| **OQ-03** | Deployment: one installation per battalion (A-01)? The companies are physically dispersed with their own stores — **how do company-store transactions reach a single computer** (entered at HQ from paper registers, or separate installations per company)? Expected number of users? | Deployment, Organization, Transactions — **critical** |
| **OQ-04** | Approval matrix: which actions need approval and by whom, at HQ and company level. Does **daily duty out/in** need a checker, or only recording by the Course NCO? Clarify the "four approving authorities" (Course NCO, JCO/GCO, Armorer, Quartermaster) and the roles of CO, 2IC, Adjutant, Company Commander. List of transaction types and document-numbering formats. Should approval-matrix changes themselves require approval? | Approvals, Transactions, Identity |
| **OQ-05** | Who approves **corrections** of erroneous entries — always the CO, or depending on level/type? | Approvals |
| **OQ-06** | Is **custody** held by a person or by an appointment (e.g. "Store in-charge, A Company")? How is a company's "store strength" defined — by physical location or by custody? *[review]* At which organizational level is **ownership** recorded (battalion, or company, e.g. "HQ Company")? When an item goes out on duty, does custody move to the individual? | Inventory |
| **OQ-07** | **Daily Parade State**: exact format, columns, grouping, signatories, as-on time. Sample of the current paper format. *[review]* Which local time does "as on date" refer to (e.g. a fixed hour)? Which states must it count separately (e.g. in store, out on duty, under maintenance, deficient)? | Reporting |
| **OQ-08** | **Weekly report** format; other existing registers/returns to reproduce. | Reporting |
| **OQ-09** | **Inspection checklist** parameters for routine maintenance, before-firing inspection and each periodic technical inspection (client offered to provide ~8–10 points each). | Maintenance |
| **OQ-10** | Ammunition codification list (categories); rule for spent cases (must cases returned equal rounds expended?); handling of expired lots (administrative status only). Are there general stores without serial or lot (A-04)? *[review]* Are deposited spent cases themselves **accounted stock** (held in store and later returned onwards), or only a count recorded on the return entry? | Inventory, Reconciliation |
| **OQ-11** | What does **flagging a person** mean operationally — display only, or block further issues until cleared? Who can clear a flag? | Personnel, Reconciliation |
| **OQ-12** | Personnel record fields (identifier format such as service number, rank, name, unit, etc.) and any data-protection rules. | Personnel |
| **OQ-13** | Authentication: passwords sufficient? Is **biometric** login required (mentioned in the meeting) and with which device? | Identity |
| **OQ-14** | Is **encryption at rest** of the database required? | Infrastructure (ADR-20) |
| **OQ-15** | Organization's **software licensing/approval policy** for third-party libraries (affects PDF library choice). | Reporting, all packages |
| **OQ-16** | WPF client: local API or in-process (ADR-14)? (Internal decision; can be taken later.) | WPF phase |
| **OQ-17** | Language of **stored data** and **printed reports** — English only, Hindi only, or bilingual? | Administration, Reporting |
| **OQ-18** | Backup media, frequency and retention; who is responsible for backups? | ADR-16 |
| **OQ-19** | Notifications: in-application only (A-07)? Which events must alert whom? | Administration, Assignments |
| **OQ-20** | The development team has a UI prototype with mock data (fields such as *custody type* and *authorization reference*). Should its field definitions be treated as requirements? | Database design |
| **OQ-21** | Are **back-dated entries** allowed (from paper registers)? Maximum delay? Who approves late entries? | Transactions, ADR-11 |
| **OQ-22** | Retention period for transaction and audit records; any archival requirement. | Audit |
| **OQ-23** | Are **teams** permanent (reused) or created per assignment? *[review]* When items are assigned to a team, who is **individually accountable**: the team leader, each member for specific items, or the team collectively? | Personnel, Assignments, Inventory |
| **OQ-24** | Should the system record the **authorized holding** (entitlement, the "static" inventory) per unit, so that reports show deficiencies against authorization? | Inventory, Reporting |
| **OQ-25** | *[review — new]* Once a day's Parade State (or any report) has been **printed and filed**, may later entries (back-dated or corrections) still change that day's figures? Or is there a **day/period closing**, after which past periods can only be changed through an approved correction dated in the current period? Who closes a period? | Transactions, Inventory, Reporting — **critical** |
| **OQ-26** | *[review — new]* Which **user interface** will operators use for daily entry and for acceptance testing in Phase 1, before the WPF client exists: the development team's existing UI prototype through this API, an earlier WPF client, or something else? | Implementation plan, ADR-14, ADR-19 — **critical for planning** |
| **OQ-27** | *[review — new]* Must changes to **master data** (personnel records, serialized item register including serial-number corrections, organizational structure, approval matrix) be **approved by a checker before taking effect**, or is it enough to record who changed what (audit)? | Personnel, Inventory, Organization, Approvals |
| **OQ-28** | *[review — new]* When an entry is made from a paper register (e.g. a company register entered later at HQ), must the system record, separately from the user who keyed it in, the **person responsible** for the original entry (e.g. the Course NCO) and a **reference to the source register** (register name, page, serial)? | Transactions, Maintenance, Reconciliation |

---

## 4. Decisions still pending (summary)

| Pending decision | Depends on | Must be decided before |
|---|---|---|
| PDF library (ADR-12, ADR-15) | OQ-15 | Reporting phase |
| WPF integration (ADR-14) | OQ-16 | WPF phase |
| Encryption at rest (ADR-20) | OQ-14 | First production data (Hardening phase at the latest) |
| Biometric authentication (ADR-19) | OQ-13 | Identity phase |
| Hash-chained audit on/off, and the printed external anchor (ADR-09) | Architect + client security expectations | Audit implementation (Platform phase) |
| API authentication mechanism (ADR-19) | — (technical) | Platform phase |
| Validation library vs hand-written validation | ADR-15 | Foundation phase |
| Default approval rule when no rule matches (ADR-08) | OQ-04 | Approvals phase |
| Deployment topology for dispersed company stores | OQ-03 | **Database design** (affects unit/store modelling) |
| Period closing and back-dating rules *(review)* | OQ-21, OQ-25 | **Database design** (ledger ordering, validation) |
| Master-data approval scope *(review)* | OQ-27 | **Database design** (pending-change storage) |
| Recorded-by vs responsible person / source reference *(review)* | OQ-28 | **Database design** (fields on every operational record) |
| Phase 1 user interface *(review)* | OQ-26 | P4 Platform (API authentication) and P14 acceptance testing |

*Phase 2B status of the rows above:* deployment topology → PD-01; period closing and back-dating → PD-11, PD-14; master-data approval scope → PD-15; recorded-by/source reference → PD-16; default approval rule → PD-02 and V-18; validation library, API authentication, hash chain → still pending, decided in P3/P4; PDF library, WPF integration, Phase 1 UI, encryption → **still pending**.

---

## 5. Phase 2B provisional decisions per open question

The development lead authorized provisional architectural decisions in place of client answers for Phase 2B. They are **not client-confirmed requirements**. Full text and rationale: DATABASE_DESIGN §12. If the client later answers a question differently, the PD is amended and the affected design is updated.

| OQ | Status after Phase 2B | Provisional decision |
|---|---|---|
| OQ-01 | PROVISIONAL | PD-17 — baseline = brief + transcript + PD register |
| OQ-02 | PROVISIONAL | PD-18 — configurable levels incl. Brigade; single-parent tree |
| OQ-03 | PROVISIONAL (directed) | PD-01 — one central offline database; central entry from location source records; no sync |
| OQ-04 | PROVISIONAL | PD-02 — 16 document kinds; duty out/in without checker by default; others one configurable step; no thresholds |
| OQ-05 | PROVISIONAL | PD-03 — reversal + corrected document, approver configurable |
| OQ-06 | PROVISIONAL (directed) | PD-04 — custody = appointment xor person; store default custodian; ownership at any level; duty out changes presence only |
| OQ-07 | PROVISIONAL | PD-05 — Parade State content and configurable as-on time |
| OQ-08 | OPEN | Layout only; data already captured |
| OQ-09 | PROVISIONAL | PD-22 — configurable versioned checklists, nothing technical seeded |
| OQ-10 | PROVISIONAL (directed) | PD-06 — lot-tracked consumable item types; cases counted on returns; accounting only |
| OQ-11 | PROVISIONAL | PD-07 — flags informational; blocking is a setting |
| OQ-12 | PROVISIONAL (directed) | PD-08 — minimal personnel master |
| OQ-13 | PROVISIONAL | PD-19 — passwords only in Phase 1 |
| OQ-14 | **OPEN** | PD-20 — not decided; schema encryption-neutral |
| OQ-15 | OPEN | — |
| OQ-16 | **CLOSED** | ADR-14 accepted: option A (WPF → local API) |
| OQ-17 | PROVISIONAL | PD-09 — English/Hindi terminology; optional local-script names |
| OQ-18 | PROVISIONAL (partial) | PD-24 — schedule/retention settings; media and custody open |
| OQ-19 | PROVISIONAL | PD-21 — in-app notifications only |
| OQ-20 | PROVISIONAL | PD-10 — "authorization reference" and "custody type" adopted |
| OQ-21 | PROVISIONAL | PD-11 — back-dating window setting (seed 7 days), open periods only |
| OQ-22 | PROVISIONAL | PD-23 — retain indefinitely |
| OQ-23 | PROVISIONAL | PD-12 — persistent teams; team assignment names a responsible person |
| OQ-24 | PROVISIONAL (directed) | PD-13 — authorized holdings per unit/item type, dated |
| OQ-25 | PROVISIONAL (directed) | PD-14 — periods with OPEN/CLOSED status; stored reports with watermarks |
| OQ-26 | **OPEN** | — (not a database matter; critical for the plan) |
| OQ-27 | PROVISIONAL | PD-15 — immediate + audited master data, except register entries and identifier corrections, which go through approved documents |
| OQ-28 | PROVISIONAL | PD-16 — maker + optional responsible person + source reference |

"Directed" = the development lead's Phase 2B instruction set the direction; the detailed design choice is the architect's.
