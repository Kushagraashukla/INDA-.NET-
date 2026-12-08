namespace Inventory.Domain.Modules.Administration;

/// <summary>
/// Fixed codes allowed in <c>adm_setting.value_type_code</c> (DATABASE_DESIGN T01).
/// </summary>
public static class SettingValueTypes
{
    public const string String = "STRING";
    public const string Integer = "INTEGER";
    public const string Boolean = "BOOLEAN";
    public const string Date = "DATE";
    public const string Time = "TIME";
    public const string Enum = "ENUM";

    public static IReadOnlyList<string> All { get; } = [String, Integer, Boolean, Date, Time, Enum];
}
