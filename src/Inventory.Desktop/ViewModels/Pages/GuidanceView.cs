using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>
/// Words the API's next-step guidance for people: what happened, what is pending and who must act,
/// in which portal and profile, and whether the signed-in user can act now. Every statement comes
/// from the guidance codes returned by the API; nothing is decided here. Switching profile happens
/// only when the user presses the button, and only to one of their own grants.
/// </summary>
public sealed partial class GuidanceView(WorkflowGuidance guidance, UserSession session) : ObservableObject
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

            if (Guidance.SwitchToUserRoleId is not null)
            {
                return L.Format("Guide.You.Switch", Role);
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

    public bool IsBlocked => Guidance.Blocked;

    public string? BlockedText => Guidance.ReasonCode == "mnt.acceptance.pending" ? L["Guide.Blocked.Acceptance"] : Guidance.Blocked ? L["Guide.Blocked.Other"] : null;

    public bool CanActNow => Guidance.CanActNow;

    public bool CanSwitch => !Guidance.CanActNow && Guidance.SwitchToUserRoleId is not null;

    public bool IsComplete => Guidance.NextActionCode == "NONE";

    /// <summary>Asks the shell to make the suggested grant (one of the user's own) the active profile.</summary>
    [RelayCommand]
    private void SwitchProfile()
    {
        if (Guidance.SwitchToUserRoleId is { } id)
        {
            session.RequestProfileSwitch(id);
        }
    }
}
