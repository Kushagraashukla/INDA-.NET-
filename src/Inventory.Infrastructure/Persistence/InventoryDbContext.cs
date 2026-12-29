using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Receipts;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Reporting;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context for the single SQLite database (ADR-04). Entity mappings live
/// in <c>Persistence/Configurations/&lt;Module&gt;</c> as <see cref="IEntityTypeConfiguration{TEntity}"/>
/// classes and are picked up automatically.
/// </summary>
public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    /// <summary>Name of the concurrency-token property shared by all mutable tables (DATABASE_DESIGN §2).</summary>
    internal const string RowVersionProperty = "RowVersion";

    // Administration (T01–T04)
    public DbSet<Setting> Settings => Set<Setting>();

    public DbSet<Term> Terms => Set<Term>();

    public DbSet<LookupList> LookupLists => Set<LookupList>();

    public DbSet<LookupValue> LookupValues => Set<LookupValue>();

    // Organization (T05–T10)
    public DbSet<LevelType> LevelTypes => Set<LevelType>();

    public DbSet<LevelRule> LevelRules => Set<LevelRule>();

    public DbSet<Unit> Units => Set<Unit>();

    public DbSet<Location> Locations => Set<Location>();

    public DbSet<Store> Stores => Set<Store>();

    public DbSet<Appointment> Appointments => Set<Appointment>();

    // Personnel (T11–T16)
    public DbSet<Person> Persons => Set<Person>();

    public DbSet<Posting> Postings => Set<Posting>();

    public DbSet<Team> Teams => Set<Team>();

    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();

    public DbSet<AppointmentHolding> AppointmentHoldings => Set<AppointmentHolding>();

    public DbSet<PersonnelFlag> PersonnelFlags => Set<PersonnelFlag>();

    // Identity (T17–T23)
    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationRecipient> NotificationRecipients => Set<NotificationRecipient>();

    // Inventory (T24–T30)
    public DbSet<ItemCategory> ItemCategories => Set<ItemCategory>();

    public DbSet<ItemType> ItemTypes => Set<ItemType>();

    public DbSet<SerializedItem> SerializedItems => Set<SerializedItem>();

    public DbSet<ItemIdentifier> ItemIdentifiers => Set<ItemIdentifier>();

    public DbSet<Lot> Lots => Set<Lot>();

    public DbSet<ItemAuthorization> ItemAuthorizations => Set<ItemAuthorization>();

    public DbSet<Holding> Holdings => Set<Holding>();

    // Transactions (T31–T36)
    public DbSet<AccountingPeriod> AccountingPeriods => Set<AccountingPeriod>();

    public DbSet<DocumentSeries> DocumentSeries => Set<DocumentSeries>();

    public DbSet<TransactionDocument> Documents => Set<TransactionDocument>();

    public DbSet<DocumentLine> DocumentLines => Set<DocumentLine>();

    public DbSet<IdentifierCorrection> IdentifierCorrections => Set<IdentifierCorrection>();

    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();

    // Assignments (T37)
    public DbSet<Assignment> Assignments => Set<Assignment>();

    // Approvals (T38–T41)
    public DbSet<ApprovalRule> ApprovalRules => Set<ApprovalRule>();

    public DbSet<ApprovalRuleStep> ApprovalRuleSteps => Set<ApprovalRuleStep>();

    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();

    public DbSet<ApprovalRequestStep> ApprovalRequestSteps => Set<ApprovalRequestStep>();

    // Maintenance (T42–T51)
    public DbSet<InspectionType> InspectionTypes => Set<InspectionType>();

    public DbSet<ChecklistTemplate> ChecklistTemplates => Set<ChecklistTemplate>();

    public DbSet<ChecklistItem> ChecklistItems => Set<ChecklistItem>();

    public DbSet<InspectionSchedule> InspectionSchedules => Set<InspectionSchedule>();

    public DbSet<Inspection> Inspections => Set<Inspection>();

    public DbSet<InspectionItem> InspectionItems => Set<InspectionItem>();

    public DbSet<InspectionResponse> InspectionResponses => Set<InspectionResponse>();

    public DbSet<Defect> Defects => Set<Defect>();

    public DbSet<MaintenanceCase> MaintenanceCases => Set<MaintenanceCase>();
    public DbSet<Condemnation> Condemnations => Set<Condemnation>();
    public DbSet<TrainingFiring> TrainingFirings => Set<TrainingFiring>();

    public DbSet<CaseEntry> CaseEntries => Set<CaseEntry>();
    public DbSet<RepairFlow> RepairFlows => Set<RepairFlow>();
    public DbSet<RepairFlowDefect> RepairFlowDefects => Set<RepairFlowDefect>();
    public DbSet<RepairStageHistory> RepairStageHistories => Set<RepairStageHistory>();
    public DbSet<RepairAssessment> RepairAssessments => Set<RepairAssessment>();
    public DbSet<RepairReview> RepairReviews => Set<RepairReview>();
    public DbSet<RepairDemand> RepairDemands => Set<RepairDemand>();
    public DbSet<RepairDispatch> RepairDispatches => Set<RepairDispatch>();
    public DbSet<RepairAcceptance> RepairAcceptances => Set<RepairAcceptance>();

    // Reconciliation (T52–T56)
    public DbSet<Verification> Verifications => Set<Verification>();

    public DbSet<VerificationMember> VerificationMembers => Set<VerificationMember>();

    public DbSet<CountLine> CountLines => Set<CountLine>();

    public DbSet<Discrepancy> Discrepancies => Set<Discrepancy>();
    public DbSet<LossReport> LossReports => Set<LossReport>();

    public DbSet<ReviewAction> ReviewActions => Set<ReviewAction>();

    public DbSet<Board> Boards => Set<Board>();

    public DbSet<ExpectedReceipt> ExpectedReceipts => Set<ExpectedReceipt>();

    public DbSet<ExpectedReceiptLine> ExpectedReceiptLines => Set<ExpectedReceiptLine>();

    public DbSet<WeaponRegistration> WeaponRegistrations => Set<WeaponRegistration>();

    public DbSet<WeaponRegistrationLine> WeaponRegistrationLines => Set<WeaponRegistrationLine>();

    public DbSet<WeaponRegistrationEvent> WeaponRegistrationEvents => Set<WeaponRegistrationEvent>();

    public DbSet<BoardSetting> BoardSettings => Set<BoardSetting>();

    public DbSet<BoardSettingMember> BoardSettingMembers => Set<BoardSettingMember>();

    public DbSet<ReceiptBoardMember> ReceiptBoardMembers => Set<ReceiptBoardMember>();

    public DbSet<ReceiptCheck> ReceiptChecks => Set<ReceiptCheck>();

    public DbSet<ReceiptDiscrepancy> ReceiptDiscrepancies => Set<ReceiptDiscrepancy>();

    public DbSet<CheckDefinition> CheckDefinitions => Set<CheckDefinition>();

    public DbSet<ReceiptCheckDef> ReceiptCheckDefs => Set<ReceiptCheckDef>();

    public DbSet<CheckDecision> CheckDecisions => Set<CheckDecision>();

    public DbSet<CheckDecisionHistory> CheckDecisionHistories => Set<CheckDecisionHistory>();

    public DbSet<ExpectedLineSerial> ExpectedLineSerials => Set<ExpectedLineSerial>();

    public DbSet<ReceiptAttachment> ReceiptAttachments => Set<ReceiptAttachment>();

    public DbSet<AppointmentRole> AppointmentRoles => Set<AppointmentRole>();
    public DbSet<Handover> Handovers => Set<Handover>();
    public DbSet<PrivateArm> PrivateArms => Set<PrivateArm>();
    public DbSet<ControlledDocument> ControlledDocuments => Set<ControlledDocument>();
    public DbSet<PrivateArmMovement> PrivateArmMovements => Set<PrivateArmMovement>();

    public DbSet<DiscrepancyNote> DiscrepancyNotes => Set<DiscrepancyNote>();

    // Audit (T57–T58)
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    // Reporting (T59–T60)
    public DbSet<GeneratedReport> GeneratedReports => Set<GeneratedReport>();

    public DbSet<GeneratedReportContent> GeneratedReportContents => Set<GeneratedReportContent>();

    // Demands
    public DbSet<Demand> Demands => Set<Demand>();

    public DbSet<DemandLine> DemandLines => Set<DemandLine>();

    public DbSet<DemandEvent> DemandEvents => Set<DemandEvent>();

    public DbSet<DemandExternalStage> DemandExternalStages => Set<DemandExternalStage>();

    public DbSet<PermanentIssue> PermanentIssues => Set<PermanentIssue>();

    public DbSet<IssueReservation> IssueReservations => Set<IssueReservation>();

    public DbSet<IssueOrder> IssueOrders => Set<IssueOrder>();

    public DbSet<IssueHandover> IssueHandovers => Set<IssueHandover>();

    // Inspection & Verification
    public DbSet<Domain.Modules.Inspections.VerificationSchedule> VerificationSchedules => Set<Domain.Modules.Inspections.VerificationSchedule>();

    public DbSet<Domain.Modules.Inspections.VerificationOccurrence> VerificationOccurrences => Set<Domain.Modules.Inspections.VerificationOccurrence>();

    public DbSet<Domain.Modules.Inspections.VerificationResponse> VerificationResponses => Set<Domain.Modules.Inspections.VerificationResponse>();

    public DbSet<Domain.Modules.Inspections.VerificationObservation> VerificationObservations => Set<Domain.Modules.Inspections.VerificationObservation>();

    public DbSet<Domain.Modules.Inspections.VerificationEvent> VerificationEvents => Set<Domain.Modules.Inspections.VerificationEvent>();

    public DbSet<Domain.Modules.Ammunition.AmmunitionAccount> AmmunitionAccounts => Set<Domain.Modules.Ammunition.AmmunitionAccount>();

    public DbSet<Domain.Modules.Ammunition.AmmunitionRequirement> AmmunitionRequirements => Set<Domain.Modules.Ammunition.AmmunitionRequirement>();

    public DbSet<Domain.Modules.Ammunition.AmmunitionApproval> AmmunitionApprovals => Set<Domain.Modules.Ammunition.AmmunitionApproval>();

    public DbSet<Domain.Modules.Ammunition.AmmunitionEntry> AmmunitionEntries => Set<Domain.Modules.Ammunition.AmmunitionEntry>();

    public DbSet<Domain.Modules.Ammunition.AmmunitionAcknowledgement> AmmunitionAcknowledgements => Set<Domain.Modules.Ammunition.AmmunitionAcknowledgement>();

    public DbSet<Domain.Modules.Ammunition.AmmunitionDocumentRef> AmmunitionDocumentRefs => Set<Domain.Modules.Ammunition.AmmunitionDocumentRef>();

    public DbSet<Domain.Modules.Ammunition.AmmunitionReconciliation> AmmunitionReconciliations => Set<Domain.Modules.Ammunition.AmmunitionReconciliation>();

    public DbSet<Domain.Modules.Ammunition.AmmunitionIndependentCheck> AmmunitionIndependentChecks => Set<Domain.Modules.Ammunition.AmmunitionIndependentCheck>();

    public DbSet<Domain.Modules.Ammunition.AmmunitionEvent> AmmunitionEvents => Set<Domain.Modules.Ammunition.AmmunitionEvent>();

    public DbSet<Domain.Modules.Inspections.VerificationException> VerificationExceptions => Set<Domain.Modules.Inspections.VerificationException>();

    public DbSet<Domain.Modules.Inspections.VerificationAuthority> VerificationAuthorities => Set<Domain.Modules.Inspections.VerificationAuthority>();

    // W2 daily duty issue and return
    public DbSet<DutyIndent> DutyIndents => Set<DutyIndent>();

    public DbSet<DutyIndentLine> DutyIndentLines => Set<DutyIndentLine>();

    public DbSet<DutyIssueLine> DutyIssueLines => Set<DutyIssueLine>();

    public DbSet<DutyHandover> DutyHandovers => Set<DutyHandover>();

    public DbSet<DutyDayClose> DutyDayCloses => Set<DutyDayClose>();

    public DbSet<IssueEvent> IssueEvents => Set<IssueEvent>();

    // W3 return request (unapproved engineering draft: T1-P1 pending)
    public DbSet<ReturnRequest> ReturnRequests => Set<ReturnRequest>();

    public DbSet<ReturnLine> ReturnLines => Set<ReturnLine>();

    public DbSet<TransferRequest> TransferRequests => Set<TransferRequest>();

    public DbSet<TransferLine> TransferLines => Set<TransferLine>();

    public DbSet<ApproverDelegation> ApproverDelegations => Set<ApproverDelegation>();

    public DbSet<ItemImage> ItemImages => Set<ItemImage>();

    public DbSet<DocumentAcknowledgement> DocumentAcknowledgements => Set<DocumentAcknowledgement>();

    public DbSet<DocumentClosure> DocumentClosures => Set<DocumentClosure>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        IncrementRowVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        IncrementRowVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // The design lists every index per table (§5: "listed per table"); EF must not add
        // unlisted indexes on foreign-key columns by itself.
        configurationBuilder.Conventions.Remove<ForeignKeyIndexConvention>();
    }

    /// <summary>
    /// <c>row_version</c> is "incremented by the application on every update" (DATABASE_DESIGN §2).
    /// The original value stays in the WHERE clause, so a concurrent change is detected.
    /// </summary>
    private void IncrementRowVersions()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State != EntityState.Modified)
            {
                continue;
            }

            var property = entry.Metadata.FindProperty(RowVersionProperty);
            if (property is null || !property.IsConcurrencyToken || property.ClrType != typeof(long))
            {
                continue;
            }

            var rowVersion = entry.Property(RowVersionProperty);
            rowVersion.CurrentValue = (long)rowVersion.OriginalValue! + 1;
        }
    }
}
