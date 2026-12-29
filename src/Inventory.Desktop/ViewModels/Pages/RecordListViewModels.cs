using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

public sealed record PrivateArmRow(Guid Id, string Number, string Owner, string Description, string Serial, string Status, bool IsDeposited);

public sealed record HandoverRow(Guid Id, string Number, string Appointment, string Outgoing, string Incoming, string Status, DateTime InitiatedAt)
{
    public bool IsOpen => Status is not ("ACCEPTED" or "DISPUTED");

    public bool IsInitiated => Status == "INITIATED";
}

/// <summary>Privately owned arms kept on the unit's register: who owns them and whether they are in the unit's custody (Kote SOP register 18).</summary>
public sealed partial class PrivateArmsViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.PrivateArms";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "PrivateArm.ListSubtitle";

    public ObservableCollection<PrivateArmRow> Arms { get; } = [];

    [ObservableProperty]
    public partial PrivateArmRow? Selected { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var page = await Api.PrivateArmsAsync(new ListQuery(Take: 200, Sort: "armNumber", UnitId: UnitId), ct);
        Arms.Clear();
        foreach (var a in page.Items)
        {
            Arms.Add(new PrivateArmRow(a.Id, a.ArmNumber, a.OwnerName, a.Description, a.SerialNumber, a.StatusCode, a.IsDeposited));
        }

        return true;
    }

    [RelayCommand]
    private Task RegisterAsync() => NavigateAsync(PageKey.RegisterPrivateArm);

    [RelayCommand]
    private Task DepositAsync(CancellationToken ct) => MoveAsync(true, ct);

    [RelayCommand]
    private Task WithdrawAsync(CancellationToken ct) => MoveAsync(false, ct);

    private async Task MoveAsync(bool deposit, CancellationToken ct)
    {
        if (Selected is not { } arm || arm.IsDeposited == deposit)
        {
            return;
        }

        var key = deposit ? "PrivateArm.Deposit" : "PrivateArm.Withdraw";
        var remarks = await Dialogs.PromptAsync(new PromptRequest(L[key + ".Title"], L.Format(key + ".Message", arm.Number), L["PrivateArm.Remarks"], L[key + ".Confirm"]));
        if (remarks is null)
        {
            return;
        }

        if (await RunActionAsync(() => deposit ? Api.DepositPrivateArmAsync(arm.Id, remarks, ct) : Api.WithdrawPrivateArmAsync(arm.Id, remarks, ct)))
        {
            Announce(UserMessage.Success(L.Format(key + ".Done", arm.Number)));
            await LoadSafelyAsync(ct);
        }
    }
}

/// <summary>Handovers of an appointment: the incoming holder accepts or disputes after the verification has been done.</summary>
public sealed partial class HandoversViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Handovers";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Handover.ListSubtitle";

    public ObservableCollection<HandoverRow> Handovers { get; } = [];

    public ObservableCollection<ChoiceRow> Verifications { get; } = [];

    [ObservableProperty]
    public partial HandoverRow? Selected { get; set; }

    [ObservableProperty]
    public partial ChoiceRow? Verification { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        Verifications.Clear();
        foreach (var v in (await Api.VerificationsAsync(new ListQuery(Take: 100, Sort: "startedAt", Desc: true, UnitId: UnitId), ct)).Items.Where(v => v.StatusCode == "COMPLETED"))
        {
            Verifications.Add(new ChoiceRow(v.Id, $"{v.VerificationNumber} — {v.StartedAt:yyyy-MM-dd}"));
        }

        var page = await Api.HandoversAsync(new ListQuery(Take: 200, Sort: "initiatedAt", Desc: true, UnitId: UnitId), ct);
        Handovers.Clear();
        foreach (var h in page.Items)
        {
            Handovers.Add(new HandoverRow(h.Id, h.HandoverNumber, h.AppointmentTitle, h.OutgoingName, h.IncomingName, h.StatusCode, h.InitiatedAt));
        }

        return true;
    }

    [RelayCommand]
    private async Task LinkCountAsync(CancellationToken ct)
    {
        if (Selected is not { IsInitiated: true } h || Verification is not { } count)
        {
            return;
        }

        if (await RunActionAsync(() => Api.LinkHandoverVerificationAsync(h.Id, count.Id, ct)))
        {
            Announce(UserMessage.Success(L.Format("Handover.Link.Done", h.Number)));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task AcceptAsync(CancellationToken ct)
    {
        if (Selected is not { IsOpen: true } h)
        {
            return;
        }

        var remarks = await Dialogs.PromptAsync(new PromptRequest(L["Handover.Accept.Title"], L.Format("Handover.Accept.Message", h.Number), L["Handover.Remarks"], L["Handover.Accept.Confirm"]));
        if (remarks is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.AcceptHandoverAsync(h.Id, remarks, ct)))
        {
            Announce(UserMessage.Success(L.Format("Handover.Accept.Done", h.Number)));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task DisputeAsync(CancellationToken ct)
    {
        if (Selected is not { IsOpen: true } h)
        {
            return;
        }

        var remarks = await Dialogs.PromptAsync(new PromptRequest(L["Handover.Dispute.Title"], L.Format("Handover.Dispute.Message", h.Number), L["Handover.Remarks"], L["Handover.Dispute.Confirm"], IsDestructive: true));
        if (remarks is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.DisputeHandoverAsync(h.Id, remarks, ct)))
        {
            Announce(UserMessage.Success(L.Format("Handover.Dispute.Done", h.Number)));
            await LoadSafelyAsync(ct);
        }
    }
}

public sealed record FiringRow(Guid Id, string Number, DateTime TrainingDate, string Purpose, string Order, string Status, int? Issued, int? Expended, int? Returned, bool PreCleaned, bool PostCleaned, string NextStep);

public sealed record ChoiceRow(Guid Id, string Label);

/// <summary>Training firings: link the inspection before issue, the issue of rounds, and close with the return and the inspection after (Kote SOP W-07).</summary>
public sealed partial class FiringsViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Firings";

    public override string GroupKey => "Nav.Group.Maintenance";

    public override string? SubtitleKey => "Firing.ListSubtitle";

    public ObservableCollection<FiringRow> Firings { get; } = [];

    public ObservableCollection<ChoiceRow> Inspections { get; } = [];

    public ObservableCollection<ChoiceRow> Cleanings { get; } = [];

    public ObservableCollection<ChoiceRow> IssueDocuments { get; } = [];

    public ObservableCollection<ChoiceRow> ReturnDocuments { get; } = [];

    [ObservableProperty]
    public partial FiringRow? Selected { get; set; }

    [ObservableProperty]
    public partial ChoiceRow? Inspection { get; set; }

    [ObservableProperty]
    public partial ChoiceRow? Cleaning { get; set; }

    [ObservableProperty]
    public partial ChoiceRow? IssueDocument { get; set; }

    [ObservableProperty]
    public partial ChoiceRow? ReturnDocument { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var firings = await Api.FiringsAsync(new ListQuery(Take: 200, Sort: "trainingDate", Desc: true, UnitId: UnitId), ct);
        var keep = Selected?.Id;
        Firings.Clear();
        foreach (var f in firings.Items)
        {
            Firings.Add(new FiringRow(f.Id, f.FiringNumber, f.TrainingDate, f.Purpose, f.AuthorityReference, f.StatusCode, f.IssuedQuantity, f.ExpendedQuantity, f.ReturnedQuantity,
                f.PreCleaningId is not null, f.PostCleaningId is not null, L[NextStepKey(f)]));
        }

        Selected = keep is { } id ? Firings.FirstOrDefault(r => r.Id == id) : null;

        var cleaningTypes = (await Api.InspectionTypesAsync(ct)).Where(t => t.TypeCode is PreCleaningType or PostCleaningType).Select(t => t.Id).ToHashSet();
        var submitted = (await Api.InspectionsAsync(new ListQuery(Take: 100, Sort: "inspectedAt", Desc: true, UnitId: UnitId), ct)).Items
            .Where(i => i.StatusCode is "SUBMITTED" or "APPROVED").ToList();
        Fill(Inspections, submitted.Where(i => !cleaningTypes.Contains(i.InspectionTypeId)).Select(i => new ChoiceRow(i.Id, $"{i.InspectionNumber} — {i.InspectedAt:yyyy-MM-dd}")));
        Fill(Cleanings, submitted.Where(i => cleaningTypes.Contains(i.InspectionTypeId)).Select(i => new ChoiceRow(i.Id, $"{i.InspectionNumber} — {i.InspectedAt:yyyy-MM-dd}")));
        Fill(IssueDocuments, await PostedAsync("DUTY_OUT", ct));
        Fill(ReturnDocuments, await PostedAsync("DUTY_IN", ct));
        return true;
    }

    private const string PreCleaningType = "PRE_FIRING_CLEANING";
    private const string PostCleaningType = "POST_FIRING_CLEANING";

    private static string NextStepKey(FiringListItem f) => f.StatusCode switch
    {
        "PLANNED" => "Firing.Next.Pre",
        "PRE_INSPECTED" when f.PreCleaningId is null => "Firing.Next.PreClean",
        "PRE_INSPECTED" => "Firing.Next.Issue",
        "ISSUED" when f.PostCleaningId is null => "Firing.Next.PostClean",
        "ISSUED" => "Firing.Next.Close",
        _ => "Firing.Next.Done",
    };

    private async Task<IEnumerable<ChoiceRow>> PostedAsync(string kind, CancellationToken ct) =>
        (await Api.DocumentsAsync(new ListQuery(Take: 100, Sort: "effectiveAt", Desc: true, UnitId: UnitId, Kind: kind, Status: "POSTED"), ct)).Items
            .Select(d => new ChoiceRow(d.Id, $"{d.DocumentNumber} — {d.EffectiveAt:yyyy-MM-dd}"));

    private static void Fill(ObservableCollection<ChoiceRow> target, IEnumerable<ChoiceRow> rows)
    {
        target.Clear();
        foreach (var row in rows)
        {
            target.Add(row);
        }
    }

    [RelayCommand]
    private Task StartAsync() => NavigateAsync(PageKey.StartFiring);

    [RelayCommand]
    private async Task LinkPreInspectionAsync(CancellationToken ct)
    {
        if (Selected is not { Status: "PLANNED" } f || Inspection is not { } inspection)
        {
            return;
        }

        if (await RunActionAsync(() => Api.LinkFiringPreInspectionAsync(f.Id, inspection.Id, ct)))
        {
            Announce(UserMessage.Success(L.Format("Firing.Pre.Done", f.Number)));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task LinkPreCleaningAsync(CancellationToken ct)
    {
        if (Selected is not { Status: "PRE_INSPECTED", PreCleaned: false } f || Cleaning is not { } cleaning)
        {
            return;
        }

        if (await RunActionAsync(() => Api.LinkFiringPreCleaningAsync(f.Id, cleaning.Id, ct)))
        {
            Announce(UserMessage.Success(L.Format("Firing.PreClean.Done", f.Number)));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task LinkPostCleaningAsync(CancellationToken ct)
    {
        if (Selected is not { Status: "ISSUED", PostCleaned: false } f || Cleaning is not { } cleaning)
        {
            return;
        }

        if (await RunActionAsync(() => Api.LinkFiringPostCleaningAsync(f.Id, cleaning.Id, ct)))
        {
            Announce(UserMessage.Success(L.Format("Firing.PostClean.Done", f.Number)));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task PrintRecordAsync(CancellationToken ct)
    {
        if (Selected is not { } f)
        {
            return;
        }

        DownloadedFile? file = null;
        if (await RunActionAsync(async () => file = await Api.FiringRecordAsync(f.Id, ct)) && file is not null)
        {
            var path = await Dialogs.SaveFileAsync($"FiringRecord_{f.Number.Replace('/', '-')}.html", file.Content);
            if (path is not null)
            {
                Announce(UserMessage.Success(L.Format("Firing.Record.Saved", f.Number), path));
                Dialogs.OpenFile(path);
            }
        }
    }

    [RelayCommand]
    private async Task LinkIssueAsync(CancellationToken ct)
    {
        if (Selected is not { Status: "PRE_INSPECTED" } f || IssueDocument is not { } document)
        {
            return;
        }

        if (await RunActionAsync(() => Api.LinkFiringIssueAsync(f.Id, document.Id, ct)))
        {
            Announce(UserMessage.Success(L.Format("Firing.Issue.Done", f.Number)));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task CloseAsync(CancellationToken ct)
    {
        if (Selected is not { Status: "ISSUED" } f || ReturnDocument is not { } document || Inspection is not { } inspection)
        {
            return;
        }

        CodeResponse? result = null;
        if (await RunActionAsync(async () => result = await Api.CloseFiringAsync(f.Id, document.Id, inspection.Id, ct)))
        {
            var balanced = result?.Status == "CLOSED";
            Announce(balanced ? UserMessage.Success(L.Format("Firing.Close.Done", f.Number)) : UserMessage.Success(L.Format("Firing.Close.Mismatch", f.Number), L["Firing.Close.Mismatch.Detail"]));
            await LoadSafelyAsync(ct);
        }
    }
}
