using Inventory.Application.Common.Abstractions;
using Inventory.Application.Installation;
using Inventory.Application.Queries;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Application.Modules.Receipts;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Modules.Reporting;
using Inventory.Application.Modules.Transactions;
using Inventory.Application.Modules.Demands;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Application;

/// <summary>
/// Registration entry point for the Application layer. Use-case services are scoped: one
/// instance per request (API) or per unit of work (future WPF client), sharing one DbContext.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IAccessControl, AccessControl>();
        services.AddScoped<OrganizationService>();
        services.AddScoped<PersonnelService>();
        services.AddScoped<AuthenticationService>();
        services.AddScoped<UserAccountService>();
        services.AddScoped<RoleService>();
        services.AddScoped<PermissionCatalogSeeder>();
        services.AddScoped<AssetIdentityService>();
        services.AddScoped<DocumentBarcodes>();
        services.AddScoped<CatalogueService>();
        services.AddScoped<StockPositionQueries>();
        services.AddScoped<WeaponQueries>();
        services.AddScoped<WeaponLabels>();
        services.AddScoped<ReceiptService>();
        services.AddScoped<WeaponRegistrationService>();
        services.AddScoped<WeaponRegistrationQueries>();
        services.AddScoped<ReceiptQueries>();
        services.AddScoped<ReceiptCheckSetupService>();
        services.AddScoped<ReceiptDocumentService>();
        services.AddScoped<ReceiptItemService>();
        services.AddScoped<SystemActor>();
        services.AddScoped<SessionService>();

        services.AddScoped<ApprovalService>();
        services.AddScoped<PostingEngine>();
        services.AddScoped<DocumentService>();
        services.AddScoped<LedgerIntegrityService>();
        services.AddScoped<AccountingPeriodService>();
        services.AddScoped<AssignmentService>();
        services.AddScoped<MaintenanceService>();
        services.AddScoped<FaultyItemService>();
        services.AddScoped<SopStarterService>();
        services.AddScoped<ReconciliationService>();
        services.AddScoped<ReportService>();
        services.AddScoped<AdministrationService>();
        services.AddScoped<SystemSeeder>();
        services.AddScoped<InstallationService>();
        services.AddScoped<BackupService>();
        services.AddScoped<ListQueries>();
        services.AddScoped<DetailQueries>();
        services.AddScoped<DemandService>();
        services.AddScoped<ItemImageService>();
        services.AddScoped<Modules.Registration.SoldierService>();
        services.AddScoped<TechnicalAcceptanceGate>();
        services.AddScoped<DutyDrawGuard>();
        services.AddScoped<ServiceabilityPostingGuard>();
        services.AddScoped<ReversalServiceabilityGuard>();
        services.AddScoped<OpenRepairFlowGuard>();
        services.AddScoped<RepairLegLookup>();
        services.AddScoped<IDocumentEventHandler, RepairLegReversalHandler>();
        services.AddScoped<TrainingService>();
        services.AddScoped<Modules.Inspections.VerificationAuthorityResolver>();
        services.AddScoped<Modules.Inspections.VerificationService>();
        services.AddScoped<Modules.Inspections.VerificationQueries>();
        services.AddScoped<Modules.Inspections.VerificationSeeder>();
        services.AddScoped<Modules.Ammunition.AmmunitionService>();
        services.AddScoped<Modules.Ammunition.AmmunitionQueries>();
        services.AddScoped<WorkflowQueries>();
        services.AddScoped<RecordQueries>();

        // Events up the module stack: approval outcomes and document postings (ADR-02).
        services.AddScoped<IApprovalOutcomeHandler, DocumentApprovalHandler>();
        services.AddScoped<IApprovalOutcomeHandler, PeriodReopenApprovalHandler>();
        services.AddScoped<IApprovalOutcomeHandler, InspectionApprovalHandler>();
        services.AddScoped<IApprovalOutcomeHandler, CaseApprovalHandler>();
        services.AddScoped<IApprovalOutcomeHandler, CondemnationApprovalHandler>();
        services.AddScoped<IApprovalOutcomeHandler, LossInquiryApprovalHandler>();
        services.AddScoped<LossReportService>();
        services.AddScoped<ReviewActionService>();
        services.AddScoped<DocumentClosureService>();
        services.AddScoped<BoardService>();
        services.AddScoped<AppointmentAccessService>();
        services.AddScoped<HandoverService>();
        services.AddScoped<PrivateArmsService>();
        services.AddScoped<DocumentLibraryService>();
        services.AddScoped<IApprovalOutcomeHandler, SopRevisionApprovalHandler>();
        services.AddScoped<IApprovalOutcomeHandler, PrivateArmApprovalHandler>();
        services.AddScoped<IApprovalOutcomeHandler, DiscrepancyApprovalHandler>();
        services.AddScoped<IDocumentEventHandler, AssignmentDocumentHandler>();
        services.AddScoped<IDocumentEventHandler, DutyReturnDiscrepancyHandler>();
        services.AddScoped<IApprovalOutcomeHandler, DemandApprovalHandler>();
        services.AddScoped<IDocumentEventHandler, DemandReceiptHandler>();
        services.AddScoped<PermanentIssueService>();
        services.AddScoped<IssueHandoverService>();
        services.AddScoped<DutyService>();
        services.AddScoped<DutyQueries>();
        services.AddScoped<ReturnRequestService>();
        services.AddScoped<IReturnAccessGate, PermissionReturnAccessGate>();
        services.AddScoped<IDocumentEventHandler, ReturnRequestDocumentHandler>();
        services.AddScoped<ReturnQueries>();
        services.AddScoped<TransferService>();
        services.AddScoped<ITransferAccessGate, PermissionTransferAccessGate>();
        services.AddScoped<TransferQueries>();
        services.AddScoped<FaultyItemQueries>();
        services.AddScoped<RepairFlowService>();
        services.AddScoped<IRepairAccessGate, PendingApprovalRepairAccessGate>();
        services.AddScoped<RepairDispatchService>();
        services.AddScoped<RepairLegConsistencyChecker>();
        services.AddScoped<IRepairDispatchAccessGate, PendingApprovalRepairDispatchAccessGate>();
        services.AddScoped<IApprovalOutcomeHandler, DutyIndentApprovalHandler>();
        services.AddScoped<IDocumentEventHandler, DutyDocumentHandler>();
        services.AddScoped<PermanentIssueQueries>();
        services.AddScoped<IApprovalOutcomeHandler, PermanentIssueApprovalHandler>();
        services.AddScoped<IApprovalStepObserver, PermanentIssueStepObserver>();
        services.AddScoped<IDocumentEventHandler, PermanentIssueReturnHandler>();
        services.AddScoped<IPostingCheck>(sp => sp.GetRequiredService<TechnicalAcceptanceGate>());
        services.AddScoped<IPostingCheck>(sp => sp.GetRequiredService<DutyDrawGuard>());
        services.AddScoped<IPostingCheck>(sp => sp.GetRequiredService<ServiceabilityPostingGuard>());
        services.AddScoped<IPostingCheck>(sp => sp.GetRequiredService<ReversalServiceabilityGuard>());
        services.AddScoped<IPostingCheck>(sp => sp.GetRequiredService<OpenRepairFlowGuard>());

        return services;
    }
}
