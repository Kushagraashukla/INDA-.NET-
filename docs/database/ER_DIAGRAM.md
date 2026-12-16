# ER Diagrams — InventorySystem

| | |
|---|---|
| **Document status** | DRAFT v1.0 — Phase 2B (Database Design). Awaiting approval. |
| **Date** | 2026-12-08 |
| **Authoritative schema** | [DATABASE_DESIGN.md](DATABASE_DESIGN.md) §4. These diagrams show tables, keys and relationships; check constraints, defaults and indexes are only in the design document. |

**Reading the diagrams**
- `||--o{` one to zero-or-many · `|o--o{` zero-or-one to zero-or-many · `||--o|` one to zero-or-one · `||--||` exactly one.
- `PK` primary key, `FK` foreign key, `UK` unique.
- Tables that belong to another diagram appear with only their key, so that the links are visible.
- Every relationship is enforced by a real foreign key with `ON DELETE RESTRICT`, except junction rows marked CASCADE in the design document. The four deliberate FK-free references (audit actor, approval subject, notification subject) are **not** drawn as relationships.

---

## 0. Module relationship diagram

Arrows point from the referencing module to the referenced module (= foreign-key direction = dependency direction). There are no cycles.

```mermaid
flowchart BT
    ADM[Administration<br/>adm_*  · 4 tables]
    AUD[Audit<br/>aud_*  · 2 tables<br/>no FKs by design]
    ORG[Organization<br/>org_*  · 6 tables]
    PER[Personnel<br/>per_*  · 6 tables]
    IDN[Identity & Access<br/>idn_*  · 7 tables]
    INV[Inventory<br/>inv_*  · 7 tables]
    APR[Approvals<br/>apr_*  · 4 tables]
    TRX[Transactions<br/>trx_*  · 6 tables]
    ASG[Assignments<br/>asg_*  · 1 table]
    MNT[Maintenance<br/>mnt_*  · 10 tables]
    REC[Reconciliation<br/>rec_*  · 5 tables]
    RPT[Reporting<br/>rpt_*  · 2 tables]

    ORG --> ADM
    PER --> ORG
    PER --> ADM
    IDN --> ORG
    IDN --> PER
    INV --> ORG
    INV --> PER
    INV --> ADM
    APR --> IDN
    APR --> ORG
    TRX --> INV
    TRX --> APR
    TRX --> IDN
    TRX --> PER
    TRX --> ORG
    TRX --> ADM
    ASG --> TRX
    ASG --> PER
    ASG --> ORG
    ASG --> IDN
    MNT --> TRX
    MNT --> APR
    MNT --> INV
    MNT --> IDN
    MNT --> PER
    MNT --> ORG
    MNT --> ADM
    REC --> TRX
    REC --> APR
    REC --> INV
    REC --> IDN
    REC --> PER
    REC --> ORG
    REC --> ADM
    RPT --> TRX
    RPT --> IDN
    RPT --> ORG
```

Reporting additionally **reads** every module through queries; the arrows above show only its foreign keys.

---

## 1. Organization, Personnel and Identity

```mermaid
erDiagram
    org_level_type ||--o{ org_level_rule : "is parent level in"
    org_level_type ||--o{ org_level_rule : "is child level in"
    org_level_type ||--o{ org_unit : classifies
    org_unit |o--o{ org_unit : "parent of"
    org_unit ||--o{ org_store : "has store"
    org_location ||--o{ org_store : "houses"
    org_unit |o--o{ org_location : "responsible for"
    org_unit ||--o{ org_appointment : "has appointment"
    org_appointment |o--o{ org_store : "default custodian of"

    per_person ||--o{ per_posting : "posted via"
    org_unit ||--o{ per_posting : receives
    org_unit ||--o{ per_team : "has team"
    per_person |o--o{ per_team : "leads"
    per_team ||--o{ per_team_member : "has member"
    per_person ||--o{ per_team_member : "member in"
    org_appointment ||--o{ per_appointment_holding : "held via"
    per_person ||--o{ per_appointment_holding : holds
    per_person ||--o{ per_flag : "flagged by"
    adm_lookup_value |o--o{ per_person : "rank / category"

    per_person |o--o| idn_user : "linked account"
    idn_role ||--o{ idn_role_permission : grants
    idn_permission ||--o{ idn_role_permission : "granted in"
    idn_user ||--o{ idn_user_role : "receives"
    idn_role ||--o{ idn_user_role : "granted as"
    org_unit ||--o{ idn_user_role : "scope of"
    idn_notification ||--o{ idn_notification_recipient : "sent to"
    idn_user ||--o{ idn_notification_recipient : receives
    org_unit |o--o{ idn_notification : "concerns"

    org_level_type {
        TEXT id PK
        TEXT level_code UK
        INTEGER rank_order
    }
    org_level_rule {
        TEXT parent_level_type_id PK,FK
        TEXT child_level_type_id PK,FK
    }
    org_unit {
        TEXT id PK
        TEXT level_type_id FK
        TEXT parent_unit_id FK
        TEXT unit_code UK
        TEXT name
    }
    org_location {
        TEXT id PK
        TEXT location_code UK
        TEXT responsible_unit_id FK
    }
    org_store {
        TEXT id PK
        TEXT store_code UK
        TEXT unit_id FK
        TEXT location_id FK
        TEXT custodian_appointment_id FK
    }
    org_appointment {
        TEXT id PK
        TEXT unit_id FK
        TEXT appointment_code
    }
    per_person {
        TEXT id PK
        TEXT personnel_number UK
        TEXT full_name
        TEXT rank_value_id FK
        TEXT category_value_id FK
        TEXT status_code
    }
    per_posting {
        TEXT id PK
        TEXT person_id FK
        TEXT unit_id FK
        TEXT posting_type_code
        TEXT from_date
        TEXT to_date
    }
    per_team {
        TEXT id PK
        TEXT unit_id FK
        TEXT team_code
        TEXT leader_person_id FK
    }
    per_team_member {
        TEXT id PK
        TEXT team_id FK
        TEXT person_id FK
        TEXT from_date
    }
    per_appointment_holding {
        TEXT id PK
        TEXT appointment_id FK
        TEXT person_id FK
        TEXT from_date
        INTEGER is_acting
    }
    per_flag {
        TEXT id PK
        TEXT person_id FK
        TEXT flag_type_value_id FK
        TEXT raised_at
        TEXT cleared_at
    }
    idn_user {
        TEXT id PK
        TEXT username UK
        TEXT person_id FK,UK
        TEXT status_code
        INTEGER is_system
    }
    idn_role {
        TEXT id PK
        TEXT role_code UK
    }
    idn_permission {
        TEXT id PK
        TEXT permission_code UK
    }
    idn_role_permission {
        TEXT role_id PK,FK
        TEXT permission_id PK,FK
    }
    idn_user_role {
        TEXT id PK
        TEXT user_id FK
        TEXT role_id FK
        TEXT scope_unit_id FK
        TEXT valid_from
    }
    idn_notification {
        TEXT id PK
        TEXT notification_type_code
        TEXT unit_id FK
        TEXT dedupe_key UK
    }
    idn_notification_recipient {
        TEXT notification_id PK,FK
        TEXT user_id PK,FK
        TEXT read_at
    }
    adm_lookup_value {
        TEXT id PK
    }
```

---

## 2. Inventory and Locations

The four holding facets are highlighted: **ownership** (`owner_unit_id`), **physical location** (`store_id` + `presence_code`), **custody** (`custodian_appointment_id` xor `custodian_person_id`) and **assignment** (`assigned_person_id` / `assigned_team_id`).

```mermaid
erDiagram
    inv_item_category |o--o{ inv_item_category : "parent of"
    inv_item_category ||--o{ inv_item_type : contains
    adm_lookup_value ||--o{ inv_item_type : "unit of measure"
    inv_item_type ||--o{ inv_serialized_item : "registered as"
    inv_serialized_item ||--o{ inv_item_identifier : "also identified by"
    adm_lookup_value ||--o{ inv_item_identifier : "identifier type"
    inv_item_type ||--o{ inv_lot : "lots of"
    org_unit ||--o{ inv_authorization : "authorized to hold"
    inv_item_type ||--o{ inv_authorization : "authorized as"

    inv_item_type ||--o{ inv_holding : "held as"
    inv_serialized_item |o--o| inv_holding : "currently at (max 1)"
    inv_lot |o--o{ inv_holding : "lot held"
    org_unit ||--o{ inv_holding : "OWNERSHIP"
    org_store ||--o{ inv_holding : "LOCATION"
    org_appointment |o--o{ inv_holding : "CUSTODY (appointment)"
    per_person |o--o{ inv_holding : "CUSTODY (person)"
    per_person |o--o{ inv_holding : "ASSIGNMENT (person)"
    per_team |o--o{ inv_holding : "ASSIGNMENT (team)"
    org_unit ||--o{ org_store : "has store"
    org_location ||--o{ org_store : houses

    inv_item_category {
        TEXT id PK
        TEXT parent_category_id FK
        TEXT category_code UK
    }
    inv_item_type {
        TEXT id PK
        TEXT category_id FK
        TEXT item_code UK
        TEXT nomenclature
        TEXT tracking_mode_code
        INTEGER is_lot_tracked
        INTEGER is_consumable
        INTEGER requires_case_return
        TEXT unit_of_measure_value_id FK
    }
    inv_serialized_item {
        TEXT id PK
        TEXT item_type_id FK
        TEXT serial_number
        TEXT charge_status_code
        TEXT serviceability_code
    }
    inv_item_identifier {
        TEXT id PK
        TEXT serialized_item_id FK
        TEXT identifier_type_value_id FK
        TEXT identifier_value
    }
    inv_lot {
        TEXT id PK
        TEXT item_type_id FK
        TEXT lot_number
        TEXT expiry_date
        TEXT lot_status_code
    }
    inv_authorization {
        TEXT id PK
        TEXT unit_id FK
        TEXT item_type_id FK
        INTEGER authorized_quantity
        TEXT effective_from
    }
    inv_holding {
        TEXT id PK
        TEXT item_type_id FK
        TEXT serialized_item_id FK,UK
        TEXT lot_id FK
        TEXT owner_unit_id FK
        TEXT store_id FK
        TEXT presence_code
        TEXT custodian_appointment_id FK
        TEXT custodian_person_id FK
        TEXT assigned_person_id FK
        TEXT assigned_team_id FK
        INTEGER quantity
    }
    org_store {
        TEXT id PK
        TEXT unit_id FK
        TEXT location_id FK
    }
    org_location {
        TEXT id PK
    }
    org_unit {
        TEXT id PK
    }
    org_appointment {
        TEXT id PK
    }
    per_person {
        TEXT id PK
    }
    per_team {
        TEXT id PK
    }
    adm_lookup_value {
        TEXT id PK
    }
```

---

## 3. Transactions and Assignments

```mermaid
erDiagram
    org_unit ||--o{ trx_accounting_period : "books of"
    idn_user |o--o{ trx_accounting_period : "closed by"
    org_unit ||--o{ trx_document_series : "numbers for"

    org_unit ||--o{ trx_document : "scope of"
    idn_user ||--o{ trx_document : "maker"
    idn_user |o--o{ trx_document : "posted by"
    trx_accounting_period |o--o{ trx_document : "posted in"
    apr_request |o--o{ trx_document : "approval of"
    org_store |o--o{ trx_document : "from / to store"
    per_person |o--o{ trx_document : "responsible person"
    trx_document |o--o| trx_document : "reversed by (once)"
    trx_document |o--o{ trx_document : "corrected by"

    trx_document ||--o{ trx_document_line : contains
    trx_document_line |o--o{ trx_document_line : "related (return of / reversal of)"
    inv_item_type ||--o{ trx_document_line : "item"
    inv_serialized_item |o--o{ trx_document_line : "serial"
    inv_lot |o--o{ trx_document_line : "lot"
    per_person |o--o{ trx_document_line : "drawn by / issued to"
    per_team |o--o{ trx_document_line : "issued to team"

    trx_document ||--o{ trx_identifier_correction : contains
    inv_serialized_item ||--o{ trx_identifier_correction : corrects

    trx_document ||--o{ trx_ledger_entry : "posts"
    trx_document_line ||--o{ trx_ledger_entry : "produces"
    inv_item_type ||--o{ trx_ledger_entry : item
    inv_serialized_item |o--o{ trx_ledger_entry : serial
    org_store ||--o{ trx_ledger_entry : "location facet"
    org_unit ||--o{ trx_ledger_entry : "ownership facet"

    trx_document ||--o| asg_assignment : "ISSUE document of"
    per_person |o--o{ asg_assignment : "individual"
    per_team |o--o{ asg_assignment : "team"
    per_person |o--o{ asg_assignment : "responsible (team)"
    org_unit ||--o{ asg_assignment : "unit"
    idn_user ||--o{ asg_assignment : "created by"

    trx_accounting_period {
        TEXT id PK
        TEXT unit_id FK
        TEXT start_date
        TEXT end_date
        TEXT status_code
    }
    trx_document_series {
        TEXT id PK
        TEXT unit_id FK
        TEXT document_kind_code
        INTEGER calendar_year
        INTEGER last_number
    }
    trx_document {
        TEXT id PK
        TEXT document_kind_code
        TEXT document_number UK
        TEXT unit_id FK
        TEXT status_code
        TEXT effective_at
        TEXT created_at
        TEXT maker_user_id FK
        TEXT approval_request_id FK
        TEXT posted_by_user_id FK
        TEXT accounting_period_id FK
        TEXT from_store_id FK
        TEXT to_store_id FK
        TEXT owner_unit_id FK
        TEXT reverses_document_id FK,UK
        TEXT corrects_document_id FK
        TEXT source_reference
        TEXT responsible_person_id FK
    }
    trx_document_line {
        TEXT id PK
        TEXT document_id FK
        INTEGER line_no
        TEXT item_type_id FK
        TEXT serialized_item_id FK
        TEXT lot_id FK
        INTEGER quantity
        TEXT person_id FK
        TEXT team_id FK
        TEXT related_line_id FK
        INTEGER quantity_returned
        INTEGER quantity_expended
        INTEGER cases_deposited
    }
    trx_identifier_correction {
        TEXT id PK
        TEXT document_id FK
        TEXT serialized_item_id FK
        TEXT old_value
        TEXT new_value
    }
    trx_ledger_entry {
        INTEGER entry_seq PK
        TEXT document_id FK
        TEXT document_line_id FK
        TEXT item_type_id FK
        TEXT serialized_item_id FK
        TEXT lot_id FK
        TEXT owner_unit_id FK
        TEXT store_id FK
        TEXT presence_code
        TEXT custodian_appointment_id FK
        TEXT custodian_person_id FK
        TEXT assigned_person_id FK
        TEXT assigned_team_id FK
        INTEGER quantity_delta
        TEXT effective_at
    }
    asg_assignment {
        TEXT id PK
        TEXT assignment_number UK
        TEXT assignment_type_code
        TEXT person_id FK
        TEXT team_id FK
        TEXT responsible_person_id FK
        TEXT issue_document_id FK,UK
        TEXT expected_end_date
        TEXT status_code
        TEXT authorization_reference
    }
    org_unit {
        TEXT id PK
    }
    org_store {
        TEXT id PK
    }
    per_person {
        TEXT id PK
    }
    per_team {
        TEXT id PK
    }
    idn_user {
        TEXT id PK
    }
    apr_request {
        TEXT id PK
    }
    inv_item_type {
        TEXT id PK
    }
    inv_serialized_item {
        TEXT id PK
    }
    inv_lot {
        TEXT id PK
    }
```

---

## 4. Maintenance and Approvals

```mermaid
erDiagram
    apr_rule ||--o{ apr_rule_step : "has step"
    org_unit |o--o{ apr_rule : "scope"
    idn_role |o--o{ apr_rule_step : "requires role"
    org_appointment |o--o{ apr_rule_step : "requires appointment"
    apr_rule |o--o{ apr_request : "applied in"
    org_unit ||--o{ apr_request : "scope"
    idn_user ||--o{ apr_request : "maker"
    apr_request ||--o{ apr_request_step : "has step"
    idn_role |o--o{ apr_request_step : "required role (snapshot)"
    org_appointment |o--o{ apr_request_step : "required appointment (snapshot)"
    idn_user |o--o{ apr_request_step : "decided by (never the maker)"

    mnt_inspection_type ||--o{ mnt_checklist_template : "template for"
    inv_item_category |o--o{ mnt_checklist_template : "applies to"
    mnt_checklist_template ||--o{ mnt_checklist_item : "parameters"
    mnt_inspection_type ||--o{ mnt_schedule : "scheduled as"
    org_unit ||--o{ mnt_schedule : "for unit"
    mnt_inspection_type ||--o{ mnt_inspection : "type"
    mnt_checklist_template |o--o{ mnt_inspection : "version used"
    mnt_schedule |o--o{ mnt_inspection : "fulfils"
    org_unit ||--o{ mnt_inspection : "unit"
    apr_request |o--o{ mnt_inspection : "approval"
    per_person |o--o{ mnt_inspection : "inspector / supervisor"
    mnt_inspection ||--o{ mnt_inspection_item : covers
    inv_serialized_item |o--o{ mnt_inspection_item : "item"
    inv_lot |o--o{ mnt_inspection_item : "lot (record check)"
    mnt_inspection_item ||--o{ mnt_inspection_response : answers
    mnt_checklist_item ||--o{ mnt_inspection_response : "answer to"

    inv_serialized_item ||--o{ mnt_defect : "has defect"
    trx_document_line |o--o{ mnt_defect : "reported on return"
    mnt_inspection_item |o--o{ mnt_defect : "found in inspection"
    mnt_case |o--o{ mnt_defect : handles
    inv_serialized_item ||--o{ mnt_case : "maintenance case"
    apr_request |o--o{ mnt_case : "return-to-service approval"
    mnt_case ||--o{ mnt_case_entry : "history"
    per_person |o--o{ mnt_case_entry : "work by"

    apr_rule {
        TEXT id PK
        TEXT action_code
        TEXT scope_unit_id FK
        INTEGER requires_approval
        TEXT effective_from
    }
    apr_rule_step {
        TEXT id PK
        TEXT rule_id FK
        INTEGER step_no
        TEXT required_role_id FK
        TEXT required_appointment_id FK
    }
    apr_request {
        TEXT id PK
        TEXT action_code
        TEXT subject_type
        TEXT subject_id
        TEXT scope_unit_id FK
        TEXT rule_id FK
        TEXT maker_user_id FK
        TEXT status_code
    }
    apr_request_step {
        TEXT id PK
        TEXT request_id FK
        INTEGER step_no
        TEXT required_role_id FK
        TEXT required_appointment_id FK
        TEXT decision_code
        TEXT decided_by_user_id FK
        TEXT decided_at
    }
    mnt_inspection_type {
        TEXT id PK
        TEXT type_code UK
        INTEGER frequency_months
        INTEGER is_event_based
    }
    mnt_checklist_template {
        TEXT id PK
        TEXT template_code
        INTEGER version_no
        TEXT inspection_type_id FK
        TEXT item_category_id FK
        TEXT status_code
    }
    mnt_checklist_item {
        TEXT id PK
        TEXT template_id FK
        INTEGER item_no
        TEXT parameter_text
    }
    mnt_schedule {
        TEXT id PK
        TEXT inspection_type_id FK
        TEXT unit_id FK
        TEXT next_due_date
    }
    mnt_inspection {
        TEXT id PK
        TEXT inspection_number UK
        TEXT inspection_type_id FK
        TEXT template_id FK
        TEXT schedule_id FK
        TEXT unit_id FK
        TEXT status_code
        TEXT approval_request_id FK
    }
    mnt_inspection_item {
        TEXT id PK
        TEXT inspection_id FK
        TEXT serialized_item_id FK
        TEXT lot_id FK
        TEXT result_code
    }
    mnt_inspection_response {
        TEXT id PK
        TEXT inspection_item_id FK
        TEXT checklist_item_id FK
        TEXT response_code
    }
    mnt_defect {
        TEXT id PK
        TEXT defect_number UK
        TEXT serialized_item_id FK
        TEXT source_document_line_id FK
        TEXT source_inspection_item_id FK
        TEXT case_id FK
        TEXT status_code
    }
    mnt_case {
        TEXT id PK
        TEXT case_number UK
        TEXT serialized_item_id FK
        TEXT status_code
        TEXT return_to_service_request_id FK
    }
    mnt_case_entry {
        TEXT id PK
        TEXT case_id FK
        TEXT entry_at
        TEXT person_id FK
    }
    org_unit {
        TEXT id PK
    }
    org_appointment {
        TEXT id PK
    }
    idn_role {
        TEXT id PK
    }
    idn_user {
        TEXT id PK
    }
    per_person {
        TEXT id PK
    }
    inv_item_category {
        TEXT id PK
    }
    inv_serialized_item {
        TEXT id PK
    }
    inv_lot {
        TEXT id PK
    }
    trx_document_line {
        TEXT id PK
    }
```

The subjects of approval requests (`trx_document`, `mnt_inspection`, `mnt_case`, `rec_discrepancy`) point **to** `apr_request`. The request's `subject_type`/`subject_id` is an untyped listing reference and is not drawn (DATABASE_DESIGN §5.4).

---

## 5. Reconciliation

```mermaid
erDiagram
    org_unit ||--o{ rec_verification : "verified unit"
    org_store |o--o{ rec_verification : "verified store"
    idn_user ||--o{ rec_verification : "recorded by"
    rec_verification ||--o{ rec_verification_member : "board"
    per_person ||--o{ rec_verification_member : "member"
    rec_verification ||--o{ rec_count_line : "counts"
    inv_item_type ||--o{ rec_count_line : item
    inv_serialized_item |o--o{ rec_count_line : serial
    inv_lot |o--o{ rec_count_line : lot

    rec_count_line |o--o{ rec_discrepancy : "found in count"
    trx_document_line |o--o{ rec_discrepancy : "found on duty return"
    inv_item_type ||--o{ rec_discrepancy : item
    per_person |o--o{ rec_discrepancy : "responsible person"
    per_flag |o--o| rec_discrepancy : "flag raised"
    trx_document |o--o{ rec_discrepancy : "resolved by document"
    apr_request |o--o{ rec_discrepancy : "resolution approval"
    rec_discrepancy ||--o{ rec_discrepancy_note : "history"
    idn_user ||--o{ rec_discrepancy_note : "noted by"

    rec_verification {
        TEXT id PK
        TEXT verification_number UK
        TEXT unit_id FK
        TEXT store_id FK
        TEXT status_code
        TEXT started_at
    }
    rec_verification_member {
        TEXT verification_id PK,FK
        TEXT person_id PK,FK
        TEXT member_role
    }
    rec_count_line {
        TEXT id PK
        TEXT verification_id FK
        TEXT item_type_id FK
        TEXT serialized_item_id FK
        TEXT lot_id FK
        INTEGER book_quantity
        INTEGER book_entry_seq
        INTEGER counted_quantity
    }
    rec_discrepancy {
        TEXT id PK
        TEXT discrepancy_number UK
        TEXT discrepancy_type_code
        INTEGER quantity_difference
        TEXT source_count_line_id FK
        TEXT source_document_line_id FK
        TEXT responsible_person_id FK
        TEXT personnel_flag_id FK
        TEXT status_code
        TEXT resolution_code
        TEXT resolution_document_id FK
        TEXT approval_request_id FK
    }
    rec_discrepancy_note {
        TEXT id PK
        TEXT discrepancy_id FK
        TEXT noted_at
        TEXT note_text
    }
    org_unit {
        TEXT id PK
    }
    org_store {
        TEXT id PK
    }
    per_person {
        TEXT id PK
    }
    per_flag {
        TEXT id PK
    }
    idn_user {
        TEXT id PK
    }
    inv_item_type {
        TEXT id PK
    }
    inv_serialized_item {
        TEXT id PK
    }
    inv_lot {
        TEXT id PK
    }
    trx_document {
        TEXT id PK
    }
    trx_document_line {
        TEXT id PK
    }
    apr_request {
        TEXT id PK
    }
```

---

## 6. Audit, Reporting and Administration

```mermaid
erDiagram
    adm_lookup_list ||--o{ adm_lookup_value : "values"
    org_unit ||--o{ rpt_generated_report : "for unit"
    trx_accounting_period |o--o{ rpt_generated_report : "period"
    idn_user ||--o{ rpt_generated_report : "generated by"
    rpt_generated_report |o--o{ rpt_generated_report : "superseded by"
    rpt_generated_report ||--|| rpt_generated_report_content : "file"

    adm_setting {
        TEXT id PK
        TEXT setting_key UK
        TEXT setting_value
        TEXT value_type_code
    }
    adm_term {
        TEXT id PK
        TEXT term_key
        TEXT language_code
        TEXT term_text
    }
    adm_lookup_list {
        TEXT id PK
        TEXT list_code UK
    }
    adm_lookup_value {
        TEXT id PK
        TEXT lookup_list_id FK
        TEXT value_code
        TEXT name
    }
    aud_entry {
        INTEGER entry_id PK
        TEXT occurred_at
        TEXT actor_user_id "no FK by design"
        TEXT actor_username
        TEXT correlation_id
        TEXT action_code
        TEXT table_name
        TEXT record_id
        TEXT changes_json
        TEXT previous_hash
        TEXT entry_hash
    }
    aud_security_event {
        INTEGER event_id PK
        TEXT occurred_at
        TEXT event_type_code
        TEXT user_id "no FK by design"
        TEXT details_json
    }
    rpt_generated_report {
        TEXT id PK
        TEXT report_code
        TEXT unit_id FK
        TEXT accounting_period_id FK
        TEXT as_of_at
        TEXT generated_by_user_id FK
        INTEGER ledger_watermark
        INTEGER audit_watermark
        TEXT supersedes_report_id FK
        TEXT content_sha256
    }
    rpt_generated_report_content {
        TEXT report_id PK,FK
        BLOB content
        INTEGER byte_length
    }
    org_unit {
        TEXT id PK
    }
    idn_user {
        TEXT id PK
    }
    trx_accounting_period {
        TEXT id PK
    }
```

`adm_lookup_value` is referenced by many tables in other diagrams (ranks, categories, store types, units of measure, identifier types, return conditions, defect types, flag types, verification types). `adm_setting` and `adm_term` are referenced by key, not by foreign key. `aud_entry` and `aud_security_event` intentionally have no foreign keys.

## 7. Permanent issue workflow W1 (added 2026-12)

```mermaid
erDiagram
    dmd_demand ||--o| dmd_permanent_issue : "one per demand"
    dmd_demand ||--o{ dmd_issue_reservation : reserves
    dmd_demand ||--o{ dmd_issue_order : "Issue Order"
    dmd_demand ||--o{ dmd_issue_handover : handover
    dmd_demand ||--o{ dmd_issue_event : history
    dmd_issue_order ||--o{ dmd_issue_handover : "one live per order"
    inv_serialized_item ||--o{ dmd_issue_reservation : "one ACTIVE at a time"
    trx_document ||--o| dmd_issue_handover : "issue voucher"
    per_person ||--o{ dmd_permanent_issue : "issued to"
    inv_item_type ||--o{ dmd_permanent_issue : item
    idn_user ||--o{ dmd_delegation : "absent / delegate"
    org_unit ||--o{ dmd_delegation : scope
    dmd_permanent_issue {
        TEXT id PK
        TEXT demand_id FK
        TEXT person_id FK
        TEXT item_type_id FK
        TEXT entitlement_basis
        TEXT stage_code
        INTEGER identical_item_held
        INTEGER is_urgent
        TEXT urgent_marked_by_user_id FK
    }
    dmd_issue_reservation {
        TEXT id PK
        TEXT demand_id FK
        TEXT serialized_item_id FK
        TEXT state_code
        TEXT reserved_by_user_id FK
    }
    dmd_issue_order {
        TEXT id PK
        TEXT order_number
        TEXT demand_id FK
        TEXT status_code
        TEXT valid_until
    }
    dmd_issue_handover {
        TEXT id PK
        TEXT demand_id FK
        TEXT order_id FK
        TEXT voucher_number
        TEXT document_id FK
        TEXT serialized_item_id FK
        TEXT status_code
    }
    dmd_issue_event {
        TEXT id PK
        TEXT demand_id FK
        TEXT event_code
        TEXT stage_code
        TEXT actor_user_id FK
    }
    dmd_delegation {
        TEXT id PK
        TEXT absent_user_id FK
        TEXT delegate_user_id FK
        TEXT scope_unit_id FK
        TEXT from_date
        TEXT to_date
    }
    dmd_demand {
        TEXT id PK
    }
    inv_serialized_item {
        TEXT id PK
    }
    inv_item_type {
        TEXT id PK
    }
    trx_document {
        TEXT id PK
    }
    per_person {
        TEXT id PK
    }
    idn_user {
        TEXT id PK
    }
    org_unit {
        TEXT id PK
    }
```

User references on `dmd_issue_handover` (preparer, Armourer, verifier, acknowledgement recorder, witness, accounter) and on
`dmd_issue_reservation`, `dmd_issue_order` and `dmd_delegation` (creator, canceller) point to `idn_user` and are omitted from the
diagram for legibility.
