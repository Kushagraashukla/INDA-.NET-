using CommunityToolkit.Mvvm.ComponentModel;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>
/// Words the API's next-step guidance for people: what happened, what is pending and who must act,
/// in which portal and profile, and whether the signed-in user can act now. Every statement comes
/// from the guidance codes returned by the API; nothing is decided here.
/// </summary>
public sealed partial class GuidanceView(WorkflowGuidance guidance) : ObservableObject
{
    private static Loc L => Loc.Instance;

    public WorkflowGuidance Guidance { get; } = guidance;

    private string Role => Guidance.RequiredRoleName ?? Guidance.RequiredRoleCode ?? L["Guide.SomeoneAuthorised"];

    private string Portal => Guidance.PortalCode is { } p ? L["Portal." + p] : L["Guide.AnyPortal"];

    private string Action => Guidance.StepActionCode is { } a ? L["StepAction." + a] : L[$"Guide.Next.{Guidance.NextActionCode}.Short"];

    /// <summary>What has happened so far (the last decided stage), or null at the start.</summary>
    public string? Happened => Guidance.LastDecisionCode is { } decision && Guidance.LastStepNo is { } step
        ? L.Format("Guide.Happened", step, L["StepAction." + (Guidance.LastStepActionCode ?? "APPROVE")], L["Decision." + decision])
        : null;

    /// <summary>What is pending now and who is responsible.</summary>
    public string Pending => Guidance.NextActionCode switch
    {
        "DECIDE" => L.Format("Guide.Pending.Decide", Action, Role, Portal, Guidance.StepNo ?? 0, Guidance.StepCount ?? 0),
        "NONE" => L["Guide.Pending.None"],
        _ => L.Format($"Guide.Pending.{Guidance.NextActionCode}", Portal),
    };

    /// <summary>Whether and how the signed-in user can take the next action.</summary>
    public string YouCan
    {
        get
        {
            if (Guidance.NextActionCode == "NONE")
            {
                return string.Empty;
            }

            if (Guidance.CanActNow)
            {
                return L["Guide.You.Can"];
            }

            return Guidance.ReasonCode switch
            {
                "apr.maker_checker" or "dmd.demand.not_maker" => L["Guide.You.Maker"],
                "apr.distinct_approvers" => L["Guide.You.Distinct"],
                "dmd.dispatch.by_sending_store" => L["Guide.You.Dispatch"],
                "trx.dispatch.receipt_pending_approval" => L["Guide.You.ReceiptPending"],
                _ when Guidance.RequiredRoleName is null && Guidance.RequiredRoleCode is null => L.Format("Guide.You.SignInPortal", Portal),
                _ => L.Format("Guide.You.SignIn", Role, Portal),
            };
        }
    }

    /// <summary>The sequence of the record: done, current and pending steps with who is responsible.</summary>
    public IReadOnlyList<StepRow> Steps { get; } = [.. guidance.Steps.Select(s => new StepRow(s))];

    public bool IsBlocked => Guidance.Blocked;

    public string? BlockedText => Guidance.ReasonCode == "mnt.acceptance.pending" ? L["Guide.Blocked.Acceptance"] : Guidance.Blocked ? L["Guide.Blocked.Other"] : null;

    public bool CanActNow => Guidance.CanActNow;

    public bool IsComplete => Guidance.NextActionCode == "NONE";
}

/// <summary>One step of the sequence, worded: number, action, responsible office and who did it.</summary>
public sealed record StepRow(GuidanceStep Step)
{
    private static Loc L => Loc.Instance;

    public string Title => L.Format("Step.Title", Step.No, L[$"Step.{Step.Code}"]);

    public string? Responsible => string.Join(" · ", new[] { Step.RoleName, Step.PortalCode is { } p ? L["Portal." + p] : null }.Where(x => x is not null)) is { Length: > 0 } text ? text : null;

    public string? Done => Step.State == "DONE" && (Step.ByName is not null || Step.At is not null)
        ? string.Join(" · ", new[] { Step.ByName, Step.At?.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", L.Culture) }.Where(x => x is not null))
        : null;

    public string State => L[$"StepState.{Step.State}"];

    public string Marker => Step.State switch { "DONE" => "\uE73E", "CURRENT" => "\uE72A", "STOPPED" => "\uE711", _ => "\uEA3A" };

    public bool IsCurrent => Step.State == "CURRENT";
}
