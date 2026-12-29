using Inventory.Application.Modules.Ammunition;

namespace Inventory.Api.Endpoints;

internal sealed record AmmUnitQuery(Guid UnitId);

internal sealed record AmmDecisionRequest(string? Remarks);

internal sealed record AmmReasonRequest(string Reason);

internal sealed record AmmAcknowledgeRequest(int QuantityReceived, string? Remarks, IReadOnlyList<AmmDocumentInput>? Documents);

internal sealed record AmmCreateAccountRequest(Guid UnitId, Guid ItemTypeId, string? LotReference);

internal sealed record AmmCompareRequest(string? Remarks);

internal sealed record AmmCheckRequest(int CheckedBalance, string? Remarks);

/// <summary>Ammunition Accounts routes (<c>/api/ammunition</c>). The services decide who may do what; these only bind and return.</summary>
internal static class AmmunitionEndpoints
{
    private static IResult Id(Guid id) => Results.Ok(new IdResponse(id));

    private static IResult Done() => Results.Ok(new CodeResponse("OK"));

    public static void MapAmmunitionEndpoints(this RouteGroupBuilder api)
    {
        var a = api.MapGroup("/ammunition").WithTags("Ammunition accounts");

        a.MapGet("/types", (AmmunitionQueries q, CancellationToken ct) => q.TypesAsync(ct));
        a.MapGet("/overview", ([AsParameters] AmmUnitQuery u, AmmunitionQueries q, CancellationToken ct) => q.OverviewAsync(u.UnitId, ct));
        a.MapGet("/receiving-authorities", ([AsParameters] AmmUnitQuery u, AmmunitionQueries q, CancellationToken ct) => q.ReceivingAuthoritiesAsync(u.UnitId, ct));
        a.MapGet("/tasks", (AmmunitionQueries q, CancellationToken ct) => q.TasksAsync(ct));

        // requirements (stages 1-5)
        a.MapGet("/requirements", ([AsParameters] AmmUnitQuery u, AmmunitionQueries q, CancellationToken ct) => q.RequirementsAsync(u.UnitId, ct));
        a.MapGet("/requirements/{id:guid}", (Guid id, AmmunitionQueries q, CancellationToken ct) => q.RequirementAsync(id, ct));
        a.MapPost("/requirements", async (SubmitRequirement cmd, AmmunitionService s, CancellationToken ct) => Id(await s.SubmitRequirementAsync(cmd, ct).ConfigureAwait(false)));
        a.MapPost("/requirements/{id:guid}/resubmit", async (Guid id, SubmitRequirement cmd, AmmunitionService s, CancellationToken ct) =>
        {
            await s.ResubmitRequirementAsync(id, cmd, ct).ConfigureAwait(false);
            return Done();
        });
        a.MapPost("/requirements/{id:guid}/cancel", async (Guid id, AmmReasonRequest r, AmmunitionService s, CancellationToken ct) =>
        {
            await s.CancelRequirementAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });
        a.MapPost("/requirements/{id:guid}/approve", async (Guid id, AmmDecisionRequest r, AmmunitionService s, CancellationToken ct) =>
        {
            await s.ApproveAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Done();
        });
        a.MapPost("/requirements/{id:guid}/return", async (Guid id, AmmReasonRequest r, AmmunitionService s, CancellationToken ct) =>
        {
            await s.ReturnAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });
        a.MapPost("/issue", async (IssueRounds cmd, AmmunitionService s, CancellationToken ct) => Id(await s.IssueAsync(cmd, ct).ConfigureAwait(false)));
        a.MapPost("/requirements/{id:guid}/acknowledge", async (Guid id, AmmAcknowledgeRequest r, AmmunitionService s, CancellationToken ct) =>
        {
            await s.AcknowledgeAsync(id, r.QuantityReceived, r.Remarks, r.Documents, ct).ConfigureAwait(false);
            return Done();
        });
        a.MapPost("/post-activity", async (PostActivity cmd, AmmunitionService s, CancellationToken ct) =>
        {
            await s.RecordPostActivityAsync(cmd, ct).ConfigureAwait(false);
            return Done();
        });

        // accounts, receipts and transfers
        a.MapGet("/accounts", ([AsParameters] AmmUnitQuery u, AmmunitionQueries q, CancellationToken ct) => q.AccountsAsync(u.UnitId, ct));
        a.MapGet("/accounts/{id:guid}", (Guid id, AmmunitionQueries q, CancellationToken ct) => q.AccountAsync(id, ct));
        a.MapPost("/accounts", async (AmmCreateAccountRequest r, AmmunitionService s, CancellationToken ct) => Id(await s.CreateAccountAsync(r.UnitId, r.ItemTypeId, r.LotReference, ct).ConfigureAwait(false)));
        a.MapPost("/receipts", async (RecordReceipt cmd, AmmunitionService s, CancellationToken ct) => Id(await s.RecordReceiptAsync(cmd, ct).ConfigureAwait(false)));
        a.MapPost("/transfers", async (RecordTransfer cmd, AmmunitionService s, CancellationToken ct) => new { reference = await s.RecordTransferAsync(cmd, ct).ConfigureAwait(false) });

        // reconciliation (stage 6)
        a.MapGet("/reconciliations", ([AsParameters] AmmUnitQuery u, AmmunitionQueries q, CancellationToken ct) => q.ReconciliationsAsync(u.UnitId, ct));
        a.MapGet("/reconciliations/{id:guid}", (Guid id, AmmunitionQueries q, CancellationToken ct) => q.ReconciliationAsync(id, ct));
        a.MapPost("/reconciliations", async (DeclareBalance cmd, AmmunitionService s, CancellationToken ct) => Id(await s.DeclareBalanceAsync(cmd, ct).ConfigureAwait(false)));
        a.MapPost("/reconciliations/{id:guid}/compare", async (Guid id, AmmCompareRequest r, AmmunitionService s, CancellationToken ct) => new { status = await s.CompareAsync(id, r.Remarks, ct).ConfigureAwait(false) });
        a.MapPost("/reconciliations/{id:guid}/check", async (Guid id, AmmCheckRequest r, AmmunitionService s, CancellationToken ct) => new { status = await s.CheckAsync(id, r.CheckedBalance, r.Remarks, ct).ConfigureAwait(false) });

        // printable documents: voucher / expenditure (by requirement id), balance (by account id)
        a.MapGet("/documents/{kind}/{id:guid}", async (string kind, Guid id, AmmunitionQueries q, CancellationToken ct) =>
            Results.Content(await q.DocumentAsync(kind, id, ct).ConfigureAwait(false), "text/html; charset=utf-8"));
    }
}
