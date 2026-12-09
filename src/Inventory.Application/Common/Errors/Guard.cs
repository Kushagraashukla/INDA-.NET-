namespace Inventory.Application.Common.Errors;

/// <summary>Input checks shared by use cases; failures become <see cref="BusinessRuleException"/>.</summary>
internal static class Guard
{
    public static string Required(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new BusinessRuleException("validation.required", $"{field} is required.");
        }

        return value.Trim();
    }

    public static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static void Period(DateOnly from, DateOnly? to, string field)
    {
        if (to is not null && to < from)
        {
            throw new BusinessRuleException("validation.period", $"{field}: the end date cannot be before the start date.");
        }
    }

    public static T Found<T>(T? entity, string name, Guid id)
        where T : class =>
        entity ?? throw new NotFoundException(name, id);

    public static void Rule(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new BusinessRuleException(code, message);
        }
    }
}
