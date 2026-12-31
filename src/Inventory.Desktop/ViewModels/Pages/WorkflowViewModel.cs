using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

public enum WorkflowStep
{
    /// <summary>Fill in the details (one efficient form, not a wizard).</summary>
    Enter,

    /// <summary>Check what will happen and to which records, then confirm.</summary>
    Review,

    /// <summary>The API's answer: reference number and status (posted, or waiting for approval).</summary>
    Done,
}

/// <summary>A labelled line of the review summary.</summary>
public sealed record ReviewFact(string Label, string Value, string? Tone = null);

/// <summary>
/// Shared behaviour of the stock workflows: enter → review → done; the effective date and time
/// (no future entries — the API also enforces its back-dating limit); one attempt key per
/// submission so a double click or a retry after a lost answer is answered from the API's
/// idempotency store instead of recording twice; and steps already completed in an attempt (e.g. a
/// draft created before a failed submit) are reused on retry rather than repeated.
/// </summary>
public abstract partial class WorkflowViewModel(PageContext context) : PageViewModel(context)
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnter), nameof(IsReview), nameof(IsDone))]
    public partial WorkflowStep Step { get; set; } = WorkflowStep.Enter;

    [ObservableProperty]
    public partial DateTime? EffectiveDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string EffectiveTime { get; set; } = DateTime.Now.ToString("HHmm", CultureInfo.InvariantCulture);

    [ObservableProperty]
    public partial string? SourceReference { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    /// <summary>Field-level problems found before sending (shown next to the fields and summarised at the top).</summary>
    public ObservableCollection<string> Problems { get; } = [];

    public ObservableCollection<ReviewFact> ReviewFacts { get; } = [];

    [ObservableProperty]
    public partial string? ReviewHeadline { get; set; }

    [ObservableProperty]
    public partial string? ReviewConsequence { get; set; }

    [ObservableProperty]
    public partial string? ResultNumber { get; set; }

    [ObservableProperty]
    public partial string? ResultStatus { get; set; }

    [ObservableProperty]
    public partial string? ResultHeadline { get; set; }

    [ObservableProperty]
    public partial string? ResultDetail { get; set; }

    [ObservableProperty]
    public partial Guid? ResultDocumentId { get; set; }

    public bool IsEnter => Step == WorkflowStep.Enter;

    public bool IsReview => Step == WorkflowStep.Review;

    public bool IsDone => Step == WorkflowStep.Done;

    public bool HasProblems => Problems.Count > 0;

    /// <summary>Key of the current submission attempt (new after success or when the details change).</summary>
    protected string AttemptKey { get; private set; } = NewKey();

    protected string KeyFor(string step) => $"{AttemptKey}:{step}";

    /// <summary>Draft created in this attempt and not yet submitted (reused on retry).</summary>
    protected DocumentCreated? PendingDraft { get; set; }

    private Guid? _acknowledgedDraft;

    protected static string NewKey() => Guid.NewGuid().ToString("N");

    /// <summary>The effective moment in UTC, or null with a problem recorded.</summary>
    protected DateTime? EffectiveAtUtc()
    {
        if (EffectiveDate is null || !TimeOnly.TryParseExact(EffectiveTime.Trim(), ["HHmm", "HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            Problems.Add(L["Workflow.Problem.When"]);
            return null;
        }

        var local = DateTime.SpecifyKind(EffectiveDate.Value.Date + time.ToTimeSpan(), DateTimeKind.Local);
        if (local > DateTime.Now.AddMinutes(1))
        {
            Problems.Add(L["Workflow.Problem.Future"]);
            return null;
        }

        return local.ToUniversalTime();
    }

    public string EffectiveText => EffectiveDate is { } d ? $"{d.ToString("dd MMM yyyy", L.Culture)}, {EffectiveTime}" : "—";

    /// <summary>Checks the form; fills <see cref="Problems"/>.</summary>
    protected abstract void Validate();

    /// <summary>Builds the review summary (what will happen, which records).</summary>
    protected abstract void BuildReview();

    /// <summary>Sends the workflow to the API; sets the Result* properties.</summary>
    protected abstract Task SubmitCoreAsync(CancellationToken ct);

    protected override Task<bool> LoadAsync(CancellationToken ct) => Task.FromResult(true);

    [RelayCommand]
    private void Review()
    {
        Problems.Clear();
        ActionMessage = null;
        Validate();
        OnPropertyChanged(nameof(HasProblems));
        if (Problems.Count > 0)
        {
            return;
        }

        ReviewFacts.Clear();
        BuildReview();
        Step = WorkflowStep.Review;
    }

    [RelayCommand]
    private void BackToEdit()
    {
        Step = WorkflowStep.Enter;
        AttemptKey = NewKey(); // details may change: a new attempt
        PendingDraft = null;
    }

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        var ok = await RunActionAsync(() => SubmitCoreAsync(ct));
        if (ok)
        {
            Step = WorkflowStep.Done;
            AttemptKey = NewKey();
            PendingDraft = null;
            Announce(UserMessage.Success(ResultHeadline ?? string.Empty, ResultDetail), ResultHeadline, ResultNumber);
        }
    }

    [RelayCommand]
    private void StartAnother()
    {
        ResetForm();
        Problems.Clear();
        OnPropertyChanged(nameof(HasProblems));
        ResultNumber = ResultStatus = ResultHeadline = ResultDetail = null;
        ResultDocumentId = null;
        ActionMessage = null;
        EffectiveDate = DateTime.Today;
        EffectiveTime = DateTime.Now.ToString("HHmm", CultureInfo.InvariantCulture);
        Step = WorkflowStep.Enter;
    }

    [RelayCommand]
    private Task OpenResultAsync() => ResultDocumentId is { } id ? NavigateAsync(PageKey.DocumentDetail, id) : Task.CompletedTask;

    /// <summary>Clears the form for another entry of the same kind.</summary>
    protected abstract void ResetForm();

    /// <summary>Submits the pending draft (created in this attempt) and describes the outcome.</summary>
    protected async Task SubmitDraftAsync(string kindKey, CancellationToken ct, Guid? acknowledgedByPersonId = null)
    {
        var draft = PendingDraft!;
        // The receiving party acknowledges before the record is sent (Kote SOP #52, #58, #64); once per draft, also after a retry.
        if (_acknowledgedDraft != draft.DocumentId)
        {
            await Api.AcknowledgePersonAsync(draft.DocumentId, acknowledgedByPersonId, ct, KeyFor("acknowledge"));
            _acknowledgedDraft = draft.DocumentId;
        }

        var result = await Api.SubmitDocumentAsync(draft.DocumentId, ct, KeyFor("submit"));
        ResultDocumentId = draft.DocumentId;
        ResultNumber = draft.DocumentNumber;
        ResultStatus = result.StatusCode;
        var kind = L[kindKey];
        if (result.StatusCode == "POSTED")
        {
            ResultHeadline = L.Format("Workflow.Done.Posted", kind, draft.DocumentNumber);
            ResultDetail = L["Workflow.Done.Posted.Detail"];
        }
        else
        {
            ResultHeadline = L.Format("Workflow.Done.Waiting", kind, draft.DocumentNumber);
            ResultDetail = L["Workflow.Done.Waiting.Detail"];
        }
    }

    protected void Fact(string labelKey, string? value) => ReviewFacts.Add(new ReviewFact(L[labelKey], string.IsNullOrWhiteSpace(value) ? "—" : value));

    protected static int? ParseQuantity(string? text) =>
        int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var q) && q > 0 ? q : null;
}
