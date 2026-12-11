using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Literal snapshot of <see cref="SchemaSql"/> after <see cref="PortalsDemandsDispatch"/>, applied by <see cref="PortalsDemandsDispatchSchemaObjects"/>. SQLite
    /// rebuilds a table to change its check constraints, and a rebuilt table loses its triggers and
    /// expression indexes (§10.4), so the migration drops every trigger and expression index that may
    /// remain and creates the complete set again. Kept literal so this migration never changes when
    /// SchemaSql evolves.
    /// </summary>
    internal static class PortalsDemandsDispatchStatements
    {
        private static readonly string[] Drops =
        [
            "DROP INDEX IF EXISTS ux_inv_holding_facets;",
            "DROP INDEX IF EXISTS ux_trx_identifier_correction_item;",
            "DROP INDEX IF EXISTS ux_apr_rule_scope;",
            "DROP INDEX IF EXISTS ux_rec_count_line_item;",
            "DROP TRIGGER IF EXISTS trg_org_unit_level_rule_insert;",
            "DROP TRIGGER IF EXISTS trg_org_unit_level_rule_update;",
            "DROP TRIGGER IF EXISTS trg_per_posting_single_open_insert;",
            "DROP TRIGGER IF EXISTS trg_per_posting_single_open_update;",
            "DROP TRIGGER IF EXISTS trg_per_appt_single_substantive_insert;",
            "DROP TRIGGER IF EXISTS trg_per_appt_single_substantive_update;",
            "DROP TRIGGER IF EXISTS trg_inv_serialized_item_type_insert;",
            "DROP TRIGGER IF EXISTS trg_inv_serialized_item_type_update;",
            "DROP TRIGGER IF EXISTS trg_inv_lot_type_insert;",
            "DROP TRIGGER IF EXISTS trg_inv_lot_type_update;",
            "DROP TRIGGER IF EXISTS trg_inv_authorization_no_overlap_insert;",
            "DROP TRIGGER IF EXISTS trg_inv_authorization_no_overlap_update;",
            "DROP TRIGGER IF EXISTS trg_trx_period_no_overlap_insert;",
            "DROP TRIGGER IF EXISTS trg_trx_period_no_overlap_update;",
            "DROP TRIGGER IF EXISTS trg_trx_identifier_correction_kind_insert;",
            "DROP TRIGGER IF EXISTS trg_trx_identifier_correction_kind_update;",
            "DROP TRIGGER IF EXISTS trg_apr_step_not_maker;",
            "DROP TRIGGER IF EXISTS trg_apr_step_distinct_approvers;",
            "DROP TRIGGER IF EXISTS trg_mnt_schedule_type_insert;",
            "DROP TRIGGER IF EXISTS trg_mnt_schedule_type_update;",
            "DROP TRIGGER IF EXISTS trg_mnt_inspection_template_active;",
            "DROP TRIGGER IF EXISTS trg_dmd_line_editable_ins;",
            "DROP TRIGGER IF EXISTS trg_dmd_line_editable_upd;",
            "DROP TRIGGER IF EXISTS trg_dmd_line_editable_del;",
            "DROP TRIGGER IF EXISTS trg_mnt_response_template_insert;",
            "DROP TRIGGER IF EXISTS trg_mnt_response_template_update;",
            "DROP TRIGGER IF EXISTS trg_adm_setting_no_delete;",
            "DROP TRIGGER IF EXISTS trg_adm_term_no_delete;",
            "DROP TRIGGER IF EXISTS trg_adm_lookup_list_no_delete;",
            "DROP TRIGGER IF EXISTS trg_adm_lookup_value_no_delete;",
            "DROP TRIGGER IF EXISTS trg_org_level_type_no_delete;",
            "DROP TRIGGER IF EXISTS trg_org_level_rule_no_delete;",
            "DROP TRIGGER IF EXISTS trg_org_unit_no_delete;",
            "DROP TRIGGER IF EXISTS trg_org_location_no_delete;",
            "DROP TRIGGER IF EXISTS trg_org_store_no_delete;",
            "DROP TRIGGER IF EXISTS trg_org_appointment_no_delete;",
            "DROP TRIGGER IF EXISTS trg_per_person_no_delete;",
            "DROP TRIGGER IF EXISTS trg_per_posting_no_delete;",
            "DROP TRIGGER IF EXISTS trg_per_team_no_delete;",
            "DROP TRIGGER IF EXISTS trg_per_team_member_no_delete;",
            "DROP TRIGGER IF EXISTS trg_per_appointment_holding_no_delete;",
            "DROP TRIGGER IF EXISTS trg_per_flag_no_delete;",
            "DROP TRIGGER IF EXISTS trg_idn_user_no_delete;",
            "DROP TRIGGER IF EXISTS trg_idn_role_no_delete;",
            "DROP TRIGGER IF EXISTS trg_idn_permission_no_delete;",
            "DROP TRIGGER IF EXISTS trg_idn_user_role_no_delete;",
            "DROP TRIGGER IF EXISTS trg_inv_item_category_no_delete;",
            "DROP TRIGGER IF EXISTS trg_inv_item_type_no_delete;",
            "DROP TRIGGER IF EXISTS trg_inv_serialized_item_no_delete;",
            "DROP TRIGGER IF EXISTS trg_inv_item_identifier_no_delete;",
            "DROP TRIGGER IF EXISTS trg_inv_lot_no_delete;",
            "DROP TRIGGER IF EXISTS trg_inv_authorization_no_delete;",
            "DROP TRIGGER IF EXISTS trg_trx_accounting_period_no_delete;",
            "DROP TRIGGER IF EXISTS trg_trx_document_series_no_delete;",
            "DROP TRIGGER IF EXISTS trg_trx_document_no_delete;",
            "DROP TRIGGER IF EXISTS trg_asg_assignment_no_delete;",
            "DROP TRIGGER IF EXISTS trg_apr_rule_no_delete;",
            "DROP TRIGGER IF EXISTS trg_apr_rule_step_no_delete;",
            "DROP TRIGGER IF EXISTS trg_apr_request_no_delete;",
            "DROP TRIGGER IF EXISTS trg_apr_request_step_no_delete;",
            "DROP TRIGGER IF EXISTS trg_mnt_inspection_type_no_delete;",
            "DROP TRIGGER IF EXISTS trg_mnt_checklist_template_no_delete;",
            "DROP TRIGGER IF EXISTS trg_mnt_schedule_no_delete;",
            "DROP TRIGGER IF EXISTS trg_mnt_inspection_no_delete;",
            "DROP TRIGGER IF EXISTS trg_mnt_defect_no_delete;",
            "DROP TRIGGER IF EXISTS trg_mnt_case_no_delete;",
            "DROP TRIGGER IF EXISTS trg_rec_verification_no_delete;",
            "DROP TRIGGER IF EXISTS trg_rec_discrepancy_no_delete;",
            "DROP TRIGGER IF EXISTS trg_dmd_demand_no_delete;",
            "DROP TRIGGER IF EXISTS trg_trx_ledger_entry_no_update;",
            "DROP TRIGGER IF EXISTS trg_trx_ledger_entry_no_delete;",
            "DROP TRIGGER IF EXISTS trg_aud_entry_no_update;",
            "DROP TRIGGER IF EXISTS trg_aud_entry_no_delete;",
            "DROP TRIGGER IF EXISTS trg_aud_security_event_no_update;",
            "DROP TRIGGER IF EXISTS trg_aud_security_event_no_delete;",
            "DROP TRIGGER IF EXISTS trg_rpt_generated_report_no_update;",
            "DROP TRIGGER IF EXISTS trg_rpt_generated_report_no_delete;",
            "DROP TRIGGER IF EXISTS trg_rpt_generated_report_content_no_update;",
            "DROP TRIGGER IF EXISTS trg_rpt_generated_report_content_no_delete;",
            "DROP TRIGGER IF EXISTS trg_mnt_case_entry_no_update;",
            "DROP TRIGGER IF EXISTS trg_mnt_case_entry_no_delete;",
            "DROP TRIGGER IF EXISTS trg_rec_discrepancy_note_no_update;",
            "DROP TRIGGER IF EXISTS trg_rec_discrepancy_note_no_delete;",
            "DROP TRIGGER IF EXISTS trg_dmd_demand_event_no_update;",
            "DROP TRIGGER IF EXISTS trg_dmd_demand_event_no_delete;",
            "DROP TRIGGER IF EXISTS trg_trx_document_frozen;",
            "DROP TRIGGER IF EXISTS trg_apr_request_frozen;",
            "DROP TRIGGER IF EXISTS trg_apr_request_step_frozen;",
            "DROP TRIGGER IF EXISTS trg_mnt_inspection_frozen;",
            "DROP TRIGGER IF EXISTS trg_rec_verification_frozen;",
            "DROP TRIGGER IF EXISTS trg_rec_discrepancy_frozen;",
            "DROP TRIGGER IF EXISTS trg_mnt_checklist_template_frozen;",
            "DROP TRIGGER IF EXISTS trg_trx_line_draft_only_ins;",
            "DROP TRIGGER IF EXISTS trg_trx_line_draft_only_upd;",
            "DROP TRIGGER IF EXISTS trg_trx_line_draft_only_del;",
            "DROP TRIGGER IF EXISTS trg_trx_identifier_correction_draft_only_ins;",
            "DROP TRIGGER IF EXISTS trg_trx_identifier_correction_draft_only_upd;",
            "DROP TRIGGER IF EXISTS trg_trx_identifier_correction_draft_only_del;",
            "DROP TRIGGER IF EXISTS trg_mnt_checklist_item_draft_only_ins;",
            "DROP TRIGGER IF EXISTS trg_mnt_checklist_item_draft_only_upd;",
            "DROP TRIGGER IF EXISTS trg_mnt_checklist_item_draft_only_del;",
            "DROP TRIGGER IF EXISTS trg_mnt_inspection_item_draft_only_ins;",
            "DROP TRIGGER IF EXISTS trg_mnt_inspection_item_draft_only_upd;",
            "DROP TRIGGER IF EXISTS trg_mnt_inspection_item_draft_only_del;",
            "DROP TRIGGER IF EXISTS trg_mnt_inspection_response_draft_only_ins;",
            "DROP TRIGGER IF EXISTS trg_mnt_inspection_response_draft_only_upd;",
            "DROP TRIGGER IF EXISTS trg_mnt_inspection_response_draft_only_del;",
            "DROP TRIGGER IF EXISTS trg_rec_count_line_draft_only_ins;",
            "DROP TRIGGER IF EXISTS trg_rec_count_line_draft_only_upd;",
            "DROP TRIGGER IF EXISTS trg_rec_count_line_draft_only_del;",
            "DROP TRIGGER IF EXISTS trg_rec_verification_member_draft_only_ins;",
            "DROP TRIGGER IF EXISTS trg_rec_verification_member_draft_only_upd;",
            "DROP TRIGGER IF EXISTS trg_rec_verification_member_draft_only_del;",
        ];

        public static readonly (string Name, string Sql)[] Statements =
        [
            ("ux_inv_holding_facets",
            """
            CREATE UNIQUE INDEX ux_inv_holding_facets ON inv_holding (
                item_type_id, ifnull(lot_id, ''), owner_unit_id, store_id, presence_code,
                ifnull(custodian_appointment_id, ''), ifnull(custodian_person_id, ''),
                ifnull(assigned_person_id, ''), ifnull(assigned_team_id, ''))
            WHERE serialized_item_id IS NULL;
            """),
            ("ux_trx_identifier_correction_item",
            """
            CREATE UNIQUE INDEX ux_trx_identifier_correction_item ON trx_identifier_correction (
                document_id, serialized_item_id, ifnull(identifier_type_value_id, ''));
            """),
            ("ux_apr_rule_scope",
            """
            CREATE UNIQUE INDEX ux_apr_rule_scope ON apr_rule (action_code, ifnull(scope_unit_id, ''), effective_from);
            """),
            ("ux_rec_count_line_item",
            """
            CREATE UNIQUE INDEX ux_rec_count_line_item ON rec_count_line (
                verification_id, item_type_id, ifnull(serialized_item_id, ''), ifnull(lot_id, ''));
            """),
            ("trg_org_unit_level_rule_insert",
            """
            CREATE TRIGGER trg_org_unit_level_rule_insert BEFORE INSERT ON org_unit
            FOR EACH ROW WHEN NEW.parent_unit_id IS NOT NULL AND NOT EXISTS (
                SELECT 1 FROM org_unit p
                JOIN org_level_rule r ON r.parent_level_type_id = p.level_type_id AND r.child_level_type_id = NEW.level_type_id
                WHERE p.id = NEW.parent_unit_id)
            BEGIN
                SELECT RAISE(ABORT, 'org_unit: parent/child level combination is not allowed by org_level_rule');
            END;
            """),
            ("trg_org_unit_level_rule_update",
            """
            CREATE TRIGGER trg_org_unit_level_rule_update BEFORE UPDATE OF parent_unit_id, level_type_id ON org_unit
            FOR EACH ROW WHEN NEW.parent_unit_id IS NOT NULL AND NOT EXISTS (
                SELECT 1 FROM org_unit p
                JOIN org_level_rule r ON r.parent_level_type_id = p.level_type_id AND r.child_level_type_id = NEW.level_type_id
                WHERE p.id = NEW.parent_unit_id) OR EXISTS (
                SELECT 1 FROM org_unit c
                WHERE c.parent_unit_id = NEW.id AND NOT EXISTS (
                    SELECT 1 FROM org_level_rule r
                    WHERE r.parent_level_type_id = NEW.level_type_id AND r.child_level_type_id = c.level_type_id))
            BEGIN
                SELECT RAISE(ABORT, 'org_unit: parent/child level combination is not allowed by org_level_rule');
            END;
            """),
            ("trg_per_posting_single_open_insert",
            """
            CREATE TRIGGER trg_per_posting_single_open_insert BEFORE INSERT ON per_posting
            FOR EACH ROW WHEN NEW.posting_type_code = 'POSTED' AND NEW.to_date IS NULL AND EXISTS (
                SELECT 1 FROM per_posting o
                WHERE o.person_id = NEW.person_id AND o.posting_type_code = 'POSTED' AND o.to_date IS NULL AND o.id <> NEW.id)
            BEGIN
                SELECT RAISE(ABORT, 'per_posting: person already has an open POSTED posting');
            END;
            """),
            ("trg_per_posting_single_open_update",
            """
            CREATE TRIGGER trg_per_posting_single_open_update BEFORE UPDATE OF person_id, posting_type_code, to_date ON per_posting
            FOR EACH ROW WHEN NEW.posting_type_code = 'POSTED' AND NEW.to_date IS NULL AND EXISTS (
                SELECT 1 FROM per_posting o
                WHERE o.person_id = NEW.person_id AND o.posting_type_code = 'POSTED' AND o.to_date IS NULL AND o.id <> NEW.id)
            BEGIN
                SELECT RAISE(ABORT, 'per_posting: person already has an open POSTED posting');
            END;
            """),
            ("trg_per_appt_single_substantive_insert",
            """
            CREATE TRIGGER trg_per_appt_single_substantive_insert BEFORE INSERT ON per_appointment_holding
            FOR EACH ROW WHEN NEW.is_acting = 0 AND NEW.to_date IS NULL AND EXISTS (
                SELECT 1 FROM per_appointment_holding o
                WHERE o.appointment_id = NEW.appointment_id AND o.is_acting = 0 AND o.to_date IS NULL AND o.id <> NEW.id)
            BEGIN
                SELECT RAISE(ABORT, 'per_appointment_holding: appointment already has an open substantive holder');
            END;
            """),
            ("trg_per_appt_single_substantive_update",
            """
            CREATE TRIGGER trg_per_appt_single_substantive_update BEFORE UPDATE OF appointment_id, is_acting, to_date ON per_appointment_holding
            FOR EACH ROW WHEN NEW.is_acting = 0 AND NEW.to_date IS NULL AND EXISTS (
                SELECT 1 FROM per_appointment_holding o
                WHERE o.appointment_id = NEW.appointment_id AND o.is_acting = 0 AND o.to_date IS NULL AND o.id <> NEW.id)
            BEGIN
                SELECT RAISE(ABORT, 'per_appointment_holding: appointment already has an open substantive holder');
            END;
            """),
            ("trg_inv_serialized_item_type_insert",
            """
            CREATE TRIGGER trg_inv_serialized_item_type_insert BEFORE INSERT ON inv_serialized_item
            FOR EACH ROW WHEN (SELECT tracking_mode_code FROM inv_item_type WHERE id = NEW.item_type_id) IS NOT 'SERIALIZED'
            BEGIN
                SELECT RAISE(ABORT, 'inv_serialized_item: item type must be SERIALIZED');
            END;
            """),
            ("trg_inv_serialized_item_type_update",
            """
            CREATE TRIGGER trg_inv_serialized_item_type_update BEFORE UPDATE OF item_type_id ON inv_serialized_item
            FOR EACH ROW WHEN (SELECT tracking_mode_code FROM inv_item_type WHERE id = NEW.item_type_id) IS NOT 'SERIALIZED'
            BEGIN
                SELECT RAISE(ABORT, 'inv_serialized_item: item type must be SERIALIZED');
            END;
            """),
            ("trg_inv_lot_type_insert",
            """
            CREATE TRIGGER trg_inv_lot_type_insert BEFORE INSERT ON inv_lot
            FOR EACH ROW WHEN (SELECT is_lot_tracked FROM inv_item_type WHERE id = NEW.item_type_id) IS NOT 1
            BEGIN
                SELECT RAISE(ABORT, 'inv_lot: item type must be lot-tracked');
            END;
            """),
            ("trg_inv_lot_type_update",
            """
            CREATE TRIGGER trg_inv_lot_type_update BEFORE UPDATE OF item_type_id ON inv_lot
            FOR EACH ROW WHEN (SELECT is_lot_tracked FROM inv_item_type WHERE id = NEW.item_type_id) IS NOT 1
            BEGIN
                SELECT RAISE(ABORT, 'inv_lot: item type must be lot-tracked');
            END;
            """),
            ("trg_inv_authorization_no_overlap_insert",
            """
            CREATE TRIGGER trg_inv_authorization_no_overlap_insert BEFORE INSERT ON inv_authorization
            FOR EACH ROW WHEN EXISTS (
                SELECT 1 FROM inv_authorization o
                WHERE o.unit_id = NEW.unit_id AND o.item_type_id = NEW.item_type_id AND o.id <> NEW.id
                  AND o.effective_from <= ifnull(NEW.effective_to, '9999-12-31')
                  AND NEW.effective_from <= ifnull(o.effective_to, '9999-12-31'))
            BEGIN
                SELECT RAISE(ABORT, 'inv_authorization: period overlaps an existing authorization');
            END;
            """),
            ("trg_inv_authorization_no_overlap_update",
            """
            CREATE TRIGGER trg_inv_authorization_no_overlap_update BEFORE UPDATE OF unit_id, item_type_id, effective_from, effective_to ON inv_authorization
            FOR EACH ROW WHEN EXISTS (
                SELECT 1 FROM inv_authorization o
                WHERE o.unit_id = NEW.unit_id AND o.item_type_id = NEW.item_type_id AND o.id <> NEW.id
                  AND o.effective_from <= ifnull(NEW.effective_to, '9999-12-31')
                  AND NEW.effective_from <= ifnull(o.effective_to, '9999-12-31'))
            BEGIN
                SELECT RAISE(ABORT, 'inv_authorization: period overlaps an existing authorization');
            END;
            """),
            ("trg_trx_period_no_overlap_insert",
            """
            CREATE TRIGGER trg_trx_period_no_overlap_insert BEFORE INSERT ON trx_accounting_period
            FOR EACH ROW WHEN EXISTS (
                SELECT 1 FROM trx_accounting_period o
                WHERE o.unit_id = NEW.unit_id AND o.id <> NEW.id
                  AND o.start_date <= NEW.end_date AND NEW.start_date <= o.end_date)
            BEGIN
                SELECT RAISE(ABORT, 'trx_accounting_period: period overlaps an existing period of the unit');
            END;
            """),
            ("trg_trx_period_no_overlap_update",
            """
            CREATE TRIGGER trg_trx_period_no_overlap_update BEFORE UPDATE OF unit_id, start_date, end_date ON trx_accounting_period
            FOR EACH ROW WHEN EXISTS (
                SELECT 1 FROM trx_accounting_period o
                WHERE o.unit_id = NEW.unit_id AND o.id <> NEW.id
                  AND o.start_date <= NEW.end_date AND NEW.start_date <= o.end_date)
            BEGIN
                SELECT RAISE(ABORT, 'trx_accounting_period: period overlaps an existing period of the unit');
            END;
            """),
            ("trg_trx_identifier_correction_kind_insert",
            """
            CREATE TRIGGER trg_trx_identifier_correction_kind_insert BEFORE INSERT ON trx_identifier_correction
            FOR EACH ROW WHEN (SELECT document_kind_code FROM trx_document WHERE id = NEW.document_id) IS NOT 'IDENTIFIER_CORRECTION'
            BEGIN
                SELECT RAISE(ABORT, 'trx_identifier_correction: document must be an IDENTIFIER_CORRECTION');
            END;
            """),
            ("trg_trx_identifier_correction_kind_update",
            """
            CREATE TRIGGER trg_trx_identifier_correction_kind_update BEFORE UPDATE OF document_id ON trx_identifier_correction
            FOR EACH ROW WHEN (SELECT document_kind_code FROM trx_document WHERE id = NEW.document_id) IS NOT 'IDENTIFIER_CORRECTION'
            BEGIN
                SELECT RAISE(ABORT, 'trx_identifier_correction: document must be an IDENTIFIER_CORRECTION');
            END;
            """),
            ("trg_apr_step_not_maker",
            """
            CREATE TRIGGER trg_apr_step_not_maker BEFORE UPDATE OF decided_by_user_id ON apr_request_step
            FOR EACH ROW WHEN NEW.decided_by_user_id = (SELECT maker_user_id FROM apr_request WHERE id = NEW.request_id)
            BEGIN
                SELECT RAISE(ABORT, 'apr_request_step: the maker cannot decide their own request');
            END;
            """),
            ("trg_apr_step_distinct_approvers",
            """
            CREATE TRIGGER trg_apr_step_distinct_approvers BEFORE UPDATE OF decided_by_user_id ON apr_request_step
            FOR EACH ROW WHEN NEW.allow_prior_step_approver = 0 AND NEW.decided_by_user_id IS NOT NULL AND EXISTS (
                SELECT 1 FROM apr_request_step s
                WHERE s.request_id = NEW.request_id AND s.step_no < NEW.step_no AND s.decided_by_user_id = NEW.decided_by_user_id)
            BEGIN
                SELECT RAISE(ABORT, 'apr_request_step: the same user already decided an earlier step');
            END;
            """),
            ("trg_mnt_schedule_type_insert",
            """
            CREATE TRIGGER trg_mnt_schedule_type_insert BEFORE INSERT ON mnt_schedule
            FOR EACH ROW WHEN (SELECT is_event_based FROM mnt_inspection_type WHERE id = NEW.inspection_type_id) IS NOT 0
            BEGIN
                SELECT RAISE(ABORT, 'mnt_schedule: event-based inspection types cannot be scheduled');
            END;
            """),
            ("trg_mnt_schedule_type_update",
            """
            CREATE TRIGGER trg_mnt_schedule_type_update BEFORE UPDATE OF inspection_type_id ON mnt_schedule
            FOR EACH ROW WHEN (SELECT is_event_based FROM mnt_inspection_type WHERE id = NEW.inspection_type_id) IS NOT 0
            BEGIN
                SELECT RAISE(ABORT, 'mnt_schedule: event-based inspection types cannot be scheduled');
            END;
            """),
            ("trg_mnt_inspection_template_active",
            """
            CREATE TRIGGER trg_mnt_inspection_template_active BEFORE INSERT ON mnt_inspection
            FOR EACH ROW WHEN NEW.template_id IS NOT NULL AND (SELECT status_code FROM mnt_checklist_template WHERE id = NEW.template_id) IS NOT 'ACTIVE'
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection: checklist template must be ACTIVE');
            END;
            """),
            ("trg_dmd_line_editable_ins",
            """
            CREATE TRIGGER trg_dmd_line_editable_ins BEFORE INSERT ON dmd_demand_line
            FOR EACH ROW WHEN (SELECT status_code FROM dmd_demand WHERE id = NEW.demand_id) NOT IN ('DRAFT','RETURNED')
            BEGIN
                SELECT RAISE(ABORT, 'dmd_demand_line: lines can be changed only while the demand is a draft or returned for correction');
            END;
            """),
            ("trg_dmd_line_editable_upd",
            """
            CREATE TRIGGER trg_dmd_line_editable_upd BEFORE UPDATE ON dmd_demand_line
            FOR EACH ROW WHEN (SELECT status_code FROM dmd_demand WHERE id = OLD.demand_id) NOT IN ('DRAFT','RETURNED') OR (SELECT status_code FROM dmd_demand WHERE id = NEW.demand_id) NOT IN ('DRAFT','RETURNED')
            BEGIN
                SELECT RAISE(ABORT, 'dmd_demand_line: lines can be changed only while the demand is a draft or returned for correction');
            END;
            """),
            ("trg_dmd_line_editable_del",
            """
            CREATE TRIGGER trg_dmd_line_editable_del BEFORE DELETE ON dmd_demand_line
            FOR EACH ROW WHEN (SELECT status_code FROM dmd_demand WHERE id = OLD.demand_id) NOT IN ('DRAFT','RETURNED')
            BEGIN
                SELECT RAISE(ABORT, 'dmd_demand_line: lines can be changed only while the demand is a draft or returned for correction');
            END;
            """),
            ("trg_mnt_response_template_insert",
            """
            CREATE TRIGGER trg_mnt_response_template_insert BEFORE INSERT ON mnt_inspection_response
            FOR EACH ROW WHEN (SELECT template_id FROM mnt_checklist_item WHERE id = NEW.checklist_item_id) IS NOT (
                SELECT i.template_id FROM mnt_inspection_item ii JOIN mnt_inspection i ON i.id = ii.inspection_id
                WHERE ii.id = NEW.inspection_item_id)
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection_response: checklist item is not from the inspection''s template');
            END;
            """),
            ("trg_mnt_response_template_update",
            """
            CREATE TRIGGER trg_mnt_response_template_update BEFORE UPDATE OF inspection_item_id, checklist_item_id ON mnt_inspection_response
            FOR EACH ROW WHEN (SELECT template_id FROM mnt_checklist_item WHERE id = NEW.checklist_item_id) IS NOT (
                SELECT i.template_id FROM mnt_inspection_item ii JOIN mnt_inspection i ON i.id = ii.inspection_id
                WHERE ii.id = NEW.inspection_item_id)
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection_response: checklist item is not from the inspection''s template');
            END;
            """),
            ("trg_adm_setting_no_delete",
            """
            CREATE TRIGGER trg_adm_setting_no_delete BEFORE DELETE ON adm_setting
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'adm_setting: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_adm_term_no_delete",
            """
            CREATE TRIGGER trg_adm_term_no_delete BEFORE DELETE ON adm_term
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'adm_term: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_adm_lookup_list_no_delete",
            """
            CREATE TRIGGER trg_adm_lookup_list_no_delete BEFORE DELETE ON adm_lookup_list
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'adm_lookup_list: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_adm_lookup_value_no_delete",
            """
            CREATE TRIGGER trg_adm_lookup_value_no_delete BEFORE DELETE ON adm_lookup_value
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'adm_lookup_value: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_org_level_type_no_delete",
            """
            CREATE TRIGGER trg_org_level_type_no_delete BEFORE DELETE ON org_level_type
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'org_level_type: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_org_level_rule_no_delete",
            """
            CREATE TRIGGER trg_org_level_rule_no_delete BEFORE DELETE ON org_level_rule
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'org_level_rule: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_org_unit_no_delete",
            """
            CREATE TRIGGER trg_org_unit_no_delete BEFORE DELETE ON org_unit
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'org_unit: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_org_location_no_delete",
            """
            CREATE TRIGGER trg_org_location_no_delete BEFORE DELETE ON org_location
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'org_location: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_org_store_no_delete",
            """
            CREATE TRIGGER trg_org_store_no_delete BEFORE DELETE ON org_store
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'org_store: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_org_appointment_no_delete",
            """
            CREATE TRIGGER trg_org_appointment_no_delete BEFORE DELETE ON org_appointment
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'org_appointment: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_per_person_no_delete",
            """
            CREATE TRIGGER trg_per_person_no_delete BEFORE DELETE ON per_person
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'per_person: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_per_posting_no_delete",
            """
            CREATE TRIGGER trg_per_posting_no_delete BEFORE DELETE ON per_posting
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'per_posting: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_per_team_no_delete",
            """
            CREATE TRIGGER trg_per_team_no_delete BEFORE DELETE ON per_team
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'per_team: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_per_team_member_no_delete",
            """
            CREATE TRIGGER trg_per_team_member_no_delete BEFORE DELETE ON per_team_member
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'per_team_member: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_per_appointment_holding_no_delete",
            """
            CREATE TRIGGER trg_per_appointment_holding_no_delete BEFORE DELETE ON per_appointment_holding
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'per_appointment_holding: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_per_flag_no_delete",
            """
            CREATE TRIGGER trg_per_flag_no_delete BEFORE DELETE ON per_flag
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'per_flag: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_idn_user_no_delete",
            """
            CREATE TRIGGER trg_idn_user_no_delete BEFORE DELETE ON idn_user
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'idn_user: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_idn_role_no_delete",
            """
            CREATE TRIGGER trg_idn_role_no_delete BEFORE DELETE ON idn_role
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'idn_role: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_idn_permission_no_delete",
            """
            CREATE TRIGGER trg_idn_permission_no_delete BEFORE DELETE ON idn_permission
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'idn_permission: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_idn_user_role_no_delete",
            """
            CREATE TRIGGER trg_idn_user_role_no_delete BEFORE DELETE ON idn_user_role
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'idn_user_role: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_inv_item_category_no_delete",
            """
            CREATE TRIGGER trg_inv_item_category_no_delete BEFORE DELETE ON inv_item_category
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'inv_item_category: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_inv_item_type_no_delete",
            """
            CREATE TRIGGER trg_inv_item_type_no_delete BEFORE DELETE ON inv_item_type
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'inv_item_type: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_inv_serialized_item_no_delete",
            """
            CREATE TRIGGER trg_inv_serialized_item_no_delete BEFORE DELETE ON inv_serialized_item
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'inv_serialized_item: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_inv_item_identifier_no_delete",
            """
            CREATE TRIGGER trg_inv_item_identifier_no_delete BEFORE DELETE ON inv_item_identifier
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'inv_item_identifier: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_inv_lot_no_delete",
            """
            CREATE TRIGGER trg_inv_lot_no_delete BEFORE DELETE ON inv_lot
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'inv_lot: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_inv_authorization_no_delete",
            """
            CREATE TRIGGER trg_inv_authorization_no_delete BEFORE DELETE ON inv_authorization
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'inv_authorization: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_trx_accounting_period_no_delete",
            """
            CREATE TRIGGER trg_trx_accounting_period_no_delete BEFORE DELETE ON trx_accounting_period
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'trx_accounting_period: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_trx_document_series_no_delete",
            """
            CREATE TRIGGER trg_trx_document_series_no_delete BEFORE DELETE ON trx_document_series
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'trx_document_series: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_trx_document_no_delete",
            """
            CREATE TRIGGER trg_trx_document_no_delete BEFORE DELETE ON trx_document
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'trx_document: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_asg_assignment_no_delete",
            """
            CREATE TRIGGER trg_asg_assignment_no_delete BEFORE DELETE ON asg_assignment
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'asg_assignment: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_apr_rule_no_delete",
            """
            CREATE TRIGGER trg_apr_rule_no_delete BEFORE DELETE ON apr_rule
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'apr_rule: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_apr_rule_step_no_delete",
            """
            CREATE TRIGGER trg_apr_rule_step_no_delete BEFORE DELETE ON apr_rule_step
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'apr_rule_step: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_apr_request_no_delete",
            """
            CREATE TRIGGER trg_apr_request_no_delete BEFORE DELETE ON apr_request
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'apr_request: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_apr_request_step_no_delete",
            """
            CREATE TRIGGER trg_apr_request_step_no_delete BEFORE DELETE ON apr_request_step
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'apr_request_step: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_mnt_inspection_type_no_delete",
            """
            CREATE TRIGGER trg_mnt_inspection_type_no_delete BEFORE DELETE ON mnt_inspection_type
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection_type: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_mnt_checklist_template_no_delete",
            """
            CREATE TRIGGER trg_mnt_checklist_template_no_delete BEFORE DELETE ON mnt_checklist_template
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'mnt_checklist_template: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_mnt_schedule_no_delete",
            """
            CREATE TRIGGER trg_mnt_schedule_no_delete BEFORE DELETE ON mnt_schedule
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'mnt_schedule: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_mnt_inspection_no_delete",
            """
            CREATE TRIGGER trg_mnt_inspection_no_delete BEFORE DELETE ON mnt_inspection
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_mnt_defect_no_delete",
            """
            CREATE TRIGGER trg_mnt_defect_no_delete BEFORE DELETE ON mnt_defect
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'mnt_defect: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_mnt_case_no_delete",
            """
            CREATE TRIGGER trg_mnt_case_no_delete BEFORE DELETE ON mnt_case
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'mnt_case: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_rec_verification_no_delete",
            """
            CREATE TRIGGER trg_rec_verification_no_delete BEFORE DELETE ON rec_verification
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'rec_verification: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_rec_discrepancy_no_delete",
            """
            CREATE TRIGGER trg_rec_discrepancy_no_delete BEFORE DELETE ON rec_discrepancy
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'rec_discrepancy: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_dmd_demand_no_delete",
            """
            CREATE TRIGGER trg_dmd_demand_no_delete BEFORE DELETE ON dmd_demand
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'dmd_demand: record cannot be deleted; deactivate or cancel it instead');
            END;
            """),
            ("trg_trx_ledger_entry_no_update",
            """
            CREATE TRIGGER trg_trx_ledger_entry_no_update BEFORE UPDATE ON trx_ledger_entry
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'trx_ledger_entry: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_trx_ledger_entry_no_delete",
            """
            CREATE TRIGGER trg_trx_ledger_entry_no_delete BEFORE DELETE ON trx_ledger_entry
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'trx_ledger_entry: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_aud_entry_no_update",
            """
            CREATE TRIGGER trg_aud_entry_no_update BEFORE UPDATE ON aud_entry
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'aud_entry: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_aud_entry_no_delete",
            """
            CREATE TRIGGER trg_aud_entry_no_delete BEFORE DELETE ON aud_entry
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'aud_entry: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_aud_security_event_no_update",
            """
            CREATE TRIGGER trg_aud_security_event_no_update BEFORE UPDATE ON aud_security_event
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'aud_security_event: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_aud_security_event_no_delete",
            """
            CREATE TRIGGER trg_aud_security_event_no_delete BEFORE DELETE ON aud_security_event
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'aud_security_event: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_rpt_generated_report_no_update",
            """
            CREATE TRIGGER trg_rpt_generated_report_no_update BEFORE UPDATE ON rpt_generated_report
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'rpt_generated_report: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_rpt_generated_report_no_delete",
            """
            CREATE TRIGGER trg_rpt_generated_report_no_delete BEFORE DELETE ON rpt_generated_report
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'rpt_generated_report: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_rpt_generated_report_content_no_update",
            """
            CREATE TRIGGER trg_rpt_generated_report_content_no_update BEFORE UPDATE ON rpt_generated_report_content
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'rpt_generated_report_content: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_rpt_generated_report_content_no_delete",
            """
            CREATE TRIGGER trg_rpt_generated_report_content_no_delete BEFORE DELETE ON rpt_generated_report_content
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'rpt_generated_report_content: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_mnt_case_entry_no_update",
            """
            CREATE TRIGGER trg_mnt_case_entry_no_update BEFORE UPDATE ON mnt_case_entry
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'mnt_case_entry: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_mnt_case_entry_no_delete",
            """
            CREATE TRIGGER trg_mnt_case_entry_no_delete BEFORE DELETE ON mnt_case_entry
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'mnt_case_entry: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_rec_discrepancy_note_no_update",
            """
            CREATE TRIGGER trg_rec_discrepancy_note_no_update BEFORE UPDATE ON rec_discrepancy_note
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'rec_discrepancy_note: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_rec_discrepancy_note_no_delete",
            """
            CREATE TRIGGER trg_rec_discrepancy_note_no_delete BEFORE DELETE ON rec_discrepancy_note
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'rec_discrepancy_note: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_dmd_demand_event_no_update",
            """
            CREATE TRIGGER trg_dmd_demand_event_no_update BEFORE UPDATE ON dmd_demand_event
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'dmd_demand_event: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_dmd_demand_event_no_delete",
            """
            CREATE TRIGGER trg_dmd_demand_event_no_delete BEFORE DELETE ON dmd_demand_event
            FOR EACH ROW WHEN 1
            BEGIN
                SELECT RAISE(ABORT, 'dmd_demand_event: append-only record cannot be changed or deleted');
            END;
            """),
            ("trg_trx_document_frozen",
            """
            CREATE TRIGGER trg_trx_document_frozen BEFORE UPDATE ON trx_document
            FOR EACH ROW WHEN OLD.status_code IN ('POSTED','CANCELLED')
            BEGIN
                SELECT RAISE(ABORT, 'trx_document: record is final and cannot be changed');
            END;
            """),
            ("trg_apr_request_frozen",
            """
            CREATE TRIGGER trg_apr_request_frozen BEFORE UPDATE ON apr_request
            FOR EACH ROW WHEN OLD.status_code <> 'PENDING'
            BEGIN
                SELECT RAISE(ABORT, 'apr_request: record is final and cannot be changed');
            END;
            """),
            ("trg_apr_request_step_frozen",
            """
            CREATE TRIGGER trg_apr_request_step_frozen BEFORE UPDATE ON apr_request_step
            FOR EACH ROW WHEN OLD.decision_code IS NOT NULL
            BEGIN
                SELECT RAISE(ABORT, 'apr_request_step: record is final and cannot be changed');
            END;
            """),
            ("trg_mnt_inspection_frozen",
            """
            CREATE TRIGGER trg_mnt_inspection_frozen BEFORE UPDATE ON mnt_inspection
            FOR EACH ROW WHEN OLD.status_code IN ('APPROVED','CANCELLED')
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection: record is final and cannot be changed');
            END;
            """),
            ("trg_rec_verification_frozen",
            """
            CREATE TRIGGER trg_rec_verification_frozen BEFORE UPDATE ON rec_verification
            FOR EACH ROW WHEN OLD.status_code IN ('COMPLETED','CANCELLED')
            BEGIN
                SELECT RAISE(ABORT, 'rec_verification: record is final and cannot be changed');
            END;
            """),
            ("trg_rec_discrepancy_frozen",
            """
            CREATE TRIGGER trg_rec_discrepancy_frozen BEFORE UPDATE ON rec_discrepancy
            FOR EACH ROW WHEN OLD.status_code IN ('RESOLVED','CANCELLED')
            BEGIN
                SELECT RAISE(ABORT, 'rec_discrepancy: record is final and cannot be changed');
            END;
            """),
            ("trg_mnt_checklist_template_frozen",
            """
            CREATE TRIGGER trg_mnt_checklist_template_frozen BEFORE UPDATE ON mnt_checklist_template
            FOR EACH ROW WHEN OLD.status_code <> 'DRAFT' AND NOT (OLD.status_code = 'ACTIVE' AND NEW.status_code = 'RETIRED'
                AND NEW.template_code = OLD.template_code AND NEW.version_no = OLD.version_no
                AND NEW.inspection_type_id = OLD.inspection_type_id AND NEW.item_category_id IS OLD.item_category_id
                AND NEW.name = OLD.name AND NEW.effective_from IS OLD.effective_from)
            BEGIN
                SELECT RAISE(ABORT, 'mnt_checklist_template: record is final and cannot be changed');
            END;
            """),
            ("trg_trx_line_draft_only_ins",
            """
            CREATE TRIGGER trg_trx_line_draft_only_ins BEFORE INSERT ON trx_document_line
            FOR EACH ROW WHEN (SELECT status_code FROM trx_document WHERE id = NEW.document_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'trx_document_line: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_trx_line_draft_only_upd",
            """
            CREATE TRIGGER trg_trx_line_draft_only_upd BEFORE UPDATE ON trx_document_line
            FOR EACH ROW WHEN (SELECT status_code FROM trx_document WHERE id = OLD.document_id) IS NOT 'DRAFT' OR (SELECT status_code FROM trx_document WHERE id = NEW.document_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'trx_document_line: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_trx_line_draft_only_del",
            """
            CREATE TRIGGER trg_trx_line_draft_only_del BEFORE DELETE ON trx_document_line
            FOR EACH ROW WHEN (SELECT status_code FROM trx_document WHERE id = OLD.document_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'trx_document_line: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_trx_identifier_correction_draft_only_ins",
            """
            CREATE TRIGGER trg_trx_identifier_correction_draft_only_ins BEFORE INSERT ON trx_identifier_correction
            FOR EACH ROW WHEN (SELECT status_code FROM trx_document WHERE id = NEW.document_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'trx_identifier_correction: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_trx_identifier_correction_draft_only_upd",
            """
            CREATE TRIGGER trg_trx_identifier_correction_draft_only_upd BEFORE UPDATE ON trx_identifier_correction
            FOR EACH ROW WHEN (SELECT status_code FROM trx_document WHERE id = OLD.document_id) IS NOT 'DRAFT' OR (SELECT status_code FROM trx_document WHERE id = NEW.document_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'trx_identifier_correction: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_trx_identifier_correction_draft_only_del",
            """
            CREATE TRIGGER trg_trx_identifier_correction_draft_only_del BEFORE DELETE ON trx_identifier_correction
            FOR EACH ROW WHEN (SELECT status_code FROM trx_document WHERE id = OLD.document_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'trx_identifier_correction: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_mnt_checklist_item_draft_only_ins",
            """
            CREATE TRIGGER trg_mnt_checklist_item_draft_only_ins BEFORE INSERT ON mnt_checklist_item
            FOR EACH ROW WHEN (SELECT status_code FROM mnt_checklist_template WHERE id = NEW.template_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'mnt_checklist_item: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_mnt_checklist_item_draft_only_upd",
            """
            CREATE TRIGGER trg_mnt_checklist_item_draft_only_upd BEFORE UPDATE ON mnt_checklist_item
            FOR EACH ROW WHEN (SELECT status_code FROM mnt_checklist_template WHERE id = OLD.template_id) IS NOT 'DRAFT' OR (SELECT status_code FROM mnt_checklist_template WHERE id = NEW.template_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'mnt_checklist_item: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_mnt_checklist_item_draft_only_del",
            """
            CREATE TRIGGER trg_mnt_checklist_item_draft_only_del BEFORE DELETE ON mnt_checklist_item
            FOR EACH ROW WHEN (SELECT status_code FROM mnt_checklist_template WHERE id = OLD.template_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'mnt_checklist_item: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_mnt_inspection_item_draft_only_ins",
            """
            CREATE TRIGGER trg_mnt_inspection_item_draft_only_ins BEFORE INSERT ON mnt_inspection_item
            FOR EACH ROW WHEN (SELECT status_code FROM mnt_inspection WHERE id = NEW.inspection_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection_item: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_mnt_inspection_item_draft_only_upd",
            """
            CREATE TRIGGER trg_mnt_inspection_item_draft_only_upd BEFORE UPDATE ON mnt_inspection_item
            FOR EACH ROW WHEN (SELECT status_code FROM mnt_inspection WHERE id = OLD.inspection_id) IS NOT 'DRAFT' OR (SELECT status_code FROM mnt_inspection WHERE id = NEW.inspection_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection_item: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_mnt_inspection_item_draft_only_del",
            """
            CREATE TRIGGER trg_mnt_inspection_item_draft_only_del BEFORE DELETE ON mnt_inspection_item
            FOR EACH ROW WHEN (SELECT status_code FROM mnt_inspection WHERE id = OLD.inspection_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection_item: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_mnt_inspection_response_draft_only_ins",
            """
            CREATE TRIGGER trg_mnt_inspection_response_draft_only_ins BEFORE INSERT ON mnt_inspection_response
            FOR EACH ROW WHEN (SELECT i.status_code FROM mnt_inspection_item ii JOIN mnt_inspection i ON i.id = ii.inspection_id WHERE ii.id = NEW.inspection_item_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection_response: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_mnt_inspection_response_draft_only_upd",
            """
            CREATE TRIGGER trg_mnt_inspection_response_draft_only_upd BEFORE UPDATE ON mnt_inspection_response
            FOR EACH ROW WHEN (SELECT i.status_code FROM mnt_inspection_item ii JOIN mnt_inspection i ON i.id = ii.inspection_id WHERE ii.id = OLD.inspection_item_id) IS NOT 'DRAFT' OR (SELECT i.status_code FROM mnt_inspection_item ii JOIN mnt_inspection i ON i.id = ii.inspection_id WHERE ii.id = NEW.inspection_item_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection_response: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_mnt_inspection_response_draft_only_del",
            """
            CREATE TRIGGER trg_mnt_inspection_response_draft_only_del BEFORE DELETE ON mnt_inspection_response
            FOR EACH ROW WHEN (SELECT i.status_code FROM mnt_inspection_item ii JOIN mnt_inspection i ON i.id = ii.inspection_id WHERE ii.id = OLD.inspection_item_id) IS NOT 'DRAFT'
            BEGIN
                SELECT RAISE(ABORT, 'mnt_inspection_response: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_rec_count_line_draft_only_ins",
            """
            CREATE TRIGGER trg_rec_count_line_draft_only_ins BEFORE INSERT ON rec_count_line
            FOR EACH ROW WHEN (SELECT status_code FROM rec_verification WHERE id = NEW.verification_id) IS NOT 'OPEN'
            BEGIN
                SELECT RAISE(ABORT, 'rec_count_line: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_rec_count_line_draft_only_upd",
            """
            CREATE TRIGGER trg_rec_count_line_draft_only_upd BEFORE UPDATE ON rec_count_line
            FOR EACH ROW WHEN (SELECT status_code FROM rec_verification WHERE id = OLD.verification_id) IS NOT 'OPEN' OR (SELECT status_code FROM rec_verification WHERE id = NEW.verification_id) IS NOT 'OPEN'
            BEGIN
                SELECT RAISE(ABORT, 'rec_count_line: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_rec_count_line_draft_only_del",
            """
            CREATE TRIGGER trg_rec_count_line_draft_only_del BEFORE DELETE ON rec_count_line
            FOR EACH ROW WHEN (SELECT status_code FROM rec_verification WHERE id = OLD.verification_id) IS NOT 'OPEN'
            BEGIN
                SELECT RAISE(ABORT, 'rec_count_line: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_rec_verification_member_draft_only_ins",
            """
            CREATE TRIGGER trg_rec_verification_member_draft_only_ins BEFORE INSERT ON rec_verification_member
            FOR EACH ROW WHEN (SELECT status_code FROM rec_verification WHERE id = NEW.verification_id) IS NOT 'OPEN'
            BEGIN
                SELECT RAISE(ABORT, 'rec_verification_member: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_rec_verification_member_draft_only_upd",
            """
            CREATE TRIGGER trg_rec_verification_member_draft_only_upd BEFORE UPDATE ON rec_verification_member
            FOR EACH ROW WHEN (SELECT status_code FROM rec_verification WHERE id = OLD.verification_id) IS NOT 'OPEN' OR (SELECT status_code FROM rec_verification WHERE id = NEW.verification_id) IS NOT 'OPEN'
            BEGIN
                SELECT RAISE(ABORT, 'rec_verification_member: child rows can be changed only while the parent is a draft or open');
            END;
            """),
            ("trg_rec_verification_member_draft_only_del",
            """
            CREATE TRIGGER trg_rec_verification_member_draft_only_del BEFORE DELETE ON rec_verification_member
            FOR EACH ROW WHEN (SELECT status_code FROM rec_verification WHERE id = OLD.verification_id) IS NOT 'OPEN'
            BEGIN
                SELECT RAISE(ABORT, 'rec_verification_member: child rows can be changed only while the parent is a draft or open');
            END;
            """),
        ];

        /// <summary>
        /// Drops every trigger and expression index first: while SQLite renames a rebuilt table it re-checks
        /// the triggers of other tables that name it, and those would fail during the rebuild.
        /// </summary>
        public static void DropAll(MigrationBuilder migrationBuilder)
        {
            foreach (var drop in Drops)
            {
                migrationBuilder.Sql(drop);
            }
        }

        public static void Apply(MigrationBuilder migrationBuilder)
        {
            foreach (var (_, sql) in Statements)
            {
                migrationBuilder.Sql(sql);
            }
        }
    }
}