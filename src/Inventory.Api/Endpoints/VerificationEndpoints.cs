using Inventory.Application.Modules.Inspections;

namespace Inventory.Api.Endpoints;

internal sealed record VerUnitQuery(Guid UnitId);

internal sealed record ExceptionQuery(Guid UnitId, bool? OpenOnly);

internal sealed record OccurrenceListQuery(
    Guid UnitId, string? View, string? Status, Guid? TypeId, string? Frequency, Guid? InspectorId, DateOnly? From, DateOnly? To, string? Search);

internal sealed record ObservationListQuery(Guid? UnitId, string? View, string? Search);

internal sealed record ReportListQuery(
    Guid UnitId, Guid? TypeId, string? Frequency, string? Status, DateOnly? From, DateOnly? To, Guid? InspectorId, bool? OpenObservationsOnly);

internal sealed record SuspendRequest(bool Suspended, string Reason);

internal sealed record GenerateRequest(Guid UnitId);

internal sealed record AssignInspectorRequest(Guid InspectorUserId, string? Reason);

internal sealed record ReassignRequest(string Role, Guid UserId, string Reason);

internal sealed record PreliminaryRequest(IReadOnlyList<ResponseInput> Responses, string? Remarks);

internal sealed record CloseRequest(bool Confirmed, string? Remarks);

internal sealed record CheckAssignmentsRequest(Guid UnitId);

internal sealed record VerReasonRequest(string Reason);

internal sealed record RemarksRequest(string? Remarks);

internal sealed record SaveResponsesRequest(IReadOnlyList<ResponseInput> Responses, string? SummaryRemarks);

internal sealed record AssignOwnerRequest(Guid OwnerUserId, DateOnly TargetDate);

internal sealed record VerNoteRequest(string Note);

internal sealed record WithdrawAuthorityRequest(string Reason);

internal sealed record ClosureRequest(string Remarks, string EvidenceReference);

/// <summary>Inspection &amp; Verification routes (<c>/api/verification</c>). All checks happen in the services; these only bind and return.</summary>
internal static class VerificationEndpoints
{
    private static IResult Id(Guid id) => Results.Ok(new IdResponse(id));

    private static IResult Done() => Results.Ok(new CodeResponse("OK"));

    public static void MapVerificationEndpoints(this RouteGroupBuilder api)
    {
        var v = api.MapGroup("/verification").WithTags("Inspection and verification");

        // reference and overview
        v.MapGet("/types", (VerificationQueries q, CancellationToken ct) => q.TypesAsync(ct));
        v.MapGet("/overview", ([AsParameters] VerUnitQuery u, VerificationQueries q, CancellationToken ct) => q.OverviewAsync(u.UnitId, ct));
        v.MapGet("/appointments", ([AsParameters] VerUnitQuery u, VerificationQueries q, CancellationToken ct) => q.AppointmentsAsync(u.UnitId, ct));
        v.MapGet("/people", ([AsParameters] VerUnitQuery u, VerificationQueries q, CancellationToken ct) => q.PeopleAsync(u.UnitId, ct));

        // authority / appointment configuration
        v.MapGet("/authorities", (VerificationQueries q, CancellationToken ct) => q.AuthoritiesAsync(ct));
        v.MapPost("/authorities", async (RecordAuthority cmd, VerificationService s, CancellationToken ct) => Id(await s.RecordAuthorityAsync(cmd, ct).ConfigureAwait(false)));
        v.MapPost("/authorities/{id:guid}/withdraw", async (Guid id, WithdrawAuthorityRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.WithdrawAuthorityAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });

        // schedules and generation
        v.MapGet("/schedules", ([AsParameters] VerUnitQuery u, VerificationQueries q, CancellationToken ct) => q.SchedulesAsync(u.UnitId, ct));
        v.MapPost("/schedules", async (CreateVerificationSchedule cmd, VerificationService s, CancellationToken ct) => Id(await s.CreateScheduleAsync(cmd, ct).ConfigureAwait(false)));
        v.MapPut("/schedules/{id:guid}", async (Guid id, UpdateVerificationSchedule cmd, VerificationService s, CancellationToken ct) =>
        {
            await s.UpdateScheduleAsync(id, cmd, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/schedules/{id:guid}/suspend", async (Guid id, SuspendRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.SetScheduleSuspendedAsync(id, r.Suspended, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/generate", async (GenerateRequest r, VerificationService s, CancellationToken ct) => Results.Ok(await s.GenerateNowAsync(r.UnitId, ct).ConfigureAwait(false)));
        v.MapGet("/exceptions", ([AsParameters] ExceptionQuery e, VerificationQueries q, CancellationToken ct) => q.ExceptionsAsync(e.UnitId, e.OpenOnly ?? true, ct));
        v.MapPost("/exceptions/{id:guid}/resolve", async (Guid id, VerificationService s, CancellationToken ct) =>
        {
            await s.ResolveExceptionAsync(id, ct).ConfigureAwait(false);
            return Done();
        });

        // occurrences
        v.MapPost("/special", async (RequestSpecialInspection cmd, VerificationService s, CancellationToken ct) => Id(await s.RequestSpecialAsync(cmd, ct).ConfigureAwait(false)));
        v.MapGet("/occurrences", ([AsParameters] OccurrenceListQuery o, VerificationQueries q, CancellationToken ct) =>
            q.OccurrencesAsync(new VerOccurrenceQuery(o.UnitId, o.View, o.Status, o.TypeId, o.Frequency, o.InspectorId, o.From, o.To, o.Search), ct));
        v.MapGet("/occurrences/{id:guid}", (Guid id, VerificationQueries q, CancellationToken ct) => q.DetailAsync(id, ct));
        v.MapGet("/occurrences/{id:guid}/context", (Guid id, VerificationQueries q, CancellationToken ct) => q.ContextAsync(id, ct));
        v.MapGet("/occurrences/{id:guid}/candidates", (Guid id, VerificationQueries q, CancellationToken ct) => q.CandidatesAsync(id, ct));
        v.MapGet("/inspector-candidates", (Guid unitId, Guid typeId, VerificationQueries q, CancellationToken ct) => q.InspectorCandidatesAsync(typeId, unitId, ct));
        v.MapPost("/occurrences/{id:guid}/assign", async (Guid id, AssignInspectorRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.AssignAsync(id, r.InspectorUserId, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/cancel", async (Guid id, VerReasonRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.CancelAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/start", async (Guid id, VerificationService s, CancellationToken ct) =>
        {
            await s.StartAsync(id, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/responses", async (Guid id, SaveResponsesRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.SaveResponsesAsync(id, r.Responses ?? [], r.SummaryRemarks, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/submit", async (Guid id, VerificationService s, CancellationToken ct) =>
        {
            await s.SubmitAsync(id, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/review/start", async (Guid id, VerificationService s, CancellationToken ct) =>
        {
            await s.StartReviewAsync(id, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/review/return", async (Guid id, VerReasonRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.ReturnReportAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/review/accept", async (Guid id, RemarksRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.AcceptReportAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/close", async (Guid id, CloseRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.CloseAsync(id, r.Confirmed, r.Remarks, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/assign-team", async (Guid id, AssignTeam r, VerificationService s, CancellationToken ct) =>
        {
            await s.AssignTeamAsync(id, r, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/reassign", async (Guid id, ReassignRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.ReassignAsync(id, r.Role, r.UserId, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/preliminary", async (Guid id, PreliminaryRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.SavePreliminaryAsync(id, r.Responses ?? [], r.Remarks, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/occurrences/{id:guid}/preliminary/submit", async (Guid id, VerificationService s, CancellationToken ct) =>
        {
            await s.SubmitPreliminaryAsync(id, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/check-assignments", async (CheckAssignmentsRequest r, VerificationService s, CancellationToken ct) => new { raised = await s.CheckAssignmentsAsync(r.UnitId, ct).ConfigureAwait(false) });
        v.MapGet("/authority-candidates", (string responsibility, Guid typeId, Guid unitId, VerificationQueries q, CancellationToken ct) => q.AuthorityCandidatesAsync(responsibility, typeId, unitId, ct));
        v.MapGet("/schedule-preview", (Guid typeId, string frequency, DateOnly startDate, Guid unitId, int? leadDays, VerificationQueries q, CancellationToken ct) => q.SchedulePreviewAsync(typeId, frequency, startDate, unitId, leadDays, ct));
        v.MapGet("/requests", (Guid? unitId, VerificationQueries q, CancellationToken ct) => q.RequestsAsync(unitId, ct));

        // observations and corrective actions
        v.MapGet("/observations", ([AsParameters] ObservationListQuery o, VerificationQueries q, CancellationToken ct) =>
            q.ObservationsAsync(new VerObservationQuery(o.UnitId, o.View, o.Search), ct));
        v.MapPost("/observations", async (SaveObservation cmd, VerificationService s, CancellationToken ct) => Id(await s.SaveObservationAsync(cmd, ct).ConfigureAwait(false)));
        v.MapPost("/observations/{id:guid}/withdraw", async (Guid id, VerReasonRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.WithdrawObservationAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/observations/{id:guid}/owner", async (Guid id, AssignOwnerRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.AssignOwnerAsync(id, r.OwnerUserId, r.TargetDate, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/observations/{id:guid}/start", async (Guid id, VerificationService s, CancellationToken ct) =>
        {
            await s.StartActionAsync(id, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapGet("/observations/{id:guid}/history", (Guid id, VerificationQueries q, CancellationToken ct) => q.ObservationHistoryAsync(id, ct));
        v.MapPost("/observations/{id:guid}/progress", async (Guid id, VerNoteRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.RecordProgressAsync(id, r.Note, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/observations/{id:guid}/closure", async (Guid id, ClosureRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.SubmitClosureAsync(id, r.Remarks, r.EvidenceReference, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/observations/{id:guid}/verification/start", async (Guid id, VerificationService s, CancellationToken ct) =>
        {
            await s.StartClosureVerificationAsync(id, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/observations/{id:guid}/verify", async (Guid id, RemarksRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.VerifyClosureAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/observations/{id:guid}/return", async (Guid id, VerReasonRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.ReturnActionAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });
        v.MapPost("/observations/{id:guid}/reopen", async (Guid id, VerReasonRequest r, VerificationService s, CancellationToken ct) =>
        {
            await s.ReopenAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Done();
        });

        // register and reports
        v.MapGet("/report", ([AsParameters] ReportListQuery r, VerificationQueries q, CancellationToken ct) =>
            q.ReportAsync(new VerReportQuery(r.UnitId, r.TypeId, r.Frequency, r.Status, r.From, r.To, r.InspectorId, r.OpenObservationsOnly ?? false), ct));
    }
}
