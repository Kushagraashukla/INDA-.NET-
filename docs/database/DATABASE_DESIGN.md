# Database Design — InventorySystem

| | |
|---|---|
| **Document status** | DRAFT v1.0 — Phase 2B (Database Design). Awaiting approval before implementation. |
| **Date** | 2026-12-08 |
| **Related** | [ER_DIAGRAM.md](ER_DIAGRAM.md) · [../architecture/SYSTEM_ARCHITECTURE.md](../architecture/SYSTEM_ARCHITECTURE.md) · [../architecture/MODULE_BOUNDARIES.md](../architecture/MODULE_BOUNDARIES.md) · [../architecture/ARCHITECTURE_DECISIONS.md](../architecture/ARCHITECTURE_DECISIONS.md) · [../architecture/ARCHITECTURE_REVIEW.md](../architecture/ARCHITECTURE_REVIEW.md) |
| **Scope** | Logical and physical relational design for SQLite. **No** C# entities, DbContext, migrations or database file are created in this phase. |

### Labels used in this document

| Label | Meaning |
|---|---|
| **CR-nn** | Client-confirmed requirement (SYSTEM_ARCHITECTURE §1.2) |
| **PD-nn** | **Provisional architectural decision** made in Phase 2B under the development lead's authorization, because the client has not answered the related open question. **Not a client requirement.** Register: §12. |
| **OQ-nn** | Open question (ARCHITECTURE_DECISIONS §3) |
| **ADR-nn** | Architecture decision |
| **V-nn** | Issue found and fixed during schema validation (§13) |

---

## 1. Database design principles

1. **One SQLite file, one schema, module-owned tables.** Every table belongs to exactly one module and carries that module's prefix (ADR-04).
2. **Referential integrity is enforced by the database.** Real foreign keys are used everywhere, **in the direction of the module dependency graph only** (a module may reference tables of modules it depends on, never upward). Where this rule would be broken, ownership was adjusted (V-01 … V-05) instead of dropping the foreign key. The **only** foreign-key-free references are deliberate and listed in §5.4.
3. **History is never overwritten.** Posted documents, ledger entries, decided approval steps, generated reports and audit entries are **append-only** and protected by triggers (§7).
4. **The ledger is the source of truth for stock; holdings are a projection.** Current holdings can be rebuilt from the ledger at any time (§7.3).
5. **Four facets, one place each.** Ownership, physical location (store + presence), custody and assignment are separate columns on the holding and ledger, and are stored nowhere else as "current state" (CR-08, ADR-06).
6. **Business-critical codes are fixed and checked; classification lists are configurable.**
   - Codes that drive logic (statuses, document kinds, tracking modes) are fixed `TEXT` codes with `CHECK` constraints. Their display text is configurable terminology (CR-17).
   - Classifications that do not drive logic (ranks, store types, defect types, units of measure) are configurable lookup values.
7. **No duplicated facts.** Derived values are computed, not stored. The few deliberate exceptions (immutable snapshots and the holdings projection) are justified in §5.5.
8. **No uncontrolled JSON for core data.** JSON appears only in audit payloads, security-event details and report parameters, all validated with `json_valid()`.
9. **Minimal personal data.** Only what an accountability register needs (PD-08).
10. **Ammunition is accounting data only.** Categories, lots, expiry metadata, quantities held, quantities drawn/returned/expended as recorded on registers, spent-case counts, discrepancies. **No** scales of issue, operational allocation rules, technical, handling or tactical data (CR-11; PD-06).

---

## 2. Conventions

| Item | Convention |
|---|---|
| Table names | `<module prefix>_<singular_noun>` in `snake_case`. Prefixes: `adm` Administration · `org` Organization · `per` Personnel · `idn` Identity · `inv` Inventory · `trx` Transactions · `asg` Assignments · `apr` Approvals · `mnt` Maintenance · `rec` Reconciliation · `aud` Audit · `rpt` Reporting |
| Column names | `snake_case`. FK columns end in `_id`. Booleans start with `is_` / `requires_` / `allow_`. UTC timestamps end in `_at`; calendar dates end in `_date`. Fixed codes end in `_code`. References to lookup values end in `_value_id`. |
| Primary keys | `id TEXT NOT NULL PRIMARY KEY` holding a **GUID v7** in canonical 36-character form (`CHECK (length(id) = 36)`). **Exceptions** (strong technical reason): `trx_ledger_entry.entry_seq`, `aud_entry.entry_id` and `aud_security_event.event_id` are `INTEGER PRIMARY KEY AUTOINCREMENT`, because their total order **is** the data (watermarks, integrity chain, report reproduction) and must never be reused. Pure junction tables use composite primary keys. |
| GUID storage | `TEXT`, upper- or lower-case consistently as produced by the application (EF Core default). Chosen over `BLOB` for readability in tools; GUID v7 text sorts in creation order. (Resolves review F-m7.) |
| Timestamps | `TEXT` ISO-8601 UTC `YYYY-MM-DD HH:MM:SS.fffffff` (EF Core SQLite default format; sorts correctly as text). |
| Dates | `TEXT` `YYYY-MM-DD` (local calendar date where the business meaning is a date, e.g. tenure end, period start). |
| Booleans | `INTEGER NOT NULL` with `CHECK (col IN (0,1))`. |
| Quantities | `INTEGER` (whole units: rounds, pieces). **No `REAL`, no decimal.** |
| Concurrency | Mutable tables carry `row_version INTEGER NOT NULL DEFAULT 1`, incremented by the application on every update and used as the EF Core concurrency token. Append-only tables have none. |
| Text comparison | Identifiers that users type (usernames, personnel numbers, serial numbers, lot numbers) use `COLLATE NOCASE` in their unique indexes. **NOCASE folds ASCII only** (review F-m6); non-ASCII text is stored and compared as entered. |
| Delete behaviour | **Default `ON DELETE RESTRICT`, `ON UPDATE RESTRICT`** (primary keys never change). `CASCADE` is used **only** for pure junction rows and 1:1 owned content, listed per table. Business records are **never physically deleted**; they are deactivated (`is_active = 0`) or cancelled (status). |
| Audit columns | **Not repeated on every table.** Who/when for every insert and update is recorded by the audit interceptor in `aud_entry` (ADR-09). Business tables carry actor columns **only** where the actor is part of the business fact (maker, approver, poster, recorder). See V-05. |
| Lookup references | `<name>_value_id TEXT` → `adm_lookup_value(id)`. Each such column belongs to one named list (documented per column); membership in the right list is validated by the application (§13, residual risk RR-02). |

---

## 3. Table catalogue

**60 tables in 12 modules.**

| # | Table | Module | Purpose | Kind |
|---|---|---|---|---|
| T01 | `adm_setting` | Administration | Typed system settings (back-dating window, period length, time zone, etc.) | Config |
| T02 | `adm_term` | Administration | Configurable terminology per language | Config |
| T03 | `adm_lookup_list` | Administration | Named classification lists | Config |
| T04 | `adm_lookup_value` | Administration | Values of classification lists | Config |
| T05 | `org_level_type` | Organization | Configurable hierarchy levels | Config |
| T06 | `org_level_rule` | Organization | Allowed parent/child level combinations | Junction |
| T07 | `org_unit` | Organization | Organizational units (single-parent tree) | Master |
| T08 | `org_location` | Organization | Physical sites | Master |
| T09 | `org_store` | Organization | Stores (central/company stores) at locations | Master |
| T10 | `org_appointment` | Organization | Appointments within units (e.g. Quartermaster) | Master |
| T11 | `per_person` | Personnel | Personnel master | Master |
| T12 | `per_posting` | Personnel | Posting/attachment history to units | History |
| T13 | `per_team` | Personnel | Named teams | Master |
| T14 | `per_team_member` | Personnel | Team membership over time | Junction (dated) |
| T15 | `per_appointment_holding` | Personnel | Who held which appointment, when | History |
| T16 | `per_flag` | Personnel | Flags on personnel (e.g. missing items) | Operational |
| T17 | `idn_user` | Identity | User accounts (including the System actor) | Master |
| T18 | `idn_role` | Identity | Roles | Config |
| T19 | `idn_permission` | Identity | Fixed permission catalogue | Config (seeded) |
| T20 | `idn_role_permission` | Identity | Role ↔ permission | Junction |
| T21 | `idn_user_role` | Identity | Role grants with organizational scope | Junction (dated) |
| T22 | `idn_notification` | Identity | In-application notifications | Operational |
| T23 | `idn_notification_recipient` | Identity | Notification ↔ user, read state | Junction |
| T24 | `inv_item_category` | Inventory | Category tree (configurable) | Config |
| T25 | `inv_item_type` | Inventory | Item master | Master |
| T26 | `inv_serialized_item` | Inventory | Register of individual serialized items | Register |
| T27 | `inv_item_identifier` | Inventory | Additional identifiers of a serialized item | Register |
| T28 | `inv_lot` | Inventory | Lots/batches with expiry metadata | Register |
| T29 | `inv_authorization` | Inventory | Authorized holdings per unit and item type | Master (dated) |
| T30 | `inv_holding` | Inventory | **Projection** of current holdings by facets | Projection |
| T31 | `trx_accounting_period` | Transactions | Reporting/accounting periods and their status | Control |
| T32 | `trx_document_series` | Transactions | Document numbering counters | Control |
| T33 | `trx_document` | Transactions | Administrative transaction documents (header) | Document |
| T34 | `trx_document_line` | Transactions | Document lines | Document |
| T35 | `trx_identifier_correction` | Transactions | Lines of identifier-correction documents | Document |
| T36 | `trx_ledger_entry` | Transactions | **Immutable stock ledger** | Ledger |
| T37 | `asg_assignment` | Assignments | Individual/team assignments with tenure | Operational |
| T38 | `apr_rule` | Approvals | Approval matrix rules | Config (dated) |
| T39 | `apr_rule_step` | Approvals | Ordered steps of a rule | Config |
| T40 | `apr_request` | Approvals | Approval requests | Operational |
| T41 | `apr_request_step` | Approvals | Step snapshot + decision | Operational |
| T42 | `mnt_inspection_type` | Maintenance | Inspection/maintenance types and frequency | Config |
| T43 | `mnt_checklist_template` | Maintenance | Versioned checklist templates | Config (versioned) |
| T44 | `mnt_checklist_item` | Maintenance | Parameters of a template | Config |
| T45 | `mnt_schedule` | Maintenance | Planned inspections and next due dates | Planning |
| T46 | `mnt_inspection` | Maintenance | Inspection/maintenance events | Record |
| T47 | `mnt_inspection_item` | Maintenance | Items/lots covered by an inspection | Record |
| T48 | `mnt_inspection_response` | Maintenance | Checklist answers per item | Record |
| T49 | `mnt_defect` | Maintenance | Defects found | Record |
| T50 | `mnt_case` | Maintenance | Maintenance (repair) cases | Record |
| T51 | `mnt_case_entry` | Maintenance | Case work history | History (append-only) |
| T52 | `rec_verification` | Reconciliation | Stock verification sessions | Record |
| T53 | `rec_verification_member` | Reconciliation | Verification board members | Junction |
| T54 | `rec_count_line` | Reconciliation | Book vs counted quantities | Record |
| T55 | `rec_discrepancy` | Reconciliation | Discrepancies and resolution | Record |
| T56 | `rec_discrepancy_note` | Reconciliation | Investigation/correction history | History (append-only) |
| T57 | `aud_entry` | Audit | Change audit trail | Append-only |
| T58 | `aud_security_event` | Audit | Security events | Append-only |
| T59 | `rpt_generated_report` | Reporting | Generated-report register | Append-only |
| T60 | `rpt_generated_report_content` | Reporting | Rendered file (1:1) | Append-only |

---

## 4. Column-level schema

Column table legend: **Null** = `NN` (NOT NULL) or `—` (nullable). **PK/FK/UQ/CK** = primary key / foreign key / unique / check. All `id` columns: `TEXT NN PK CK(length(id)=36)` unless stated. All `row_version`: `INTEGER NN DEFAULT 1`.

### 4.1 Administration

#### T01 `adm_setting` — typed system settings

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| setting_key | TEXT | NN | | UQ; `CK(setting_key GLOB '[A-Z]*')` |
| setting_value | TEXT | NN | | Validated against `value_type_code` by the application |
| value_type_code | TEXT | NN | | `CK IN ('STRING','INTEGER','BOOLEAN','DATE','TIME','ENUM')` |
| description | TEXT | — | | |
| is_system | INTEGER | NN | 0 | `CK IN (0,1)`; system settings cannot be removed |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`setting_key`). Seeded keys are listed in §12.1.

#### T02 `adm_term` — configurable terminology (CR-17, CR-18)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| term_key | TEXT | NN | | e.g. `status.trx.POSTED`, `heading.parade_state.title` |
| language_code | TEXT | NN | | `CK IN ('en','hi')` (PD-09) |
| term_text | TEXT | NN | | |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`term_key`, `language_code`).

#### T03 `adm_lookup_list`

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| list_code | TEXT | NN | | UQ; e.g. `RANK`, `PERSONNEL_CATEGORY`, `STORE_TYPE`, `UNIT_OF_MEASURE`, `IDENTIFIER_TYPE`, `RETURN_CONDITION`, `DEFECT_TYPE`, `FLAG_TYPE`, `VERIFICATION_TYPE` |
| name | TEXT | NN | | |
| description | TEXT | — | | |
| is_system | INTEGER | NN | 0 | `CK IN (0,1)` — system lists are referenced by code and cannot be removed |
| row_version | INTEGER | NN | 1 | |

#### T04 `adm_lookup_value`

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| lookup_list_id | TEXT | NN | | FK → `adm_lookup_list(id)` RESTRICT |
| value_code | TEXT | NN | | Stable code |
| name | TEXT | NN | | Default (English) label |
| name_local | TEXT | — | | Optional local-language label |
| sort_order | INTEGER | NN | 0 | |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)`; deactivate, never delete |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`lookup_list_id`, `value_code`); IX(`lookup_list_id`, `sort_order`).

### 4.2 Organization

#### T05 `org_level_type` — configurable hierarchy levels (CR-05)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| level_code | TEXT | NN | | UQ; seeded `COMMAND`, `CORPS`, `DIVISION`, `BRIGADE`, `BATTALION`, `COMPANY`, `PLATOON` (PD-18) |
| name | TEXT | NN | | |
| name_local | TEXT | — | | |
| rank_order | INTEGER | NN | | `CK(rank_order > 0)`; 1 = highest; used for display/sorting only |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

#### T06 `org_level_rule` — allowed parent/child levels (M:N self-junction)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| parent_level_type_id | TEXT | NN | | PK(1); FK → `org_level_type(id)` RESTRICT |
| child_level_type_id | TEXT | NN | | PK(2); FK → `org_level_type(id)` RESTRICT |

`CK(parent_level_type_id <> child_level_type_id)`. Allows level skipping by configuration (e.g. Company directly under Battalion, or under a Brigade-level HQ if configured).

#### T07 `org_unit` — organizational units (single-parent tree, PD-18)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| level_type_id | TEXT | NN | | FK → `org_level_type(id)` RESTRICT |
| parent_unit_id | TEXT | — | | FK → `org_unit(id)` RESTRICT; NULL only for root units; `CK(parent_unit_id IS NULL OR parent_unit_id <> id)` |
| unit_code | TEXT | NN | | UQ `COLLATE NOCASE` |
| name | TEXT | NN | | e.g. "HQ Company", "Alpha Company" |
| short_name | TEXT | — | | |
| name_local | TEXT | — | | |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`unit_code`); IX(`parent_unit_id`); IX(`level_type_id`).
Integrity: parent/child level combination must exist in `org_level_rule` — **trigger** `trg_org_unit_level_rule` (BEFORE INSERT/UPDATE). Cycle prevention (an ancestor cannot become a descendant) is enforced by the application, because SQLite does not allow recursive CTEs inside triggers (V-11). Subtree queries use `WITH RECURSIVE`.

#### T08 `org_location` — physical sites

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| location_code | TEXT | NN | | UQ `COLLATE NOCASE` |
| name | TEXT | NN | | |
| description | TEXT | — | | Free description; **no coordinates or operational data** |
| responsible_unit_id | TEXT | — | | FK → `org_unit(id)` RESTRICT |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

#### T09 `org_store` — stores (central store at HQ, company stores, …) (CR-05, PD-01)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| store_code | TEXT | NN | | UQ `COLLATE NOCASE` |
| name | TEXT | NN | | e.g. "Battalion HQ Central Store", "Alpha Coy Store" |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT — unit whose store this is |
| location_id | TEXT | NN | | FK → `org_location(id)` RESTRICT |
| store_type_value_id | TEXT | — | | FK → `adm_lookup_value(id)` RESTRICT; list `STORE_TYPE` |
| custodian_appointment_id | TEXT | — | | FK → `org_appointment(id)` RESTRICT — **default custodian** for stock placed in this store (PD-04) |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`store_code`); IX(`unit_id`); IX(`location_id`).

#### T10 `org_appointment` — appointments within units

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| appointment_code | TEXT | NN | | e.g. `CO`, `QM`, `ADJT`, `2IC`, `COY_CDR`, `STORE_IC` (names are examples, configurable) |
| title | TEXT | NN | | |
| title_local | TEXT | — | | |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`unit_id`, `appointment_code`).
Note: **who holds** an appointment is stored in Personnel (`per_appointment_holding`, V-01).

### 4.3 Personnel

#### T11 `per_person` — personnel master (CR-06, PD-08)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| personnel_number | TEXT | NN | | UQ `COLLATE NOCASE` — the organization's identifying number (format configurable, validated by application) |
| full_name | TEXT | NN | | |
| full_name_local | TEXT | — | | Optional name in local script (PD-09) |
| rank_value_id | TEXT | — | | FK → `adm_lookup_value(id)`; list `RANK` |
| category_value_id | TEXT | — | | FK → `adm_lookup_value(id)`; list `PERSONNEL_CATEGORY` (e.g. officer, JCO, NCO, cadet — configurable) |
| status_code | TEXT | NN | 'ACTIVE' | `CK IN ('ACTIVE','INACTIVE')` |
| remarks | TEXT | — | | |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`personnel_number`); IX(`full_name`).
**Deliberately not stored** (PD-08): date of birth, addresses, phone numbers, family details, biometrics, photographs.

#### T12 `per_posting` — posting/attachment history

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| person_id | TEXT | NN | | FK → `per_person(id)` RESTRICT |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| posting_type_code | TEXT | NN | | `CK IN ('POSTED','ATTACHED')` |
| from_date | TEXT | NN | | |
| to_date | TEXT | — | | `CK(to_date IS NULL OR to_date >= from_date)` |
| remarks | TEXT | — | | |
| row_version | INTEGER | NN | 1 | |

Indexes: IX(`person_id`, `from_date`); IX(`unit_id`, `to_date`).
Rule: at most one open `POSTED` row per person (trigger `trg_per_posting_single_open`); attachments may overlap. The current unit is **derived** from this table (not stored on `per_person`).

#### T13 `per_team` — named teams (CR-09, PD-12)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| team_code | TEXT | NN | | |
| name | TEXT | NN | | Any name (CR-09) |
| leader_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT — default accountable person for team assignments |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`unit_id`, `team_code`).

#### T14 `per_team_member` — team membership (M:N person ↔ team, dated)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK (surrogate, because the same person may rejoin) |
| team_id | TEXT | NN | | FK → `per_team(id)` RESTRICT |
| person_id | TEXT | NN | | FK → `per_person(id)` RESTRICT |
| from_date | TEXT | NN | | |
| to_date | TEXT | — | | `CK(to_date IS NULL OR to_date >= from_date)` |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`team_id`, `person_id`, `from_date`); IX(`person_id`).

#### T15 `per_appointment_holding` — appointment holders over time (V-01)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| appointment_id | TEXT | NN | | FK → `org_appointment(id)` RESTRICT |
| person_id | TEXT | NN | | FK → `per_person(id)` RESTRICT |
| from_date | TEXT | NN | | |
| to_date | TEXT | — | | `CK(to_date IS NULL OR to_date >= from_date)` |
| is_acting | INTEGER | NN | 0 | `CK IN (0,1)` — officiating holder (e.g. 2IC acting for QM) |
| row_version | INTEGER | NN | 1 | |

Indexes: IX(`appointment_id`, `from_date`); IX(`person_id`).
Rule: at most one open non-acting holder per appointment (trigger `trg_per_appt_single_substantive`).

#### T16 `per_flag` — personnel flags (CR-14, PD-07)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| person_id | TEXT | NN | | FK → `per_person(id)` RESTRICT |
| flag_type_value_id | TEXT | NN | | FK → `adm_lookup_value(id)`; list `FLAG_TYPE` (e.g. missing items) |
| reason | TEXT | NN | | |
| raised_at | TEXT | NN | | |
| cleared_at | TEXT | — | | `CK(cleared_at IS NULL OR cleared_at >= raised_at)` |
| clearance_remarks | TEXT | — | | `CK(cleared_at IS NULL OR clearance_remarks IS NOT NULL)` |
| row_version | INTEGER | NN | 1 | |

Indexes: IX(`person_id`) **partial** `WHERE cleared_at IS NULL` (open flags).
Who raised/cleared is in the audit trail. The discrepancy that caused a flag points **to** the flag (`rec_discrepancy.personnel_flag_id`).

### 4.4 Identity and Access

#### T17 `idn_user` — user accounts

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| username | TEXT | NN | | UQ `COLLATE NOCASE` |
| display_name | TEXT | NN | | |
| password_hash | TEXT | — | | Framework password-hasher output (salted, iterated). NULL only for the System actor. `CK(is_system = 1 OR password_hash IS NOT NULL)` |
| person_id | TEXT | — | | FK → `per_person(id)` RESTRICT; **UQ** (optional 1:1 user ↔ person) |
| status_code | TEXT | NN | 'ACTIVE' | `CK IN ('ACTIVE','DISABLED')` |
| must_change_password | INTEGER | NN | 1 | `CK IN (0,1)` |
| failed_login_count | INTEGER | NN | 0 | `CK(failed_login_count >= 0)` |
| lockout_until_at | TEXT | — | | |
| last_login_at | TEXT | — | | |
| password_changed_at | TEXT | — | | |
| is_system | INTEGER | NN | 0 | `CK IN (0,1)`; exactly one seeded **System actor** (`username = 'system'`, `DISABLED`, cannot log in) used for background work (review F-m4) |
| created_at | TEXT | NN | | |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`username`); UQ(`person_id`) (partial `WHERE person_id IS NOT NULL`); UQ(`is_system`) partial `WHERE is_system = 1` (single System actor).

#### T18 `idn_role`

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| role_code | TEXT | NN | | UQ |
| name | TEXT | NN | | |
| description | TEXT | — | | |
| is_system | INTEGER | NN | 0 | `CK IN (0,1)` (seeded administrator role) |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

#### T19 `idn_permission` — fixed permission catalogue (seeded by the application)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| permission_code | TEXT | NN | | UQ; e.g. `trx.document.create`, `trx.document.post`, `apr.decide`, `org.manage`, `rpt.generate`, `adm.backup.restore` |
| module_code | TEXT | NN | | `CK IN ('ADM','ORG','PER','IDN','INV','TRX','ASG','APR','MNT','REC','AUD','RPT')` |
| description | TEXT | NN | | |

#### T20 `idn_role_permission` — junction (M:N role ↔ permission)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| role_id | TEXT | NN | | PK(1); FK → `idn_role(id)` **CASCADE** |
| permission_id | TEXT | NN | | PK(2); FK → `idn_permission(id)` **CASCADE** |

CASCADE is safe: pure junction rows; every change is audited.

#### T21 `idn_user_role` — role grants with organizational scope (dated)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT |
| role_id | TEXT | NN | | FK → `idn_role(id)` RESTRICT |
| scope_unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| include_subunits | INTEGER | NN | 1 | `CK IN (0,1)` |
| valid_from | TEXT | NN | | date |
| valid_to | TEXT | — | | `CK(valid_to IS NULL OR valid_to >= valid_from)` |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`user_id`, `role_id`, `scope_unit_id`, `valid_from`); IX(`user_id`).
Grants are ended (`valid_to`), never deleted, so "who had authority on date D" is answerable.

#### T22 `idn_notification` — in-app notifications (A-07, PD-21; ownership moved from Administration, V-02)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| notification_type_code | TEXT | NN | | `CK IN ('APPROVAL_PENDING','ASSIGNMENT_OVERDUE','DISCREPANCY_RAISED','INSPECTION_DUE','LOT_EXPIRY','DUTY_OUTSTANDING','GENERAL')` |
| severity_code | TEXT | NN | 'INFO' | `CK IN ('INFO','WARNING','CRITICAL')` |
| unit_id | TEXT | — | | FK → `org_unit(id)` RESTRICT |
| title | TEXT | NN | | |
| message | TEXT | NN | | |
| subject_type | TEXT | — | | Untyped reference for navigation (see §5.4) |
| subject_id | TEXT | — | | `CK((subject_type IS NULL) = (subject_id IS NULL))` |
| dedupe_key | TEXT | — | | UQ (partial, non-null) — prevents repeat alerts, e.g. `ASG-OVERDUE:<assignment id>` |
| created_at | TEXT | NN | | |
| resolved_at | TEXT | — | | |

Indexes: IX(`created_at`); UQ(`dedupe_key`) partial.

#### T23 `idn_notification_recipient` — junction (M:N notification ↔ user)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| notification_id | TEXT | NN | | PK(1); FK → `idn_notification(id)` **CASCADE** |
| user_id | TEXT | NN | | PK(2); FK → `idn_user(id)` RESTRICT |
| read_at | TEXT | — | | |

Indexes: IX(`user_id`, `read_at`).

### 4.5 Inventory

#### T24 `inv_item_category` — configurable category tree

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| parent_category_id | TEXT | — | | FK → `inv_item_category(id)` RESTRICT; `CK(parent_category_id IS NULL OR parent_category_id <> id)` |
| category_code | TEXT | NN | | UQ |
| name | TEXT | NN | | e.g. "Arms", "Ammunition", "Ammunition – Training", "Ammunition – First line", "General stores" (examples; all configurable, PD-06) |
| name_local | TEXT | — | | |
| sort_order | INTEGER | NN | 0 | |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

Indexes: IX(`parent_category_id`). Reports (e.g. the Parade State) group by this tree.

#### T25 `inv_item_type` — item master (CR-07)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| category_id | TEXT | NN | | FK → `inv_item_category(id)` RESTRICT |
| item_code | TEXT | NN | | UQ `COLLATE NOCASE` |
| nomenclature | TEXT | NN | | Official description |
| nomenclature_local | TEXT | — | | |
| part_number | TEXT | — | | Catalogue/part number (CR-07, [M] "part numbers") |
| tracking_mode_code | TEXT | NN | | `CK IN ('SERIALIZED','QUANTITY')` (ADR-07) |
| is_lot_tracked | INTEGER | NN | 0 | `CK IN (0,1)` |
| is_consumable | INTEGER | NN | 0 | `CK IN (0,1)` — quantity may be recorded as *expended* on return (ammunition) |
| requires_case_return | INTEGER | NN | 0 | `CK IN (0,1)` — expended quantity must be matched by spent cases deposited (PD-06) |
| unit_of_measure_value_id | TEXT | NN | | FK → `adm_lookup_value(id)`; list `UNIT_OF_MEASURE` |
| is_controlled | INTEGER | NN | 0 | `CK IN (0,1)` — controlled item category for approval/report purposes |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

Checks:
- `CK(tracking_mode_code = 'QUANTITY' OR (is_lot_tracked = 0 AND is_consumable = 0))` — serialized items are neither lot-tracked nor consumable.
- `CK(requires_case_return = 0 OR is_consumable = 1)`.

Three tracking modes (ADR-07) are therefore `SERIALIZED`, `QUANTITY + lot`, `QUANTITY without lot`. **No stock item is forced to have a serial number** (PD-13).

#### T26 `inv_serialized_item` — serialized item register

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| item_type_id | TEXT | NN | | FK → `inv_item_type(id)` RESTRICT; trigger: type must be `SERIALIZED` |
| serial_number | TEXT | NN | | Primary identifier as marked on the item |
| charge_status_code | TEXT | NN | 'PENDING' | `CK IN ('PENDING','ON_CHARGE','STRUCK_OFF','VOID')` — `PENDING` while the receipt/opening document is unposted; `VOID` if that draft is cancelled |
| serviceability_code | TEXT | NN | 'SERVICEABLE' | `CK IN ('SERVICEABLE','UNSERVICEABLE','UNDER_MAINTENANCE')` — **availability**, owned by Inventory, changed by Maintenance through the Inventory contract |
| remarks | TEXT | — | | |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`item_type_id`, `serial_number` COLLATE NOCASE); IX(`charge_status_code`); IX(`serviceability_code`).
`serial_number` changes **only** by posting an `IDENTIFIER_CORRECTION` document (PD-15).

#### T27 `inv_item_identifier` — additional identifiers (chassis no., registration no., etc.)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| serialized_item_id | TEXT | NN | | FK → `inv_serialized_item(id)` RESTRICT |
| identifier_type_value_id | TEXT | NN | | FK → `adm_lookup_value(id)`; list `IDENTIFIER_TYPE` |
| identifier_value | TEXT | NN | | |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`serialized_item_id`, `identifier_type_value_id`); UQ(`identifier_type_value_id`, `identifier_value` COLLATE NOCASE).
After the item is `ON_CHARGE`, values change only through `IDENTIFIER_CORRECTION` (PD-15).

#### T28 `inv_lot` — lots/batches (CR-11: lot number, expiry)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| item_type_id | TEXT | NN | | FK → `inv_item_type(id)` RESTRICT; trigger: type must be lot-tracked |
| lot_number | TEXT | NN | | |
| manufacture_date | TEXT | — | | Administrative metadata |
| expiry_date | TEXT | — | | `CK(expiry_date IS NULL OR manufacture_date IS NULL OR expiry_date >= manufacture_date)` |
| lot_status_code | TEXT | NN | 'ACTIVE' | `CK IN ('ACTIVE','EXPIRED','BLOCKED')` — administrative status only |
| remarks | TEXT | — | | |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`item_type_id`, `lot_number` COLLATE NOCASE); IX(`expiry_date`).

#### T29 `inv_authorization` — authorized holdings (entitlement, PD-13 / OQ-24)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| item_type_id | TEXT | NN | | FK → `inv_item_type(id)` RESTRICT |
| authorized_quantity | INTEGER | NN | | `CK(authorized_quantity >= 0)` |
| effective_from | TEXT | NN | | date |
| effective_to | TEXT | — | | `CK(effective_to IS NULL OR effective_to >= effective_from)` |
| authority_reference | TEXT | — | | Letter/order reference |
| remarks | TEXT | — | | |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`unit_id`, `item_type_id`, `effective_from`). Overlapping periods for the same unit and item type are rejected (trigger `trg_inv_authorization_no_overlap`).
Authorized holdings are **never** mixed with actual holdings; they are compared only in reports.

#### T30 `inv_holding` — current holdings projection (ADR-06)

Each row is one **facet combination** with a positive quantity. A serialized item occupies exactly one row with quantity 1.

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| item_type_id | TEXT | NN | | FK → `inv_item_type(id)` RESTRICT |
| serialized_item_id | TEXT | — | | FK → `inv_serialized_item(id)` RESTRICT |
| lot_id | TEXT | — | | FK → `inv_lot(id)` RESTRICT |
| owner_unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT — **ownership** facet |
| store_id | TEXT | NN | | FK → `org_store(id)` RESTRICT — **physical location** facet (store on whose register the item is held) |
| presence_code | TEXT | NN | | `CK IN ('IN_STORE','OUT_ON_DUTY','AWAY_FOR_MAINTENANCE')` — **physical location** facet (where, relative to that store) |
| custodian_appointment_id | TEXT | — | | FK → `org_appointment(id)` RESTRICT — **custody** facet (appointment) |
| custodian_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT — **custody** facet (person) |
| assigned_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT — **assignment** facet (individual) |
| assigned_team_id | TEXT | — | | FK → `per_team(id)` RESTRICT — **assignment** facet (team) |
| quantity | INTEGER | NN | | `CK(quantity > 0)` — rows reaching 0 are deleted by the posting service |
| last_entry_seq | INTEGER | NN | | Last `trx_ledger_entry.entry_seq` applied (consistency checking) |
| row_version | INTEGER | NN | 1 | |

Checks:
- `CK((custodian_appointment_id IS NULL) <> (custodian_person_id IS NULL))` — **exactly one custodian** (PD-04)
- `CK(assigned_person_id IS NULL OR assigned_team_id IS NULL)` — at most one assignee
- `CK(serialized_item_id IS NULL OR (quantity = 1 AND lot_id IS NULL))`

Indexes:
- **UQ(`serialized_item_id`) partial `WHERE serialized_item_id IS NOT NULL`** — a serialized item can never be in two places at once.
- **UQ expression** for quantity rows: (`item_type_id`, `ifnull(lot_id,'')`, `owner_unit_id`, `store_id`, `presence_code`, `ifnull(custodian_appointment_id,'')`, `ifnull(custodian_person_id,'')`, `ifnull(assigned_person_id,'')`, `ifnull(assigned_team_id,'')`) `WHERE serialized_item_id IS NULL` — one row per facet combination (needed because SQLite treats NULLs as distinct in plain unique indexes, V-06).
- IX(`store_id`, `presence_code`); IX(`owner_unit_id`); IX(`assigned_person_id`); IX(`assigned_team_id`); IX(`lot_id`).

**Projection rule:** this table is written **only** by the posting service in the same database transaction as the ledger entries, and can be fully rebuilt from `trx_ledger_entry` (§7.3).

### 4.6 Transactions

**Document kinds** (fixed codes, PD-02). Used by `trx_document.document_kind_code`, `trx_document_series.document_kind_code` and approval action codes `TRX.<kind>`:

`OPENING_BALANCE`, `RECEIPT`, `TRANSFER`, `OWNERSHIP_TRANSFER`, `CUSTODY_CHANGE`, `ISSUE`, `RETURN`, `DUTY_OUT`, `DUTY_IN`, `MAINTENANCE_OUT`, `MAINTENANCE_IN`, `ADJUSTMENT_INCREASE`, `ADJUSTMENT_DECREASE`, `WRITE_OFF`, `REVERSAL`, `IDENTIFIER_CORRECTION` (16 kinds).

#### T31 `trx_accounting_period` — reporting/accounting periods (PD-14 / OQ-25)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT — the unit whose books the period covers (normally the battalion) |
| start_date | TEXT | NN | | local date |
| end_date | TEXT | NN | | `CK(end_date >= start_date)` |
| status_code | TEXT | NN | 'OPEN' | `CK IN ('OPEN','CLOSED')` |
| closed_at | TEXT | — | | |
| closed_by_user_id | TEXT | — | | FK → `idn_user(id)` RESTRICT |
| row_version | INTEGER | NN | 1 | |

Checks: `CK(status_code = 'OPEN' OR (closed_at IS NOT NULL AND closed_by_user_id IS NOT NULL))`.
Indexes: UQ(`unit_id`, `start_date`). Overlapping periods per unit rejected (trigger `trg_trx_period_no_overlap`).
Re-opening a closed period is a permissioned, approvable action (`TRX.PERIOD_REOPEN`) recorded as a security event (PD-14).
**Period creation (V-19):** posting requires an OPEN period covering `effective_at`. The System actor creates the next period automatically, ahead of need, according to `PERIOD_LENGTH`. The first period is created at installation from `ACCOUNTING_START_DATE`.

#### T32 `trx_document_series` — numbering counters

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| document_kind_code | TEXT | NN | | `CK IN (<16 kinds>)` |
| calendar_year | INTEGER | NN | | `CK(calendar_year BETWEEN 2000 AND 2999)` |
| prefix | TEXT | NN | | Configurable, e.g. `ACOY/RCT/` |
| last_number | INTEGER | NN | 0 | `CK(last_number >= 0)` |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`unit_id`, `document_kind_code`, `calendar_year`). Incremented inside the `BEGIN IMMEDIATE` write transaction (ADR-04), so numbers are never duplicated.

#### T33 `trx_document` — administrative transaction document (header) (CR-10, CR-13)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| document_kind_code | TEXT | NN | | `CK IN (<16 kinds>)` |
| document_number | TEXT | NN | | UQ — assigned at creation from `trx_document_series` |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT — accounting/approval scope |
| status_code | TEXT | NN | 'DRAFT' | `CK IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','POSTED','CANCELLED')` |
| effective_at | TEXT | NN | | **When the event happened** (UTC) — CR-10 times, PD-11 |
| created_at | TEXT | NN | | **When it was entered** (UTC) — recorded-at |
| maker_user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT — the user who keyed the entry |
| submitted_at | TEXT | — | | |
| approval_request_id | TEXT | — | | FK → `apr_request(id)` RESTRICT — current request, if approval applies |
| posted_at | TEXT | — | | |
| posted_by_user_id | TEXT | — | | FK → `idn_user(id)` RESTRICT (the System actor when posting follows approval automatically) |
| accounting_period_id | TEXT | — | | FK → `trx_accounting_period(id)` RESTRICT — set at posting |
| from_store_id | TEXT | — | | FK → `org_store(id)` RESTRICT |
| to_store_id | TEXT | — | | FK → `org_store(id)` RESTRICT; `CK(from_store_id IS NULL OR to_store_id IS NULL OR from_store_id <> to_store_id)` |
| owner_unit_id | TEXT | — | | FK → `org_unit(id)` RESTRICT — owner of stock affected / new owner (kind-specific, §4.6.1) |
| presence_code | TEXT | — | | `CK(presence_code IS NULL OR presence_code IN ('IN_STORE','OUT_ON_DUTY','AWAY_FOR_MAINTENANCE'))` — selects stock for adjustments/write-offs |
| to_custodian_appointment_id | TEXT | — | | FK → `org_appointment(id)` RESTRICT |
| to_custodian_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT; `CK(to_custodian_appointment_id IS NULL OR to_custodian_person_id IS NULL)` |
| reverses_document_id | TEXT | — | | FK → `trx_document(id)` RESTRICT; **UQ** (partial, non-null) — a document can be reversed only once |
| corrects_document_id | TEXT | — | | FK → `trx_document(id)` RESTRICT — corrected replacement for an earlier document |
| source_reference | TEXT | — | | Paper register reference, e.g. "A Coy Duty Register, p.14, s.no 7" (PD-16) |
| responsible_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT — person responsible for the source entry, e.g. the Course NCO (PD-16) |
| authority_reference | TEXT | — | | Order/authority for the transaction (PD-10) |
| remarks | TEXT | — | | |
| row_version | INTEGER | NN | 1 | |

Checks:
- `CK((document_kind_code = 'REVERSAL') = (reverses_document_id IS NOT NULL))`
- `CK(corrects_document_id IS NULL OR document_kind_code NOT IN ('REVERSAL','IDENTIFIER_CORRECTION'))`
- `CK(status_code NOT IN ('SUBMITTED','APPROVED','REJECTED','POSTED') OR submitted_at IS NOT NULL)`
- `CK(status_code <> 'POSTED' OR (posted_at IS NOT NULL AND posted_by_user_id IS NOT NULL AND accounting_period_id IS NOT NULL))`
- `CK(effective_at <= created_at)` — no future-dated entries (clock-rollback detection is separate, ADR-11)

Indexes: UQ(`document_number`); IX(`status_code`); IX(`unit_id`, `effective_at`); IX(`document_kind_code`, `effective_at`); IX(`corrects_document_id`); UQ(`reverses_document_id`) partial; IX(`approval_request_id`).

Immutability triggers: `trg_trx_document_no_delete` (no DELETE ever); `trg_trx_document_frozen` (no UPDATE when `OLD.status_code IN ('POSTED','CANCELLED')`).
Allowed transitions (domain-enforced): `DRAFT→SUBMITTED→APPROVED→POSTED`; `DRAFT→POSTED` when no approval applies; `SUBMITTED→REJECTED→DRAFT` (revise and resubmit with a new request); `DRAFT→CANCELLED`.
"Corrected by …" and "reversed by …" are **derived** by querying `corrects_document_id` / `reverses_document_id`, so the original row is never touched.

#### T34 `trx_document_line`

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| document_id | TEXT | NN | | FK → `trx_document(id)` RESTRICT |
| line_no | INTEGER | NN | | `CK(line_no > 0)` |
| item_type_id | TEXT | NN | | FK → `inv_item_type(id)` RESTRICT |
| serialized_item_id | TEXT | — | | FK → `inv_serialized_item(id)` RESTRICT |
| lot_id | TEXT | — | | FK → `inv_lot(id)` RESTRICT |
| quantity | INTEGER | NN | | `CK(quantity > 0)` |
| person_id | TEXT | — | | FK → `per_person(id)` RESTRICT — individual concerned (drawn by / issued to / returned by) |
| team_id | TEXT | — | | FK → `per_team(id)` RESTRICT; `CK(person_id IS NULL OR team_id IS NULL)` |
| related_line_id | TEXT | — | | FK → `trx_document_line(id)` RESTRICT — DUTY_IN→DUTY_OUT line, RETURN→ISSUE line, MAINTENANCE_IN→MAINTENANCE_OUT line, REVERSAL→original line |
| quantity_returned | INTEGER | — | | `CK(quantity_returned IS NULL OR quantity_returned >= 0)` (DUTY_IN) |
| quantity_expended | INTEGER | — | | `CK(quantity_expended IS NULL OR quantity_expended >= 0)` (DUTY_IN, consumables only) |
| cases_deposited | INTEGER | — | | `CK(cases_deposited IS NULL OR cases_deposited >= 0)` (DUTY_IN, `requires_case_return` items) |
| return_condition_value_id | TEXT | — | | FK → `adm_lookup_value(id)`; list `RETURN_CONDITION` (e.g. all correct / defect reported) |
| line_remarks | TEXT | — | | Defect description etc. |
| row_version | INTEGER | NN | 1 | |

Checks:
- `CK(serialized_item_id IS NULL OR (quantity = 1 AND lot_id IS NULL))`
- `CK(quantity_returned IS NULL OR quantity_returned + ifnull(quantity_expended,0) = quantity)` — on a DUTY_IN line, `quantity` = quantity accounted for by this return (returned + expended)

Indexes: UQ(`document_id`, `line_no`); IX(`serialized_item_id`); IX(`related_line_id`); IX(`person_id`); IX(`lot_id`).
Triggers: lines may be inserted/updated/deleted **only while the parent document is `DRAFT`** (`trg_trx_line_draft_only_ins/upd/del`).
Partial returns are allowed: several DUTY_IN lines may reference one DUTY_OUT line. The outstanding quantity is **derived**: `out.quantity − Σ(in.quantity)`.

#### T35 `trx_identifier_correction` — identifier corrections (PD-15 / OQ-27)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| document_id | TEXT | NN | | FK → `trx_document(id)` RESTRICT (kind `IDENTIFIER_CORRECTION`, trigger-checked) |
| serialized_item_id | TEXT | NN | | FK → `inv_serialized_item(id)` RESTRICT |
| identifier_type_value_id | TEXT | — | | FK → `adm_lookup_value(id)`; NULL = the primary `serial_number` |
| old_value | TEXT | NN | | |
| new_value | TEXT | NN | | `CK(old_value <> new_value)` |

Indexes: UQ(`document_id`, `serialized_item_id`, `ifnull(identifier_type_value_id,'')`) (expression). Draft-only edit triggers as for lines.
On posting, Inventory applies the new value; the old value stays here permanently.

#### T36 `trx_ledger_entry` — immutable stock ledger (ownership moved from Inventory, V-03)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| entry_seq | INTEGER | NN | | **PK AUTOINCREMENT** — global posting order; never reused |
| document_id | TEXT | NN | | FK → `trx_document(id)` RESTRICT |
| document_line_id | TEXT | NN | | FK → `trx_document_line(id)` RESTRICT |
| item_type_id | TEXT | NN | | FK → `inv_item_type(id)` RESTRICT |
| serialized_item_id | TEXT | — | | FK → `inv_serialized_item(id)` RESTRICT |
| lot_id | TEXT | — | | FK → `inv_lot(id)` RESTRICT |
| owner_unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| store_id | TEXT | NN | | FK → `org_store(id)` RESTRICT |
| presence_code | TEXT | NN | | `CK IN ('IN_STORE','OUT_ON_DUTY','AWAY_FOR_MAINTENANCE')` |
| custodian_appointment_id | TEXT | — | | FK → `org_appointment(id)` RESTRICT |
| custodian_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT |
| assigned_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT |
| assigned_team_id | TEXT | — | | FK → `per_team(id)` RESTRICT |
| quantity_delta | INTEGER | NN | | `CK(quantity_delta <> 0)` — negative leaves a facet combination, positive enters one |
| effective_at | TEXT | NN | | Copied from the document at posting (immutable snapshot) |
| posted_at | TEXT | NN | | |

Checks: exactly-one-custodian and at-most-one-assignee checks as on `inv_holding`; `CK(serialized_item_id IS NULL OR (abs(quantity_delta) = 1 AND lot_id IS NULL))`.
Indexes: IX(`item_type_id`, `effective_at`); IX(`serialized_item_id`, `effective_at`); IX(`store_id`, `effective_at`); IX(`document_id`); IX(`lot_id`).
Triggers: `trg_trx_ledger_no_update`, `trg_trx_ledger_no_delete` — RAISE(ABORT) unconditionally.

Each entry is a **complete facet snapshot** at posting time: why this is not duplication is explained in §5.5.

##### 4.6.1 Posting rules by document kind (PD-02, PD-04)

"Source" = holding rows decremented; "Target" = holding rows incremented. Unlisted facets keep their source values.

| Kind | Source → Target change | Notes |
|---|---|---|
| `OPENING_BALANCE`, `RECEIPT` | none → owner `owner_unit_id`, store `to_store_id`, `IN_STORE`, custodian = header custodian or the store's default appointment, unassigned | New serialized items: `PENDING → ON_CHARGE` |
| `TRANSFER` | store `from_store_id` → `to_store_id`; custodian → destination store default unless overridden | **Ownership and assignment unchanged** (CR-08 example) |
| `OWNERSHIP_TRANSFER` | owner → `owner_unit_id` | Location/custody/assignment unchanged |
| `CUSTODY_CHANGE` | custodian → header `to_custodian_*` | |
| `ISSUE` | assignment → line `person_id` / `team_id` | Always created together with an `asg_assignment` (PD-12). Custody and location unchanged |
| `RETURN` | assignment → none | `related_line_id` → ISSUE line |
| `DUTY_OUT` | presence `IN_STORE` → `OUT_ON_DUTY` | Line `person_id` required (drawn by). **Custody, ownership and assignment unchanged** (PD-04; not an issue) |
| `DUTY_IN` | `OUT_ON_DUTY` → `IN_STORE` for `quantity_returned`; `quantity_expended` leaves stock (negative entry only) | Defect → `mnt_defect`; shortfall or case shortfall → `rec_discrepancy` (PD-06) |
| `MAINTENANCE_OUT` / `MAINTENANCE_IN` | `IN_STORE` ↔ `AWAY_FOR_MAINTENANCE` | Only when an item physically leaves the store for repair |
| `ADJUSTMENT_INCREASE` | none → facets from header (store, owner, presence, custodian default) | Normally created from an approved discrepancy resolution |
| `ADJUSTMENT_DECREASE`, `WRITE_OFF` | facets from header (`from_store_id`, `owner_unit_id`, `presence_code`) → none | `WRITE_OFF` sets serialized items `STRUCK_OFF` |
| `REVERSAL` | exact negation of every ledger entry of `reverses_document_id` | Lines mirror the original lines via `related_line_id`; serialized status changes are reversed |
| `IDENTIFIER_CORRECTION` | no ledger entries | Applies `trx_identifier_correction` rows to the register |

**Precondition (V-20):** every holding needs exactly one custodian. Stock can therefore be received into or transferred to a store only if the document names a custodian **or** the store has a default `custodian_appointment_id`. Otherwise the domain rejects the document with a clear message. Store set-up requires a custodian appointment before first use.

Kind-specific header/line requirements (e.g. `TRANSFER` needs both stores) are enforced by the domain model. They cannot be expressed as SQLite `CHECK`s without one table per kind (residual risk RR-03).

### 4.7 Assignments

#### T37 `asg_assignment` — individual and team assignments with tenure (CR-09)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| assignment_number | TEXT | NN | | UQ |
| assignment_type_code | TEXT | NN | | `CK IN ('INDIVIDUAL','TEAM')` |
| person_id | TEXT | — | | FK → `per_person(id)` RESTRICT |
| team_id | TEXT | — | | FK → `per_team(id)` RESTRICT |
| responsible_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT — accountable person for a team assignment (PD-12) |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| issue_document_id | TEXT | NN | | FK → `trx_document(id)` RESTRICT; **UQ** — 1:1 with its ISSUE document |
| start_date | TEXT | NN | | |
| expected_end_date | TEXT | — | | Tenure end; NULL = open-ended (e.g. personal issue on posting); `CK(expected_end_date IS NULL OR expected_end_date >= start_date)` |
| status_code | TEXT | NN | 'PENDING' | `CK IN ('PENDING','ACTIVE','CLOSED','CANCELLED')` — `PENDING` until the ISSUE document posts |
| closed_at | TEXT | — | | `CK(status_code <> 'CLOSED' OR closed_at IS NOT NULL)` |
| authorization_reference | TEXT | — | | Prototype field "authorization reference" (PD-10) |
| remarks | TEXT | — | | |
| created_by_user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT |
| row_version | INTEGER | NN | 1 | |

Checks:
- `CK((assignment_type_code = 'INDIVIDUAL' AND person_id IS NOT NULL AND team_id IS NULL) OR (assignment_type_code = 'TEAM' AND team_id IS NOT NULL AND person_id IS NULL AND responsible_person_id IS NOT NULL))`

Indexes: UQ(`assignment_number`); UQ(`issue_document_id`); IX(`status_code`, `expected_end_date`) (overdue scan); IX(`person_id`); IX(`team_id`).
**Items of an assignment are the lines of its ISSUE document**: no item copy is stored (single source of truth, review F-C3). "Overdue" is derived (`ACTIVE` and `expected_end_date < today`) and raises one notification (`dedupe_key`). The assignment closes when every ISSUE line has been returned.

### 4.8 Approvals

**Action codes** (fixed by the application; examples): `TRX.<document kind>` for each of the 16 kinds, `TRX.PERIOD_REOPEN`, `MNT.INSPECTION`, `MNT.RETURN_TO_SERVICE`, `REC.RESOLUTION`. Seeded rules are listed in PD-02.

#### T38 `apr_rule` — approval matrix rule (CR-13, ADR-08)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| action_code | TEXT | NN | | `CK(action_code GLOB '[A-Z][A-Z][A-Z].[A-Z]*')` |
| scope_unit_id | TEXT | — | | FK → `org_unit(id)` RESTRICT; NULL = installation-wide default |
| include_subunits | INTEGER | NN | 1 | `CK IN (0,1)` |
| requires_approval | INTEGER | NN | 1 | `CK IN (0,1)` — 0 = action may be posted by an authorized maker without a checker |
| effective_from | TEXT | NN | | date |
| effective_to | TEXT | — | | `CK(effective_to IS NULL OR effective_to >= effective_from)` |
| remarks | TEXT | — | | |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ expression (`action_code`, `ifnull(scope_unit_id,'')`, `effective_from`); IX(`action_code`).
**No quantity thresholds or other conditions** (review F-M4). Rule resolution: the most specific active scope that contains the subject's unit wins; with no rule, the `APPROVAL_DEFAULT_WHEN_NO_RULE` setting applies (seed: `REQUIRED`, fail-safe).
Rules are not edited once used; a change is a new row with a new `effective_from` (old row gets `effective_to`). Requests keep their own step snapshot either way.

#### T39 `apr_rule_step`

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| rule_id | TEXT | NN | | FK → `apr_rule(id)` RESTRICT |
| step_no | INTEGER | NN | | `CK(step_no > 0)` |
| required_role_id | TEXT | — | | FK → `idn_role(id)` RESTRICT |
| required_appointment_id | TEXT | — | | FK → `org_appointment(id)` RESTRICT |
| allow_prior_step_approver | INTEGER | NN | 0 | `CK IN (0,1)` — may someone who approved an earlier step also approve this one |

Checks: `CK((required_role_id IS NULL) <> (required_appointment_id IS NULL))` — a step requires **either** a role (with scope) **or** a specific appointment (e.g. "CO of this battalion").
Indexes: UQ(`rule_id`, `step_no`).

#### T40 `apr_request` — approval request

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| action_code | TEXT | NN | | |
| subject_type | TEXT | NN | | e.g. `trx_document`, `mnt_inspection`, `mnt_case`, `rec_discrepancy`, `trx_accounting_period` — untyped reference (§5.4) |
| subject_id | TEXT | NN | | |
| subject_reference | TEXT | NN | | Human-readable reference, e.g. document number |
| scope_unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| rule_id | TEXT | — | | FK → `apr_rule(id)` RESTRICT — rule applied; NULL when the installation default applied |
| maker_user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT |
| status_code | TEXT | NN | 'PENDING' | `CK IN ('PENDING','APPROVED','REJECTED','WITHDRAWN')` |
| submitted_at | TEXT | NN | | |
| completed_at | TEXT | — | | `CK(status_code = 'PENDING' OR completed_at IS NOT NULL)` |
| row_version | INTEGER | NN | 1 | |

Indexes: IX(`status_code`, `scope_unit_id`); IX(`subject_type`, `subject_id`); **UQ(`subject_type`, `subject_id`) partial `WHERE status_code = 'PENDING'`** (one open request per subject).
Trigger: no UPDATE once `status_code` is not `PENDING` (`trg_apr_request_frozen`); no DELETE.

#### T41 `apr_request_step` — step snapshot and decision

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| request_id | TEXT | NN | | FK → `apr_request(id)` RESTRICT |
| step_no | INTEGER | NN | | `CK(step_no > 0)` |
| required_role_id | TEXT | — | | FK → `idn_role(id)` RESTRICT — snapshot of the rule at submission |
| required_appointment_id | TEXT | — | | FK → `org_appointment(id)` RESTRICT — snapshot; `CK((required_role_id IS NULL) <> (required_appointment_id IS NULL))` |
| allow_prior_step_approver | INTEGER | NN | 0 | `CK IN (0,1)` — snapshot |
| decision_code | TEXT | — | | `CK(decision_code IS NULL OR decision_code IN ('APPROVED','REJECTED'))` |
| decided_by_user_id | TEXT | — | | FK → `idn_user(id)` RESTRICT |
| acting_appointment_id | TEXT | — | | FK → `org_appointment(id)` RESTRICT — appointment under which the checker acted |
| decided_at | TEXT | — | | |
| remarks | TEXT | — | | |

Checks:
- `CK((decision_code IS NULL) = (decided_by_user_id IS NULL) AND (decision_code IS NULL) = (decided_at IS NULL))`
- `CK(decision_code IS NOT 'REJECTED' OR remarks IS NOT NULL)` — rejections need a reason

Indexes: UQ(`request_id`, `step_no`); IX(`decided_by_user_id`).
**Maker-checker in the database (defence in depth, ADR-08):**
- `trg_apr_step_not_maker` — BEFORE UPDATE: `RAISE(ABORT)` if `NEW.decided_by_user_id = (SELECT maker_user_id FROM apr_request WHERE id = NEW.request_id)`.
- `trg_apr_step_distinct_approvers` — BEFORE UPDATE: abort if `allow_prior_step_approver = 0` and the same user decided an earlier step of the same request.
- `trg_apr_step_frozen` — no UPDATE once decided; no DELETE.

Snapshotting steps is deliberate (§5.5): the matrix may change later, but the request must show the authority that applied when it was decided.

### 4.9 Maintenance (CR-12, PD-22)

#### T42 `mnt_inspection_type`

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| type_code | TEXT | NN | | UQ; seeded `ROUTINE_MAINTENANCE` (1 month), `BEFORE_FIRING` (event-based), `TECH_MONTHLY` (1), `TECH_QUARTERLY` (3), `TECH_HALF_YEARLY` (6), `TECH_YEARLY` (12) — from CR-12; names configurable |
| name | TEXT | NN | | |
| name_local | TEXT | — | | |
| frequency_months | INTEGER | — | | `CK(frequency_months IS NULL OR frequency_months > 0)` |
| is_event_based | INTEGER | NN | 0 | `CK IN (0,1)`; `CK((is_event_based = 1) = (frequency_months IS NULL))` |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

#### T43 `mnt_checklist_template` — versioned templates (ownership: Maintenance, review F-M9)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| template_code | TEXT | NN | | |
| version_no | INTEGER | NN | 1 | `CK(version_no > 0)` |
| inspection_type_id | TEXT | NN | | FK → `mnt_inspection_type(id)` RESTRICT |
| item_category_id | TEXT | — | | FK → `inv_item_category(id)` RESTRICT — category the template applies to |
| name | TEXT | NN | | |
| status_code | TEXT | NN | 'DRAFT' | `CK IN ('DRAFT','ACTIVE','RETIRED')` |
| effective_from | TEXT | — | | `CK(status_code = 'DRAFT' OR effective_from IS NOT NULL)` |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`template_code`, `version_no`); IX(`inspection_type_id`, `status_code`).
A template is editable only in `DRAFT`. Changing an active template means creating a new version, so past inspection answers always refer to the parameters actually used.

#### T44 `mnt_checklist_item` — checklist parameters (client to supply ~8–10 per type; OQ-09)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| template_id | TEXT | NN | | FK → `mnt_checklist_template(id)` RESTRICT |
| item_no | INTEGER | NN | | `CK(item_no > 0)` |
| parameter_text | TEXT | NN | | Configurable text; **no technical content is seeded** |
| parameter_text_local | TEXT | — | | |
| response_type_code | TEXT | NN | 'PASS_FAIL' | `CK IN ('PASS_FAIL','PASS_FAIL_NA','TEXT')` |
| is_mandatory | INTEGER | NN | 1 | `CK IN (0,1)` |

Indexes: UQ(`template_id`, `item_no`). Trigger: insert/update/delete only while the template is `DRAFT`. "Others" findings are recorded in inspection-item remarks (CR-12).

#### T45 `mnt_schedule` — planned inspections

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| inspection_type_id | TEXT | NN | | FK → `mnt_inspection_type(id)` RESTRICT; trigger: type must not be event-based |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| store_id | TEXT | — | | FK → `org_store(id)` RESTRICT |
| item_category_id | TEXT | — | | FK → `inv_item_category(id)` RESTRICT |
| next_due_date | TEXT | NN | | Planning state; advanced by `frequency_months` when an inspection under this schedule is approved |
| is_active | INTEGER | NN | 1 | `CK IN (0,1)` |
| row_version | INTEGER | NN | 1 | |

Indexes: IX(`is_active`, `next_due_date`). The last inspection is **derived** from `mnt_inspection.schedule_id` (no back-reference, V-07).

#### T46 `mnt_inspection` — inspection / maintenance event

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| inspection_number | TEXT | NN | | UQ |
| inspection_type_id | TEXT | NN | | FK → `mnt_inspection_type(id)` RESTRICT |
| template_id | TEXT | — | | FK → `mnt_checklist_template(id)` RESTRICT — exact version used; trigger: must be `ACTIVE` at creation |
| schedule_id | TEXT | — | | FK → `mnt_schedule(id)` RESTRICT |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| store_id | TEXT | — | | FK → `org_store(id)` RESTRICT |
| inspected_at | TEXT | NN | | effective time |
| created_at | TEXT | NN | | recorded time |
| inspector_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT — e.g. armorer |
| supervisor_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT — e.g. JCO / Course NCO |
| status_code | TEXT | NN | 'DRAFT' | `CK IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','CANCELLED')` |
| approval_request_id | TEXT | — | | FK → `apr_request(id)` RESTRICT |
| recorded_by_user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT |
| source_reference | TEXT | — | | Paper record reference (PD-16) |
| remarks | TEXT | — | | |
| row_version | INTEGER | NN | 1 | |

Checks: `CK(inspected_at <= created_at)`.
Indexes: UQ(`inspection_number`); IX(`unit_id`, `inspected_at`); IX(`schedule_id`); IX(`status_code`).
Triggers: frozen when `APPROVED` or `CANCELLED`; no DELETE.

#### T47 `mnt_inspection_item` — items or lots covered

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| inspection_id | TEXT | NN | | FK → `mnt_inspection(id)` RESTRICT |
| serialized_item_id | TEXT | — | | FK → `inv_serialized_item(id)` RESTRICT |
| lot_id | TEXT | — | | FK → `inv_lot(id)` RESTRICT — lot record check (e.g. expiry/lot verification before firing, CR-12) |
| result_code | TEXT | NN | | `CK IN ('SATISFACTORY','DEFECTIVE','NOT_INSPECTED')` |
| remarks | TEXT | — | | Includes "Others" observations |

Checks: `CK((serialized_item_id IS NULL) <> (lot_id IS NULL))`.
Indexes: UQ(`inspection_id`, `serialized_item_id`) partial non-null; UQ(`inspection_id`, `lot_id`) partial non-null; IX(`serialized_item_id`). Editable only while the inspection is `DRAFT` (trigger).

#### T48 `mnt_inspection_response` — checklist answers

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| inspection_item_id | TEXT | NN | | FK → `mnt_inspection_item(id)` RESTRICT |
| checklist_item_id | TEXT | NN | | FK → `mnt_checklist_item(id)` RESTRICT; trigger: must belong to the inspection's template |
| response_code | TEXT | — | | `CK(response_code IS NULL OR response_code IN ('PASS','FAIL','NA'))` |
| response_text | TEXT | — | | for `TEXT` parameters; `CK(response_code IS NOT NULL OR response_text IS NOT NULL)` |
| remarks | TEXT | — | | |

Indexes: UQ(`inspection_item_id`, `checklist_item_id`). Editable only while the inspection is `DRAFT`.

#### T49 `mnt_defect` — defects

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| defect_number | TEXT | NN | | UQ |
| serialized_item_id | TEXT | NN | | FK → `inv_serialized_item(id)` RESTRICT |
| defect_type_value_id | TEXT | — | | FK → `adm_lookup_value(id)`; list `DEFECT_TYPE` |
| description | TEXT | NN | | |
| detected_at | TEXT | NN | | |
| source_code | TEXT | NN | | `CK IN ('DUTY_RETURN','INSPECTION','OTHER')` |
| source_document_line_id | TEXT | — | | FK → `trx_document_line(id)` RESTRICT (DUTY_IN line) |
| source_inspection_item_id | TEXT | — | | FK → `mnt_inspection_item(id)` RESTRICT |
| reported_by_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT |
| case_id | TEXT | — | | FK → `mnt_case(id)` RESTRICT — case handling this defect |
| status_code | TEXT | NN | 'OPEN' | `CK IN ('OPEN','IN_MAINTENANCE','RECTIFIED','NOT_RECTIFIABLE')` |
| row_version | INTEGER | NN | 1 | |

Checks: `CK((source_code = 'DUTY_RETURN') = (source_document_line_id IS NOT NULL))`; `CK((source_code = 'INSPECTION') = (source_inspection_item_id IS NOT NULL))`.
Indexes: UQ(`defect_number`); IX(`serialized_item_id`); IX(`case_id`); IX(`status_code`).

#### T50 `mnt_case` — maintenance (repair) case

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| case_number | TEXT | NN | | UQ |
| serialized_item_id | TEXT | NN | | FK → `inv_serialized_item(id)` RESTRICT |
| opened_at | TEXT | NN | | |
| opened_by_user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT |
| status_code | TEXT | NN | 'OPEN' | `CK IN ('OPEN','IN_PROGRESS','AWAITING_APPROVAL','CLOSED_SERVICEABLE','CLOSED_NOT_RECTIFIABLE','CANCELLED')` |
| return_to_service_request_id | TEXT | — | | FK → `apr_request(id)` RESTRICT — separate approval after maintenance (CR-12) |
| outcome_remarks | TEXT | — | | |
| closed_at | TEXT | — | | `CK(status_code NOT LIKE 'CLOSED%' OR closed_at IS NOT NULL)` |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`case_number`); **UQ(`serialized_item_id`) partial `WHERE status_code IN ('OPEN','IN_PROGRESS','AWAITING_APPROVAL')`** (one open case per item); IX(`status_code`).
Rule: `CLOSED_SERVICEABLE` requires an approved return-to-service request decided by someone other than the maker; on closure Maintenance sets the item's `serviceability_code` through the Inventory contract.

#### T51 `mnt_case_entry` — case history (append-only)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| case_id | TEXT | NN | | FK → `mnt_case(id)` RESTRICT |
| entry_at | TEXT | NN | | effective time of the work/event |
| person_id | TEXT | — | | FK → `per_person(id)` RESTRICT — e.g. armorer who did the work |
| entry_text | TEXT | NN | | Administrative description of work done/status; **no technical procedures** |
| recorded_by_user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT |
| created_at | TEXT | NN | | |

Indexes: IX(`case_id`, `entry_at`). Triggers: no UPDATE, no DELETE.

### 4.10 Reconciliation (CR-14)

#### T52 `rec_verification` — stock verification session

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| verification_number | TEXT | NN | | UQ |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| store_id | TEXT | — | | FK → `org_store(id)` RESTRICT |
| verification_type_value_id | TEXT | — | | FK → `adm_lookup_value(id)`; list `VERIFICATION_TYPE` |
| started_at | TEXT | NN | | |
| completed_at | TEXT | — | | `CK(completed_at IS NULL OR completed_at >= started_at)` |
| status_code | TEXT | NN | 'OPEN' | `CK IN ('OPEN','COMPLETED','CANCELLED')`; `CK(status_code <> 'COMPLETED' OR completed_at IS NOT NULL)` |
| recorded_by_user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT |
| source_reference | TEXT | — | | |
| remarks | TEXT | — | | |
| row_version | INTEGER | NN | 1 | |

Indexes: UQ(`verification_number`); IX(`unit_id`, `started_at`). Frozen once `COMPLETED` or `CANCELLED`.

#### T53 `rec_verification_member` — board members (M:N verification ↔ person)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| verification_id | TEXT | NN | | PK(1); FK → `rec_verification(id)` RESTRICT |
| person_id | TEXT | NN | | PK(2); FK → `per_person(id)` RESTRICT |
| member_role | TEXT | — | | e.g. "Presiding officer" (free text) |

Editable only while the verification is `OPEN`.

#### T54 `rec_count_line` — book vs counted

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| verification_id | TEXT | NN | | FK → `rec_verification(id)` RESTRICT |
| item_type_id | TEXT | NN | | FK → `inv_item_type(id)` RESTRICT |
| serialized_item_id | TEXT | — | | FK → `inv_serialized_item(id)` RESTRICT |
| lot_id | TEXT | — | | FK → `inv_lot(id)` RESTRICT |
| book_quantity | INTEGER | NN | | `CK(book_quantity >= 0)` — snapshot of the ledger position when counting started |
| book_entry_seq | INTEGER | NN | | Ledger watermark of that snapshot (reproducibility) |
| counted_quantity | INTEGER | NN | | `CK(counted_quantity >= 0)` |
| remarks | TEXT | — | | |

Checks: `CK(serialized_item_id IS NULL OR (book_quantity IN (0,1) AND counted_quantity IN (0,1) AND lot_id IS NULL))`.
Indexes: UQ expression (`verification_id`, `item_type_id`, `ifnull(serialized_item_id,'')`, `ifnull(lot_id,'')`). Editable only while the verification is `OPEN`.

#### T55 `rec_discrepancy` — discrepancy and its resolution

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| discrepancy_number | TEXT | NN | | UQ |
| discrepancy_type_code | TEXT | NN | | `CK IN ('MISSING_ITEM','QUANTITY_SHORT','QUANTITY_EXCESS','CASES_SHORT','IDENTIFIER_MISMATCH','OTHER')` |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| store_id | TEXT | — | | FK → `org_store(id)` RESTRICT |
| item_type_id | TEXT | NN | | FK → `inv_item_type(id)` RESTRICT |
| serialized_item_id | TEXT | — | | FK → `inv_serialized_item(id)` RESTRICT |
| lot_id | TEXT | — | | FK → `inv_lot(id)` RESTRICT |
| quantity_difference | INTEGER | NN | | Signed: negative = short, positive = excess; `CK(quantity_difference <> 0 OR discrepancy_type_code IN ('IDENTIFIER_MISMATCH','OTHER'))` |
| source_code | TEXT | NN | | `CK IN ('VERIFICATION','DUTY_RETURN','OTHER')` |
| source_count_line_id | TEXT | — | | FK → `rec_count_line(id)` RESTRICT; `CK((source_code = 'VERIFICATION') = (source_count_line_id IS NOT NULL))` |
| source_document_line_id | TEXT | — | | FK → `trx_document_line(id)` RESTRICT; `CK((source_code = 'DUTY_RETURN') = (source_document_line_id IS NOT NULL))` |
| responsible_person_id | TEXT | — | | FK → `per_person(id)` RESTRICT |
| personnel_flag_id | TEXT | — | | FK → `per_flag(id)` RESTRICT — flag raised for this discrepancy (CR-14) |
| detected_at | TEXT | NN | | |
| status_code | TEXT | NN | 'OPEN' | `CK IN ('OPEN','UNDER_INVESTIGATION','PENDING_APPROVAL','RESOLVED','CANCELLED')` |
| resolution_code | TEXT | — | | `CK(resolution_code IS NULL OR resolution_code IN ('RECOVERED','ADJUSTED','WRITTEN_OFF','EXPLAINED'))` |
| resolution_remarks | TEXT | — | | |
| resolution_document_id | TEXT | — | | FK → `trx_document(id)` RESTRICT — adjustment / write-off / recovery receipt |
| approval_request_id | TEXT | — | | FK → `apr_request(id)` RESTRICT — maker-checker on the resolution (CR-14) |
| resolved_at | TEXT | — | | |
| recorded_by_user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT |
| row_version | INTEGER | NN | 1 | |

Checks:
- `CK(status_code <> 'RESOLVED' OR (resolution_code IS NOT NULL AND resolution_remarks IS NOT NULL AND resolved_at IS NOT NULL))`
- `CK(resolution_code NOT IN ('ADJUSTED','WRITTEN_OFF') OR resolution_document_id IS NOT NULL)`

Indexes: UQ(`discrepancy_number`); IX(`status_code`, `unit_id`); IX(`responsible_person_id`); IX(`serialized_item_id`).
Frozen once `RESOLVED` or `CANCELLED` (trigger).

#### T56 `rec_discrepancy_note` — investigation and correction history (append-only)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| discrepancy_id | TEXT | NN | | FK → `rec_discrepancy(id)` RESTRICT |
| noted_at | TEXT | NN | | |
| note_text | TEXT | NN | | |
| recorded_by_user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT |

Indexes: IX(`discrepancy_id`, `noted_at`). Triggers: no UPDATE, no DELETE.

### 4.11 Audit (CR-14, ADR-09)

#### T57 `aud_entry` — change audit trail (append-only)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| entry_id | INTEGER | NN | | **PK AUTOINCREMENT** |
| occurred_at | TEXT | NN | | UTC |
| actor_user_id | TEXT | — | | **No FK by design** (§5.4); NULL only for pre-login events such as seeding |
| actor_username | TEXT | NN | | Snapshot of the username at the time |
| acting_appointment_id | TEXT | — | | No FK (§5.4) |
| correlation_id | TEXT | NN | | Groups all changes of one use case |
| action_code | TEXT | NN | | `CK IN ('INSERT','UPDATE','DELETE')` |
| table_name | TEXT | NN | | |
| record_id | TEXT | NN | | Primary key value (composite keys joined with `|`) |
| changes_json | TEXT | NN | | `CK(json_valid(changes_json))` — `{column: [before, after]}` for changed columns only |
| reason | TEXT | — | | Reason/remarks when the action requires one |
| previous_hash | TEXT | — | | Reserved for the optional integrity chain (ADR-09, decided in P4) |
| entry_hash | TEXT | — | | Reserved |

Indexes: IX(`table_name`, `record_id`); IX(`occurred_at`); IX(`actor_user_id`, `occurred_at`); IX(`correlation_id`).
Triggers: `trg_aud_entry_no_update`, `trg_aud_entry_no_delete`.
**The local audit log is tamper-*evident* at best, not tamper-proof** (§8.3).

#### T58 `aud_security_event` — security events (append-only)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| event_id | INTEGER | NN | | **PK AUTOINCREMENT** |
| occurred_at | TEXT | NN | | |
| event_type_code | TEXT | NN | | `CK IN ('LOGIN_SUCCESS','LOGIN_FAILURE','LOCKOUT','LOGOUT','PASSWORD_CHANGED','ROLE_GRANT_CHANGED','APPROVAL_RULE_CHANGED','PERIOD_CLOSED','PERIOD_REOPENED','BACKUP_CREATED','BACKUP_RESTORED','MIGRATION_APPLIED','CLOCK_ROLLBACK_DETECTED','INTEGRITY_CHECK')` |
| user_id | TEXT | — | | No FK (§5.4) |
| username | TEXT | — | | As typed / snapshot |
| details_json | TEXT | — | | `CK(details_json IS NULL OR json_valid(details_json))` |
| correlation_id | TEXT | — | | |

Indexes: IX(`occurred_at`); IX(`event_type_code`, `occurred_at`). Triggers: no UPDATE, no DELETE.

### 4.12 Reporting (CR-15, PD-05, PD-14)

#### T59 `rpt_generated_report` — register of every generated report (append-only)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| id | TEXT | NN | | PK |
| report_code | TEXT | NN | | e.g. `PARADE_STATE`, `WEEKLY_RETURN`, `HOLDINGS`, `AUTH_VS_HELD`, `MAINTENANCE`, `INSPECTION`, `DISCREPANCY`, `AUDIT_TRAIL` |
| unit_id | TEXT | NN | | FK → `org_unit(id)` RESTRICT |
| accounting_period_id | TEXT | — | | FK → `trx_accounting_period(id)` RESTRICT |
| as_of_at | TEXT | NN | | Position date/time the report represents (UTC) |
| parameters_json | TEXT | — | | `CK(parameters_json IS NULL OR json_valid(parameters_json))` — filters only; not core data |
| output_format_code | TEXT | NN | | `CK IN ('PDF','XLSX')` |
| generated_at | TEXT | NN | | |
| generated_by_user_id | TEXT | NN | | FK → `idn_user(id)` RESTRICT |
| ledger_watermark | INTEGER | NN | | Highest `trx_ledger_entry.entry_seq` included (`0` if none) |
| audit_watermark | INTEGER | NN | | Highest `aud_entry.entry_id` at generation |
| audit_digest | TEXT | — | | Optional printed integrity anchor (ADR-09) |
| supersedes_report_id | TEXT | — | | FK → `rpt_generated_report(id)` RESTRICT — a regenerated version points to the earlier one |
| file_name | TEXT | NN | | |
| content_sha256 | TEXT | NN | | `CK(length(content_sha256) = 64)` |

Indexes: IX(`report_code`, `unit_id`, `as_of_at`); IX(`generated_at`).
Triggers: no UPDATE, no DELETE.

#### T60 `rpt_generated_report_content` — rendered file (1:1)

| Column | Type | Null | Default | Constraints / notes |
|---|---|---|---|---|
| report_id | TEXT | NN | | **PK and FK** → `rpt_generated_report(id)` RESTRICT (1:1) |
| content | BLOB | NN | | The exact file given to the user / printed |
| byte_length | INTEGER | NN | | `CK(byte_length = length(content))` |

Triggers: no UPDATE, no DELETE. Kept separate so that listing reports never loads file contents.

---

## 5. Keys and relationships

### 5.1 Primary keys

| Key style | Tables |
|---|---|
| GUID v7 `TEXT` `id` | All tables except those below (53 tables) |
| `INTEGER PRIMARY KEY AUTOINCREMENT` | `trx_ledger_entry.entry_seq`, `aud_entry.entry_id`, `aud_security_event.event_id` |
| Composite (pure junctions) | `org_level_rule`, `idn_role_permission`, `idn_notification_recipient`, `rec_verification_member` |
| Shared PK = FK (1:1) | `rpt_generated_report_content.report_id` |

*Consolidation note (CR-19, future):* integer sequences are unique per installation only. A future consolidation export would qualify them with an installation identifier; GUID keys need no change.

### 5.2 Cross-module foreign-key direction

Foreign keys follow the module dependency graph (MODULE_BOUNDARIES §3, as adjusted in §13). ✔ = this module has FKs into that module.

| From ↓ / To → | adm | org | per | idn | inv | apr | trx |
|---|---|---|---|---|---|---|---|
| **org** | ✔ | — | | | | | |
| **per** | ✔ | ✔ | — | | | | |
| **idn** | | ✔ | ✔ | — | | | |
| **inv** | ✔ | ✔ | ✔ | | — | | |
| **apr** | | ✔ | | ✔ | | — | |
| **trx** | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | — |
| **asg** | | ✔ | ✔ | ✔ | | | ✔ |
| **mnt** | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| **rec** | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| **rpt** | | ✔ | | ✔ | | | ✔ |
| **aud** | | | | | | | |

No upward or sideways FKs exist; therefore **no circular FK dependencies between modules**. Self-references (`org_unit.parent_unit_id`, `inv_item_category.parent_category_id`, `trx_document.reverses/corrects_document_id`, `trx_document_line.related_line_id`, `rpt_generated_report.supersedes_report_id`) are hierarchical or historical links within one table, not cycles between tables.

`idn` and `inv` sit at the same dependency level (3) and do not reference each other.

Compared with MODULE_BOUNDARIES v0.2, the schema adds these **downward** dependencies (V-17): Transactions → Identity; Assignments → Organization, Identity; Maintenance → Organization, Identity; Reconciliation → Organization, Identity. All of them are actor columns (maker, recorder) or scope units. The dependency table in MODULE_BOUNDARIES has been updated accordingly.

### 5.3 Relationship catalogue

**One-to-one**

| Parent | Child | Enforcement |
|---|---|---|
| `per_person` | `idn_user` (optional) | `idn_user.person_id` UQ partial |
| `trx_document` (ISSUE) | `asg_assignment` | `asg_assignment.issue_document_id` UQ |
| `trx_document` | `trx_document` (reversal) | `reverses_document_id` UQ partial |
| `rpt_generated_report` | `rpt_generated_report_content` | shared PK |
| `inv_serialized_item` | `inv_holding` (current) | `inv_holding.serialized_item_id` UQ partial |

**One-to-many (principal ones)**

| Parent (1) | Child (N) |
|---|---|
| `adm_lookup_list` | `adm_lookup_value` |
| `org_level_type` | `org_unit` |
| `org_unit` | `org_unit` (children), `org_store`, `org_appointment`, `per_posting`, `per_team`, `inv_authorization`, `trx_accounting_period`, `trx_document_series`, `trx_document`, `asg_assignment`, `mnt_schedule`, `mnt_inspection`, `rec_verification`, `rec_discrepancy`, `rpt_generated_report`, `idn_user_role` (scope), `apr_rule` (scope) |
| `org_location` | `org_store` |
| `org_appointment` | `per_appointment_holding`, `org_store` (default custodian), `apr_rule_step` |
| `per_person` | `per_posting`, `per_team_member`, `per_appointment_holding`, `per_flag`, `trx_document_line`, `asg_assignment`, `inv_holding` (custodian/assignee) |
| `inv_item_category` | `inv_item_category` (children), `inv_item_type`, `mnt_checklist_template` |
| `inv_item_type` | `inv_serialized_item`, `inv_lot`, `inv_authorization`, `inv_holding`, `trx_document_line`, `trx_ledger_entry` |
| `inv_serialized_item` | `inv_item_identifier`, `trx_ledger_entry`, `mnt_defect`, `mnt_case`, `mnt_inspection_item` |
| `trx_document` | `trx_document_line`, `trx_identifier_correction`, `trx_ledger_entry` |
| `trx_document_line` | `trx_ledger_entry`, `trx_document_line` (related lines), `mnt_defect`, `rec_discrepancy` |
| `apr_rule` | `apr_rule_step`, `apr_request` |
| `apr_request` | `apr_request_step`; referenced by `trx_document`, `mnt_inspection`, `mnt_case`, `rec_discrepancy` |
| `mnt_checklist_template` | `mnt_checklist_item`, `mnt_inspection` |
| `mnt_inspection` | `mnt_inspection_item` → `mnt_inspection_response` |
| `mnt_case` | `mnt_case_entry`, `mnt_defect` |
| `rec_verification` | `rec_count_line`, `rec_verification_member` |
| `rec_discrepancy` | `rec_discrepancy_note` |

**Many-to-many (junction tables)**

| Relationship | Junction | Attributes on the junction |
|---|---|---|
| Level type ↔ level type (allowed parent/child) | `org_level_rule` | — |
| Person ↔ team | `per_team_member` | from/to dates |
| Person ↔ appointment | `per_appointment_holding` | from/to dates, acting |
| Role ↔ permission | `idn_role_permission` | — |
| User ↔ role (within a unit scope) | `idn_user_role` | scope unit, subunits, validity |
| Notification ↔ user | `idn_notification_recipient` | read time |
| Verification ↔ person (board) | `rec_verification_member` | member role |

**Exclusive alternatives without polymorphism (PD-04).** Where something can be one of two kinds of thing, two typed nullable FKs plus a `CHECK` are used, never a `(type, id)` pair:
- custody: `custodian_appointment_id` **xor** `custodian_person_id` (exactly one);
- assignment: `assigned_person_id` / `assigned_team_id` (at most one);
- approval step authority: `required_role_id` **xor** `required_appointment_id`;
- inspection coverage: `serialized_item_id` **xor** `lot_id`.

Both alternatives are real foreign keys, so referential integrity is complete.

### 5.4 Deliberate references without foreign keys

| Column(s) | Why no FK |
|---|---|
| `aud_entry.actor_user_id`, `aud_entry.acting_appointment_id`, `aud_security_event.user_id` | Audit is the lowest-level module and must record events even for failed logins or deleted junction rows. Usernames are snapshotted alongside. |
| `aud_entry.record_id` | Refers to rows in any table. |
| `apr_request.subject_type` / `subject_id` | Approvals is generic and lower than its subjects. The **authoritative** link is the FK *from* the subject to the request (`trx_document.approval_request_id`, etc.). The untyped pair only serves the approval inbox and history listing. A consistency check verifies both directions. |
| `idn_notification.subject_type` / `subject_id` | Navigation link only. |

### 5.5 Controlled redundancy (and why it is not duplication)

| Stored value | Could be derived from | Why stored |
|---|---|---|
| `inv_holding` (whole table) | `trx_ledger_entry` | Fast current-state queries and the DB-level "one place per serialized item" constraint. Written only with the ledger, in one transaction; rebuildable; consistency-checked (§7.3). |
| Facet columns in `trx_ledger_entry` | Holdings at posting time | Holdings are mutable; the ledger must preserve **what the facets were** when posted. Immutable snapshot. |
| `trx_ledger_entry.effective_at` | `trx_document.effective_at` | Needed for indexed as-of queries; the document is frozen at posting, so the values cannot diverge. |
| `trx_ledger_entry.item_type_id` | the serialized item / lot | Uniform indexed grouping for both tracking modes; never changes for an item. |
| `apr_request_step` authority columns | `apr_rule_step` | The matrix may change; the request must show the authority **as applied**. |
| `rec_count_line.book_quantity` | the ledger at `book_entry_seq` | The figure the board saw, recorded for the verification record; reproducible from the watermark. |
| `mnt_schedule.next_due_date` | inspections + frequency | Planning state that the user may adjust (e.g. reschedule); not a pure derivation. |
| `aud_entry.actor_username` | `idn_user.username` | Usernames can change; audit must show the name used at the time. |

Values that **are** derived and therefore **not** stored: current unit of a person, current appointment holder, assignment items, outstanding duty quantities, overdue status, "corrected by"/"reversed by" markers, last inspection, store strength, report-affected flags.

---

## 6. Constraints, triggers and indexes

### 6.1 Constraint strategy

| Mechanism | Used for |
|---|---|
| `NOT NULL`, `CHECK` | Mandatory data; fixed code lists; value ranges; exclusive alternatives; status-dependent required fields |
| `UNIQUE` (plain) | Natural/business keys (codes, numbers) |
| `UNIQUE` **partial** | Rules that apply to a subset (one location per serialized item; one open case per item; one pending request per subject; one open posting per person) |
| `UNIQUE` **expression** with `ifnull()` | Uniqueness across nullable columns (holding facet key, approval rule key, count lines, identifier corrections) — V-06 |
| Foreign keys (RESTRICT) | Referential integrity everywhere except §5.4 |
| Triggers | Immutability, cross-row/cross-table rules a CHECK cannot express (§6.2) |
| Domain model | Everything else (kind-specific requirements, state transitions, authorization, timeline validity) |

### 6.2 Trigger catalogue

| Group | Triggers |
|---|---|
| **Append-only (no UPDATE, no DELETE)** | `trx_ledger_entry`, `aud_entry`, `aud_security_event`, `rpt_generated_report`, `rpt_generated_report_content`, `mnt_case_entry`, `rec_discrepancy_note` |
| **Frozen after a final state** (no UPDATE/DELETE) | `trx_document` (POSTED/CANCELLED), `apr_request` (non-PENDING), `apr_request_step` (decided), `mnt_inspection` (APPROVED/CANCELLED), `rec_verification` (COMPLETED/CANCELLED), `rec_discrepancy` (RESOLVED/CANCELLED), `mnt_checklist_template` (only `ACTIVE→RETIRED` allowed) |
| **Child edits only while parent is draft/open** | `trx_document_line`, `trx_identifier_correction`, `mnt_checklist_item`, `mnt_inspection_item`, `mnt_inspection_response`, `rec_count_line`, `rec_verification_member` |
| **No physical delete of business records** | All master/document tables (deactivate or cancel instead) |
| **Maker-checker** | `trg_apr_step_not_maker`, `trg_apr_step_distinct_approvers` |
| **Cross-table type rules** | serialized item → `SERIALIZED` type; lot → lot-tracked type; `trx_identifier_correction` → `IDENTIFIER_CORRECTION` document; inspection response → checklist item of the inspection's template; schedule → non-event-based type; `org_unit` level must match `org_level_rule` |
| **No overlap** | `inv_authorization`, `trx_accounting_period`, open `per_posting` (POSTED), substantive `per_appointment_holding` |

All triggers are created by migrations. An automated test verifies, after all migrations have run, that every trigger in this catalogue exists (ADR-04, review F-M6).

### 6.3 Index strategy

- Every FK column used in joins or "list by parent" screens has an index (listed per table).
- Time-ordered access paths: (`…`, `effective_at`) on documents and ledger; (`status_code`, …) for work queues.
- Partial indexes for "open" subsets (open flags, open cases, pending requests).
- No speculative indexes; P4/P14 performance checks may add more.

---

## 7. Historical record strategy

### 7.1 What is immutable

| Record | Becomes immutable when |
|---|---|
| Transaction document + lines + identifier corrections | `POSTED` or `CANCELLED` |
| Ledger entries | Always (insert-only) |
| Approval request / step | Decided / completed |
| Inspection + items + responses | `APPROVED` or `CANCELLED` |
| Checklist template + items | Leaves `DRAFT` |
| Verification + count lines + members | `COMPLETED` or `CANCELLED` |
| Discrepancy | `RESOLVED` or `CANCELLED` (notes are always append-only) |
| Maintenance case entries | Always |
| Generated reports and contents | Always |
| Audit / security events | Always |

Mutable master data (personnel, units, stores, item types, settings, roles) is never deleted, only deactivated. Every change is captured in `aud_entry` with before/after values (PD-15).

### 7.2 Corrections, reversals and back-dated entries (PD-03, PD-11, PD-14)

1. **Correction of a posted document:** post a `REVERSAL` (exact negation, `reverses_document_id`), then post a corrected document of the original kind with `corrects_document_id` → original. Both go through the approval matrix (`TRX.REVERSAL`, `TRX.<kind>`). The original is unchanged; "corrected by" is derived.
2. **Effective date vs entry time:** every document has `effective_at` (when it happened) and `created_at` (when it was keyed). Ledger entries carry `effective_at` and `entry_seq` (posting order).
3. **Back-dating window (PD-11):** `effective_at` may be earlier than entry time by at most `BACKDATE_MAX_DAYS` (setting; seed 7) **and** must fall in an `OPEN` accounting period of the document's unit. Otherwise the entry is rejected.
4. **Closed periods (PD-14):** nothing can be posted with an effective time inside a `CLOSED` period. A late discovery about a closed period is corrected by a document dated in the current open period, with `corrects_document_id` pointing to the original and the reason in `remarks`. Re-opening a period is possible (`TRX.PERIOD_REOPEN`, approvable, security event).
5. **Timeline validity for serialized items:** before posting a back-dated movement, the domain replays the item's ledger in `effective_at` order including the new entries and rejects the posting if any step becomes impossible (e.g. an item returned from duty that was not out at that time). This keeps historical positions consistent (review F-C4).

### 7.3 Reproducing positions and rebuilding holdings

- **Position as of time T, as known at watermark W:**
  `SELECT <facets>, SUM(quantity_delta) FROM trx_ledger_entry WHERE effective_at <= T AND entry_seq <= W GROUP BY <facets> HAVING SUM(quantity_delta) <> 0`
- **Current holdings** = the same query with T = now and W = max(entry_seq). The `inv_holding` projection must equal it.
- **Consistency check** (scheduled and on demand): compares `inv_holding` with the ledger aggregation; any difference is reported as an `INTEGRITY_CHECK` security event, and an administrator can rebuild the projection from the ledger.

---

## 8. Audit and approval design

### 8.1 Audit capture

- The EF Core `SaveChanges` interceptor writes one `aud_entry` per inserted/updated/deleted row, **in the same transaction**, with changed columns only (`changes_json`), the actor, the acting appointment and the use-case `correlation_id`.
- **Excluded from row-level audit** (V-15): `trx_ledger_entry` and `inv_holding`. The ledger is itself an immutable record of who posted what (via its document's maker/poster). The projection is derived from it, so auditing either would only duplicate data. All other tables are audited, including append-only business tables (cheap, and it keeps one uniform trail).
- Security-relevant events go to `aud_security_event` (logins, lockouts, grants, rule changes, period close/reopen, backup/restore, migrations, clock rollback, integrity checks).

### 8.2 Approval flow (PD-02)

1. The maker submits a subject (e.g. a document). Approvals resolves the active rule for `(action_code, subject unit)`: the most specific scope wins; otherwise the default setting applies.
2. If `requires_approval = 0`, the subject may be posted by an authorized maker immediately (still audited).
3. Otherwise `apr_request` + one `apr_request_step` per rule step are created (snapshot). The subject stores `approval_request_id`.
4. **Eligible checkers for a step:**
   - *role step:* active `idn_user_role` grants of that role whose scope unit equals or contains the subject's unit;
   - *appointment step:* users whose `person_id` currently holds the appointment (`per_appointment_holding`, substantive or acting).
   In both cases the maker is excluded (domain **and** trigger), and so is a prior-step approver unless allowed.
5. Steps are decided in order. A rejection ends the request (`REJECTED`) and returns the subject to the maker. Approval of the last step completes it; the subject module reacts to the event (e.g. Transactions posts the document with `posted_by_user_id` = System actor).

**Seeded matrix (provisional, PD-02; all editable):**

| Action | Seed |
|---|---|
| `TRX.DUTY_OUT`, `TRX.DUTY_IN` | `requires_approval = 0` (high volume, A-09). Discrepancies arising from them **do** require approval (`REC.RESOLUTION`) |
| All other `TRX.*`, `TRX.PERIOD_REOPEN`, `MNT.INSPECTION`, `MNT.RETURN_TO_SERVICE`, `REC.RESOLUTION` | `requires_approval = 1`, one step, role `APPROVER` (seed role with no fixed appointment) |
| No matching rule | `APPROVAL_DEFAULT_WHEN_NO_RULE = REQUIRED`: one step requiring the role named in `APPROVAL_DEFAULT_ROLE_CODE` (seed `APPROVER`), scoped to the subject's unit. `apr_request.rule_id` is NULL and the step snapshot records that role (V-18) |

No approval authorities (CO, QM, etc.) are hard-coded. The client's named roles can be configured as roles or appointments without schema change.

### 8.3 What the audit can and cannot prove

- It records **who did what, when, with before/after values**, for every change made through the application.
- It **cannot prove** that nobody edited the database file directly. A Windows administrator can edit SQLite, and also the audit rows. Defences: append-only triggers (bypassable by a determined editor), the optional hash chain plus printed digest (`rpt_generated_report.audit_digest`, decided in P4), OS file permissions, and encryption at rest (unresolved, §10.6). **The design never claims the local audit log is tamper-proof.**

---

## 9. Reporting and period-closing strategy

### 9.1 Daily Parade State (CR-15; content provisional, PD-05)

Generated per unit and store **as of** a time (setting `PARADE_STATE_AS_ON_TIME`; empty = the moment of generation). Grouped by category → item type, with lots for lot-tracked items.

| Column (provisional) | Source |
|---|---|
| Authorized | `inv_authorization` effective on the as-of date (if recorded) |
| Held on register | Ledger position as of T (all presences) |
| In store | presence `IN_STORE` |
| Out on duty | presence `OUT_ON_DUTY` |
| Away for maintenance | presence `AWAY_FOR_MAINTENANCE` |
| Unserviceable / under maintenance | serialized `serviceability_code` + open `mnt_case` |
| Deficiency vs authorization | Authorized − Held (when authorization is recorded) |
| Ammunition (lot-tracked consumables) | Held / in store / out by lot; expended and cases deposited during the day (from DUTY_IN lines); lots expired or near expiry |
| Open discrepancies | `rec_discrepancy` not resolved |

Column labels come from terminology (CR-17), so they can be renamed to match the client's paper format without schema changes.

### 9.2 Other reports

Weekly report (issued, received, expended, cases deposited, from posted documents in the week; OQ-08 layout open), holdings by store/owner/custodian/assignee, authorized vs held, assignment overdue list, inspection due/completed, maintenance history, discrepancy register, audit trail extract.

### 9.3 Generated reports are preserved and never silently rewritten (PD-14)

1. Every generation writes `rpt_generated_report` (who, when, as-of, parameters, **ledger and audit watermarks**) and the exact file in `rpt_generated_report_content`. Both are append-only.
2. **Reproduction:** the figures of any earlier report can be recomputed exactly using its `as_of_at` and `ledger_watermark` (§7.3). The original file is also kept byte-for-byte (`content_sha256`).
3. **Affected-report detection:** a report is *affected by later entries* if `EXISTS (ledger entry with effective_at <= as_of_at AND entry_seq > ledger_watermark)`. The UI shows this warning. Nothing is changed automatically.
4. **Regeneration** creates a **new** row with `supersedes_report_id` pointing to the earlier report. The filed original remains available.
5. **Period closing** (`trx_accounting_period`) stops new postings into the period (§7.2), so reports of closed periods are stable. Period length is a setting (`PERIOD_LENGTH`, seed `MONTHLY`; PD-14).

---

## 10. SQLite-specific considerations

### 10.1 Connection settings (every connection)

| Setting | Value | Reason |
|---|---|---|
| `PRAGMA foreign_keys` | `ON` | Off by default in SQLite; required for all FK enforcement |
| `PRAGMA journal_mode` | `WAL` | Readers do not block the writer |
| `PRAGMA synchronous` | `FULL` | Durability of committed accountability records on power loss (write volume is low) |
| `PRAGMA busy_timeout` | `5000` ms | Wait rather than fail on a brief lock |
| Write transactions | `BEGIN IMMEDIATE` | Serialized writers: gap-free numbering, ordered audit, correct watermarks (ADR-04) |

### 10.2 Types and values

- Dynamic typing: SQLite does not enforce declared types. The EF mapping writes the right types, and `CHECK`s guard codes, booleans and ranges. `STRICT` tables are **not** relied upon because EF Core migrations do not generate them; this can be re-evaluated in P3.
- Dates and times are ISO-8601 `TEXT`; string order equals time order. `DateTimeOffset` is not used (ADR-04).
- Local dates for reports use a fixed offset setting `TIMEZONE_OFFSET` (seed `+05:30`; no daylight saving).
- No `REAL` or decimal columns.
- `COLLATE NOCASE` is ASCII-only (F-m6). Searching names in a local script relies on exact or `LIKE` matching; a normalized search column can be added later if needed.

### 10.3 Indexes and keys

- Partial and expression indexes are supported (SQLite ≥ 3.9 / 3.8) and are used for the rules in §6.1.
- `AUTOINCREMENT` is used on the three sequence tables so numbers are never reused, even after a failed transaction.

### 10.4 Triggers and migrations

- SQLite triggers cannot contain `WITH` (CTE) clauses, so hierarchy-cycle checks live in the domain (V-11).
- EF Core rebuilds tables for many `ALTER` operations; a rebuild **drops the table's triggers**. Every migration touching a protected table must recreate them, and the trigger-catalogue test (§6.2) guards this.
- Migrations are applied by an explicit installer/upgrade step after an automatic backup; hosts refuse to start on a schema mismatch (ADR-16).

### 10.5 Volume estimate (planning figures, not requirements)

Assuming ~1,000 serialized items, a few hundred duty out/in lines per day and daily reports: ≈ 250k document lines, ≈ 500k ledger entries, ≈ 1–2 million audit rows and ≈ 30–60 MB of report files per year. This is well within SQLite's comfortable range for a single-user desktop database; P14 includes a performance check at these volumes.

### 10.6 Encryption and key management — UNRESOLVED (OQ-14, ADR-20)

| Option | Effect | Open issues |
|---|---|---|
| A. No DB encryption; BitLocker + NTFS permissions | No schema or package impact | Does not protect against a logged-in Windows administrator |
| B. SQLCipher (encrypted SQLite build) | Whole-file encryption; backups also encrypted | Replaces the SQLite native package; key storage (Windows DPAPI on the same machine protects against disk theft, not against the machine's administrator); **key loss = data loss**; recovery-key custody procedure needed |
| C. A + B | Defence in depth | As B |

The schema is **identical** under all options. The decision is required before the first production data is entered (P14 at the latest).

---

## 11. Backup and recovery approach (ADR-16, PD-24)

| Aspect | Design |
|---|---|
| Method | SQLite **online backup API** (consistent copy while the application runs) to a configurable target folder (second disk / removable media) |
| Schedule | Automatic every `BACKUP_INTERVAL_HOURS` (seed 24) + on demand + **automatically before every migration** and before every restore |
| Retention | Keep the last `BACKUP_RETENTION_COUNT` (seed 30) automatic backups; manual backups are never auto-deleted |
| Manifest | A sidecar file per backup: timestamp, schema version, file size, SHA-256, highest `entry_seq` and `aud_entry.entry_id`. **Kept outside the database**, so it survives a restore |
| Verification | After each backup: open the copy, `PRAGMA integrity_check`, `PRAGMA foreign_key_check`, compare the hash |
| Restore | Privileged permission (`adm.backup.restore`); application stopped; pre-restore safety backup of the current file; manifest hash verified; file replaced; integrity checks; a `BACKUP_RESTORED` security event is written **into the restored database**; the holdings projection consistency check is run |
| After restore | Entries made after the backup point are lost and must be re-entered from paper registers, as back-dated entries (PD-11). A period may need re-opening (approvable). Reports generated after the backup point are lost from the database but still exist on paper and as filed files |
| Media, rotation, off-machine custody | **UNRESOLVED** (OQ-18); configurable target only |

---

## 12. Provisional decisions register (PD) — assumptions and rationale

All entries are **provisional architectural decisions** authorized by the development lead for Phase 2B. **None is a client-confirmed requirement.** Each is reversible as stated.

| PD | Related OQ | Decision | Rationale | Reversibility |
|---|---|---|---|---|
| **PD-01** | OQ-03 | Multiple locations and stores are modelled (`org_location`, `org_store`). Phase 1 uses **one central offline database**; authorized operators enter records centrally from source information received from each location. No synchronization or multi-device features. | Directed by the development lead; simplest design meeting CR-01 and CR-05 | Store model already supports per-store data; multi-site sync would be added later without schema redesign of business tables |
| **PD-02** | OQ-04 | 16 fixed document kinds (§4.6). Duty out/in are documents (batch lines) with approval **not required by default**; all other actions seeded with one approval step by a configurable `APPROVER` role. No thresholds; no fixed authorities. | Volume (A-09); maker-checker kept configurable; avoids invented authority rules | Change seed rules via configuration; no schema change |
| **PD-03** | OQ-05 | Corrections use REVERSAL + corrected document, each approvable under its own action code. Approver configurable. | ADR-05; preserves history | Configuration |
| **PD-04** | OQ-06 | Custody = **appointment xor person** (two typed FKs + CHECK). Stock placed in a store defaults to the store's custodian appointment. Ownership may be recorded at any unit level. **Store strength = holdings whose `store_id` is that store**, broken down by presence. Duty out changes **presence only**; custody, ownership and assignment are unchanged. | Directed: facets separate; no automatic changes; avoids polymorphic FKs; matches the CR-08 example | Defaults are configuration; custody can be changed explicitly by `CUSTODY_CHANGE` |
| **PD-05** | OQ-07 | Parade State content as §9.1; as-of time configurable; labels via terminology. | Uses only data already captured; adapts to the paper format by configuration | Layout/labels changeable without schema change |
| **PD-06** | OQ-10 | Ammunition = `QUANTITY` + lot-tracked + consumable item types under configurable categories (e.g. training / first-line). Spent cases are a **count on DUTY_IN lines**, checked against expended quantity when `requires_case_return = 1`; not separate stock. Expired lots have administrative status only. Plain-count general stores supported. **No** scales of issue, operational allocation, technical or handling data. | CR-11 as confirmed; directed scope limit | If cases must become stock, define a case item type and receive it; no schema change |
| **PD-07** | OQ-11 | Flags are informational by default; setting `BLOCK_ISSUE_TO_FLAGGED` (seed `false`) can make them block ISSUE/DUTY_OUT. Clearing requires remarks and permission. | Escalation is outside the system (CR-14) | Setting |
| **PD-08** | OQ-12 | Minimal personnel master: personnel number (required, unique), name, optional local-script name, optional rank and category, status, remarks. No DOB, address, contact, biometric or family data. | Directed: avoid unnecessary personal information | Columns can be added by migration if confirmed |
| **PD-09** | OQ-17 | Terminology in English and Hindi (`adm_term`); stored master names in English with an optional local-script name column. | CR-18; minimal impact | Additional languages need a CHECK change (migration) |
| **PD-10** | OQ-20 | Prototype fields adopted: **authorization reference** (`asg_assignment.authorization_reference`, `trx_document.authority_reference`) and **custody type** (derived from which custody FK is set). No other prototype fields assumed. | Named in the transcript; cheap to support | Additive |
| **PD-11** | OQ-21 | Back-dating allowed within `BACKDATE_MAX_DAYS` (seed 7) and only into OPEN periods; timeline validation for serialized items. | Central entry from paper (PD-01) makes late entry normal | Setting |
| **PD-12** | OQ-23 | Teams are persistent with dated membership. A TEAM assignment **must name a responsible person** (defaulting to the team leader). | Individual accountability must always resolve to a person | Remove the CHECK to allow collective accountability |
| **PD-13** | OQ-24 | Authorized holdings recorded per unit and item type with effective dates; compared with actual holdings only in reports. | Directed; matches the client's "static" inventory | Optional data; unused if not entered |
| **PD-14** | OQ-25 | Accounting periods (seed length `MONTHLY`) with OPEN/CLOSED status; generated reports stored with watermarks and files; affected-report detection; regeneration creates a new version. | Directed; protects filed paper reports | Period length is a setting; re-opening possible with approval |
| **PD-15** | OQ-27 | Master data changes take effect immediately and are fully audited, **except** the serialized register: items enter only via approved RECEIPT/OPENING_BALANCE documents, and identifier changes only via approved `IDENTIFIER_CORRECTION` documents. | Applies maker-checker where the client explicitly mentioned it (manually entered identifiers) without pending-version complexity everywhere | Further master-data approval can be added per table later |
| **PD-16** | OQ-28 | Operational records store the entering user (maker/recorded-by) **and**, optionally, the responsible person and a source-register reference. | Consequence of PD-01 | Optional columns |
| **PD-17** | OQ-01 | Requirements baseline for design = written brief + meeting transcript + this PD register. | No other document available | Superseded if a document is provided |
| **PD-18** | OQ-02 | Configurable levels seeded Command, Corps, Division, Brigade, Battalion, Company, Platoon; **single-parent tree**; allowed parent/child combinations configurable. | CR-05 + transcript mention of Brigade | Seed data |
| **PD-19** | OQ-13 | Password authentication only in Phase 1; no biometric data stored. | Offline, minimal personal data | Additive (Identity only) |
| **PD-20** | OQ-14 | **Not decided.** Schema is encryption-neutral; options in §10.6. | Requires security owner's decision | — |
| **PD-21** | OQ-19 | In-application notifications only; recipients resolved from permissions and scope at creation. | Offline (A-07) | Additive |
| **PD-22** | OQ-09 | Checklist templates fully configurable and versioned; **no technical parameters seeded**. | Client to supply parameters; scope limit | Configuration |
| **PD-23** | OQ-22 | Retain all records indefinitely in Phase 1; no archival. | Volumes are small (§10.5) | Archival can be added later |
| **PD-24** | OQ-18 | Backup schedule and retention as configurable settings (§11); media/custody unresolved. | Operational choice | Settings |

### 12.1 Seeded settings (`adm_setting`) — all provisional and editable

| Key | Seed | Type | Related |
|---|---|---|---|
| `BACKDATE_MAX_DAYS` | `7` | INTEGER | PD-11 |
| `PERIOD_LENGTH` | `MONTHLY` | ENUM (`DAILY`,`WEEKLY`,`MONTHLY`) | PD-14 |
| `ACCOUNTING_START_DATE` | set at installation | DATE | V-19 |
| `TIMEZONE_OFFSET` | `+05:30` | STRING | §10.2 |
| `PARADE_STATE_AS_ON_TIME` | *(empty = time of generation)* | TIME | PD-05 |
| `BLOCK_ISSUE_TO_FLAGGED` | `false` | BOOLEAN | PD-07 |
| `APPROVAL_DEFAULT_WHEN_NO_RULE` | `REQUIRED` | ENUM (`REQUIRED`,`NOT_REQUIRED`) | PD-02 |
| `APPROVAL_DEFAULT_ROLE_CODE` | `APPROVER` | STRING | V-18 |
| `BACKUP_INTERVAL_HOURS` | `24` | INTEGER | PD-24 |
| `BACKUP_RETENTION_COUNT` | `30` | INTEGER | PD-24 |
| `BACKUP_TARGET_PATH` | *(set at installation)* | STRING | PD-24 |
| `LOCKOUT_THRESHOLD` | `5` | INTEGER | ADR-19 |
| `LOCKOUT_MINUTES` | `15` | INTEGER | ADR-19 |
| `SESSION_IDLE_TIMEOUT_MINUTES` | `30` | INTEGER | ADR-19 |
| `DEFAULT_LANGUAGE` | `en` | ENUM (`en`,`hi`) | PD-09 |

Numeric seeds are starting values chosen for practicality, **not client requirements**.

Not addressed by the database design (remain open): **OQ-08** (weekly report layout), **OQ-15** (library licensing), **OQ-16** (WPF integration), **OQ-26** (Phase 1 UI). None affects the schema.

---

## 13. Schema validation

### 13.1 Checklist

| Check | Result | Evidence |
|---|---|---|
| No missing foreign keys | ✅ | Every `_id` column is a FK except the documented exceptions in §5.4 |
| No unnecessary duplication | ✅ | Only the controlled redundancy in §5.5, each justified; derived values listed as not stored |
| No contradictory ownership / custody / location / assignment | ✅ | Facets exist only on `inv_holding` (current) and `trx_ledger_entry` (history); posting rules (§4.6.1) change exactly one facet group per kind; duty out changes presence only |
| Serialized inventory works | ✅ | Register + identifiers; one-location partial unique index; quantity = 1 checks; identifier corrections approved |
| Quantity-based inventory works | ✅ | Facet-key expression index; lot and non-lot modes; consumables with expended and case counts |
| Multiple company stores supported | ✅ | `org_store` per unit and location; store-level custody default; transfers between stores keep ownership and assignment |
| Single-computer offline operation | ✅ | One SQLite file; no network-dependent columns; central entry with source references (PD-01, PD-16) |
| Posted transactions preserve history | ✅ | Frozen documents, insert-only ledger, reversal/correction links, triggers |
| Maker-checker representable | ✅ | Configurable rules/steps by role or appointment; maker exclusion in domain **and** trigger; step snapshots |
| Reports reproducible from history | ✅ | Ledger watermark + as-of; stored file + hash; affected-report detection |
| Future WPF integration | ✅ | Schema is host-agnostic; no API-specific tables; sessions not stored in DB |
| Ammunition scope restricted | ✅ | Only accounting fields; no technical/handling/operational columns |
| No circular FK dependencies | ✅ | §5.2 |

### 13.2 Issues found during design and fixed

| ID | Issue | Fix |
|---|---|---|
| **V-01** | Appointment **holders** in Organization would need a FK to Personnel (upward). | Holders moved to Personnel: `per_appointment_holding`. Organization keeps appointments. |
| **V-02** | Notifications in Administration would need FKs to users and units (upward). | Ownership moved to Identity: `idn_notification`, `idn_notification_recipient`. |
| **V-03** | A stock ledger in Inventory would need a FK to transaction lines (upward). | Ledger ownership moved to Transactions (`trx_ledger_entry`). Inventory keeps the register and the holdings projection, written only as part of posting. |
| **V-04** | Accounting periods owned by Reporting would make Transactions depend upward. | Periods owned by Transactions (`trx_accounting_period`); Reporting references them. |
| **V-05** | Generic `created_by_user_id` columns on every table would add upward FKs (e.g. Personnel → Identity) and duplicate the audit trail. | Removed. Actor columns exist only where they are business facts, in modules above Identity. |
| **V-06** | SQLite `UNIQUE` treats NULLs as distinct, so facet keys with NULL lot/assignee would allow duplicates. | Expression unique indexes with `ifnull()`. |
| **V-07** | `mnt_schedule.last_inspection_id` + `mnt_inspection.schedule_id` would form a table cycle. | Back-reference removed; last inspection derived. |
| **V-08** | An approval request FK to its subject would point upward. | FK placed on the subject (`approval_request_id`); request keeps an untyped reference for listing (§5.4). |
| **V-09** | A serialized item could appear in several holding rows. | Partial unique index on `inv_holding.serialized_item_id`. |
| **V-10** | Duty out modelled as an issue would overwrite assignment (review F-C3). | `DUTY_OUT` changes presence only (§4.6.1). |
| **V-11** | Hierarchy cycle checks need recursive queries, which SQLite triggers do not allow. | Enforced in the domain; tests cover it. |
| **V-12** | Assignment items copied into an assignment table would duplicate ISSUE lines. | No item table; items = ISSUE document lines. |
| **V-13** | Generic old/new value columns on every line would weaken typing. | Dedicated `trx_identifier_correction` table. |
| **V-14** | `UNIQUE(related_line_id)` would block partial duty returns. | Not unique; outstanding quantity derived. |
| **V-15** | Auditing ledger and holding rows would duplicate immutable data. | Both excluded from row-level audit (§8.1). |
| **V-16** | Report files in the same table would make listing slow. | 1:1 content table. |
| **V-18** | The fail-safe "approval required when no rule matches" did not say who approves, so such requests could never be decided. | Default step role from setting `APPROVAL_DEFAULT_ROLE_CODE` (§8.2). |
| **V-19** | Posting requires an open period, but nothing created periods. | System actor creates periods ahead of need; first period from `ACCOUNTING_START_DATE` (T31). |
| **V-20** | A receipt into a store with no default custodian would violate the exactly-one-custodian check at posting time without explanation. | Explicit precondition and domain validation (§4.6.1). |
| **V-17** | The schema's actor and scope FKs add dependencies not listed in MODULE_BOUNDARIES (Transactions/Assignments/Maintenance/Reconciliation → Identity; Assignments/Maintenance/Reconciliation → Organization). | Verified all are downward (no cycle). MODULE_BOUNDARIES dependency table updated. |

### 13.3 Residual risks (design level)

| ID | Risk | Mitigation |
|---|---|---|
| RR-01 | Provisional decisions (PD register) may differ from what the client later says. | Each PD is configuration or additive; record client answers and amend PDs. |
| RR-02 | Lookup-list membership (e.g. a `RANK` value used as a `STORE_TYPE`) is enforced by the application, not the database. | Domain validation + tests; optional validation triggers can be added per column. |
| RR-03 | Kind-specific document requirements cannot be expressed as `CHECK`s. | Domain model + tests per kind (§4.6.1). |
| RR-04 | `inv_holding` could drift from the ledger through a bug. | Same-transaction writes; consistency check; rebuild procedure. |
| RR-05 | A privileged local user can edit the database file directly. | §8.3; encryption decision pending (§10.6). |
| RR-06 | Approval rule configuration errors. | Fail-safe default; "who can approve what" report; seed tests. |
| RR-07 | Report BLOBs grow the database. | Estimated small (§10.5); archival possible later (PD-23). |
| RR-08 | Checklist response volume (items × parameters per inspection). | Acceptable at estimated scale; indexes by inspection item. |


## 14. Approved additive change — portals, demands, dispatch (2026-12)

Approved by the product owner as an additive change; migrations `20261210163905_PortalsDemandsDispatch` (schema; SQLite table
rebuilds for changed checks) and `20261210164325_PortalsDemandsDispatchSchemaObjects` (re-creates every trigger and expression
index). Neither migration can be rolled back: the installer takes and verifies a pre-migration backup first, and after migrating
the database must pass `integrity_check` and `foreign_key_check` or startup stops (restore that backup). The model now has **63 tables**.

| Table / column | Definition |
|---|---|
| `dmd_demand` (new) | id, demand_number UQ, unit_id FK, status_code CK (DRAFT, SUBMITTED, RETURNED, APPROVED, REJECTED, CANCELLED, DISPATCHED, RECEIVED), purpose CK non-empty, required_by, created_at, maker_user_id FK, submitted_at (CK set once submitted), approval_request_id FK, remarks, row_version. No delete (trigger). |
| `dmd_demand_line` (new) | id, demand_id FK, line_no CK > 0, item_type_id FK, quantity CK > 0, remarks; UQ(demand_id, line_no). Insert/update/delete only while the demand is DRAFT or RETURNED (triggers). |
| `dmd_demand_event` (new) | id, demand_id FK, event_code CK (CREATED, SUBMITTED, RETURNED, REJECTED, APPROVED, CANCELLED, DISPATCHED, RECEIVED), actor_user_id FK, occurred_at, approval_request_id FK, document_id FK (required for DISPATCHED/RECEIVED), remarks. Append-only (triggers). |
| `apr_rule_step.step_action_code`, `apr_request_step.step_action_code` | NN, default APPROVE, CK (VERIFY, PREPARE, REVIEW, APPROVE, AUTHORISE). |
| `apr_request_step.decision_code` | CK adds RETURNED (return for correction); REJECTED and RETURNED need remarks. The request ends REJECTED in both cases. |
| `idn_role.portal_code` | NULL or CK (BRIGADE, BATTALION_COMMAND, QUARTERMASTER, KOTE_OPERATIONS, ARMOURER, COMPANY). A portal role is a profile: it applies only while selected as the session's active profile. |
| `idn_permission.module_code` | CK adds DMD (`dmd.raise`). |
| `aud_security_event.event_type_code` | CK adds PROFILE_SWITCHED. |
| `inv_holding.presence_code`, `trx_ledger_entry.presence_code`, `trx_document.presence_code` | CK adds IN_TRANSIT. CK: IN_TRANSIT only on TRANSFER documents (a dispatch). |
| `trx_document.dispatch_document_id` | FK → trx_document; RECEIPT only; UQ partial (live receipts: status ≠ CANCELLED) — one receipt per dispatch. |
| `trx_document.acknowledged_by_user_id`, `acknowledged_at` | Set together, only on receipts against a dispatch; required before such a receipt is SUBMITTED/APPROVED/POSTED. |

Posting rules: a dispatch (TRANSFER + IN_TRANSIT) changes presence only (stock stays in the sending store, owner and custodian
unchanged); a receipt against it moves exactly the dispatched lines into the destination store (no stock created, charge status
unchanged; reversal restores IN_TRANSIT). Settings (seeded, **pending unit confirmation**): `TECHNICAL_ACCEPTANCE_REQUIRED`
(true), `TECHNICAL_ACCEPTANCE_INSPECTION_TYPE` (empty = nothing counts as acceptance; serial/lot onward movement blocked),
`TECHNICAL_ACCEPTANCE_QUANTITY_POLICY` (UNRESOLVED = quantity-only items received against a dispatch cannot move onward;
NOT_APPLICABLE = no gate). A per-quantity acceptance record would need a further approved schema change.

## 15. Additive change — external stage and catalogue pictures (2026-12)

Migration `20261211083058_ExternalStageAndItemImage` (two new tables, no table rebuilds; not reversible by design — restore the
pre-migration backup). The model now has **77 tables** (`trx_document_acknowledgement` added for the Kote SOP: the receiving party's append-only acknowledgement of a receipt, issue or return).

| Table | Definition |
|---|---|
| `dmd_external_stage` | id, demand_id FK UQ, forwarded_by_user_id FK, forwarded_at, authorised_at, is_simulated CK = 1, reference. Append-only (triggers). The Phase 1 stand-in for formations above Brigade: **simulated, never a real approval**, moves no stock. |
| `inv_item_image` | id, item_type_id FK UQ, content_type CK (image/png, image/jpeg), content BLOB (1..1 048 576 bytes), source_note (required), uploaded_by_user_id FK, uploaded_at, row_version. Audited by size and hash only. |

No schema change was needed for the rest: soldier registration uses `apr_request` (action `PER.REGISTRATION`, subject
`per_person`). `aud_security_event` keeps the `PROFILE_SWITCHED` code for earlier records; profile switching has been removed and
an account now acts with all of its own valid grants.

## 16. Additive change — Permanent issue workflow W1 (2026-12)

Migration `20261216055953_PermanentIssueWorkflow` (six new tables, no table rebuilds; not reversible by design — restore the
pre-migration backup). The model now has **83 tables**. No other table changed shape; `apr_request` carries the chain (action
`DMD.PERMANENT_ISSUE`, subject type `dmd_permanent_issue`, subject id = `dmd_permanent_issue.id`) and `trx_document` carries the
issue voucher (kind ISSUE). Permissions added to the catalogue: `dmd.reserve`, `hnd.prepare`, `hnd.verify`, `hnd.acknowledge`,
`hnd.witness`, `hnd.account`, `dmd.urgent`, `dmd.roster.manage`, `amm.account` (Ammunition permissions are separate from W1 ones).

| Table | Definition |
|---|---|
| `dmd_permanent_issue` | id, demand_id FK UQ (one row per demand), person_id FK, item_type_id FK, entitlement_basis CK non-empty, stage_code CK (DRAFT, RAISED, VERIFIED-COY, COY-APPROVED, RESERVED, QM-CLEARED, SM-VERIFIED, 2IC-REVIEWED, CO-APPROVED, ISV-DRAFT, ARMOURER-CONFIRMED, VERIFIED, ACKNOWLEDGED, ISSUED, PENDING-RETURN, CLOSED, RETURNED-TO-HAV, CANCELLED, EXPIRED), identical_item_held, is_urgent, urgent_marked_by_user_id FK (CK required when urgent), urgent_marked_at, urgent_due_at, created_at, row_version. IX(person_id, stage_code), IX(stage_code). |
| `dmd_issue_reservation` | id, demand_id FK, serialized_item_id FK, reserved_by_user_id FK, reserved_at, state_code CK (ACTIVE, CONSUMED, RELEASED), released_at (CK set unless ACTIVE), released_by_user_id FK, release_reason, row_version. UQ partial (serialized_item_id WHERE ACTIVE) and UQ partial (demand_id WHERE ACTIVE): a serial is reserved for one demand at a time and a demand holds one serial. |
| `dmd_issue_order` | id, order_number UQ (CK set unless DRAFT/CANCELLED; given when the CO approves), demand_id FK, status_code CK, prepared_by_user_id FK, prepared_at, approved_by_user_id FK, approved_at, valid_until (NULL = no validity assumed), row_version. IX(demand_id, status_code). |
| `dmd_issue_handover` | id, demand_id FK, order_id FK (UQ partial: one live handover per order), voucher_number UQ, document_id FK UQ → trx_document, assignment_id FK, serialized_item_id FK, status_code CK, then one user/time/remarks group per step: prepared_by_user_id, armourer_user_id, verified_by_user_id, acknowledged_person_id + acknowledgement_recorded_by_user_id, witness_user_id, accounted_by_user_id (+ account_reference), issued_at, cancel_reason (CK required when CANCELLED), row_version. Maker-checker separation (preparer ≠ Armourer ≠ verifier; witness ≠ the person who recorded the acknowledgement) is enforced in the application. |
| `dmd_issue_event` | id, demand_id FK, event_code, stage_code, actor_user_id FK, occurred_at, remarks. Append-only (triggers). IX(demand_id, occurred_at). |
| `dmd_delegation` | id, absent_user_id FK, delegate_user_id FK (NULL = nobody covers), scope_unit_id FK, from_date, to_date (CK ≥ from_date), remarks, created_by_user_id FK, created_at, cancelled_at, cancelled_by_user_id FK, row_version. CK delegate ≠ absent. The Adjutant's leave roster: the absent approver cannot decide while on leave; only the named delegate holding `apr.decide` may. |

Ledger note: the issue voucher posts through the existing posting engine at the document's own `effective_at` (CK
`effective_at <= created_at` stays in force); the witness time is stored on `dmd_issue_handover.witnessed_at`.
