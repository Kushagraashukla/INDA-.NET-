namespace Inventory.Application.Common.Errors;

/// <summary>
/// A use case was refused because a business rule or constraint would be broken. The message
/// is written for the operator and contains no internal details.
/// </summary>
public sealed class BusinessRuleException : Exception
{
    public BusinessRuleException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>Stable machine-readable code, e.g. <c>org.unit.level_not_allowed</c>.</summary>
    public string Code { get; }
}
