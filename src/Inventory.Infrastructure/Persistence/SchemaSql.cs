namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Schema objects EF Core cannot model: the trigger catalogue (DATABASE_DESIGN §6.2) and expression
/// indexes (§6.1, V-06). The initial migration applies every statement
/// with <c>migrationBuilder.Sql(...)</c>; tests apply them to their temporary databases so the
/// rules are verified now. A rebuilt table loses its triggers, so a migration touching one of
/// these tables must re-apply them (§10.4).
/// </summary>
public static class SchemaSql
{
    /// <summary>Error text raised by the triggers; stable so callers and tests can recognise it.</summary>
    public static class Messages
    {
        public const string UnitLevelRule = "org_unit: parent/child level combination is not allowed by org_level_rule";
        public const string PostingSingleOpen = "per_posting: person already has an open POSTED posting";
        public const string AppointmentSingleSubstantive = "per_appointment_holding: appointment already has an open substantive holder";
        public const string SerializedItemType = "inv_serialized_item: item type must be SERIALIZED";
        public const string LotItemType = "inv_lot: item type must be lot-tracked";
        public const string AuthorizationOverlap = "inv_authorization: period overlaps an existing authorization";
        public const string NoDelete = "record cannot be deleted; deactivate or cancel it instead";
        public const string AppendOnly = "append-only record cannot be changed or deleted";
        public const string Frozen = "record is final and cannot be changed";
        public const string DraftOnly = "child rows can be changed only while the parent is a draft or open";
        public const string StepNotMaker = "apr_request_step: the maker cannot decide their own request";
        public const string StepDistinctApprovers = "apr_request_step: the same user already decided an earlier step";
        public const string PeriodOverlap = "trx_accounting_period: period overlaps an existing period of the unit";
        public const string IdentifierCorrectionKind = "trx_identifier_correction: document must be an IDENTIFIER_CORRECTION";
        public const string ScheduleEventBased = "mnt_schedule: event-based inspection types cannot be scheduled";
        public const string InspectionTemplateActive = "mnt_inspection: checklist template must be ACTIVE";
        public const string ResponseTemplate = "mnt_inspection_response: checklist item is not from the inspection's template";
        public const string RepairFlowCaseItem = "mnt_repair_flow: case belongs to a different item";
        public const string CaseItemLocked = "mnt_case: item cannot change while a repair flow references the case";
        public const string AssetIdImmutable = "inv_serialized_item: the Asset ID is permanent and cannot be changed";
        public const string DemandLineEditable = "dmd_demand_line: lines can be changed only while the demand is a draft or returned for correction";
    }

    /// <summary>Master and document tables: rows are deactivated or cancelled, never deleted (§6.2, §7.1).</summary>
    public static IReadOnlyList<string> NoDeleteTables { get; } =
    [
        "adm_setting", "adm_term", "adm_lookup_list", "adm_lookup_value",
        "org_level_type", "org_level_rule", "org_unit", "org_location", "org_store", "org_appointment",
        "per_person", "per_posting", "per_team", "per_team_member", "per_appointment_holding", "per_flag",
        "idn_user", "idn_role", "idn_permission", "idn_user_role",
        "inv_item_category", "inv_item_type", "inv_serialized_item", "inv_item_identifier", "inv_lot", "inv_authorization",
        "trx_accounting_period", "trx_document_series", "trx_document",
        "asg_assignment",
        "apr_rule", "apr_rule_step", "apr_request", "apr_request_step",
        "mnt_inspection_type", "mnt_checklist_template", "mnt_schedule", "mnt_inspection", "mnt_defect", "mnt_case",
        "mnt_repair_flow", "mnt_repair_demand", "mnt_repair_dispatch", "mnt_repair_review",
        "rec_verification", "rec_discrepancy",
        "rcp_expected_receipt", "rcp_expected_receipt_line", "rcp_board_setting", "rcp_board_setting_member", "rcp_receipt_board_member", "rcp_receipt_check", "rcp_receipt_discrepancy",
        "rcp_check_definition", "rcp_receipt_check_def", "rcp_check_decision", "rcp_expected_line_serial", "rcp_receipt_attachment",
        "dmd_demand", "dmd_permanent_issue", "dmd_issue_reservation", "dmd_issue_order", "dmd_issue_handover", "dmd_delegation",
        "ver_schedule", "ver_occurrence", "ver_response", "ver_observation", "ver_exception", "ver_authority",
        "amm_account", "amm_requirement", "amm_document_ref", "amm_reconciliation",
    ];

    /// <summary>Insert-only tables: no UPDATE and no DELETE ever (§6.2).</summary>
    public static IReadOnlyList<string> AppendOnlyTables { get; } =
        ["trx_ledger_entry", "aud_entry", "aud_security_event", "rpt_generated_report", "rpt_generated_report_content", "mnt_case_entry", "mnt_repair_stage_history", "mnt_repair_assessment", "mnt_repair_acceptance", "rec_discrepancy_note", "dmd_demand_event", "dmd_external_stage", "dmd_issue_event", "trx_document_acknowledgement", "rec_private_arm_movement", "rcp_check_decision_history", "amm_acknowledgement", "amm_approval", "amm_entry", "amm_event", "amm_independent_check", "ver_event"];

    // Final states after which a row is frozen (§7.1): table → SQL condition on OLD.
    private static readonly (string Table, string FrozenWhen)[] FrozenTables =
    [
        ("trx_document", "OLD.status_code IN ('POSTED','CANCELLED')"),
        ("apr_request", "OLD.status_code <> 'PENDING'"),
        ("apr_request_step", "OLD.decision_code IS NOT NULL"),
        ("mnt_inspection", "OLD.status_code IN ('APPROVED','CANCELLED')"),
        ("rec_verification", "OLD.status_code IN ('COMPLETED','CANCELLED')"),
        ("rec_discrepancy", "OLD.status_code IN ('RESOLVED','CANCELLED')"),
        (
            "mnt_checklist_template",
            """
            OLD.status_code <> 'DRAFT' AND NOT (OLD.status_code = 'ACTIVE' AND NEW.status_code = 'RETIRED'
                AND NEW.template_code = OLD.template_code AND NEW.version_no = OLD.version_no
                AND NEW.inspection_type_id = OLD.inspection_type_id AND NEW.item_category_id IS OLD.item_category_id
                AND NEW.name = OLD.name AND NEW.effective_from IS OLD.effective_from)
            """
        ),
    ];

    // Child tables editable only while the parent is in its editable state: table, short name,
    // parent-state expression (with {0} = NEW/OLD) and the editable state.
    private static readonly (string Table, string Name, string ParentState, string Editable)[] DraftChildren =
    [
        ("trx_document_line", "trx_line", "(SELECT status_code FROM trx_document WHERE id = {0}.document_id)", "DRAFT"),
        ("trx_identifier_correction", "trx_identifier_correction", "(SELECT status_code FROM trx_document WHERE id = {0}.document_id)", "DRAFT"),
        ("mnt_checklist_item", "mnt_checklist_item", "(SELECT status_code FROM mnt_checklist_template WHERE id = {0}.template_id)", "DRAFT"),
        ("mnt_inspection_item", "mnt_inspection_item", "(SELECT status_code FROM mnt_inspection WHERE id = {0}.inspection_id)", "DRAFT"),
        (
            "mnt_inspection_response",
            "mnt_inspection_response",
            "(SELECT i.status_code FROM mnt_inspection_item ii JOIN mnt_inspection i ON i.id = ii.inspection_id WHERE ii.id = {0}.inspection_item_id)",
            "DRAFT"
        ),
        ("rec_count_line", "rec_count_line", "(SELECT status_code FROM rec_verification WHERE id = {0}.verification_id)", "OPEN"),
        ("rec_verification_member", "rec_verification_member", "(SELECT status_code FROM rec_verification WHERE id = {0}.verification_id)", "OPEN"),
    ];

    // A unit with a parent must have a level combination listed in org_level_rule. On update the
    // unit's children are re-checked too, because changing a unit's level changes their combination.
    private const string UnitLevelRuleViolation = """
        NEW.parent_unit_id IS NOT NULL AND NOT EXISTS (
            SELECT 1 FROM org_unit p
            JOIN org_level_rule r ON r.parent_level_type_id = p.level_type_id AND r.child_level_type_id = NEW.level_type_id
            WHERE p.id = NEW.parent_unit_id)
        """;

    private const string OpenPostedPostingExists = """
        NEW.posting_type_code = 'POSTED' AND NEW.to_date IS NULL AND EXISTS (
            SELECT 1 FROM per_posting o
            WHERE o.person_id = NEW.person_id AND o.posting_type_code = 'POSTED' AND o.to_date IS NULL AND o.id <> NEW.id)
        """;

    private const string OpenSubstantiveHolderExists = """
        NEW.is_acting = 0 AND NEW.to_date IS NULL AND EXISTS (
            SELECT 1 FROM per_appointment_holding o
            WHERE o.appointment_id = NEW.appointment_id AND o.is_acting = 0 AND o.to_date IS NULL AND o.id <> NEW.id)
        """;

    private const string AuthorizationOverlaps = """
        EXISTS (
            SELECT 1 FROM inv_authorization o
            WHERE o.unit_id = NEW.unit_id AND o.item_type_id = NEW.item_type_id AND o.id <> NEW.id
              AND o.effective_from <= ifnull(NEW.effective_to, '9999-12-31')
              AND NEW.effective_from <= ifnull(o.effective_to, '9999-12-31'))
        """;

    private const string PeriodOverlaps = """
        EXISTS (
            SELECT 1 FROM trx_accounting_period o
            WHERE o.unit_id = NEW.unit_id AND o.id <> NEW.id
              AND o.start_date <= NEW.end_date AND NEW.start_date <= o.end_date)
        """;

    private const string ResponseOutsideTemplate = """
        (SELECT template_id FROM mnt_checklist_item WHERE id = NEW.checklist_item_id) IS NOT (
            SELECT i.template_id FROM mnt_inspection_item ii JOIN mnt_inspection i ON i.id = ii.inspection_id
            WHERE ii.id = NEW.inspection_item_id)
        """;

    private static string DemandNotEditable(string row) =>
        $"(SELECT status_code FROM dmd_demand WHERE id = {row}.demand_id) NOT IN ('DRAFT','RETURNED')";

    private const string StepDecidedByEarlierApprover = """
        NEW.allow_prior_step_approver = 0 AND NEW.decided_by_user_id IS NOT NULL AND EXISTS (
            SELECT 1 FROM apr_request_step s
            WHERE s.request_id = NEW.request_id AND s.step_no < NEW.step_no AND s.decided_by_user_id = NEW.decided_by_user_id)
        """;

    /// <summary>Trigger names and their <c>CREATE TRIGGER</c> statements.</summary>
    public static IReadOnlyList<(string Name, string Sql)> Triggers => LazyTriggers.Value;

    // Built on first use, after every static table above has been initialized.
    private static readonly Lazy<List<(string Name, string Sql)>> LazyTriggers = new(BuildTriggers);

    private static List<(string Name, string Sql)> BuildTriggers()
    {
        List<(string Name, string Sql)> triggers = [.. RuleTriggers];
        triggers.AddRange(NoDeleteTables.Select(t => Trigger($"trg_{t}_no_delete", $"BEFORE DELETE ON {t}", "1", $"{t}: {Messages.NoDelete}")));
        foreach (var t in AppendOnlyTables)
        {
            triggers.Add(Trigger($"trg_{t}_no_update", $"BEFORE UPDATE ON {t}", "1", $"{t}: {Messages.AppendOnly}"));
            triggers.Add(Trigger($"trg_{t}_no_delete", $"BEFORE DELETE ON {t}", "1", $"{t}: {Messages.AppendOnly}"));
        }

        triggers.AddRange(FrozenTables.Select(f => Trigger($"trg_{f.Table}_frozen", $"BEFORE UPDATE ON {f.Table}", f.FrozenWhen, $"{f.Table}: {Messages.Frozen}")));
        foreach (var (table, name, parentState, editable) in DraftChildren)
        {
            string NotEditable(string row) => $"{string.Format(System.Globalization.CultureInfo.InvariantCulture, parentState, row)} IS NOT '{editable}'";
            var message = $"{table}: {Messages.DraftOnly}";
            triggers.Add(Trigger($"trg_{name}_draft_only_ins", $"BEFORE INSERT ON {table}", NotEditable("NEW"), message));
            triggers.Add(Trigger($"trg_{name}_draft_only_upd", $"BEFORE UPDATE ON {table}", $"{NotEditable("OLD")} OR {NotEditable("NEW")}", message));
            triggers.Add(Trigger($"trg_{name}_draft_only_del", $"BEFORE DELETE ON {table}", NotEditable("OLD"), message));
        }

        return triggers;
    }

    // A repair flow that names a case must name the same item as the case (new-table side only).
    private const string RepairFlowCaseMismatch = """
        NEW.case_id IS NOT NULL AND (SELECT serialized_item_id FROM mnt_case WHERE id = NEW.case_id) IS NOT NEW.serialized_item_id
        """;

    // W4 Phase 2 (C-1): reverse side of the case/item rule above. Refuses a change of a case's item while a repair flow references the case.
    private const string CaseItemChangedWhileFlowExists = """
        NEW.serialized_item_id IS NOT OLD.serialized_item_id AND EXISTS (SELECT 1 FROM mnt_repair_flow WHERE case_id = OLD.id)
        """;

    private static readonly (string Name, string Sql)[] RuleTriggers =
    [
        Trigger("trg_mnt_case_item_locked", "BEFORE UPDATE OF serialized_item_id ON mnt_case", CaseItemChangedWhileFlowExists, Messages.CaseItemLocked),
        Trigger("trg_mnt_repair_flow_case_item_ins", "BEFORE INSERT ON mnt_repair_flow", RepairFlowCaseMismatch, Messages.RepairFlowCaseItem),
        Trigger("trg_mnt_repair_flow_case_item_upd", "BEFORE UPDATE OF case_id, serialized_item_id ON mnt_repair_flow", RepairFlowCaseMismatch, Messages.RepairFlowCaseItem),
        Trigger("trg_org_unit_level_rule_insert", "BEFORE INSERT ON org_unit", UnitLevelRuleViolation, Messages.UnitLevelRule),
        Trigger(
            "trg_org_unit_level_rule_update",
            "BEFORE UPDATE OF parent_unit_id, level_type_id ON org_unit",
            UnitLevelRuleViolation + """
                 OR EXISTS (
                    SELECT 1 FROM org_unit c
                    WHERE c.parent_unit_id = NEW.id AND NOT EXISTS (
                        SELECT 1 FROM org_level_rule r
                        WHERE r.parent_level_type_id = NEW.level_type_id AND r.child_level_type_id = c.level_type_id))
                """,
            Messages.UnitLevelRule),
        Trigger("trg_per_posting_single_open_insert", "BEFORE INSERT ON per_posting", OpenPostedPostingExists, Messages.PostingSingleOpen),
        Trigger(
            "trg_per_posting_single_open_update",
            "BEFORE UPDATE OF person_id, posting_type_code, to_date ON per_posting",
            OpenPostedPostingExists,
            Messages.PostingSingleOpen),
        Trigger(
            "trg_per_appt_single_substantive_insert",
            "BEFORE INSERT ON per_appointment_holding",
            OpenSubstantiveHolderExists,
            Messages.AppointmentSingleSubstantive),
        Trigger(
            "trg_per_appt_single_substantive_update",
            "BEFORE UPDATE OF appointment_id, is_acting, to_date ON per_appointment_holding",
            OpenSubstantiveHolderExists,
            Messages.AppointmentSingleSubstantive),
        Trigger(
            "trg_inv_serialized_item_type_insert",
            "BEFORE INSERT ON inv_serialized_item",
            "(SELECT tracking_mode_code FROM inv_item_type WHERE id = NEW.item_type_id) IS NOT 'SERIALIZED'",
            Messages.SerializedItemType),
        Trigger(
            "trg_inv_serialized_item_type_update",
            "BEFORE UPDATE OF item_type_id ON inv_serialized_item",
            "(SELECT tracking_mode_code FROM inv_item_type WHERE id = NEW.item_type_id) IS NOT 'SERIALIZED'",
            Messages.SerializedItemType),
        Trigger(
            "trg_inv_serialized_item_asset_id_immutable",
            "BEFORE UPDATE OF asset_id ON inv_serialized_item",
            "OLD.asset_id IS NOT NULL AND NEW.asset_id IS NOT OLD.asset_id",
            Messages.AssetIdImmutable),
        Trigger(
            "trg_inv_lot_type_insert",
            "BEFORE INSERT ON inv_lot",
            "(SELECT is_lot_tracked FROM inv_item_type WHERE id = NEW.item_type_id) IS NOT 1",
            Messages.LotItemType),
        Trigger(
            "trg_inv_lot_type_update",
            "BEFORE UPDATE OF item_type_id ON inv_lot",
            "(SELECT is_lot_tracked FROM inv_item_type WHERE id = NEW.item_type_id) IS NOT 1",
            Messages.LotItemType),
        Trigger("trg_inv_authorization_no_overlap_insert", "BEFORE INSERT ON inv_authorization", AuthorizationOverlaps, Messages.AuthorizationOverlap),
        Trigger(
            "trg_inv_authorization_no_overlap_update",
            "BEFORE UPDATE OF unit_id, item_type_id, effective_from, effective_to ON inv_authorization",
            AuthorizationOverlaps,
            Messages.AuthorizationOverlap),
        Trigger("trg_trx_period_no_overlap_insert", "BEFORE INSERT ON trx_accounting_period", PeriodOverlaps, Messages.PeriodOverlap),
        Trigger(
            "trg_trx_period_no_overlap_update",
            "BEFORE UPDATE OF unit_id, start_date, end_date ON trx_accounting_period",
            PeriodOverlaps,
            Messages.PeriodOverlap),
        Trigger(
            "trg_trx_identifier_correction_kind_insert",
            "BEFORE INSERT ON trx_identifier_correction",
            "(SELECT document_kind_code FROM trx_document WHERE id = NEW.document_id) IS NOT 'IDENTIFIER_CORRECTION'",
            Messages.IdentifierCorrectionKind),
        Trigger(
            "trg_trx_identifier_correction_kind_update",
            "BEFORE UPDATE OF document_id ON trx_identifier_correction",
            "(SELECT document_kind_code FROM trx_document WHERE id = NEW.document_id) IS NOT 'IDENTIFIER_CORRECTION'",
            Messages.IdentifierCorrectionKind),
        Trigger(
            "trg_apr_step_not_maker",
            "BEFORE UPDATE OF decided_by_user_id ON apr_request_step",
            "NEW.decided_by_user_id = (SELECT maker_user_id FROM apr_request WHERE id = NEW.request_id)",
            Messages.StepNotMaker),
        Trigger(
            "trg_apr_step_distinct_approvers",
            "BEFORE UPDATE OF decided_by_user_id ON apr_request_step",
            StepDecidedByEarlierApprover,
            Messages.StepDistinctApprovers),
        Trigger(
            "trg_mnt_schedule_type_insert",
            "BEFORE INSERT ON mnt_schedule",
            "(SELECT is_event_based FROM mnt_inspection_type WHERE id = NEW.inspection_type_id) IS NOT 0",
            Messages.ScheduleEventBased),
        Trigger(
            "trg_mnt_schedule_type_update",
            "BEFORE UPDATE OF inspection_type_id ON mnt_schedule",
            "(SELECT is_event_based FROM mnt_inspection_type WHERE id = NEW.inspection_type_id) IS NOT 0",
            Messages.ScheduleEventBased),
        Trigger(
            "trg_mnt_inspection_template_active",
            "BEFORE INSERT ON mnt_inspection",
            "NEW.template_id IS NOT NULL AND (SELECT status_code FROM mnt_checklist_template WHERE id = NEW.template_id) IS NOT 'ACTIVE'",
            Messages.InspectionTemplateActive),
        Trigger("trg_dmd_line_editable_ins", "BEFORE INSERT ON dmd_demand_line", DemandNotEditable("NEW"), Messages.DemandLineEditable),
        Trigger("trg_dmd_line_editable_upd", "BEFORE UPDATE ON dmd_demand_line", $"{DemandNotEditable("OLD")} OR {DemandNotEditable("NEW")}", Messages.DemandLineEditable),
        Trigger("trg_dmd_line_editable_del", "BEFORE DELETE ON dmd_demand_line", DemandNotEditable("OLD"), Messages.DemandLineEditable),
        Trigger("trg_mnt_response_template_insert", "BEFORE INSERT ON mnt_inspection_response", ResponseOutsideTemplate, Messages.ResponseTemplate),
        Trigger(
            "trg_mnt_response_template_update",
            "BEFORE UPDATE OF inspection_item_id, checklist_item_id ON mnt_inspection_response",
            ResponseOutsideTemplate,
            Messages.ResponseTemplate),
    ];

    /// <summary>Expression indexes and their <c>CREATE INDEX</c> statements.</summary>
    public static IReadOnlyList<(string Name, string Sql)> Indexes { get; } =
    [
        (
            "ux_inv_holding_facets",
            """
            CREATE UNIQUE INDEX ux_inv_holding_facets ON inv_holding (
                item_type_id, ifnull(lot_id, ''), owner_unit_id, store_id, presence_code,
                ifnull(custodian_appointment_id, ''), ifnull(custodian_person_id, ''),
                ifnull(assigned_person_id, ''), ifnull(assigned_team_id, ''))
            WHERE serialized_item_id IS NULL;
            """
        ),
        (
            "ux_trx_identifier_correction_item",
            """
            CREATE UNIQUE INDEX ux_trx_identifier_correction_item ON trx_identifier_correction (
                document_id, serialized_item_id, ifnull(identifier_type_value_id, ''));
            """
        ),
        (
            "ux_apr_rule_scope",
            """
            CREATE UNIQUE INDEX ux_apr_rule_scope ON apr_rule (action_code, ifnull(scope_unit_id, ''), effective_from);
            """
        ),
        (
            "ux_rec_count_line_item",
            """
            CREATE UNIQUE INDEX ux_rec_count_line_item ON rec_count_line (
                verification_id, item_type_id, ifnull(serialized_item_id, ''), ifnull(lot_id, ''));
            """
        ),
    ];

    /// <summary>Every statement, in the order a migration applies them.</summary>
    public static IEnumerable<string> AllStatements => Indexes.Concat(Triggers).Select(s => s.Sql);

    private static (string Name, string Sql) Trigger(string name, string timing, string violation, string message) =>
        (name, $"""
            CREATE TRIGGER {name} {timing}
            FOR EACH ROW WHEN {violation}
            BEGIN
                SELECT RAISE(ABORT, '{message.Replace("'", "''", StringComparison.Ordinal)}');
            END;
            """);
}
