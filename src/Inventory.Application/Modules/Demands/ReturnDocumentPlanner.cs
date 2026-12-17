namespace Inventory.Application.Modules.Demands;

/// <summary>An issue line to be returned, with the facts that decide which RETURN document it belongs on.</summary>
public sealed record ReturnPlanLine(Guid IssueLineId, Guid IssueDocumentId, bool IsAmmunition);

/// <summary>One RETURN document to create: its lines, in the order they were given.</summary>
public sealed record PlannedReturnDocument(Guid IssueDocumentId, bool IsAmmunition, IReadOnlyList<Guid> IssueLineIds);

/// <summary>
/// Pure grouping of the lines of one W3 request into the RETURN documents the existing engine needs. It creates nothing and moves no
/// stock. Rules, both taken from existing behaviour: (1) lines of different issue documents go on different RETURN documents, as
/// <c>AssignmentService.CreateReturnAsync</c> builds one per assignment (the engine could carry several, but the per-document
/// handlers and acknowledgement are proven one issue at a time); (2) when the setting <c>SeparateAmmunitionAccount</c> is on (the
/// caller reads it), ammunition is never mixed with other stores on a document (<c>trx.account.mixed</c>).
/// </summary>
public static class ReturnDocumentPlanner
{
    public static IReadOnlyList<PlannedReturnDocument> Plan(IReadOnlyCollection<ReturnPlanLine> lines, bool separateAmmunition)
    {
        ArgumentNullException.ThrowIfNull(lines);
        Common.Errors.Guard.Rule(lines.Count > 0, "ret.plan.no_lines", "There are no lines to plan.");
        Common.Errors.Guard.Rule(lines.All(l => l.IssueLineId != Guid.Empty && l.IssueDocumentId != Guid.Empty), "ret.plan.bad_reference", "Every line needs an issue line and an issue document.");
        Common.Errors.Guard.Rule(lines.Select(l => l.IssueLineId).Distinct().Count() == lines.Count, "ret.line.duplicate", "An issue line can appear only once in a return request.");

        return lines
            .GroupBy(l => (l.IssueDocumentId, Ammunition: separateAmmunition && l.IsAmmunition))
            .Select(g => new PlannedReturnDocument(g.Key.IssueDocumentId, g.Key.Ammunition, g.Select(l => l.IssueLineId).ToList()))
            .ToList();
    }
}
