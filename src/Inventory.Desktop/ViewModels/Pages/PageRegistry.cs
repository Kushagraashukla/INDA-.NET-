using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>Which view model implements each page (the view for each is chosen by DataTemplate).</summary>
public static class PageRegistry
{
    private static readonly Dictionary<PageKey, Type> Types = new()
    {
        [PageKey.Workspace] = typeof(WorkspaceViewModel),
        [PageKey.StockPosition] = typeof(StockPositionViewModel),
        [PageKey.Weapons] = typeof(WeaponRegisterViewModel),
        [PageKey.Weapon] = typeof(WeaponRecordViewModel),
        [PageKey.Receipts] = typeof(ReceiptsViewModel),
        [PageKey.Receipt] = typeof(ReceiptViewModel),
        [PageKey.ReceiptNew] = typeof(NewReceiptViewModel),
        [PageKey.ReceiptBoard] = typeof(ReceiptBoardViewModel),
        [PageKey.ReceiptVoucher] = typeof(ReceiptVoucherViewModel),
        [PageKey.Receive] = typeof(ReceiveViewModel),
        [PageKey.Issue] = typeof(IssueViewModel),
        [PageKey.Return] = typeof(ReturnViewModel),
        [PageKey.Replace] = typeof(ReplaceViewModel),
        [PageKey.Transactions] = typeof(TransactionsViewModel),
        [PageKey.DocumentDetail] = typeof(DocumentDetailViewModel),
        [PageKey.Catalogue] = typeof(CatalogueViewModel),
        [PageKey.Personnel] = typeof(PersonnelViewModel),
        [PageKey.Assignments] = typeof(AssignmentsViewModel),
        [PageKey.Maintenance] = typeof(MaintenanceViewModel),
        [PageKey.ReportDefect] = typeof(ReportDefectViewModel),
        [PageKey.ReportLoss] = typeof(ReportLossViewModel),
        [PageKey.RegisterPrivateArm] = typeof(RegisterPrivateArmViewModel),
        [PageKey.Firings] = typeof(FiringsViewModel),
        [PageKey.PrivateArms] = typeof(PrivateArmsViewModel),
        [PageKey.Handovers] = typeof(HandoversViewModel),
        [PageKey.RecordReviewAction] = typeof(RecordReviewActionViewModel),
        [PageKey.OrderBoard] = typeof(OrderBoardViewModel),
        [PageKey.RecordObservation] = typeof(RecordObservationViewModel),
        [PageKey.CloseDocument] = typeof(CloseDocumentViewModel),
        [PageKey.AppointmentRoles] = typeof(AppointmentRolesViewModel),
        [PageKey.SopStarter] = typeof(SopStarterViewModel),
        [PageKey.StartFiring] = typeof(StartFiringViewModel),
        [PageKey.ProposeDocument] = typeof(ProposeDocumentViewModel),
        [PageKey.Inspections] = typeof(InspectionsViewModel),
        [PageKey.Inspection] = typeof(InspectionViewModel),
        [PageKey.StockCount] = typeof(StockCountViewModel),
        [PageKey.Periods] = typeof(PeriodsViewModel),
        [PageKey.ApprovalRules] = typeof(ApprovalRulesViewModel),
        [PageKey.Approvals] = typeof(ApprovalsViewModel),
        [PageKey.Reconciliation] = typeof(ReconciliationViewModel),
        [PageKey.Reports] = typeof(ReportsViewModel),
        [PageKey.AuditLog] = typeof(AuditLogViewModel),
        [PageKey.Organization] = typeof(OrganizationViewModel),
        [PageKey.Users] = typeof(UsersViewModel),
        [PageKey.Roles] = typeof(RolesViewModel),
        [PageKey.Settings] = typeof(SettingsViewModel),
        [PageKey.Backups] = typeof(BackupsViewModel),
        [PageKey.Preferences] = typeof(PreferencesViewModel),
        [PageKey.Demands] = typeof(DemandsViewModel),
        [PageKey.Demand] = typeof(DemandViewModel),
        [PageKey.HavPortal] = typeof(HavPortalViewModel),
        [PageKey.IssueDesk] = typeof(IssueDeskViewModel),
        [PageKey.AmmunitionPortal] = typeof(AmmunitionPortalViewModel),
        [PageKey.DutyIndents] = typeof(DutyIndentPortalViewModel),
        [PageKey.DutyDesk] = typeof(DutyDeskViewModel),
        [PageKey.DutyVerification] = typeof(DutyVerificationViewModel),
        [PageKey.DutyDayClose] = typeof(DutyDayCloseViewModel),
        [PageKey.DailyIssue] = typeof(DailyIssueViewModel),
        [PageKey.DailyActivity] = typeof(DailyActivityViewModel),
        [PageKey.LeaveRoster] = typeof(LeaveRosterViewModel),
        [PageKey.Dispatch] = typeof(DispatchViewModel),
        [PageKey.IncomingDispatches] = typeof(IncomingDispatchesViewModel),
        [PageKey.Person] = typeof(PersonViewModel),
        [PageKey.MyCharge] = typeof(PersonViewModel),
    };

    public static IEnumerable<Type> AllTypes => Types.Values.Distinct();

    public static Type TypeOf(PageKey key) => Types[key];
}
