using Inventory.Application.Common.Errors;

namespace Inventory.Application.Modules.Identity;

/// <summary>
/// Password acceptance rules. The minimum length is a provisional default (no client
/// password policy is documented); the maximum bounds hashing cost.
/// </summary>
public static class PasswordRules
{
    public const int MinimumLength = 8;
    public const int MaximumLength = 128;

    public static void Validate(string? password)
    {
        if (password is null || password.Length < MinimumLength || password.Length > MaximumLength)
        {
            throw new BusinessRuleException(
                "idn.password.length",
                $"The password must be between {MinimumLength} and {MaximumLength} characters long.");
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            throw new BusinessRuleException("idn.password.blank", "The password cannot consist of spaces only.");
        }
    }
}
