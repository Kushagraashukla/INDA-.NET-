namespace Inventory.Domain.Modules.Administration;

/// <summary>
/// Language codes allowed in <c>adm_term.language_code</c>. Provisional decision PD-09
/// (English and Hindi); adding a language requires a schema change.
/// </summary>
public static class TermLanguages
{
    public const string English = "en";
    public const string Hindi = "hi";

    public static IReadOnlyList<string> All { get; } = [English, Hindi];
}
