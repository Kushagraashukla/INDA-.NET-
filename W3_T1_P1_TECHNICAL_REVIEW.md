# W3 T1-P1 — Technical Review of the Minimum Schema Package (corrected review draft)

Status: **DRAFT FOR REVIEW. Every approval, technical and policy, is PENDING. Nothing here is approved.**

**No implementation was created.** No entity, EF configuration, DbSet, migration, schema change, permission, seeder change, source edit or database change was made. W1, W2, `PostingEngine`, `DocumentService` and the generic RETURN were not touched. This file is the only artefact; nothing was committed or pushed.

Marking: **VERIFIED** = read in the repository (file reference given). **SQLITE-DOCUMENTED** = standard SQLite behaviour that I did not execute here; the constraint tests must prove it. **UNVERIFIED** = could not be established from the repository.

---

## 1. Confirmed conventions (with references)

| Convention | Evidence |
|---|---|
| Table and constraint names: `pk_<table>`, `fk_<table>_<column>`, `ux_<table>_<cols>`, `ix_<table>_<cols>`, `ck_<table>_<rule>` | `Persistence/Configurations/SchemaConventions.cs` (class summary) |
| `HasGuidPrimaryKey`: `id TEXT NOT NULL`, PK named `pk_<table>`, plus `ck_<table>_id_length` = `length(id) = 36` | `SchemaConventions.cs` (`HasGuidPrimaryKey`) |
| `HasRowVersion`: `row_version INTEGER NOT NULL DEFAULT 1` | `SchemaConventions.cs` (`HasRowVersion`) |
| `HasTextColumn` = TEXT, `HasIntegerColumn` = INTEGER | `SchemaConventions.cs` |
| `HasUtcTimestampColumn`: TEXT, fixed-width ISO-8601 `yyyy-MM-ddTHH:mm:ss.fffffffZ`, so **string order equals time order** | `SchemaConventions.cs` (`UtcTimestampFormat`, doc comment) |
| `HasRestrictedReference`: `HasOne().WithMany().HasForeignKey().HasConstraintName("fk_<table>_<column>").OnDelete(Restrict)`; required-ness follows the key property's nullability | `SchemaConventions.cs:126–140` |
| `HasCodeCheck(column, list)`: `ck_<table>_<column>` = `<column> IN (list)` | `SchemaConventions.cs` (`HasCodeCheck`) |
| `HasCheck(rule, sql)`: `ck_<table>_<rule>` | `SchemaConventions.cs` (`HasCheck`) |
| Partial unique index: `HasIndex(...).IsUnique().HasFilter("…").HasDatabaseName(...)` | `TransactionConfigurations.cs:137,142`; `DutyConfigurations.cs:168–169` |
| Defaults with `ValueGeneratedNever()` for status columns | `DutyConfigurations.cs` (status columns) |
| Foreign-key enforcement is switched on for every connection (`PRAGMA foreign_keys = ON`), WAL, `busy_timeout = 5000` | `SqlitePragmaInterceptor.cs:21–25` |
| Referenced tables and their key column `id`: `org_unit`, `per_person`, `idn_user`, `adm_lookup_value`, `trx_document`, `trx_document_line` | `ToTable(...)` in `UnitConfiguration.cs:15`, `PersonConfiguration.cs:13`, `UserConfiguration.cs:13`, `LookupValueConfiguration.cs:12`, `TransactionConfigurations.cs:67,152` |
| `trx_document_line` columns used: `document_id`, `related_line_id` (FK to itself) | `TransactionConfigurations.cs:154,162,179,185` |
| Status/lookups: lookup list `RETURN_CONDITION` is seeded in code; **no `RETURN_REASON` list exists** | `SystemSeeder.cs:83`; `LookupLists.cs:12`; search for `RETURN_REASON` finds nothing |
| Lookup-list membership can be checked by the service: `IAdministrationReader.IsActiveLookupValueAsync(valueId, listCode, ct)` | `IAdministrationReader.cs:7` |
| Module prefix map: Demands = `dmd_` | `ModelCoverageTests.cs` (`ModulePrefixes`) |
| Cancelling a document exists: `DocumentService.CancelAsync(documentId, reason, ct)`; handlers have `OnCancelledAsync` and (B1) `OnRejectedAsync` | `DocumentService.cs:369`; `TransactionContracts.cs:169,176` |

---

## 2. Confirmed schema and constraint definitions (corrected package)

SQLite types: guid, text and UTC timestamps = TEXT; quantities and `row_version` = INTEGER. Every FK is `ON DELETE RESTRICT` to the referenced table's `id`. No triggers.

### 2.1 `dmd_return_request`

| Column | Type | Null | Reference / note |
|---|---|---|---|
| id | TEXT | no | PK |
| return_number | TEXT | no | `RET-yyyy-nnnn`; unique |
| unit_id | TEXT | no | FK `org_unit.id` |
| person_id | TEXT | no | FK `per_person.id` |
| reason_value_id | TEXT | no | FK `adm_lookup_value.id`; list `RETURN_REASON` **does not exist yet; its values are PENDING (D7)** |
| reason_reference | TEXT | yes | |
| status_code | TEXT | no | default `REQUESTED` |
| requested_by_user_id | TEXT | no | FK `idn_user.id` |
| requested_at | TEXT | no | UTC |
| presented_at | TEXT | yes | |
| received_by_user_id, received_at | TEXT | yes | FK `idn_user.id` |
| verified_by_user_id, verified_at | TEXT | yes | FK `idn_user.id` |
| soldier_acknowledged_at | TEXT | yes | summary time only |
| accounted_by_user_id, accounted_at | TEXT | yes | FK `idn_user.id` |
| closed_at | TEXT | yes | |
| remarks, cancel_reason | TEXT | yes | |
| row_version | INTEGER | no | default 1 |

Status list (`ck_dmd_return_request_status_code`): REQUESTED, PRESENTED, RECEIVED, VERIFIED, ACKNOWLEDGED, ACCOUNTED, CLOSED, CANCELLED.

CHECKs (all NULL-safe, see 3):
1. `return_number_not_blank`: `length(trim(return_number)) > 0`.
2. `cancelled_has_reason`: `status_code <> 'CANCELLED' OR cancel_reason IS NOT NULL`.
3. Pair checks (user and time set together): `(received_by_user_id IS NULL) = (received_at IS NULL)`; the same for verified and accounted.
4. `receiver_not_verifier`: `verified_by_user_id IS NULL OR received_by_user_id IS NULL OR verified_by_user_id <> received_by_user_id`.
5. Timestamp order **with required predecessors** (see 4): 
   - `presented_at IS NULL OR presented_at >= requested_at`
   - `received_at IS NULL OR (presented_at IS NOT NULL AND received_at >= presented_at)`
   - `verified_at IS NULL OR (received_at IS NOT NULL AND verified_at >= received_at)`
6. Status implies its own timestamp (self-coupling only, no cross-step ordering): `status_code <> 'PRESENTED' OR presented_at IS NOT NULL`; the same for RECEIVED (`received_at`), VERIFIED (`verified_at`), ACCOUNTED (`accounted_at`), CLOSED (`closed_at`).

Indexes: unique `ux_dmd_return_request_return_number`; `ix_dmd_return_request_unit_id_status_code`; `ix_dmd_return_request_person_id_status_code`.
FKs (7): `unit_id`, `person_id`, `reason_value_id`, `requested_by_user_id`, `received_by_user_id`, `verified_by_user_id`, `accounted_by_user_id`.

### 2.2 `dmd_return_line` (corrected: no `return_document_id`, see 6)

| Column | Type | Null | Reference / note |
|---|---|---|---|
| id | TEXT | no | PK |
| request_id | TEXT | no | FK `dmd_return_request.id` |
| issue_line_id | TEXT | no | FK `trx_document_line.id`; item, serial and lot are read through it |
| expected_quantity | INTEGER | no | |
| received_quantity | INTEGER | no | default 0 |
| received_serial_number | TEXT | yes | |
| line_status_code | TEXT | no | default `EXPECTED` |
| condition_value_id | TEXT | yes | FK `adm_lookup_value.id`; existing list `RETURN_CONDITION` |
| return_document_line_id | TEXT | yes | FK `trx_document_line.id` (the RETURN document's line; its document is found through `trx_document_line.document_id`) |
| row_version | INTEGER | no | default 1 |

Status list (`ck_dmd_return_line_line_status_code`): EXPECTED, RECEIVED, POSTED, CANCELLED.

CHECKs: `expected_quantity > 0`; `received_quantity >= 0 AND received_quantity <= expected_quantity`; `line_status_code <> 'EXPECTED' OR received_quantity = 0`; `line_status_code NOT IN ('RECEIVED','POSTED') OR received_quantity > 0`; `line_status_code <> 'POSTED' OR return_document_line_id IS NOT NULL`.

Indexes:
- Unique `ux_dmd_return_line_request_id_issue_line_id`.
- Partial unique `ux_dmd_return_line_open_issue_line` on `issue_line_id` WHERE `line_status_code IN ('EXPECTED','RECEIVED')`.
- Plain unique `ux_dmd_return_line_return_document_line_id` (no filter; see 7).
- `ix_dmd_return_line_request_id`.

FKs (4): `request_id`, `issue_line_id`, `condition_value_id`, `return_document_line_id`.

---

## 3. NULL behaviour (SQLITE-DOCUMENTED; proven by the constraint tests)

- A CHECK fails only when its expression is **false**; a NULL result passes. So `a >= b` with either side NULL passes. Every ordering rule above therefore needs an explicit `IS NOT NULL` predecessor term (section 4), or a row could carry `verified_at` with no `received_at`.
- `(x IS NULL) = (y IS NULL)` yields 0 or 1, never NULL, so the pair checks are strict.
- `HasCodeCheck` (`col IN (...)`) passes a NULL value; the status columns are NOT NULL with defaults, so this cannot occur.
- `receiver_not_verifier` is written with `IS NULL OR` guards so an unset side cannot fail it; it fails only when both are set and equal.
- A UNIQUE index treats NULLs as distinct (see 7).

## 4. Timestamp ordering and required predecessors

- **Valid comparison:** timestamps are fixed-width ISO TEXT (VERIFIED, `SchemaConventions.cs`), so `>=` on TEXT equals time order. Equal timestamps are allowed.
- **Included:** `presented_at >= requested_at`; `received_at` requires `presented_at` and `>=` it; `verified_at` requires `received_at` and `>=` it. These follow the status order already coded in `ReturnRequestRules` (REQUESTED → PRESENTED → RECEIVED → VERIFIED), taken from the workflow brief.
- **Omitted on purpose (policy-dependent, PENDING):** `soldier_acknowledged_at` ordering (D9e: when the acknowledgement is recorded); `accounted_at` after verification or after acknowledgements (D9, R-C); `closed_at` after accounting or posting (R-C). Adding these later is a CHECK widening.
- **Residual gap:** SQLite CHECKs cannot compare against another table, so a time later than the linked RETURN document's posting time cannot be checked here. That is not required and is left to the service.

## 5. ACKNOWLEDGED while D9 is pending

- It stays in the status list. It is the brief's step 6 and is already in the coded transition table (VERIFIED → ACKNOWLEDGED → ACCOUNTED).
- **No column and no CHECK is tied to it** (no Kote acknowledgement columns exist in this package). Its entry condition, who records it, and whether the soldier's acknowledgement alone is enough are **PENDING D9a–e**. This review gives it no meaning beyond its position in the order.
- **Rejected alternative:** drop it from the list now and add it with the D9 migration. Cost: VERIFIED → ACCOUNTED would then be the only path, which silently decides that no acknowledgement step exists. That is a policy decision, so it is not recommended.
- **UNRESOLVED:** if D9 results in a different state set, the list is widened or narrowed in that later migration (a table rebuild, see 8).

## 6. `return_document_line_id` and its parent RETURN document

**Finding:** two independent FKs (`return_document_id` → `trx_document`, `return_document_line_id` → `trx_document_line`) cannot guarantee that the line belongs to the document. A composite FK would need a `UNIQUE (id, document_id)` on `trx_document_line`, which is a change to an existing W1 table and is out of bounds.

**Correction recommended (technical):** remove `return_document_id` from `dmd_return_line`. The document is derived from `trx_document_line.document_id`, so the inconsistency cannot be stored. Consequences: no direct index on the document id (a join is used; `trx_document_line` already has `ux_..._document_id_line_no`); the POSTED CHECK moves to `return_document_line_id` alone (done above).

**Alternative (not recommended):** keep both columns and add a service-level rule plus a test. It stores redundant data that can disagree and relies only on code.

**Service-level validation still required either way** (cross-table, so not a CHECK): the referenced line's document is kind `RETURN`; that line's `related_line_id` equals the W3 line's `issue_line_id`; the document belongs to the request's unit.

## 7. Partial unique index semantics

- `ux_dmd_return_line_open_issue_line` (`issue_line_id` WHERE status IN (`EXPECTED`,`RECEIVED`)): a line is open from creation until it leaves EXPECTED/RECEIVED. The lifecycle moves are EXPECTED→RECEIVED→POSTED, and EXPECTED/RECEIVED→CANCELLED (coded in `ReturnRequestRules`), so POSTED and CANCELLED free the slot and a new request is allowed. This matches the intent: one open W3 return per issue line.
- Precedent for filtered unique indexes with `HasFilter`: `TransactionConfigurations.cs:137,142`; `DutyConfigurations.cs:168`.
- The earlier `return_document_line_id IS NOT NULL` filter is **unnecessary**: SQLite unique indexes allow many NULLs (SQLITE-DOCUMENTED). A plain unique index is simpler and gives the same guarantee. The constraint test must insert two NULLs and expect success.
- **Lifecycle gaps the index does not cover (UNRESOLVED, service behaviour):**
  - If the RETURN draft is rejected or cancelled, the line must be restored (clear the pointer and stay RECEIVED, or move to CANCELLED). The CHECKs allow both. Which one is **not decided** and needs the handler rule from the B1 pattern.
  - A line posted with `received_quantity < expected_quantity` is POSTED while the remainder stays outstanding on the issue. A new request for the remainder is allowed by the index. What the system should record for the unreturned remainder is not defined in P1 (UNRETURNED is P3).

## 8. FK behaviour, widening and rollback

- **RESTRICT:** `onDelete: ReferentialAction.Restrict` appears in the W2 migration (`20261216104246_DutyIssueReturn.cs:44,50,90`); `PRAGMA foreign_keys = ON` is set per connection (`SqlitePragmaInterceptor.cs:21`). VERIFIED. FK checks apply to hard deletes only; the system does not hard-delete these records in P1.
- **FKs do not enforce list membership.** `condition_value_id` and `reason_value_id` accept any `adm_lookup_value`. The service must call `IsActiveLookupValueAsync(valueId, "RETURN_CONDITION" / "RETURN_REASON", ct)`.
- **`Up()`:** one migration; create request, then line; indexes and CHECKs; no triggers, so no `SchemaObjects` companion; no seeding.
- **`Down()`:** drop line, then request. It deletes W3 data; development copies only.
- **Project rollback mechanism (VERIFIED):** `DatabaseInitializer.cs` refuses to start on a database with pending migrations unless `Database:ApplyMigrations` is set, creates an automatic verified `PRE_MIGRATION` backup before migrating (`BackupKinds.PreMigration`), runs `VerifyAfterMigrationAsync`, then runs the seeder. The real rollback is restoring that backup. `ApplyMigrations` defaults to **false** (`DatabaseOptions.cs:21`).
- **Widening later:** `DropCheckConstraint`/`AddCheckConstraint` precedents exist (`20261212184000_KoteInspectionObservation.cs`, which also drops and re-adds an FK on `rec_review_action`; `PortalsDemandsDispatch`; `KotePortalsAndRoles`). P1 tables have no triggers, so no drop-and-recreate of schema objects is needed.
- **UNVERIFIED preservation risks (must be rehearsed before any widening):** that EF's SQLite table rebuild (a) keeps both partial unique indexes and their filters, (b) keeps the inbound FK `dmd_return_line.request_id` when `dmd_return_request` is rebuilt, with `foreign_keys = ON`, and (c) keeps all named CHECKs. I could not establish from the repository that the precedent migrations rebuilt a table with inbound FKs. The rehearsal should widen the request status list on a database that already contains lines and compare `sqlite_master`, row counts and `PRAGMA foreign_key_check`.

## 9. Pin changes against the actual repository (VERIFIED)

| Pin | Location | Now | After |
|---|---|---|---|
| Entity types in the model | `tests/Inventory.UnitTests/Architecture/ModelCoverageTests.cs:84` | 88 | 90 |
| Tables in a migrated database | `tests/Inventory.IntegrationTests/Persistence/MigrationTests.cs:32` | 88 | 90 |
| Distinct 4-character table prefixes | `MigrationTests.cs:33` | 13 | 13 (`dmd_` exists) |
| Migration-id list | `MigrationTests.cs:34` | 19 ids ending `20261216104246_DutyIssueReturn` | one id appended |
| Whole-model table count | `tests/Inventory.IntegrationTests/Persistence/Core/CoreSchemaTests.cs:128` (test `Whole_model_has_the_eighty_eight_tables_of_the_thirteen_modules`) | 88 | 90, and the test name |

The earlier package listed two pins; **`CoreSchemaTests.cs:128` is a third** and must change in the same increment. Other pinned counts, if any, are UNVERIFIED beyond a search for `88` and `13` in `tests/`. `ModelCoverageTests.Every_mapped_entity_has_a_dbset` requires a `DbSet` for each entity, and `Every_domain_entity_is_mapped_to_a_table_with_its_module_prefix` requires the `dmd_` prefix for entities in `Inventory.Domain.Modules.Demands`.

## 10. Issues found and corrections

| # | Issue | Correction |
|---|---|---|
| 1 | NULL makes ordering CHECKs pass when a predecessor is missing | Explicit predecessor terms (2.1, item 5) |
| 2 | Two independent FKs cannot tie a document line to its document | Remove `return_document_id`; derive; service checks (6) |
| 3 | Filtered unique index on `return_document_line_id` is redundant | Plain unique index (7) |
| 4 | Two pins listed; a third exists | Add `CoreSchemaTests.cs:128` (9) |
| 5 | FKs do not restrict lookup lists | Service-level list-membership check (8) |
| 6 | `RETURN_REASON` list does not exist | Not created by the migration or this package; values and list are PENDING D7 (the column is NOT NULL, so no request can be raised until the list exists, which fails closed) |
| 7 | Package had no status-to-timestamp coupling | Self-coupling only (2.1, item 6), no cross-step ordering |
| 8 | Earlier text implied the rollback was manual only | The project already takes and verifies a `PRE_MIGRATION` backup (8) |

## 11. Unresolved technical questions

1. Restoration of a line after its RETURN draft is rejected or cancelled: clear the pointer and stay RECEIVED, or CANCELLED (7).
2. Preservation of indexes, CHECKs and inbound FKs when EF rebuilds a table on later widening (8). UNVERIFIED.
3. The service rules for cross-table consistency (6) and lookup membership (8): to be written and tested at implementation.
4. Whether any other test, script or installer pins table counts (9). UNVERIFIED.
5. How `RET-yyyy-nnnn` numbers are generated: needs a `RecordSeries` value and a count branch in `WorkflowData.cs` over the new table (code only, depends on this package).
6. Whether a production install sets `Database:ApplyMigrations`. UNVERIFIED (default false).

## 12. Policy-dependent items that must remain PENDING

- **D7** reason values and the `RETURN_REASON` list; whether a reference is mandatory per reason.
- **D9a–e** Kote acknowledgement: columns, separation CHECKs, the meaning and entry condition of ACKNOWLEDGED, the ordering of `soldier_acknowledged_at`.
- **D2d** `cc_informed_at`.
- **D2a–c, R-C** approval and the order of accounting, approval and posting (so no CHECK on `accounted_at` or `closed_at` ordering, and the meaning of CLOSED).
- **Cancellation:** who may cancel, and at which status (the coded rule "from REQUESTED only" is a conservative placeholder, not approved). No CHECK ties a CANCELLED request to the state of its lines (cross-table), so that remains a service rule.
- **Partial returns:** what is recorded for an unreturned remainder (D5/P3).
- **R-A, R-B, R-E** release matters; **T2-P1** permissions and grants.

## 13. Exact scope that T1-P1 approval would authorise

**Authorised (technical):**
1. Domain entities `ReturnRequest` and `ReturnLine` and status constants `ReturnRequestStatuses`, `ReturnLineStatuses` in `Domain/Modules/Demands/` (the `DutyIndentStatuses` pattern); `ReturnRequestRules` updated to use them.
2. EF configurations for `dmd_return_request` and `dmd_return_line` exactly as section 2 (conventions in section 1).
3. Two `DbSet`s in `InventoryDbContext`.
4. One migration, created only on a disposable copy, with its hash recorded and the rehearsal in 8.
5. The five pin changes in section 9.
6. Constraint tests against a real SQLite file: every CHECK including NULL cases, both partial and plain unique indexes, restrict FKs, receiver ≠ verifier at database level, timestamp predecessors.

**Not authorised by T1-P1:** permissions or grants (T2-P1); the service, handler, posting, API and screens; Kote acknowledgement columns (D9); `cc_informed_at` (D2d); any seeded value or lookup list (D7); the generic-return guard (R-B); any change to W1, W2, `PostingEngine` or `DocumentService`.

## 14. Approval record (blank on purpose)

**Technical approval (schema, constraints, migration, rollback, pins)**
- Designation: ____________ (none recorded in the repository)
- Name: ____________  Reference: ____________  Date: ____________
- Package version / migration hash: ____________ (no migration exists)
- **Status: PENDING**

**Army policy approval (D7 reason list; acceptance that D9, D2d, cancellation and partial-return items stay open)**
- Designation: ____________ (none recorded in the repository)
- Name: ____________  Reference: ____________  Date: ____________
- **Status: PENDING**
