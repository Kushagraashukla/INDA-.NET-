using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;

namespace Inventory.Desktop.ViewModels.Infrastructure;

/// <summary>
/// The plain-language name of the workflow a record belongs to ("Permanent issue", "Return of an issued item", "Daily weapon issue" ...),
/// shown beside every record number so the reader knows why the record exists, whatever its number prefix.
/// </summary>
public static class WorkflowNames
{
    /// <summary>The name for an approval action code, an "All records" workflow code or a document kind (<c>DOC.RECEIPT</c>, <c>TRX.RECEIPT</c>).</summary>
    public static string ForCode(string? code)
    {
        var l = Loc.Instance;
        if (string.IsNullOrEmpty(code))
        {
            return string.Empty;
        }

        var doc = code.StartsWith("DOC.", StringComparison.Ordinal) ? code[4..] : code.StartsWith("TRX.", StringComparison.Ordinal) ? code[4..] : null;
        if (doc is not null && !l[$"Wf.{code}"].StartsWith('['))
        {
            return l[$"Wf.{code}"];
        }

        if (doc is not null)
        {
            var kind = l[$"Kind.{doc}"];
            return l.Format("Wf.StockRecord", kind.StartsWith('[') ? doc.Replace('_', ' ') : kind);
        }

        var text = l[$"Wf.{code}"];
        return text.StartsWith('[') ? code.Replace('_', ' ').Replace('.', ' ') : text;
    }

    /// <summary>The workflow of a pending-work task.</summary>
    public static string ForTask(WorkTask task) => ForCode(task.WorkflowCode ?? task.Kind switch
    {
        "ISSUE" => "DMD.PERMANENT_ISSUE",
        "DEMAND" => "DMD.DEMAND",
        "DUTY" => "DMD.DUTY_INDENT",
        "DISPATCH" => "DISPATCH",
        "ACCEPTANCE" => "ACCEPTANCE",
        var k => k,
    });
}
