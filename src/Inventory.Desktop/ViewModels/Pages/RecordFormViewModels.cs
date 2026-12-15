using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>Register a privately owned arm in the unit's custody (Kote SOP W-20). It is usable only after another authority approves it.</summary>
public sealed partial class RegisterPrivateArmViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.RegisterPrivateArm";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "PrivateArm.Subtitle";

    public IReadOnlyList<PersonListItem> People => Reference.People;

    [ObservableProperty]
    public partial PersonListItem? Owner { get; set; }

    [ObservableProperty]
    public partial string? Description { get; set; }

    [ObservableProperty]
    public partial string? SerialNumber { get; set; }

    [ObservableProperty]
    public partial string? LicenceReference { get; set; }

    [ObservableProperty]
    public partial string? OwnerError { get; set; }

    [ObservableProperty]
    public partial string? DescriptionError { get; set; }

    [ObservableProperty]
    public partial string? SerialError { get; set; }

    [ObservableProperty]
    public partial string? LicenceError { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    private string _attempt = Guid.NewGuid().ToString("N");

    protected override Task<bool> LoadAsync(CancellationToken ct) => Task.FromResult(true);

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        OwnerError = Owner is null ? L["PrivateArm.Problem.Owner"] : null;
        DescriptionError = string.IsNullOrWhiteSpace(Description) ? L["PrivateArm.Problem.Description"] : null;
        SerialError = string.IsNullOrWhiteSpace(SerialNumber) ? L["PrivateArm.Problem.Serial"] : null;
        LicenceError = string.IsNullOrWhiteSpace(LicenceReference) ? L["PrivateArm.Problem.Licence"] : null;
        if (OwnerError is not null || DescriptionError is not null || SerialError is not null || LicenceError is not null)
        {
            return;
        }

        var request = new RegisterPrivateArmRequest(UnitId, Owner!.Id, Description!.Trim(), SerialNumber!.Trim(), LicenceReference!.Trim());
        if (await RunActionAsync(() => Api.RegisterPrivateArmAsync(request, ct, _attempt)))
        {
            _attempt = Guid.NewGuid().ToString("N");
            Announce(UserMessage.Success(L.Format("PrivateArm.Done", request.SerialNumber), L["PrivateArm.Done.Detail"]), L.Format("PrivateArm.Done", request.SerialNumber), request.SerialNumber);
            IsDone = true;
        }
    }

    [RelayCommand]
    private void RegisterAnother()
    {
        Owner = null;
        Description = null;
        SerialNumber = null;
        LicenceReference = null;
        IsDone = false;
        ActionMessage = null;
    }
}

/// <summary>Plan a training firing under a training order (Kote SOP W-07). Inspections and issue of rounds follow.</summary>
public sealed partial class StartFiringViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.StartFiring";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Firing.Subtitle";

    [ObservableProperty]
    public partial DateTime? TrainingDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string? Purpose { get; set; }

    [ObservableProperty]
    public partial string? OrderReference { get; set; }

    [ObservableProperty]
    public partial string? PurposeError { get; set; }

    [ObservableProperty]
    public partial string? OrderError { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    private string _attempt = Guid.NewGuid().ToString("N");

    protected override Task<bool> LoadAsync(CancellationToken ct) => Task.FromResult(true);

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        PurposeError = string.IsNullOrWhiteSpace(Purpose) ? L["Firing.Problem.Purpose"] : null;
        OrderError = string.IsNullOrWhiteSpace(OrderReference) ? L["Firing.Problem.Order"] : null;
        if (PurposeError is not null || OrderError is not null)
        {
            return;
        }

        var date = DateTime.SpecifyKind((TrainingDate ?? DateTime.Today).Date.AddHours(12), DateTimeKind.Local).ToUniversalTime();
        var request = new StartFiringRequest(UnitId, date, Purpose!.Trim(), OrderReference!.Trim());
        if (await RunActionAsync(() => Api.StartFiringAsync(request, ct, _attempt)))
        {
            _attempt = Guid.NewGuid().ToString("N");
            Announce(UserMessage.Success(L.Format("Firing.Done", request.TrainingOrderReference), L["Firing.Done.Detail"]), L.Format("Firing.Done", request.TrainingOrderReference), request.TrainingOrderReference);
            IsDone = true;
        }
    }

    [RelayCommand]
    private void StartAnother()
    {
        Purpose = null;
        OrderReference = null;
        IsDone = false;
        ActionMessage = null;
    }
}

/// <summary>A choice of document category with its translated label.</summary>
public sealed record DocumentCategoryOption(string Code, string Label);

/// <summary>Propose a new controlled document or a revision of one (Kote SOP W-22). It becomes current only after another authority approves it.</summary>
public sealed partial class ProposeDocumentViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.ProposeDocument";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Document.Subtitle";

    public IReadOnlyList<DocumentCategoryOption> Categories =>
        [new("SOP", L["Document.Category.SOP"]), new("ORDER", L["Document.Category.ORDER"]), new("ANNEXURE", L["Document.Category.ANNEXURE"]), new("OTHER", L["Document.Category.OTHER"])];

    [ObservableProperty]
    public partial string? Code { get; set; }

    [ObservableProperty]
    public partial string? DocumentTitle { get; set; }

    [ObservableProperty]
    public partial DocumentCategoryOption? Category { get; set; }

    [ObservableProperty]
    public partial string? Summary { get; set; }

    [ObservableProperty]
    public partial DateTime? IssuedOn { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial DateTime? ReviewDueOn { get; set; }

    [ObservableProperty]
    public partial string? CodeError { get; set; }

    [ObservableProperty]
    public partial string? TitleError { get; set; }

    [ObservableProperty]
    public partial string? SummaryError { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    private string _attempt = Guid.NewGuid().ToString("N");

    protected override Task<bool> LoadAsync(CancellationToken ct)
    {
        Category ??= Categories[0];
        return Task.FromResult(true);
    }

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        CodeError = string.IsNullOrWhiteSpace(Code) ? L["Document.Problem.Code"] : null;
        TitleError = string.IsNullOrWhiteSpace(DocumentTitle) ? L["Document.Problem.Title"] : null;
        SummaryError = string.IsNullOrWhiteSpace(Summary) ? L["Document.Problem.Summary"] : null;
        if (CodeError is not null || TitleError is not null || SummaryError is not null)
        {
            return;
        }

        var issued = DateTime.SpecifyKind((IssuedOn ?? DateTime.Today).Date, DateTimeKind.Local).ToUniversalTime();
        DateTime? review = ReviewDueOn is { } due ? DateTime.SpecifyKind(due.Date, DateTimeKind.Local).ToUniversalTime() : null;
        var request = new ProposeDocumentRequest(UnitId, Code!.Trim(), DocumentTitle!.Trim(), (Category ?? Categories[0]).Code, Summary!.Trim(), issued, review);
        if (await RunActionAsync(() => Api.ProposeDocumentAsync(request, ct, _attempt)))
        {
            _attempt = Guid.NewGuid().ToString("N");
            Announce(UserMessage.Success(L.Format("Document.Done", request.DocumentCode), L["Document.Done.Detail"]), L.Format("Document.Done", request.DocumentCode), request.DocumentCode);
            IsDone = true;
        }
    }

    [RelayCommand]
    private void ProposeAnother()
    {
        Code = null;
        DocumentTitle = null;
        Summary = null;
        ReviewDueOn = null;
        IsDone = false;
        ActionMessage = null;
    }
}

/// <summary>Record a decision of the monthly review as an action with an owner and a target date (Kote SOP Annex E).</summary>
public sealed partial class RecordReviewActionViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.RecordReviewAction";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Review.Subtitle";

    public IReadOnlyList<PersonListItem> People => Reference.People;

    [ObservableProperty]
    public partial string? ReviewMonth { get; set; } = DateTime.Today.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    [ObservableProperty]
    public partial string? Decision { get; set; }

    [ObservableProperty]
    public partial PersonListItem? Owner { get; set; }

    [ObservableProperty]
    public partial DateTime? TargetDate { get; set; } = DateTime.Today.AddDays(14);

    [ObservableProperty]
    public partial string? MonthError { get; set; }

    [ObservableProperty]
    public partial string? DecisionError { get; set; }

    [ObservableProperty]
    public partial string? OwnerError { get; set; }

    [ObservableProperty]
    public partial string? TargetError { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    private string _attempt = Guid.NewGuid().ToString("N");

    protected override Task<bool> LoadAsync(CancellationToken ct) => Task.FromResult(true);

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        MonthError = DateTime.TryParseExact(ReviewMonth?.Trim(), "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _) ? null : L["Review.Problem.Month"];
        DecisionError = string.IsNullOrWhiteSpace(Decision) ? L["Review.Problem.Decision"] : null;
        OwnerError = Owner is null ? L["Review.Problem.Owner"] : null;
        TargetError = TargetDate is null ? L["Review.Problem.Target"] : null;
        if (MonthError is not null || DecisionError is not null || OwnerError is not null || TargetError is not null)
        {
            return;
        }

        var request = new RecordReviewActionRequest(UnitId, ReviewMonth!.Trim(), Decision!.Trim(), Owner!.Id, DateOnly.FromDateTime(TargetDate!.Value));
        if (await RunActionAsync(() => Api.RecordReviewActionAsync(request, ct, _attempt)))
        {
            _attempt = Guid.NewGuid().ToString("N");
            Announce(UserMessage.Success(L.Format("Review.Done", Owner.FullName), L["Review.Done.Detail"]), L.Format("Review.Done", Owner.FullName), request.ReviewMonth);
            IsDone = true;
        }
    }

    [RelayCommand]
    private void RecordAnother()
    {
        Decision = null;
        Owner = null;
        IsDone = false;
        ActionMessage = null;
    }
}

/// <summary>REQ-03-06: the Commanding Officer orders a board (inquiry, survey or verification); a board exists only on that order.</summary>
public sealed partial class OrderBoardViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.OrderBoard";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Board.Subtitle";

    public IReadOnlyList<ChoiceCode> Kinds { get; } = [new("INQUIRY", "Board.Kind.INQUIRY"), new("SURVEY", "Board.Kind.SURVEY"), new("VERIFICATION", "Board.Kind.VERIFICATION")];

    public IReadOnlyList<string> KindLabels => Kinds.Select(k => L[k.LabelKey]).ToList();

    [ObservableProperty]
    public partial string? Kind { get; set; }

    [ObservableProperty]
    public partial string? Purpose { get; set; }

    [ObservableProperty]
    public partial string? OrderReference { get; set; }

    [ObservableProperty]
    public partial string? KindError { get; set; }

    [ObservableProperty]
    public partial string? PurposeError { get; set; }

    [ObservableProperty]
    public partial string? OrderError { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    private string _attempt = Guid.NewGuid().ToString("N");

    protected override Task<bool> LoadAsync(CancellationToken ct) => Task.FromResult(true);

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        var code = Kinds.FirstOrDefault(k => L[k.LabelKey] == Kind)?.Code;
        KindError = code is null ? L["Board.Problem.Kind"] : null;
        PurposeError = string.IsNullOrWhiteSpace(Purpose) ? L["Board.Problem.Purpose"] : null;
        OrderError = string.IsNullOrWhiteSpace(OrderReference) ? L["Board.Problem.Order"] : null;
        if (KindError is not null || PurposeError is not null || OrderError is not null)
        {
            return;
        }

        var request = new OrderBoardRequest(UnitId, code!, Purpose!.Trim(), OrderReference!.Trim(), null, null);
        if (await RunActionAsync(() => Api.OrderBoardAsync(request, ct, _attempt)))
        {
            _attempt = Guid.NewGuid().ToString("N");
            Announce(UserMessage.Success(L["Board.Done"], L["Board.Done.Detail"]), L["Board.Done"], request.OrderReference);
            IsDone = true;
        }
    }

    [RelayCommand]
    private void OrderAnother()
    {
        Kind = Purpose = OrderReference = null;
        IsDone = false;
        ActionMessage = null;
    }
}

public sealed record ChoiceCode(string Code, string LabelKey);

/// <summary>Kote SOP register 24: a posted document is reconciled, then closed; closing is refused while a discrepancy from it is open.</summary>
public sealed partial class CloseDocumentViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.CloseDocument";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "CloseDoc.Subtitle";

    public ObservableCollection<ChoiceRow> Documents { get; } = [];

    [ObservableProperty]
    public partial ChoiceRow? Document { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    public partial string? DocumentError { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var documents = await Api.DocumentsAsync(new ListQuery(Take: 100, Sort: "effectiveAt", Desc: true, UnitId: UnitId, Status: "POSTED"), ct);
        Documents.Clear();
        foreach (var d in documents.Items)
        {
            Documents.Add(new ChoiceRow(d.Id, $"{d.DocumentNumber} — {d.EffectiveAt:yyyy-MM-dd}"));
        }

        return true;
    }

    [RelayCommand]
    private Task ReconcileAsync(CancellationToken ct) => ActAsync(true, ct);

    [RelayCommand]
    private Task CloseAsync(CancellationToken ct) => ActAsync(false, ct);

    private async Task ActAsync(bool reconcile, CancellationToken ct)
    {
        DocumentError = Document is null ? L["CloseDoc.Problem.Document"] : null;
        if (Document is null)
        {
            return;
        }

        var request = new ClosureRemarksRequest(Remarks?.Trim() ?? string.Empty);
        var ok = await RunActionAsync(() => reconcile ? Api.ReconcileDocumentAsync(Document.Id, request, ct) : Api.CloseDocumentAsync(Document.Id, request, ct));
        if (ok)
        {
            Announce(UserMessage.Success(L.Format(reconcile ? "CloseDoc.Done.Reconciled" : "CloseDoc.Done.Closed", Document.Label)));
            Remarks = null;
        }
    }
}

/// <summary>D-07: the roles that go with an appointment, so the holder's access follows the appointment when it is handed over.</summary>
public sealed partial class AppointmentRolesViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.AppointmentRoles";

    public override string GroupKey => "Nav.Group.Admin";

    public override string? SubtitleKey => "AppRole.Subtitle";

    public ObservableCollection<AppointmentListItem> Appointments { get; } = [];

    public ObservableCollection<RoleListItem> Roles { get; } = [];

    [ObservableProperty]
    public partial AppointmentListItem? Appointment { get; set; }

    [ObservableProperty]
    public partial RoleListItem? Role { get; set; }

    [ObservableProperty]
    public partial string? AppointmentError { get; set; }

    [ObservableProperty]
    public partial string? RoleError { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        Appointments.Clear();
        foreach (var a in (await Api.AppointmentsAsync(new ListQuery(Take: 200, UnitId: UnitId, Sort: "title"), ct)).Items.Where(a => a.IsActive))
        {
            Appointments.Add(a);
        }

        Roles.Clear();
        foreach (var r in (await Api.RolesAsync(new ListQuery(Take: 200, Sort: "name"), ct)).Items.Where(r => r.IsActive))
        {
            Roles.Add(r);
        }

        return true;
    }

    [RelayCommand]
    private Task AttachAsync(CancellationToken ct) => ActAsync(true, ct);

    [RelayCommand]
    private Task DetachAsync(CancellationToken ct) => ActAsync(false, ct);

    private async Task ActAsync(bool attach, CancellationToken ct)
    {
        AppointmentError = Appointment is null ? L["AppRole.Problem.Appointment"] : null;
        RoleError = Role is null ? L["AppRole.Problem.Role"] : null;
        if (Appointment is not { } appointment || Role is not { } role)
        {
            return;
        }

        if (await RunActionAsync(() => attach ? Api.AttachAppointmentRoleAsync(appointment.Id, role.Id, ct) : Api.DetachAppointmentRoleAsync(appointment.Id, role.Id, ct)))
        {
            Announce(UserMessage.Success(L.Format(attach ? "AppRole.Done.Attached" : "AppRole.Done.Detached", role.Name, appointment.Title)));
        }
    }
}

/// <summary>Annex C: an observation made at an inspection, with its risk, the corrective action, who owns it and when it is due.</summary>
public sealed partial class RecordObservationViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.RecordObservation";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Observation.Subtitle";

    public IReadOnlyList<PersonListItem> People => Reference.People;

    [ObservableProperty]
    public partial string? Observation { get; set; }

    [ObservableProperty]
    public partial string? Risk { get; set; }

    [ObservableProperty]
    public partial string? CorrectiveAction { get; set; }

    [ObservableProperty]
    public partial PersonListItem? Owner { get; set; }

    [ObservableProperty]
    public partial DateTime? DueDate { get; set; } = DateTime.Today.AddDays(14);

    [ObservableProperty]
    public partial string? ObservationError { get; set; }

    [ObservableProperty]
    public partial string? RiskError { get; set; }

    [ObservableProperty]
    public partial string? ActionError { get; set; }

    [ObservableProperty]
    public partial string? OwnerError { get; set; }

    [ObservableProperty]
    public partial string? DueError { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    private string _attempt = Guid.NewGuid().ToString("N");

    protected override Task<bool> LoadAsync(CancellationToken ct) => Task.FromResult(true);

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        ObservationError = string.IsNullOrWhiteSpace(Observation) ? L["Observation.Problem.Observation"] : null;
        RiskError = string.IsNullOrWhiteSpace(Risk) ? L["Observation.Problem.Risk"] : null;
        ActionError = string.IsNullOrWhiteSpace(CorrectiveAction) ? L["Observation.Problem.Action"] : null;
        OwnerError = Owner is null ? L["Observation.Problem.Owner"] : null;
        DueError = DueDate is null ? L["Observation.Problem.Due"] : null;
        if (ObservationError is not null || RiskError is not null || ActionError is not null || OwnerError is not null || DueError is not null)
        {
            return;
        }

        var request = new RecordObservationRequest(UnitId, Observation!.Trim(), Risk!.Trim(), CorrectiveAction!.Trim(), Owner!.Id, DateOnly.FromDateTime(DueDate!.Value), null);
        if (await RunActionAsync(() => Api.RecordObservationAsync(request, ct, _attempt)))
        {
            _attempt = Guid.NewGuid().ToString("N");
            Announce(UserMessage.Success(L.Format("Observation.Done", Owner.FullName), L["Observation.Done.Detail"]), L.Format("Observation.Done", Owner.FullName), request.Observation);
            IsDone = true;
        }
    }

    [RelayCommand]
    private void RecordAnother()
    {
        Observation = Risk = CorrectiveAction = null;
        Owner = null;
        IsDone = false;
        ActionMessage = null;
    }
}

/// <summary>Loads the inspection types of SOP section 7 and the section 7.1 checklist, once. Running it again changes nothing.</summary>
public sealed partial class SopStarterViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.SopStarter";

    public override string GroupKey => "Nav.Group.Admin";

    public override string? SubtitleKey => "SopStarter.Subtitle";

    protected override Task<bool> LoadAsync(CancellationToken ct) => Task.FromResult(true);

    [RelayCommand]
    private async Task LoadStarterAsync(CancellationToken ct)
    {
        SopStarterResult? result = null;
        if (await RunActionAsync(async () => result = await Api.LoadSopStarterAsync(ct)) && result is not null)
        {
            Announce(UserMessage.Success(L.Format("SopStarter.Done", result.InspectionTypesAdded, result.ChecklistItemsAdded)));
        }
    }
}

