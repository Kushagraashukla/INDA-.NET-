# Implementation Plan — InventorySystem

| | |
|---|---|
| **Document status** | DRAFT v0.3 — v0.2 revised after architecture review ([ARCHITECTURE_REVIEW.md](ARCHITECTURE_REVIEW.md)); v0.3 records the completion of P2b (database design, pending approval) and aligns phase scopes with it. Awaiting approval. |
| **Date** | 2026-12-07 |
| **Related** | [SYSTEM_ARCHITECTURE.md](SYSTEM_ARCHITECTURE.md) · [MODULE_BOUNDARIES.md](MODULE_BOUNDARIES.md) · [ARCHITECTURE_DECISIONS.md](ARCHITECTURE_DECISIONS.md) |

Tags (CR / ADR / A / OQ) have the same meaning as in SYSTEM_ARCHITECTURE.md §0.

> **Gate rule:** each phase starts only after the previous phase's Definition of Done is met **and** the development lead approves. Open questions listed as *blocking* for a phase must be answered before that phase starts; otherwise the affected part is deferred, never guessed.

---

## 1. Proposed solution structure

This is the target structure created in **Phase 3**. Nothing below exists yet.

```
E:\Projects\InventorySystem\
├─ InventorySystem.slnx                 (existing — projects added in Phase 3)
├─ global.json                          SDK 10.0.404, rollForward latestPatch     (ADR-03)
├─ Directory.Build.props                net10.0, nullable, warnings as errors, analyzers
├─ Directory.Packages.props             central package versions                  (ADR-15)
├─ .editorconfig  .gitignore  README.md
├─ docs\
│  ├─ architecture\                     this document set
│  ├─ requirements\                     P2a output (client clarification record)
│  └─ database\                         P2b outputs: DATABASE_DESIGN.md, ER_DIAGRAM.md
├─ src\
│  ├─ InventorySystem.Domain\
│  │  ├─ SharedKernel\                  base types, common value objects, domain errors
│  │  ├─ Administration\  Organization\  Personnel\  Identity\  Inventory\
│  │  ├─ Transactions\    Assignments\   Maintenance\ Approvals\ Reconciliation\
│  │  │                                 (Audit and Reporting have no Domain code — review F-m1)
│  ├─ InventorySystem.Application\
│  │  ├─ Common\                        ports (ICurrentUser, IClock, unit of work), event dispatch, authorization
│  │  └─ <Module>\                      use cases + Contracts\ (public surface for other modules)
│  │     … one folder per module, incl. Reporting\
│  ├─ InventorySystem.Infrastructure\
│  │  ├─ Persistence\                   DbContext, SQLite setup, migrations, conventions
│  │  ├─ Audit\                         SaveChanges interceptor, integrity check
│  │  ├─ Security\                      password hashing
│  │  ├─ Reporting\                     PDF/Excel renderers
│  │  ├─ Backup\
│  │  └─ <Module>\                      entity configurations + repositories per module
│  └─ InventorySystem.Api\
│     ├─ Program.cs                     composition root, loopback binding        (ADR-13)
│     └─ <Module>\                      endpoint mapping only
└─ tests\
   ├─ InventorySystem.Domain.Tests\
   ├─ InventorySystem.Application.Tests\
   ├─ InventorySystem.Infrastructure.Tests\
   ├─ InventorySystem.Api.IntegrationTests\
   └─ InventorySystem.ArchitectureTests\

src\Inventory.Desktop\  (WPF client, API-only; ADR-14 accepted, option A)
```

**Why this shape (ADR-02):** four `src` projects make the Clean Architecture direction compiler-enforced (CR-03) with minimal ceremony for one developer. The twelve modules (MODULE_BOUNDARIES §1) exist as matching folders in each layer, so a module is always found in the same place. Module boundaries are checked by ArchitectureTests.

---

## 2. Phases

### Phase overview and dependencies

```
P1 Architecture ─► P2a Clarification ─► P2b Database design ─► P3 Foundation ─► P4 Platform
                                                                                     │
          ┌──────────────────────────────────────────────────────────────────────────┘
          ▼
   P5 Organization ─► P6 Personnel
                           │
          ┌────────────────┘
          ▼
                                         P7 Inventory ─► P8 Approvals ─► P9 Transactions
                                                                               │
                         ┌─────────────────────┬────────────────────┬──────────┴────────────┐
                         ▼                     ▼                    ▼                       ▼
                  P10 Assignments     P11 Maintenance     P12 Reconciliation        P13 Reporting
                         └─────────────────────┴────────────────────┴──────────┬────────────┘
                                                                               ▼
                                                                   P14 Hardening & Deployment
                                                                               ▼
                                                                   P15 WPF client (future)
```

P8 depends only on P6, so it may be done before or alongside P7; it is shown in sequence for a single developer. P10–P13 depend only on P9 (and earlier) and can be done in any order. **Recommended order: P13 (Parade State first) → P10 → P11 → P12 → rest of P13**, because the Parade State is the most visible daily deliverable (CR-15).

---

### P1 — Architecture Design *(current phase)*

| | |
|---|---|
| **Goal** | Approved architecture blueprint. |
| **Outputs** | The four architecture documents in `docs/architecture/` plus `ARCHITECTURE_REVIEW.md`. |
| **Depends on** | Repository inspection; brief [B]; meeting transcript [M]. |
| **Definition of Done** | Documents reviewed and approved by the development lead; independent architecture review completed (ARCHITECTURE_REVIEW.md) and its corrections applied; inconsistencies resolved; open questions list accepted for client follow-up. |

> **Review correction (F-C5).** Draft v0.1 defined a single P2 phase listing ten blocking questions while the gate rule says blocking questions must be answered **before** a phase starts. As defined, P2 could never start. P2 is therefore split into **P2a** (obtain answers) and **P2b** (design). Phases after P2 keep their numbers.

> **Phase 2B execution note (2026-12-08).** The development lead directed that development **not** wait for client answers. P2a was therefore not held as a client session. Instead, every blocker received a **provisional architectural decision** (PD-01 … PD-24, DATABASE_DESIGN §12; mapped per question in ARCHITECTURE_DECISIONS §5). P2a remains in the plan as the place where client answers are recorded **when they arrive**. Each answer either confirms a PD (promote it to a CR) or amends it (update the design).

### P2a — Requirements Clarification *(client sessions; no design, no code)*

| | |
|---|---|
| **Goal** | Answers to every question classified **BLOCKER BEFORE DATABASE DESIGN** in ARCHITECTURE_REVIEW §6. |
| **Inputs** | ARCHITECTURE_DECISIONS §3; samples of the current paper registers, the Parade State and the weekly report; the team's UI prototype field list. |
| **Outputs** | A clarification record in `docs/requirements/` (answers, who confirmed them, date). Confirmed answers are promoted to CR entries in SYSTEM_ARCHITECTURE §1.2; affected ADRs are updated. |
| **Depends on** | P1 approval. |
| **Definition of Done** | Every blocker answered **or** explicitly deferred by the development lead, with the affected module(s) excluded from P2b; no answer has been assumed. |

### P2b — Database Design *(documents only, no code)*

| | |
|---|---|
| **Goal** | Conceptual and logical data model per module, validated against confirmed requirements. |
| **Blocking questions** | Those classified as blockers in ARCHITECTURE_REVIEW §6 (OQ-01, OQ-03, OQ-04, OQ-06, OQ-07, OQ-10, OQ-12, OQ-20, OQ-21, OQ-23, OQ-24, OQ-25, OQ-27, OQ-28). Modules whose blockers are answered can be designed before the others (readiness per module: ARCHITECTURE_REVIEW §8). |
| **Outputs** | `docs/database/` — data model per module (concepts, attributes, keys, relationships, ownership), table-naming conventions, lifecycle/state rules for documents, approvals, assignments, maintenance and discrepancies; requirements traceability update. |
| **Status** | **Completed — awaiting approval.** [DATABASE_DESIGN.md](../database/DATABASE_DESIGN.md) (60 tables, constraints, triggers, history/audit/approval/reporting strategy, PD register, validation) and [ER_DIAGRAM.md](../database/ER_DIAGRAM.md). Built on provisional decisions rather than client answers (see note above). |
| **Depends on** | P2a. |
| **Definition of Done** | Every table traces to a CR; no table crosses module ownership; SQLite constraints of ADR-04 respected (no decimals, UTC times, version columns); each holding facet has exactly one source of truth (ADR-06); point-in-time (as-on) queries are supported by the design; lifecycle diagrams reviewed; approved by development lead. |

### P3 — Solution Foundation

| | |
|---|---|
| **Goal** | Empty but correctly wired solution. |
| **Scope** | `git init` + `.gitignore`; `global.json` (ADR-03); `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`; four `src` projects and five test projects added to the existing `.slnx`; project references per layer rules; API host bound to loopback with a health endpoint; SQLite connection and pragmas; architecture tests for layer rules; a local build-and-test script. |
| **Depends on** | P2b (naming conventions). |
| **Definition of Done** | `dotnet --version` in the folder reports 10.0.404; `dotnet build` with zero warnings; `dotnet test` green including architecture tests; API starts offline and answers on 127.0.0.1 only; first commit made. |
| **Implementation notes (2026-12-08)** | Implemented as instructed for Phase 3, with these deviations from the scope above: (1) projects are named `Inventory.Domain`, `Inventory.Application`, `Inventory.Infrastructure`, `Inventory.Api`; (2) two test projects instead of five: `Inventory.UnitTests` (unit + architecture tests under `Architecture/`) and `Inventory.IntegrationTests` (real SQLite files and the real host); (3) tests run on Microsoft.Testing.Platform (selected in `global.json`, required by xunit.v3 4.x on the .NET 10 SDK), so `Microsoft.NET.Test.Sdk` / `xunit.runner.visualstudio` are not referenced. The runtime opens the database read-write without create; creating and migrating the file is the explicit tool/installer step (ADR-16). Schema-version check at startup (ADR-16) is deferred to P4 with the first migration. DoD status: all items met except the first commit, which awaits approval. |

### P4 — Platform (cross-cutting + Administration + basic Identity + Audit)

| | |
|---|---|
| **Goal** | Every later module gets audit, authorization, terminology and notifications "for free". |
| **Scope** | Unit of work and in-process event dispatcher (ADR-10); `ICurrentUser`, `IClock`; error model; **Audit capture** interceptor, append-only triggers, integrity check (ADR-09); **Administration**: terminology, lookup lists, settings (ADR-18); **Identity (basic)**: user accounts including the System actor, password hashing, lockout, roles and permissions, in-app notifications (moved from Administration, ADR-21), API authentication (ADR-19) — organizational scope added in P6; write serialization with `BEGIN IMMEDIATE` (ADR-04); System actor for background work; migration applied by an explicit step after an automatic backup, with the host refusing to start on schema mismatch (ADR-16). |
| **Blocking questions** | OQ-13 (biometrics), OQ-17 (languages), OQ-26 (Phase 1 UI — determines the API authentication mechanism). |
| **Depends on** | P3. |
| **Definition of Done** | Every write in tests produces correct before/after audit rows in the same transaction; UPDATE/DELETE on audit rejected; unauthenticated requests rejected; terminology change is audited; tests green. |
| **Implementation notes (2026-12-08, backend batch 1 — tables T01–T30 and use cases of P4–P7 without Audit, ledger or API endpoints)** | Provisional, reversible defaults: (1) **Data access** — Application defines narrow per-module ports (`I<Module>Data`), implemented over the single DbContext in `Infrastructure/Persistence/DataAccess`; Application stays free of EF Core. (2) **Trigger and expression-index SQL** the first migration must apply lives in `SchemaSql` (one INSERT and one UPDATE trigger per catalogue rule, because SQLite triggers fire on a single event); tests apply it to every temporary database. (3) **Authorization** — "installation-wide" operations (catalogue, roles, level types, user accounts, personnel registration) need the permission granted at a top-level unit including sub-units; person-level changes use the person's current posted unit. Accounts that must change their password are refused everything except the change. (4) **Permission codes** beyond the design's examples are provisional (`PermissionCatalog`). (5) **Passwords** — PBKDF2-HMAC-SHA512, 210,000 iterations, BCL only (the ASP.NET Core Identity hasher would pull `Microsoft.AspNetCore.*` into Infrastructure); minimum length 8 is a provisional default, no client policy exists. (6) **Lockout/timezone** use the §12.1 setting seeds when a setting is absent. (7) **Timestamps** are stored as fixed-width `yyyy-MM-ddTHH:mm:ss.fffffffZ`. (8) **Not yet built:** Audit capture, append-only/no-delete triggers, the API authentication mechanism and session idle timeout (OQ-26; the API host currently treats every request as unauthenticated), the posting service that writes `inv_holding`, Approvals. |

### P5 — Organization

| | |
|---|---|
| **Scope** | Configurable level types and parent/child rules; units; locations; stores; appointments and dated holders. |
| **Blocking questions** | OQ-02, OQ-03. |
| **Depends on** | P4. |
| **Definition of Done** | Hierarchy can be configured without code changes; subtree queries correct; invalid parent/child combinations rejected; all changes audited. |

### P6 — Personnel (+ Identity organizational scope)

| | |
|---|---|
| **Scope** | Personnel records; posting history; teams; flags (raise/clear contract); appointment holdings (moved from Organization, ADR-21). Identity completed: user ↔ personnel link, role grants bound to appointments, organizational scope applied to all queries/commands. |
| **Blocking questions** | OQ-11, OQ-12, OQ-23. |
| **Depends on** | P5. |
| **Definition of Done** | No self-service path exists; users outside a unit's scope cannot read or change its personnel; flags audited; tests green. |

### P7 — Inventory (master, register, lots, holdings, ledger)

| | |
|---|---|
| **Scope** | Item categories; item master with tracking modes (ADR-07); serialized register and identifiers; lots with expiry; authorized holdings (PD-13); holdings projection with four facets (ADR-06) and the "apply posted movements" contract; availability status. *(The ledger itself and the holdings-vs-ledger consistency check are built in P9, because the ledger is owned by Transactions — ADR-21.)* |
| **Blocking questions** | OQ-06, OQ-10, OQ-24. |
| **Depends on** | P6. |
| **Definition of Done** | Holdings always equal ledger replay (property-style tests); a serialized item can never be in two places; counts never negative unless explicitly modelled as deficit; the client's CR-08 example is reproduced as a test. |

### P8 — Approvals

| | |
|---|---|
| **Scope** | Approval matrix configuration; request evaluation; steps; decisions; maker ≠ checker in Domain; approval events; "who can approve what" query. |
| **Blocking questions** | **OQ-04**, OQ-05. |
| **Depends on** | P6 (appointments/roles); independent of P7. |
| **Definition of Done** | Maker cannot approve own request (domain test + API test); default rule behaviour tested; matrix changes audited; rejection and approval events published. |

### P9 — Transactions

| | |
|---|---|
| **Scope** | Document lifecycle; confirmed document types (OQ-04) including opening balances, receipt, issue, return, internal transfer, duty out/in (with times, condition, rounds, spent cases), adjustment, write-off, correction/reversal (ADR-05); posting to Inventory; events (posted, returned defective, return short); occurred-at vs recorded-at (ADR-11); document numbering. *Phase 2B additions:* the 16 document kinds and posting rules (DATABASE_DESIGN §4.6.1); the immutable ledger and its triggers; accounting periods, automatic period creation and closing/re-opening (PD-14); back-dating window and timeline validation (PD-11); identifier corrections (PD-15); holdings-vs-ledger consistency check and rebuild. |
| **Blocking questions** | OQ-04, OQ-05, OQ-21. |
| **Depends on** | P7, P8. |
| **Definition of Done** | Posted documents cannot be changed by any path (domain, API, database trigger); corrections preserve the original and require approval; duty out reduces store strength and an unreturned item shows as deficit (CR-10); end-to-end test of the CR-08 example. |

### P10 — Assignments

| | |
|---|---|
| **Scope** | Individual and team assignments; tenure; activation/closure on posted issue/return; overdue detection; notifications. |
| **Blocking questions** | OQ-19, OQ-23. |
| **Depends on** | P9. |
| **Definition of Done** | Overdue unreturned assignment raises exactly one notification per configured rule; team assignment lists all members; tests use a fake clock. |

### P11 — Maintenance & Inspections

| | |
|---|---|
| **Scope** | Inspection checklist templates (moved from P4 by review, F-M9); maintenance records (routine monthly); before-firing inspection; periodic technical inspections with checklist results; defect intake from returns; item availability updates; return-to-service with approval; due-inspection detection. |
| **Blocking questions** | OQ-09, OQ-04 (approvers). |
| **Depends on** | P9 (and P8). |
| **Definition of Done** | A defective return automatically opens a maintenance case and marks the item unavailable; the item cannot be issued until return-to-service is approved by a different user; checklist template changes do not alter past results. |

### P12 — Reconciliation

| | |
|---|---|
| **Scope** | Stock verification sessions; discrepancies from verification and from short returns (items, rounds, spent cases); alerts; flagging the responsible person; resolution via approved correction documents. |
| **Blocking questions** | OQ-10, OQ-11. |
| **Depends on** | P9 (and P8). |
| **Definition of Done** | A short return creates a discrepancy, an alert and a flag; a discrepancy can only be closed through an approved correction or an approved explanation; full history visible in the audit report. |

### P13 — Reporting & Exports

| | |
|---|---|
| **Scope** | Daily Parade State; weekly report; inventory, maintenance/inspection, audit and reconciliation reports; PDF and Excel rendering (ADR-12); generated-report log. |
| **Blocking questions** | **OQ-07**, OQ-08, OQ-15, OQ-17. |
| **Depends on** | P9 (Parade State); P10–P12 for their respective reports. |
| **Definition of Done** | Report figures match hand-calculated fixtures; layouts approved against client samples; output generated fully offline; every generated report logged. |
| **Implementation notes (2026-12-09, backend batch 3)** | Provisional, pending OQ-07/OQ-08/OQ-15: (1) 14 report codes (`ReportCodes`), each built from the ledger as of a time with stored ledger/audit watermarks; layouts are **provisional defaults** until client samples exist. (2) PDF (A4 landscape, standard Helvetica, Latin-1 only, so Devanagari prints as `?` in PDF; XLSX keeps it) and XLSX are written with the BCL, no new dependency. (3) Default ranges: same day for the in/out, audit and security reports; 7 days weekly; 30 days otherwise; maximum 366 days. The Parade State uses `PARADE_STATE_AS_ON_TIME` when set. (4) Stored reports are append-only (triggers) and served byte-for-byte with hash verification; regeneration adds a superseding row; a report is flagged *affected* when a later entry is back-dated before its as-of time. (5) `rpt.generate` on the unit; audit and security reports also need `aud.view` installation-wide. |

### P14 — Hardening & Deployment

| | |
|---|---|
| **Scope** | Scheduled/on-demand backup and tested restore (ADR-16); encryption decision applied (ADR-20); self-contained release build; installer/offline upgrade procedure; running the API as a Windows service; clock-rollback detection; performance check with realistic volumes (≈1,000 serialized items, lots, a year of daily duty entries); security review; operator and administrator guides; user acceptance testing with the client. |
| **Blocking questions** | OQ-14, OQ-18, OQ-22, **OQ-26** (user acceptance testing needs an operator interface; Swagger is not one — review F-C2). |
| **Depends on** | P13 (and P10–P12), and the availability of the Phase 1 user interface (OQ-26). |
| **Definition of Done** | Clean install, upgrade and restore performed on a machine with no network and no pre-installed .NET; UAT sign-off by the client. |
| **Implementation notes (2026-12-09, backend batch 3)** | (1) **Migration** `InitialCreate` creates all 60 tables plus every `SchemaSql` trigger and expression index; `Down` throws by design (recovery is a verified restore). (2) **Startup** (`DatabaseInitializer`): a missing file is created only with `Database:AllowCreate`; a file with tables but no migration history, or with unknown migrations, is refused without modification; pending migrations run only with `Database:ApplyMigrations`, after a PRE_MIGRATION backup, and are recorded as `MIGRATION_APPLIED`. Seeding is idempotent and never overwrites values. (3) **First administrator**: no default account. A one-time token is written to `setup-token.txt` next to the database while no user exists; `POST /api/setup` needs it and creates the root unit, first period and an administrator with administrative permissions only (no document, approval or operational permissions). Later periods are created only by `periods/next`, never in the future. (4) **Seeds**: an `APPROVER` role holding only `apr.decide`; installation-wide approval rules from 2000-01-01 (DUTY_OUT/DUTY_IN without approval; every other action one APPROVER step; existing rules are never changed); lookup values only for Each and the return conditions; an additive `INSTALLATION_ID` setting (read-only). (5) **Backups**: SQLite online backup API to a temporary file, then integrity, foreign-key and schema-version checks, then a SHA-256 JSON manifest. The folder is `BACKUP_TARGET_PATH` (an absolute local path; UNC is refused) or `<db folder>\Backups`. Restore needs the file name repeated, a valid backup from the same installation and a PRE_RESTORE safety backup; afterwards it checks the ledger, ends all sessions and records `BACKUP_RESTORED`. Automatic backups follow `BACKUP_INTERVAL_HOURS` and prune to `BACKUP_RETENTION_COUNT`; manual backups are never pruned. (6) **API**: session transport stays configurable (Bearer by default, OQ-26). Sessions are in memory, so a restart signs everyone out. Lists are paged (max 200) with whitelisted sort keys. An optional `Idempotency-Key` header blocks duplicate submits. Read rules are provisional because the catalogue has no view permissions (see `ListQueries`). |

### P15 — WPF Desktop Client *(future, planned separately)*

ADR-14 decided: option A (WPF → local API). Delivered as `src/Inventory.Desktop`; status in `docs/design/IMPLEMENTATION_STATUS.md`.

---

## 3. Testing strategy

### 3.1 Test projects and scope

| Project | Tests | Persistence |
|---|---|---|
| **Domain.Tests** | Invariants and state transitions of each aggregate: immutability after posting, maker ≠ checker, facet changes, tracking-mode rules, tenure rules. Written test-first for every rule. | None |
| **Application.Tests** | Use cases: authorization and organizational scope, cross-module orchestration, event handling, rollback on handler failure. | Real SQLite in-memory |
| **Infrastructure.Tests** | Entity mappings, migrations apply cleanly to an empty database, append-only triggers, audit interceptor output, backup/restore, report renderers produce readable files. | Real SQLite (temp file) |
| **Api.IntegrationTests** | End-to-end scenarios through HTTP with `WebApplicationFactory`: authentication, error mapping, the key client workflows. | Real SQLite (temp file) |
| **ArchitectureTests** | Layer references; module namespace rules; no references to ASP.NET Core/WPF/EF from Domain/Application; no cross-module Domain references. | None |

### 3.2 Cross-cutting test themes (required in every relevant phase)

1. **Maker-checker negative tests** — the maker is always rejected as checker, through every entry point.
2. **Immutability tests** — posted/approved records cannot be changed via domain, API or direct SQL.
3. **Ledger consistency** — holdings equal ledger replay after any sequence of postings.
4. **Audit completeness** — every write produces audit entries with correct before/after values and user.
5. **Scope tests** — a user can never read or change data outside their organizational scope.
6. **Time tests** — fake `IClock` for tenure, due inspections, expiry, clock rollback and occurred-at/recorded-at.
7. **Client scenario tests** — the workflows described in the meeting (CR-08 internal movement, CR-10 duty out/in with deficit, CR-12 defective return → maintenance → approved return-to-service, CR-14 short return → discrepancy → flag → approved resolution) as executable acceptance tests.
8. **Report fixtures** — known data sets with expected report figures.
9. **Migration safety** *(review, F-M6)* — after applying all migrations to an empty database **and** to a database at the previous release's schema, every required append-only trigger exists and seeded data is intact.
10. **Write serialization** *(review, F-M5)* — concurrent writers (two connections, and two processes) never produce duplicate document numbers or a forked audit chain.
11. **Timeline validity** *(review, F-C4; rules pending OQ-21/OQ-25)* — a back-dated movement that would create an impossible serialized-item history is rejected; point-in-time positions match the expected values.

### 3.3 Practices

- Test-first for domain rules; tests run on every build via the local script.
- No EF Core in-memory provider (ADR-17).
- Test data builders per module; no shared mutable fixtures.
- Coverage is reported, not targeted as a number; every confirmed requirement must have at least one acceptance test (traceability).

---

## 4. Definition of Done — applies to every implementation phase (P3–P14)

1. Builds with **zero warnings** (warnings as errors).
2. All tests green, including architecture tests.
3. Every new write path is **audited** and **authorization-checked** (permission + scope).
4. No posted/approved record can be changed silently.
5. New schema changes are delivered as reviewed migrations; migration applied after automatic backup.
6. No new package outside the library policy (ADR-15); new packages recorded in `Directory.Packages.props`.
7. No open question was silently resolved in code — any assumption is recorded in the documentation and flagged for review.
8. Architecture documents updated if a decision changed (new or superseded ADR).
9. Work committed to git with a meaningful message.
10. Development lead review and approval before the next phase.
