using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

public sealed record CustodyRow(CustodyEventView Event)
{
    public string Kind => Localization.Loc.Instance["Kind." + Event.DocumentKindCode];
}

/// <summary>
/// One soldier''s record: details, verification steps, posting history, items held and custody history.
/// Edits, transfer and status change are offered to holders of personnel rights; the API checks them again.
/// </summary>
public sealed partial class PersonViewModel(PageContext context) : PageViewModel(context)
{
    private Guid _id;

    public override string TitleKey => "Soldier.Title";

    public override string GroupKey => "Nav.Group.People";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rank), nameof(PostedTo), nameof(CanEdit), nameof(CanResubmit), nameof(CanTransfer), nameof(IsActive), nameof(StatusToggleLabel), nameof(VerificationStatus), nameof(CanIssue))]
    public partial PersonProfileView? Profile { get; set; }

    [ObservableProperty]
    public partial GuidanceView? Guide { get; set; }

    [ObservableProperty]
    public partial bool IsEditing { get; set; }

    [ObservableProperty]
    public partial string? EditName { get; set; }

    [ObservableProperty]
    public partial string? EditNameLocal { get; set; }

    [ObservableProperty]
    public partial LookupValueView? EditRank { get; set; }

    [ObservableProperty]
    public partial UnitListItem? TransferTo { get; set; }

    public ObservableCollection<CustodyRow> History { get; } = [];

    public IReadOnlyList<LookupValueView> Ranks => Reference.LookupValues("RANK");

    public IReadOnlyList<UnitListItem> TransferUnits => Session.Units.Where(u => u.IsActive && u.Id != Profile?.UnitId).ToList();

    public string Rank => Profile is { } p ? Reference.LookupName(p.RankValueId) : string.Empty;

    public string PostedTo => Profile?.UnitId is { } id ? Session.PathOf(id) : "—";

    /// <summary>Verification of the registration; records needing none count as approved.</summary>
    public string VerificationStatus => Profile?.RegistrationStatus ?? "APPROVED";

    private bool Verified => VerificationStatus == "APPROVED";

    private bool CanManage => Session.Can(Capability.PersonnelManage);

    public bool IsActive => Profile?.StatusCode == "ACTIVE";

    public bool CanEdit => CanManage && VerificationStatus != "PENDING";

    public bool CanTransfer => CanManage && Verified;

    public bool CanResubmit => CanManage && VerificationStatus == "REJECTED";

    public bool CanIssue => Verified && IsActive && Session.Can(Capability.RecordStock);

    public string StatusToggleLabel => L[IsActive ? "Soldier.Deactivate" : "Soldier.Activate"];

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        if (parameter is Guid id)
        {
            _id = id;
        }

        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        await Reference.LoadAsync(ct);
        Profile = await Api.SoldierAsync(_id, ct);
        Guide = new GuidanceView(await Api.GuidanceAsync("per_person", _id, ct));
        History.Clear();
        foreach (var e in Profile.History)
        {
            History.Add(new CustodyRow(e));
        }

        OnPropertyChanged(nameof(TransferUnits));
        return true;
    }

    [RelayCommand]
    private void StartEdit()
    {
        EditName = Profile?.FullName;
        EditNameLocal = Profile?.FullNameLocal;
        EditRank = Ranks.FirstOrDefault(r => r.Id == Profile?.RankValueId);
        IsEditing = true;
    }

    [RelayCommand]
    private void CancelEdit() => IsEditing = false;

    [RelayCommand]
    private async Task SaveAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(EditName) || Profile is null)
        {
            ActionMessage = UserMessage.Validation(L["Personnel.Problem.Register"]);
            return;
        }

        if (await RunActionAsync(() => Api.UpdateSoldierAsync(_id,
                new UpdateSoldier(EditName.Trim(), string.IsNullOrWhiteSpace(EditNameLocal) ? null : EditNameLocal.Trim(), EditRank?.Id, null, Profile.Remarks), ct)))
        {
            IsEditing = false;
            await ReloadAfterAsync(L.Format("Soldier.Saved", EditName), ct);
        }
    }

    [RelayCommand]
    private async Task TransferAsync(CancellationToken ct)
    {
        if (TransferTo is not { } unit || Profile is null)
        {
            ActionMessage = UserMessage.Validation(L["Soldier.Problem.Unit"]);
            return;
        }

        if (!await Dialogs.ConfirmAsync(new ConfirmRequest(L["Soldier.Transfer"], L.Format("Soldier.Transfer.Message", Profile.FullName, Session.PathOf(unit.Id)), L["Soldier.Transfer"])))
        {
            return;
        }

        if (await RunActionAsync(() => Api.TransferSoldierAsync(_id, unit.Id, ct)))
        {
            TransferTo = null;
            await ReloadAfterAsync(L.Format("Soldier.Transferred", Profile.FullName, unit.Name), ct);
        }
    }

    [RelayCommand]
    private async Task ToggleStatusAsync(CancellationToken ct)
    {
        if (Profile is null || !await Dialogs.ConfirmAsync(new ConfirmRequest(StatusToggleLabel, L.Format("Soldier.Status.Message", Profile.FullName), StatusToggleLabel, IsDestructive: IsActive)))
        {
            return;
        }

        var next = IsActive ? "INACTIVE" : "ACTIVE";
        if (await RunActionAsync(() => Api.SetPersonStatusAsync(_id, next, ct)))
        {
            await ReloadAfterAsync(L.Format("Soldier.Saved", Profile.FullName), ct);
        }
    }

    [RelayCommand]
    private async Task ResubmitAsync(CancellationToken ct)
    {
        if (await RunActionAsync(() => Api.ResubmitSoldierAsync(_id, ct)))
        {
            await ReloadAfterAsync(L.Format("Soldier.Resubmitted", Profile!.FullName), ct);
        }
    }

    [RelayCommand]
    private Task IssueAsync() => NavigateAsync(PageKey.Issue, _id);

    [RelayCommand]
    private Task OpenDocumentAsync(CustodyRow? row) => row is null ? Task.CompletedTask : NavigateAsync(PageKey.DocumentDetail, row.Event.DocumentId);

    private async Task ReloadAfterAsync(string message, CancellationToken ct)
    {
        Announce(UserMessage.Success(message), message);
        await LoadSafelyAsync(ct);
    }
}
