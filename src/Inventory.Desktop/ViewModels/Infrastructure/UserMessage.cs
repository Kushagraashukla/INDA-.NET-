using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;

namespace Inventory.Desktop.ViewModels.Infrastructure;

public enum MessageSeverity
{
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>
/// A message for the operator in three parts — what happened, why (if known), what to do next —
/// plus a reference (trace id) for support. Never contains stack traces or technical details.
/// </summary>
public sealed record UserMessage(string Title, string? Detail, string? Next, MessageSeverity Severity = MessageSeverity.Error, string? Reference = null)
{
    public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);

    public bool HasNext => !string.IsNullOrWhiteSpace(Next);

    public bool HasReference => !string.IsNullOrWhiteSpace(Reference);

    /// <summary>Translates an API failure into plain language. Business-rule titles come from the API, which writes them for operators.</summary>
    public static UserMessage From(ApiException error, string? unitName = null)
    {
        ArgumentNullException.ThrowIfNull(error);
        var l = Loc.Instance;
        var reference = error.TraceId is null ? null : l.Format("Error.Reference", error.TraceId);
        return error.Kind switch
        {
            ApiErrorKind.Network => new(l["Error.Network.Title"], l["Error.Network.Why"], l["Error.Network.Next"]),
            ApiErrorKind.Unauthorized => new(l["Error.Session.Title"], l["Error.Session.Why"], l["Error.Session.Next"], MessageSeverity.Warning),
            ApiErrorKind.Forbidden => new(
                unitName is null ? l["Error.Forbidden.Title"] : l.Format("Error.Forbidden.TitleUnit", unitName),
                l["Error.Forbidden.Why"], l["Error.Forbidden.Next"], MessageSeverity.Warning, reference),
            ApiErrorKind.Rule when error.Code == "idn.password.change_required" =>
                new(l["Error.PasswordChange.Title"], null, l["Error.PasswordChange.Next"], MessageSeverity.Warning),
            ApiErrorKind.Rule => new(error.Title ?? l["Error.Rule.Title"], null, l["Error.Rule.Next"], MessageSeverity.Error, reference),
            ApiErrorKind.NotFound => new(l["Error.NotFound.Title"], l["Error.NotFound.Why"], l["Error.NotFound.Next"], MessageSeverity.Warning, reference),
            ApiErrorKind.Conflict => new(error.Title ?? l["Error.Conflict.Title"], l["Error.Conflict.Why"], l["Error.Conflict.Next"], MessageSeverity.Warning, reference),
            _ => new(l["Error.Server.Title"], l["Error.Server.Why"], l["Error.Server.Next"], MessageSeverity.Error, reference),
        };
    }

    public static UserMessage Success(string title, string? detail = null) => new(title, detail, null, MessageSeverity.Success);

    public static UserMessage Validation(string title) => new(title, null, Loc.Instance["Error.Rule.Next"], MessageSeverity.Error);
}
