using CommunityToolkit.Mvvm.ComponentModel;
using Inventory.Desktop.Services;

namespace Inventory.Desktop.ViewModels.Infrastructure;

/// <summary>Every page of the application.</summary>
public enum PageKey
{
    Workspace,
    StockPosition,
    Receive,
    Issue,
    Return,
    ReturnDesk,
    TransferDesk,
    FaultyDesk,
    Replace,
    Transactions,
    DocumentDetail,
    Catalogue,
    Personnel,
    Assignments,
    Maintenance,
    ReportDefect,
    ReportLoss,
    RegisterPrivateArm,
    RecordReviewAction,
    OrderBoard,
    RecordObservation,
    Observations,
    CloseDocument,
    AppointmentRoles,
    SopStarter,
    PrivateArms,
    Firings,
    Handovers,
    StartFiring,
    ProposeDocument,
    Inspections,
    Inspection,
    StockCount,
    Periods,
    ApprovalRules,
    Approvals,
    Reconciliation,
    Reports,
    AuditLog,
    Organization,
    Users,
    Roles,
    Settings,
    Backups,
    Preferences,
    Demands,
    Demand,
    HavPortal,
    IssueDesk,
    AmmunitionPortal,
    AmmunitionAccounts,
    DutyIndents,
    DutyDesk,
    DutyVerification,
    DutyDayClose,
    DailyIssue,
    DailyActivity,
    LeaveRoster,
    Dispatch,
    IncomingDispatches,
    Person,
    MyCharge,
    Weapons,
    Weapon,
    Receipts,
    Receipt,
    ReceiptNew,
    ReceiptBoard,
    ReceiptVoucher,
    Verification,
    InspectionRequests,
    CoordOverview,
    CoordGenerate,
    CoordHistory,
    CoordAwaiting,
    CoordInProgress,
    CoordReview,
    CoordReturned,
    CoordExceptions,
    WeaponRegistrations,
    RegisterWeapons,
    ScanWeapon,
}

/// <summary>One entry of the left navigation. Visible when the account has any of <see cref="RequiresAny"/> (or always when empty).</summary>
public sealed record NavItem(PageKey Key, string LabelKey, string Glyph, params Capability[] RequiresAny)
{
    /// <summary>An extra condition on the account (for example "only the dedicated coordinator profile").</summary>
    public Func<UserSession, bool>? When { get; init; }

    public bool IsAvailable(UserSession session) =>
        (When?.Invoke(session) ?? true) &&
        // Appointment handover is not part of the company havildar's work (it appears for him only because he can view stock).
        !(Key == PageKey.Handovers && session.IsCompanyHavildar) && (RequiresAny.Length == 0 || RequiresAny.Any(session.Can));
}

/// <summary>A task-oriented navigation group (not one entry per backend module; see INFORMATION_ARCHITECTURE.md).</summary>
public sealed record NavGroup(string LabelKey, string Glyph, IReadOnlyList<NavItem> Items);

public static class NavigationCatalog
{
    private const Capability Stock = Capability.StockView;

    public static IReadOnlyList<NavGroup> Groups { get; } =
    [
        new("Nav.Group.Workspace", Glyphs.Home,
        [
            new(PageKey.Workspace, "Nav.Workspace", Glyphs.Home) { When = s => !s.IsCoordinatorPortal },
        ]),
        new("Nav.Group.CoordMain", Glyphs.Home,
        [
            new(PageKey.CoordOverview, "Nav.Coord.Overview", Glyphs.Home, Capability.VerificationCoordinate) { When = s => s.IsCoordinatorPortal },
            new(PageKey.CoordGenerate, "Nav.Coord.Generate", Glyphs.Calendar, Capability.VerificationCoordinate) { When = s => s.IsCoordinatorPortal },
            new(PageKey.CoordHistory, "Nav.Coord.History", Glyphs.History, Capability.VerificationCoordinate) { When = s => s.IsCoordinatorPortal },
        ]),
        new("Nav.Group.CoordStages", Glyphs.Checklist,
        [
            new(PageKey.CoordAwaiting, "Nav.Coord.Awaiting", Glyphs.Contact, Capability.VerificationCoordinate) { When = s => s.IsCoordinatorPortal },
            new(PageKey.CoordInProgress, "Nav.Coord.InProgress", Glyphs.Checklist, Capability.VerificationCoordinate) { When = s => s.IsCoordinatorPortal },
            new(PageKey.CoordReview, "Nav.Coord.Review", Glyphs.Approve, Capability.VerificationCoordinate) { When = s => s.IsCoordinatorPortal },
            new(PageKey.CoordReturned, "Nav.Coord.Returned", Glyphs.Return, Capability.VerificationCoordinate) { When = s => s.IsCoordinatorPortal },
            new(PageKey.CoordExceptions, "Nav.Coord.Exceptions", Glyphs.Warning, Capability.VerificationCoordinate) { When = s => s.IsCoordinatorPortal },
        ]),
        new("Nav.Group.Demands", Glyphs.Checklist,
        [
            new(PageKey.Demands, "Nav.Demands", Glyphs.Checklist, Capability.DemandRaise, Capability.ApprovalDecide, Stock),
            new(PageKey.HavPortal, "Nav.HavPortal", Glyphs.People, Capability.DemandRaise),
            new(PageKey.IssueDesk, "Nav.IssueDesk", Glyphs.Checklist, Capability.IssueDesk, Capability.HandoverWitness),
            new(PageKey.AmmunitionPortal, "Nav.AmmunitionPortal", Glyphs.Package, Capability.AmmunitionAccount),
            new(PageKey.AmmunitionAccounts, "Nav.AmmunitionAccounts", Glyphs.Ammunition, Capability.AmmunitionAny),
            new(PageKey.DutyIndents, "Nav.DutyIndents", Glyphs.Calendar, Capability.DutyRaise),
            new(PageKey.DutyDesk, "Nav.DutyDesk", Glyphs.Issue, Capability.DutyIssue, Capability.MaintenanceRecord),
            new(PageKey.DutyVerification, "Nav.DutyVerification", Glyphs.Approve, Capability.DutyVerify),
            new(PageKey.DutyDayClose, "Nav.DutyDayClose", Glyphs.Report, Capability.DutyVerify, Capability.DutySheetApprove),
            new(PageKey.DailyIssue, "Nav.DailyIssue", Glyphs.Issue, Capability.DutyDirect),
            new(PageKey.DailyActivity, "Nav.DailyActivity", Glyphs.Report, Capability.ApprovalDecide),
            new(PageKey.LeaveRoster, "Nav.LeaveRoster", Glyphs.Contact, Capability.RosterManage),
            new(PageKey.Dispatch, "Nav.Dispatch", Glyphs.Issue, Capability.RecordStock),
            new(PageKey.IncomingDispatches, "Nav.IncomingDispatches", Glyphs.Receive, Capability.RecordStock),
        ]),
        new("Nav.Group.Stock", Glyphs.Package,
        [
            new(PageKey.StockPosition, "Nav.StockPosition", Glyphs.Package, Stock),
            new(PageKey.Weapons, "Nav.Weapons", Glyphs.Package, Stock),
            new(PageKey.ScanWeapon, "Nav.ScanWeapon", Glyphs.Document, Stock),
            new(PageKey.Receipts, "Nav.Receipts", Glyphs.Receive, Stock),
            new(PageKey.WeaponRegistrations, "Nav.WeaponRegistrations", Glyphs.Receive, Capability.ReceiptEnter, Capability.ReceiptCustody, Capability.Reports),
            new(PageKey.Receive, "Nav.Receive", Glyphs.Receive, Capability.RecordStock),
            new(PageKey.Issue, "Nav.Issue", Glyphs.Issue, Capability.RecordStock),
            new(PageKey.Return, "Nav.Return", Glyphs.Return, Capability.RecordStock),
            new(PageKey.ReturnDesk, "Nav.ReturnDesk", Glyphs.Return, Capability.ReturnRaise, Capability.ReturnReceive, Capability.ReturnVerify, Capability.ReturnAcknowledge, Capability.ReturnAccount, Capability.MaintenanceRecord),
            new(PageKey.TransferDesk, "Nav.TransferDesk", Glyphs.Transfer, Capability.TransferRaise, Capability.TransferApprove, Capability.TransferPrepare, Capability.TransferVerify, Capability.TransferReceive, Capability.TransferAccount),
            new(PageKey.FaultyDesk, "Nav.FaultyDesk", Glyphs.Repair, Capability.RepairTakeIn, Capability.RepairReview, Capability.RepairDemand, Capability.RepairApprove, Capability.MaintenanceCertify, Capability.MaintenanceRecord),
            new(PageKey.Replace, "Nav.Replace", Glyphs.Replace, Capability.RecordStock),
            new(PageKey.Transactions, "Nav.Transactions", Glyphs.Document, Stock),
            new(PageKey.Catalogue, "Nav.Catalogue", Glyphs.Library),
        ]),
        new("Nav.Group.People", Glyphs.People,
        [
            new(PageKey.MyCharge, "Nav.MyCharge", Glyphs.Package, Capability.OwnCharge),
        new(PageKey.Personnel, "Nav.Personnel", Glyphs.People, Capability.PersonnelView),
            new(PageKey.Assignments, "Nav.Assignments", Glyphs.Contact, Stock, Capability.PersonnelView),
        ]),
        new("Nav.Group.Maintenance", Glyphs.Repair,
        [
            new(PageKey.Maintenance, "Nav.Maintenance", Glyphs.Repair, Capability.MaintenanceView),
            new(PageKey.ReportDefect, "Nav.ReportDefect", Glyphs.Warning, Capability.MaintenanceView, Capability.DefectReport),
            new(PageKey.ReportLoss, "Nav.ReportLoss", Glyphs.Warning, Capability.ReconciliationRecord),
            new(PageKey.Firings, "Nav.Firings", Glyphs.Checklist, Capability.TrainingRecord),
            new(PageKey.StartFiring, "Nav.StartFiring", Glyphs.Checklist, Capability.TrainingRecord),
            new(PageKey.PrivateArms, "Nav.PrivateArms", Glyphs.Package, Capability.PrivateArmsRecord),
            new(PageKey.Handovers, "Nav.Handovers", Glyphs.Contact, Capability.ReconciliationView),
            new(PageKey.RecordReviewAction, "Nav.RecordReviewAction", Glyphs.Checklist, Capability.ReconciliationRecord),
            new(PageKey.Observations, "Nav.Observations", Glyphs.Checklist, Capability.ReconciliationView, Capability.OwnCharge),
            new(PageKey.RecordObservation, "Nav.RecordObservation", Glyphs.Checklist, Capability.ReconciliationRecord),
            new(PageKey.OrderBoard, "Nav.OrderBoard", Glyphs.Checklist, Capability.BoardOrder),
            new(PageKey.CloseDocument, "Nav.CloseDocument", Glyphs.Report, Capability.ReconciliationRecord),
            new(PageKey.RegisterPrivateArm, "Nav.RegisterPrivateArm", Glyphs.Package, Capability.PrivateArmsRecord),
            new(PageKey.ProposeDocument, "Nav.ProposeDocument", Glyphs.Report, Capability.SettingsManage),
            new(PageKey.Inspections, "Nav.Inspections", Glyphs.Checklist, Capability.MaintenanceRecord, Capability.MaintenanceView, Capability.StockView),
        ]),
        new("Nav.Group.Verification", Glyphs.Checklist,
        [
            new(PageKey.Verification, "Nav.Verification", Glyphs.Checklist,
                Capability.VerificationCoordinate, Capability.VerificationInspect, Capability.VerificationReview, Capability.VerificationSchedule, Capability.VerificationSpecial, Capability.VerificationView,
                Capability.VerificationVerify, Capability.VerificationOwnActions, Capability.VerificationAuthority) { When = s => !s.IsCoordinatorPortal },
            new(PageKey.InspectionRequests, "Nav.InspectionRequests", Glyphs.Document,
                Capability.VerificationInspect, Capability.VerificationReview, Capability.VerificationVerify, Capability.VerificationOwnActions, Capability.VerificationView,
                Capability.VerificationSchedule, Capability.VerificationSpecial) { When = s => !s.IsCoordinatorPortal },
        ]),
        new("Nav.Group.Approvals", Glyphs.Approve,
        [
            new(PageKey.Approvals, "Nav.Approvals", Glyphs.Approve, Capability.ApprovalDecide),
            new(PageKey.Reconciliation, "Nav.Reconciliation", Glyphs.Checklist, Capability.ReconciliationView),
        ]),
        new("Nav.Group.Reports", Glyphs.Report,
        [
            new(PageKey.Reports, "Nav.Reports", Glyphs.Report, Capability.Reports),
            new(PageKey.AuditLog, "Nav.AuditLog", Glyphs.History, Capability.AuditView),
        ]),
        new("Nav.Group.Admin", Glyphs.Settings,
        [
            new(PageKey.Organization, "Nav.Organization", Glyphs.Organization, Capability.OrganizationManage, Capability.UserManage, Capability.RoleManage, Capability.SettingsManage),
            new(PageKey.Users, "Nav.Users", Glyphs.Contact, Capability.UserManage),
            new(PageKey.Roles, "Nav.Roles", Glyphs.Permissions, Capability.RoleManage),
            new(PageKey.SopStarter, "Nav.SopStarter", Glyphs.Checklist, Capability.MaintenanceManage),
            new(PageKey.AppointmentRoles, "Nav.AppointmentRoles", Glyphs.Permissions, Capability.RoleManage),
            new(PageKey.Periods, "Nav.Periods", Glyphs.Calendar, Capability.PeriodManage),
            new(PageKey.ApprovalRules, "Nav.ApprovalRules", Glyphs.Approve, Capability.ApprovalRuleManage),
            new(PageKey.ReceiptBoard, "Nav.ReceiptBoard", Glyphs.People, Capability.SettingsManage),
            new(PageKey.Settings, "Nav.Settings", Glyphs.Settings, Capability.SettingsManage),
            new(PageKey.Backups, "Nav.Backups", Glyphs.Backup, Capability.BackupRestore),
        ]),
    ];

    public static NavItem? Find(PageKey key) => Groups.SelectMany(g => g.Items).FirstOrDefault(i => i.Key == key);

    public static NavGroup? GroupOf(PageKey key) => Groups.FirstOrDefault(g => g.Items.Any(i => i.Key == key));
}

/// <summary>Segoe MDL2 Assets glyphs (built into Windows 10/11; one consistent icon family, no emoji).</summary>
public static class Glyphs
{
    public const string Home = "";
    public const string Package = "";
    public const string Receive = "";
    public const string Issue = "";
    public const string Return = "";
    public const string Transfer = "\uE8AB";
    public const string Replace = "";
    public const string Document = "";
    public const string Library = "";
    public const string People = "";
    public const string Contact = "";
    public const string Repair = "";
    public const string Warning = "";
    public const string Approve = "";
    public const string Checklist = "";
    public const string Report = "";
    public const string History = "";
    public const string Settings = "";
    public const string Organization = "";
    public const string Permissions = "";
    public const string Backup = "";
    public const string Lock = "";
    public const string Calendar = "";
    public const string Ammunition = "\uE8EF";
}

/// <summary>
/// View-model-first navigation with history. Page view models are created per visit by the
/// factory (DI), so every page loads fresh data; availability follows the session's capabilities.
/// </summary>
public sealed partial class Navigator(Func<PageKey, PageViewModel> createPage, UserSession session) : ObservableObject
{
    private readonly Stack<(PageKey Key, object? Parameter)> _history = new();
    private CancellationTokenSource? _loading;

    [ObservableProperty]
    public partial PageViewModel? Current { get; set; }

    public bool CanGoBack => _history.Count > 0;

    public async Task NavigateAsync(PageKey key, object? parameter = null, bool addToHistory = true)
    {
        if (key == PageKey.Workspace && session.IsCoordinatorPortal)
        {
            // The coordinator's home is the coordinator overview (the general home has nothing for this profile).
            key = PageKey.CoordOverview;
        }

        var item = NavigationCatalog.Find(key);
        if (key == PageKey.MyCharge && item is not null && item.IsAvailable(session) && session.Profile?.PersonId is { } self)
        {
            // "Items on my charge" is the signed-in person's own soldier record.
            key = PageKey.Person;
            parameter = self;
            item = null;
        }

        if (item is not null && !item.IsAvailable(session))
        {
            key = PageKey.Workspace;
            parameter = null;
        }

        if (addToHistory && Current is not null)
        {
            _history.Push((Current.Key, Current.NavigationParameter));
        }

        if (_loading is not null)
        {
            await _loading.CancelAsync();
            _loading.Dispose();
        }

        _loading = new CancellationTokenSource();
        var page = createPage(key);
        page.Key = key;
        page.NavigationParameter = parameter;
        Current = page;
        OnPropertyChanged(nameof(CanGoBack));
        await page.OnNavigatedToAsync(parameter, _loading.Token);
    }

    public Task GoBackAsync()
    {
        if (_history.Count == 0)
        {
            return Task.CompletedTask;
        }

        var (key, parameter) = _history.Pop();
        return NavigateAsync(key, parameter, addToHistory: false);
    }

    public void Reset()
    {
        _history.Clear();
        Current = null;
        OnPropertyChanged(nameof(CanGoBack));
    }
}
