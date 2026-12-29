using Inventory.Api.Security;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Installation;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Application.Modules.Registration;
using Inventory.Application.Modules.Receipts;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Modules.Reporting;
using Inventory.Application.Modules.Transactions;
using Inventory.Application.Queries;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Api.Endpoints;

internal sealed record IdResponse(Guid Id);

internal sealed record CodeResponse(string Status);

/// <summary>Query-string paging, sorting and filtering shared by list endpoints.</summary>
internal sealed record ListQuery(
    int? Skip, int? Take, string? Sort, bool? Desc, Guid? UnitId, string? Status, string? Kind, string? Search, DateTime? From, DateTime? To, Guid? UserId)
{
    public PageRequest Page => new(Skip ?? 0, Take ?? PageRequest.DefaultTake, Sort, Desc ?? false);

    public ListFilter Filter => new(UnitId, Status, Kind, Search, From, To, UserId);
}

internal sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

internal sealed record ResetPasswordRequest(string TemporaryPassword);

internal sealed record StatusRequest(string StatusCode);

internal sealed record PermissionRequest(string PermissionCode);

internal sealed record EndDateRequest(DateOnly Date);

internal sealed record LevelRuleRequest(Guid ParentLevelTypeId, Guid ChildLevelTypeId);

internal sealed record MoveUnitRequest(Guid NewParentUnitId);

internal sealed record UnitLevelRequest(Guid LevelTypeId);

internal sealed record TeamMemberRequest(Guid PersonId, DateOnly FromDate);

internal sealed record ClearFlagRequest(string ClearanceRemarks);

internal sealed record SetAssignmentModeRequest(string ModeCode);
internal sealed record MoveCategoryRequest(Guid? NewParentCategoryId);

internal sealed record ReceiptReasonRequest(string Reason);
internal sealed record ReceiptAttachmentRequest(string FileName, byte[] Content);

internal sealed record ReceiptParticipateRequest(string? Remarks);

internal sealed record SerializedItemRequest(Guid ItemTypeId, string SerialNumber, string? Remarks, Guid? ReceivingUnitId = null, string? ChcNumber = null, string? ManufacturerSerial = null);

internal sealed record IdentifierRequest(Guid IdentifierTypeValueId, string IdentifierValue);

internal sealed record ReasonRequest(string Reason);
internal sealed record PermanentIssueListQuery(Guid UnitId, string? Stage, int? Skip, int? Take);
internal sealed record SoldierSearchQuery(Guid UnitId, string? Search, int? Take);
internal sealed record UnitQuery(Guid UnitId);

internal sealed record DutyListQuery(Guid UnitId, string? Status);

internal sealed record DutyAvailableQuery(Guid ItemTypeId);

internal sealed record DutyUnitAvailableQuery(Guid UnitId, Guid ItemTypeId);

internal sealed record DutyDayQuery(Guid UnitId, DateOnly? Date);

internal sealed record DutyDocumentQuery(Guid? UnitId, Guid? Id, DateOnly? Date);

internal sealed record DutyDefectRequest(string Description, Guid? DefectTypeValueId);

/// <summary>Who acknowledges an issue or return: the soldier (a person record). Empty for a receipt.</summary>
internal sealed record AcknowledgeRequest(Guid? PersonId);

internal sealed record PeriodRequest(Guid UnitId, DateOnly StartDate, DateOnly EndDate);

internal sealed record NextPeriodRequest(Guid UnitId);

internal sealed record ReturnRequest(DateTime EffectiveAt, IReadOnlyList<ReturnLineInput> Lines);

/// <summary><see cref="Decision"/> (APPROVED, REJECTED or RETURNED) takes precedence over <see cref="Approve"/> when given.</summary>
internal sealed record DecisionRequest(bool Approve, string? Remarks, string? Decision = null);

internal sealed record DispatchLinkRequest(Guid DispatchDocumentId);

internal sealed record ImageRequest(byte[] Content, string SourceNote);

internal sealed record TransferRequest(Guid UnitId);

internal sealed record DemandListQuery(Guid UnitId, string? Status, int? Skip, int? Take);

internal sealed record InspectionTypeRequest(string TypeCode, string Name, int? FrequencyMonths);

internal sealed record TemplateRequest(string TemplateCode, Guid InspectionTypeId, Guid? ItemCategoryId, string Name);

internal sealed record ChecklistItemRequest(string ParameterText, string ResponseTypeCode, bool IsMandatory);

internal sealed record ActivateRequest(DateOnly EffectiveFrom);

internal sealed record ScheduleRequest(Guid InspectionTypeId, Guid UnitId, Guid? StoreId, Guid? ItemCategoryId, DateOnly NextDueDate);

internal sealed record InspectionItemRequest(Guid? SerializedItemId, Guid? LotId, string ResultCode, IReadOnlyList<ChecklistResponseInput> Responses, string? Remarks);

internal sealed record OpenCaseRequest(Guid SerializedItemId, IReadOnlyList<Guid> DefectIds);

internal sealed record CaseEntryRequest(DateTime EntryAt, Guid? PersonId, string EntryText);

internal sealed record OutcomeRequest(string OutcomeRemarks);

internal sealed record ProposeCondemnationRequest(Guid SerializedItemId, string Reason);

internal sealed record ReportLossRequest(Guid UnitId, Guid ItemTypeId, Guid? SerializedItemId, int Quantity, string KindCode, DateTime DiscoveredAt, string Circumstances);

internal sealed record FindingsRequest(string Findings);

internal sealed record OrderBoardRequest(Guid UnitId, string KindCode, string Purpose, string OrderReference, string? SubjectType, Guid? SubjectId);

internal sealed record RecordReviewActionRequest(Guid UnitId, string ReviewMonth, string Decision, Guid OwnerPersonId, DateOnly TargetDate);

internal sealed record CompleteReviewActionRequest(string Remarks);

internal sealed record RecordObservationRequest(Guid UnitId, string Observation, string Risk, string CorrectiveAction, Guid OwnerPersonId, DateOnly DueDate, Guid? InspectionId);

internal sealed record ProposeDocumentRequest(Guid UnitId, string DocumentCode, string Title, string CategoryCode, string Summary, DateTime IssuedOn, DateTime? ReviewDueOn);

internal sealed record RegisterPrivateArmRequest(Guid UnitId, Guid OwnerPersonId, string Description, string SerialNumber, string LicenceReference);

internal sealed record InitiateHandoverRequest(Guid UnitId, Guid AppointmentId, Guid OutgoingPersonId, Guid IncomingPersonId, string AuthorityReference);

internal sealed record HandoverDecisionRequest(string? Remarks);

internal sealed record StartFiringRequest(Guid UnitId, DateTime TrainingDate, string Purpose, string TrainingOrderReference);

internal sealed record LinkDocumentRequest(Guid DocumentId);

internal sealed record CloseFiringRequest(Guid ReturnDocumentId, Guid PostInspectionId);

internal sealed record VerificationRequest(Guid UnitId, Guid? StoreId, DateTime StartedAt, string? SourceReference, string? Remarks);

internal sealed record MemberRequest(Guid PersonId, string? MemberRole);

internal sealed record CountRequest(Guid ItemTypeId, Guid? SerializedItemId, Guid? LotId, int CountedQuantity, string? Remarks);

internal sealed record NoteRequest(string NoteText);

internal sealed record ResponsiblePersonRequest(Guid PersonId, Guid? PersonnelFlagId);

internal sealed record ResolutionRequest(string ResolutionCode, string Remarks, Guid? ResolutionDocumentId);

internal sealed record RegenerateRequest(string? OutputFormat);

internal sealed record SettingRequest(string Value);

internal sealed record ActiveRequest(bool IsActive);

internal sealed record TermRequest(string Text);

internal sealed record RestoreRequest(string FileName, string ConfirmFileName);

internal sealed record SetupStatusResponse(bool SetupPending);

/// <summary>
/// The REST surface over the Application services (DTOs and commands only; every authorization
/// and business rule is enforced by the services, which the WPF client reuses). All routes except
/// health, setup and sign-in require a session (401 otherwise); permission or scope failures are 403.
/// </summary>
internal static class ApiEndpoints
{
    public static IEndpointRouteBuilder MapApiEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapSetup(endpoints);
        var api = endpoints.MapGroup("/api").AddEndpointFilter(RequireSession);
        MapIdentity(api);
        MapOrganization(api);
        MapPersonnel(api);
        MapCatalogue(api);
        MapTransactions(api);
        MapAssignmentsAndApprovals(api);
        MapMaintenance(api);
        MapReconciliation(api);
        MapReports(api);
        MapAdministration(api);
        return endpoints;
    }

    private static async ValueTask<object?> RequireSession(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        context.HttpContext.RequestServices.GetRequiredService<SessionCurrentUser>().UserId is null
            ? Results.Problem(title: "Sign in first.", statusCode: StatusCodes.Status401Unauthorized)
            : await next(context).ConfigureAwait(false);

    private static IResult Id(Guid id) => Results.Ok(new IdResponse(id));

    private static async Task<IResult> DutySheetAsync(DutyDayQuery q, DutyService s, IClock clock, IAdministrationReader admin, CancellationToken ct)
    {
        var date = q.Date ?? await admin.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
        return Results.Ok(await s.GetDayCloseSheetAsync(q.UnitId, date, ct).ConfigureAwait(false));
    }

    private static void MapSetup(IEndpointRouteBuilder app)
    {
        var setup = app.MapGroup("/api/setup").WithTags("Setup");
        setup.MapGet("/", async (InstallationService s, CancellationToken ct) => Results.Ok(new SetupStatusResponse(await s.IsSetupPendingAsync(ct).ConfigureAwait(false))));
        setup.MapPost("/", (InitialSetup cmd, InstallationService s, CancellationToken ct) => s.SetUpAsync(cmd, ct));
    }

    private static void MapIdentity(RouteGroupBuilder api)
    {
        api.MapPost("/session/password", async (ChangePasswordRequest r, SessionCurrentUser user, AuthenticationService s, CancellationToken ct) =>
        {
            await s.ChangePasswordAsync(user.UserId!.Value, r.CurrentPassword, r.NewPassword, ct).ConfigureAwait(false);
            return Results.NoContent();
        }).WithTags("Session");
        api.MapGet("/session/me", (DetailQueries s, CancellationToken ct) => s.ProfileAsync(ct)).WithTags("Session");

        var users = api.MapGroup("/users").WithTags("Users");
        users.MapGet("/", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.UsersAsync(q.Filter, q.Page, ct));
        users.MapPost("/", async (CreateUser cmd, UserAccountService s, CancellationToken ct) => Id(await s.CreateUserAsync(cmd, ct).ConfigureAwait(false)));
        users.MapPost("/{id:guid}/password-reset", async (Guid id, ResetPasswordRequest r, UserAccountService s, CancellationToken ct) =>
        {
            await s.ResetPasswordAsync(id, r.TemporaryPassword, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        users.MapPut("/{id:guid}/status", async (Guid id, StatusRequest r, UserAccountService s, CancellationToken ct) =>
        {
            await s.SetStatusAsync(id, r.StatusCode, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        users.MapGet("/{id:guid}/grants", (Guid id, ListQueries s, CancellationToken ct) => s.RoleGrantsAsync(id, ct));

        var roles = api.MapGroup("/roles").WithTags("Roles");
        roles.MapGet("/", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.RolesAsync(q.Filter, q.Page, ct));
        roles.MapPost("/", async (CreateRole cmd, RoleService s, CancellationToken ct) => Id(await s.CreateRoleAsync(cmd, ct).ConfigureAwait(false)));
        roles.MapPost("/{id:guid}/permissions", async (Guid id, PermissionRequest r, RoleService s, CancellationToken ct) =>
        {
            await s.GrantPermissionAsync(id, r.PermissionCode, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        roles.MapDelete("/{id:guid}/permissions/{code}", async (Guid id, string code, RoleService s, CancellationToken ct) =>
        {
            await s.RevokePermissionAsync(id, code, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        api.MapGet("/permissions", (ListQueries s, CancellationToken ct) => s.PermissionsAsync(ct)).WithTags("Roles");
        api.MapPost("/role-grants", async (GrantRole cmd, RoleService s, CancellationToken ct) => Id(await s.GrantRoleAsync(cmd, ct).ConfigureAwait(false))).WithTags("Roles");
        api.MapPost("/role-grants/{id:guid}/end", async (Guid id, EndDateRequest r, RoleService s, CancellationToken ct) =>
        {
            await s.EndRoleGrantAsync(id, r.Date, ct).ConfigureAwait(false);
            return Results.NoContent();
        }).WithTags("Roles");
    }

    private static void MapOrganization(RouteGroupBuilder api)
    {
        var org = api.MapGroup("/organization").WithTags("Organization");
        org.MapGet("/level-types", (ListQueries s, CancellationToken ct) => s.LevelTypesAsync(ct));
        org.MapPost("/level-types", async (CreateLevelType cmd, OrganizationService s, CancellationToken ct) => Id(await s.CreateLevelTypeAsync(cmd, ct).ConfigureAwait(false)));
        org.MapPost("/level-rules", async (LevelRuleRequest r, OrganizationService s, CancellationToken ct) =>
        {
            await s.AllowLevelCombinationAsync(r.ParentLevelTypeId, r.ChildLevelTypeId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        org.MapGet("/units", (ListQueries s, CancellationToken ct) => s.UnitsAsync(ct));
        org.MapPost("/units", async (CreateUnit cmd, OrganizationService s, CancellationToken ct) => Id(await s.CreateUnitAsync(cmd, ct).ConfigureAwait(false)));
        org.MapPost("/units/{id:guid}/move", async (Guid id, MoveUnitRequest r, OrganizationService s, CancellationToken ct) =>
        {
            await s.MoveUnitAsync(id, r.NewParentUnitId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        org.MapPut("/units/{id:guid}/level", async (Guid id, UnitLevelRequest r, OrganizationService s, CancellationToken ct) =>
        {
            await s.ChangeUnitLevelAsync(id, r.LevelTypeId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        org.MapGet("/locations", (ListQueries s, CancellationToken ct) => s.LocationsAsync(ct));
        org.MapPost("/locations", async (CreateLocation cmd, OrganizationService s, CancellationToken ct) => Id(await s.CreateLocationAsync(cmd, ct).ConfigureAwait(false)));
        org.MapGet("/appointments", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.AppointmentsAsync(q.Filter, q.Page, ct));
        org.MapPost("/appointments", async (CreateAppointment cmd, OrganizationService s, CancellationToken ct) => Id(await s.CreateAppointmentAsync(cmd, ct).ConfigureAwait(false)));
        org.MapGet("/stores", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.StoresAsync(q.Filter, q.Page, ct));
        org.MapPost("/stores", async (CreateStore cmd, OrganizationService s, CancellationToken ct) => Id(await s.CreateStoreAsync(cmd, ct).ConfigureAwait(false)));
    }

    private static void MapPersonnel(RouteGroupBuilder api)
    {
        var per = api.MapGroup("/personnel").WithTags("Personnel");
        per.MapGet("/", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.PersonnelAsync(q.Filter, q.Page, ct));
        per.MapPost("/", async (RegisterPerson cmd, PersonnelService s, CancellationToken ct) => Id(await s.RegisterPersonAsync(cmd, ct).ConfigureAwait(false)));
        per.MapPut("/{id:guid}/status", async (Guid id, StatusRequest r, PersonnelService s, CancellationToken ct) =>
        {
            await s.SetPersonStatusAsync(id, r.StatusCode, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        per.MapPost("/postings", async (StartPosting cmd, PersonnelService s, CancellationToken ct) => Id(await s.StartPostingAsync(cmd, ct).ConfigureAwait(false)));
        per.MapPost("/postings/{id:guid}/end", async (Guid id, EndDateRequest r, PersonnelService s, CancellationToken ct) =>
        {
            await s.EndPostingAsync(id, r.Date, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        per.MapPost("/appointment-holdings", async (AssignAppointmentHolder cmd, PersonnelService s, CancellationToken ct) => Id(await s.AssignAppointmentHolderAsync(cmd, ct).ConfigureAwait(false)));
        per.MapPost("/appointment-holdings/{id:guid}/end", async (Guid id, EndDateRequest r, PersonnelService s, CancellationToken ct) =>
        {
            await s.EndAppointmentHoldingAsync(id, r.Date, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        per.MapGet("/teams", ([AsParameters] ListQuery q, DetailQueries s, CancellationToken ct) => s.TeamsAsync(q.UnitId ?? Guid.Empty, ct));
        per.MapPost("/teams", async (CreateTeam cmd, PersonnelService s, CancellationToken ct) => Id(await s.CreateTeamAsync(cmd, ct).ConfigureAwait(false)));
        per.MapPost("/teams/{id:guid}/members", async (Guid id, TeamMemberRequest r, PersonnelService s, CancellationToken ct) => Id(await s.AddTeamMemberAsync(id, r.PersonId, r.FromDate, ct).ConfigureAwait(false)));
        per.MapPost("/team-members/{id:guid}/end", async (Guid id, EndDateRequest r, PersonnelService s, CancellationToken ct) =>
        {
            await s.EndTeamMembershipAsync(id, r.Date, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        per.MapPost("/flags", async (RaiseFlag cmd, PersonnelService s, CancellationToken ct) => Id(await s.RaiseFlagAsync(cmd, ct).ConfigureAwait(false)));
        per.MapPost("/flags/{id:guid}/clear", async (Guid id, ClearFlagRequest r, PersonnelService s, CancellationToken ct) =>
        {
            await s.ClearFlagAsync(id, r.ClearanceRemarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
    }

    private static void MapCatalogue(RouteGroupBuilder api)
    {
        var cat = api.MapGroup("/catalogue").WithTags("Catalogue");
        cat.MapGet("/categories", (ListQueries s, CancellationToken ct) => s.CategoriesAsync(ct));
        cat.MapPost("/categories", async (CreateItemCategory cmd, CatalogueService s, CancellationToken ct) => Id(await s.CreateCategoryAsync(cmd, ct).ConfigureAwait(false)));
        cat.MapPost("/categories/{id:guid}/assignment-mode", async (Guid id, SetAssignmentModeRequest r, CatalogueService s, CancellationToken ct) =>
        {
            await s.SetCategoryAssignmentModeAsync(id, r.ModeCode, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        cat.MapPost("/categories/{id:guid}/move", async (Guid id, MoveCategoryRequest r, CatalogueService s, CancellationToken ct) =>
        {
            await s.MoveCategoryAsync(id, r.NewParentCategoryId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        cat.MapGet("/item-types", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.ItemTypesAsync(q.Filter, q.Page, ct));
        cat.MapPost("/item-types", async (CreateItemType cmd, CatalogueService s, CancellationToken ct) => Id(await s.CreateItemTypeAsync(cmd, ct).ConfigureAwait(false)));
        cat.MapPost("/serialized-items", async (SerializedItemRequest r, CatalogueService s, CancellationToken ct) => Id(await s.RegisterSerializedItemAsync(r.ItemTypeId, r.SerialNumber, r.Remarks, ct, r.ReceivingUnitId, r.ChcNumber, r.ManufacturerSerial).ConfigureAwait(false)));
        cat.MapPost("/item-types/{id:guid}/asset-prefix", (Guid id, SetAssetPrefix r, CatalogueService s, CancellationToken ct) => s.SetAssetPrefixAsync(id, r.Prefix, ct));
        cat.MapPost("/item-types/{id:guid}/serial-policy", async (Guid id, SetSerialPolicy r, CatalogueService s, CancellationToken ct) =>
        {
            await s.SetSerialPolicyAsync(id, r, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        cat.MapPost("/item-types/{id:guid}/details", async (Guid id, UpdateItemTypeDetails r, CatalogueService s, CancellationToken ct) =>
        {
            await s.UpdateItemTypeDetailsAsync(id, r, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        cat.MapPost("/serialized-items/{id:guid}/identification", async (Guid id, UpdateItemIdentification r, CatalogueService s, CancellationToken ct) =>
        {
            await s.UpdateItemIdentificationAsync(id, r, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        cat.MapPost("/serialized-items/{id:guid}/identifiers", async (Guid id, IdentifierRequest r, CatalogueService s, CancellationToken ct) =>
            Id(await s.AddIdentifierAsync(id, r.IdentifierTypeValueId, r.IdentifierValue, ct).ConfigureAwait(false)));
        cat.MapPost("/lots", async (CreateLot cmd, CatalogueService s, CancellationToken ct) => Id(await s.CreateLotAsync(cmd, ct).ConfigureAwait(false)));
        cat.MapPost("/authorizations", async (SetAuthorization cmd, CatalogueService s, CancellationToken ct) => Id(await s.SetAuthorizationAsync(cmd, ct).ConfigureAwait(false)));
        cat.MapPost("/authorizations/{id:guid}/end", async (Guid id, EndDateRequest r, CatalogueService s, CancellationToken ct) =>
        {
            await s.EndAuthorizationAsync(id, r.Date, ct).ConfigureAwait(false);
            return Results.NoContent();
        });

        var stock = api.MapGroup("/stock").WithTags("Stock");
        var wreg = api.MapGroup("/weapon-registrations").WithTags("Existing weapon registration");
        wreg.MapGet("/stores", (Guid unitId, WeaponRegistrationQueries s, CancellationToken ct) => s.StoresAsync(unitId, ct));
        wreg.MapGet("/", (Guid unitId, WeaponRegistrationQueries s, CancellationToken ct) => s.ListAsync(unitId, ct));
        wreg.MapGet("/{id:guid}", (Guid id, WeaponRegistrationQueries s, CancellationToken ct) => s.GetAsync(id, ct));
        wreg.MapPost("/", (SubmitWeaponRegistration cmd, WeaponRegistrationService s, CancellationToken ct) => s.SubmitAsync(cmd, ct));
        wreg.MapPost("/{id:guid}/correct", async (Guid id, CorrectWeaponRegistration cmd, WeaponRegistrationService s, CancellationToken ct) =>
        {
            await s.CorrectAsync(id, cmd, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        wreg.MapPost("/{id:guid}/approve", async (Guid id, WeaponRegistrationDecision d, WeaponRegistrationService s, CancellationToken ct) =>
        {
            await s.ApproveAsync(id, d, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        wreg.MapPost("/{id:guid}/reject", async (Guid id, WeaponRegistrationDecision d, WeaponRegistrationService s, CancellationToken ct) =>
        {
            await s.RejectAsync(id, d, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        wreg.MapPost("/{id:guid}/return", async (Guid id, WeaponRegistrationDecision d, WeaponRegistrationService s, CancellationToken ct) =>
        {
            await s.ReturnAsync(id, d, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        wreg.MapGet("/{id:guid}/document", async (Guid id, WeaponRegistrationService s, DocumentBarcodes barcodes, CancellationToken ct) =>
            Results.Content(await barcodes.AddAsync(await s.GenerateDocumentAsync(id, ct).ConfigureAwait(false), ct).ConfigureAwait(false), "text/html; charset=utf-8"));
        wreg.MapPost("/{id:guid}/confirm-signed", (Guid id, ConfirmSignedRegistration cmd, WeaponRegistrationService s, CancellationToken ct) => s.ConfirmSignedAndPostAsync(id, cmd, ct));

        var rcp = api.MapGroup("/receipts");
        rcp.MapGet("/", (Guid unitId, string? status, string? type, string? text, ReceiptQueries s, CancellationToken ct) => s.ListAsync(new ReceiptListFilter(unitId, status, type, text), ct));
        rcp.MapGet("/{id:guid}", (Guid id, ReceiptQueries s, CancellationToken ct) => s.GetAsync(id, ct));
        rcp.MapPost("/", async (CreateExpectedReceipt cmd, ReceiptService s, CancellationToken ct) => Id(await s.CreateAsync(cmd, ct).ConfigureAwait(false)));
        rcp.MapGet("/{id:guid}/voucher", (Guid id, ReceiptQueries s, CancellationToken ct) => s.GetVoucherAsync(id, ct));
        rcp.MapPost("/{id:guid}/voucher", async (Guid id, SaveReceiptVoucher cmd, ReceiptService s, CancellationToken ct) =>
        {
            await s.SaveVoucherAsync(id, cmd, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rcp.MapPost("/{id:guid}/voucher/complete", async (Guid id, ReceiptService s, CancellationToken ct) =>
        {
            await s.CompleteVoucherAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rcp.MapPost("/{id:guid}/board", async (Guid id, ReceiptService s, CancellationToken ct) =>
        {
            await s.AssignBoardAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rcp.MapPost("/{id:guid}/checks", async (Guid id, RecordReceiptCheck cmd, ReceiptService s, CancellationToken ct) =>
        {
            await s.RecordCheckAsync(id, cmd, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rcp.MapPost("/{id:guid}/participate", async (Guid id, ReceiptParticipateRequest r, ReceiptService s, CancellationToken ct) =>
        {
            await s.ParticipateAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rcp.MapPost("/{id:guid}/certify", async (Guid id, ReceiptService s, CancellationToken ct) =>
        {
            await s.CertifyAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rcp.MapPost("/{id:guid}/accept", (Guid id, AcceptReceipt cmd, ReceiptService s, CancellationToken ct) => s.AcceptAsync(id, cmd, ct));
        rcp.MapPost("/{id:guid}/custody", async (Guid id, TakeCustody cmd, ReceiptService s, CancellationToken ct) =>
        {
            await s.TakeCustodyAsync(id, cmd, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rcp.MapPost("/{id:guid}/cancel", async (Guid id, ReceiptReasonRequest r, ReceiptService s, CancellationToken ct) =>
        {
            await s.CancelAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rcp.MapPost("/{id:guid}/attachments", async (Guid id, ReceiptAttachmentRequest r, ReceiptDocumentService s, CancellationToken ct) => Id(await s.UploadAsync(id, r.FileName, r.Content, ct).ConfigureAwait(false)));
        rcp.MapGet("/{id:guid}/attachments/{attachmentId:guid}", async (Guid id, Guid attachmentId, ReceiptQueries s, CancellationToken ct) =>
        {
            var file = await s.GetAttachmentAsync(id, attachmentId, ct).ConfigureAwait(false);
            return Results.File(file.Content, file.ContentType, file.FileName);
        });
        rcp.MapPost("/{id:guid}/attachments/{attachmentId:guid}/remove", async (Guid id, Guid attachmentId, ReceiptReasonRequest r, ReceiptDocumentService s, CancellationToken ct) =>
        {
            await s.RemoveAsync(id, attachmentId, r.Reason, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rcp.MapPost("/items", async (CreateReceiptItem cmd, ReceiptItemService s, CancellationToken ct) => Results.Ok(await s.CreateAsync(cmd, ct).ConfigureAwait(false)));
        api.MapGet("/receipt-checks", (Guid unitId, ReceiptCheckSetupService s, CancellationToken ct) => s.GetAsync(unitId, ct));
        api.MapPost("/receipt-checks", async (SetCheckDefinitions cmd, ReceiptCheckSetupService s, CancellationToken ct) =>
        {
            await s.SetAsync(cmd, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        api.MapGet("/receipt-boards/current", (Guid unitId, ReceiptQueries s, CancellationToken ct) => s.CurrentBoardAsync(unitId, ct));
        api.MapPost("/receipt-boards", async (SetReceivingBoard cmd, ReceiptService s, CancellationToken ct) => Id(await s.SetBoardAsync(cmd, ct).ConfigureAwait(false)));
        api.MapGet("/weapons", (Guid unitId, string? text, Guid? itemTypeId, WeaponQueries s, CancellationToken ct) => s.ListAsync(unitId, text, itemTypeId, ct));
        api.MapGet("/weapons/{id:guid}", (Guid id, WeaponQueries s, CancellationToken ct) => s.GetAsync(id, ct));
        api.MapGet("/weapons/{id:guid}/barcode", (Guid id, WeaponQueries s, CancellationToken ct) => s.GetBarcodeAsync(id, ct));
        stock.MapGet("/stores/{id:guid}/holdings", (Guid id, StockPositionQueries s, CancellationToken ct) => s.GetStoreHoldingsAsync(id, ct));
        stock.MapGet("/stores/{id:guid}/position", (Guid id, StockPositionQueries s, CancellationToken ct) => s.GetStoreStockPositionAsync(id, ct));
        stock.MapGet("/units/{id:guid}/position", (Guid id, StockPositionQueries s, CancellationToken ct) => s.GetOwnedStockPositionAsync(id, ct));
    }

    private static void MapTransactions(RouteGroupBuilder api)
    {
        var docs = api.MapGroup("/documents").WithTags("Documents");
        docs.MapGet("/", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.DocumentsAsync(q.Filter, q.Page, ct));
        docs.MapGet("/{id:guid}", (Guid id, ListQueries s, CancellationToken ct) => s.DocumentAsync(id, ct));
        docs.MapPost("/", (CreateDocument cmd, DocumentService s, CancellationToken ct) => s.CreateAsync(cmd, ct));
        docs.MapPost("/reversals", (CreateReversal cmd, DocumentService s, CancellationToken ct) => s.CreateReversalAsync(cmd, ct));
        docs.MapPut("/{id:guid}/lines", async (Guid id, IReadOnlyList<DocumentLineInput> lines, DocumentService s, CancellationToken ct) =>
        {
            await s.ReplaceLinesAsync(id, lines, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        docs.MapPost("/{id:guid}/submit", (Guid id, DocumentService s, CancellationToken ct) => s.SubmitAsync(id, ct));
        docs.MapPost("/dispatch-receipts", (CreateDispatchReceipt cmd, DocumentService s, CancellationToken ct) => s.CreateDispatchReceiptAsync(cmd, ct));
        docs.MapPost("/{id:guid}/acknowledge", async (Guid id, AcknowledgeRequest? r, DocumentService s, CancellationToken ct) =>
        {
            await s.AcknowledgeAsync(id, r?.PersonId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        docs.MapPost("/{id:guid}/revise", async (Guid id, DocumentService s, CancellationToken ct) =>
        {
            await s.ReviseAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        docs.MapPost("/{id:guid}/cancel", async (Guid id, ReasonRequest r, DocumentService s, CancellationToken ct) =>
        {
            await s.CancelAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Results.NoContent();
        });

        var periods = api.MapGroup("/periods").WithTags("Periods");
        periods.MapGet("/", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.PeriodsAsync(q.Filter, q.Page, ct));
        periods.MapPost("/", async (PeriodRequest r, AccountingPeriodService s, CancellationToken ct) => Id(await s.CreateAsync(r.UnitId, r.StartDate, r.EndDate, ct).ConfigureAwait(false)));
        periods.MapPost("/next", async (NextPeriodRequest r, AccountingPeriodService s, CancellationToken ct) => Id(await s.CreateNextAsync(r.UnitId, ct).ConfigureAwait(false)));
        periods.MapPost("/{id:guid}/close", async (Guid id, AccountingPeriodService s, CancellationToken ct) =>
        {
            await s.CloseAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        periods.MapPost("/{id:guid}/reopen-request", async (Guid id, AccountingPeriodService s, CancellationToken ct) => Id(await s.RequestReopenAsync(id, ct).ConfigureAwait(false)));
    }

    private static void MapAssignmentsAndApprovals(RouteGroupBuilder api)
    {
        var asg = api.MapGroup("/assignments").WithTags("Assignments");
        asg.MapGet("/", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.AssignmentsAsync(q.Filter, q.Page, ct));
        asg.MapPost("/", (IssueOnAssignment cmd, AssignmentService s, CancellationToken ct) => s.IssueAsync(cmd, ct));
        asg.MapGet("/{id:guid}/lines", (Guid id, DetailQueries s, CancellationToken ct) => s.AssignmentLinesAsync(id, ct));
        asg.MapPost("/{id:guid}/returns", (Guid id, ReturnRequest r, AssignmentService s, CancellationToken ct) => s.CreateReturnAsync(id, r.EffectiveAt, r.Lines, ct));

        var apr = api.MapGroup("/approvals").WithTags("Approvals");
        apr.MapGet("/", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.ApprovalRequestsAsync(q.Filter, q.Page, ct));
        apr.MapPost("/{id:guid}/decision", async (Guid id, DecisionRequest r, ApprovalService s, CancellationToken ct) =>
            Results.Ok(new CodeResponse(await (r.Decision is { Length: > 0 } decision
                ? s.DecideAsync(id, decision, r.Remarks, ct)
                : s.DecideAsync(id, r.Approve, r.Remarks, ct)).ConfigureAwait(false))));
        apr.MapGet("/{id:guid}/eligible-approvers", (Guid id, ApprovalService s, CancellationToken ct) => s.GetEligibleApproversAsync(id, ct));
        apr.MapGet("/{id:guid}", (Guid id, DetailQueries s, CancellationToken ct) => s.ApprovalRequestAsync(id, ct));
        apr.MapGet("/rules", (DetailQueries s, CancellationToken ct) => s.ApprovalRulesAsync(ct));
        apr.MapPost("/rules", async (CreateApprovalRule cmd, ApprovalService s, CancellationToken ct) => Id(await s.CreateRuleAsync(cmd, ct).ConfigureAwait(false)));
        apr.MapGet("/{id:guid}/eligibility", (Guid id, ApprovalService s, CancellationToken ct) => s.CheckEligibilityAsync(id, ct));

        var dmd = api.MapGroup("/demands").WithTags("Demands");
        dmd.MapGet("/", ([AsParameters] DemandListQuery q, WorkflowQueries s, CancellationToken ct) =>
            s.DemandsAsync(q.UnitId, q.Status, new PageRequest(q.Skip ?? 0, q.Take ?? PageRequest.DefaultTake), ct));
        dmd.MapGet("/{id:guid}", (Guid id, WorkflowQueries s, CancellationToken ct) => s.DemandAsync(id, ct));
        dmd.MapPost("/", (CreateDemand cmd, DemandService s, CancellationToken ct) => s.CreateAsync(cmd, ct));
        dmd.MapPut("/{id:guid}", async (Guid id, UpdateDemand cmd, DemandService s, CancellationToken ct) =>
        {
            await s.UpdateAsync(id, cmd, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        dmd.MapPost("/{id:guid}/submit", (Guid id, DemandService s, CancellationToken ct) => s.SubmitAsync(id, ct));
        dmd.MapPost("/{id:guid}/cancel", async (Guid id, ReasonRequest r, DemandService s, CancellationToken ct) =>
        {
            await s.CancelAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        dmd.MapPost("/{id:guid}/dispatches", async (Guid id, DispatchLinkRequest r, DemandService s, CancellationToken ct) =>
        {
            await s.RecordDispatchAsync(id, r.DispatchDocumentId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });

        dmd.MapPost("/{id:guid}/forward-external", async (Guid id, DemandService s, CancellationToken ct) =>
        {
            await s.ForwardExternalAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });

        var perm = api.MapGroup("/permanent-issues").WithTags("Permanent issue (W1)");
        perm.MapGet("/", ([AsParameters] PermanentIssueListQuery q, PermanentIssueQueries s, CancellationToken ct) =>
            s.ListAsync(q.UnitId, q.Stage, q.Skip ?? 0, Math.Clamp(q.Take ?? 50, 1, 200), ct));
        api.MapGet("/soldiers/{id:guid}/summary", (Guid id, PermanentIssueQueries s, CancellationToken ct) => s.SoldierSummaryAsync(id, ct)).WithTags("Soldiers");
        perm.MapGet("/soldiers", ([AsParameters] SoldierSearchQuery q, PermanentIssueQueries s, CancellationToken ct) =>
            s.SoldiersAsync(q.UnitId, q.Search, Math.Clamp(q.Take ?? 50, 1, 200), ct));
        perm.MapGet("/{id:guid}", (Guid id, PermanentIssueQueries s, CancellationToken ct) => s.DetailAsync(id, ct));
        perm.MapGet("/{id:guid}/reservable-serials", (Guid id, PermanentIssueQueries s, CancellationToken ct) => s.ReservableSerialsAsync(id, ct));
        perm.MapPost("/", (CreatePermanentIssue cmd, PermanentIssueService s, CancellationToken ct) => s.CreateAsync(cmd, ct));
        perm.MapPut("/{id:guid}", async (Guid id, UpdatePermanentIssue cmd, PermanentIssueService s, CancellationToken ct) =>
        {
            await s.UpdateAsync(id, cmd, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        perm.MapPost("/{id:guid}/submit", (Guid id, PermanentIssueService s, CancellationToken ct) => s.SubmitAsync(id, ct));
        perm.MapPost("/{id:guid}/cancel", async (Guid id, ReasonRequest r, PermanentIssueService s, CancellationToken ct) =>
        {
            await s.CancelAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        perm.MapPost("/{id:guid}/reserve", async (Guid id, ReserveSerialRequest r, PermanentIssueService s, CancellationToken ct) =>
        {
            await s.ReserveAsync(id, r.SerializedItemId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        perm.MapPost("/{id:guid}/release-reservation", async (Guid id, ReasonRequest r, PermanentIssueService s, CancellationToken ct) =>
        {
            await s.ReleaseReservationAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        perm.MapPost("/{id:guid}/urgent", async (Guid id, HandoverStepRequest r, PermanentIssueService s, CancellationToken ct) =>
        {
            await s.MarkUrgentAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        perm.MapGet("/{id:guid}/documents/{kind}", async (Guid id, string kind, PermanentIssueQueries s, DocumentBarcodes barcodes, CancellationToken ct) =>
            Results.Content(await barcodes.AddAsync(PermanentIssueDocuments.Render(kind, await s.DetailAsync(id, ct).ConfigureAwait(false)), ct).ConfigureAwait(false), "text/html; charset=utf-8"));
        perm.MapPost("/{id:guid}/voucher", (Guid id, IssueHandoverService s, CancellationToken ct) => s.PrepareVoucherAsync(id, ct));

        var hnd = api.MapGroup("/issue-handovers").WithTags("Permanent issue (W1)");
        hnd.MapPost("/{id:guid}/serviceability", async (Guid id, ServiceabilityRequest r, IssueHandoverService s, CancellationToken ct) =>
            Results.Ok(new CodeResponse(await s.ConfirmServiceabilityAsync(id, r, ct).ConfigureAwait(false))));
        hnd.MapPost("/{id:guid}/verify", async (Guid id, HandoverStepRequest r, IssueHandoverService s, CancellationToken ct) =>
        {
            await s.VerifyAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        hnd.MapPost("/{id:guid}/acknowledge", async (Guid id, AcknowledgeHandoverRequest r, IssueHandoverService s, CancellationToken ct) =>
        {
            await s.AcknowledgeAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        hnd.MapPost("/{id:guid}/witness", async (Guid id, HandoverStepRequest r, IssueHandoverService s, CancellationToken ct) =>
        {
            await s.WitnessAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        hnd.MapPost("/{id:guid}/account", async (Guid id, HandoverStepRequest r, IssueHandoverService s, CancellationToken ct) =>
        {
            await s.AccountAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });

        var roster = api.MapGroup("/delegations").WithTags("Permanent issue (W1)");
        roster.MapGet("/", ([AsParameters] UnitQuery q, PermanentIssueQueries s, CancellationToken ct) => s.DelegationsAsync(q.UnitId, ct));
        roster.MapGet("/candidates", ([AsParameters] UnitQuery q, PermanentIssueQueries s, CancellationToken ct) => s.RosterCandidatesAsync(q.UnitId, ct));
        roster.MapPost("/", (CreateDelegation cmd, PermanentIssueService s, CancellationToken ct) => s.CreateDelegationAsync(cmd, ct));
        roster.MapPost("/{id:guid}/cancel", async (Guid id, PermanentIssueService s, CancellationToken ct) =>
        {
            await s.CancelDelegationAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });

        var duty = api.MapGroup("/duty").WithTags("Daily duty issue and return (W2)");
        duty.MapGet("/indents", ([AsParameters] DutyListQuery q, DutyQueries s, CancellationToken ct) => s.IndentsAsync(q.UnitId, q.Status, ct));
        duty.MapGet("/soldiers", ([AsParameters] SoldierSearchQuery q, DutyQueries s, CancellationToken ct) => s.SoldiersAsync(q.UnitId, q.Search, q.Take ?? 50, ct));
        duty.MapGet("/indents/{id:guid}", (Guid id, DutyQueries s, CancellationToken ct) => s.IndentAsync(id, ct));
        duty.MapPost("/indents", (SaveDutyIndent cmd, DutyService s, CancellationToken ct) => s.CreateIndentAsync(cmd, ct));
        duty.MapPut("/indents/{id:guid}", (Guid id, SaveDutyIndent cmd, DutyService s, CancellationToken ct) => s.UpdateIndentAsync(id, cmd, ct));
        duty.MapPost("/indents/{id:guid}/submit", async (Guid id, DutyService s, CancellationToken ct) =>
            Results.Ok(new { approvalRequestId = await s.SubmitIndentAsync(id, ct).ConfigureAwait(false) }));
        duty.MapPost("/indents/{id:guid}/cancel", async (Guid id, ReasonRequest r, DutyService s, CancellationToken ct) =>
        {
            await s.CancelIndentAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        duty.MapPost("/indent-lines/{id:guid}/cancel", async (Guid id, ReasonRequest r, DutyService s, CancellationToken ct) =>
        {
            await s.CancelIndentLineAsync(id, r.Reason, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        duty.MapGet("/indents/{id:guid}/available", async (Guid id, [AsParameters] DutyAvailableQuery q, DutyQueries s, CancellationToken ct) =>
        {
            var (serials, lots) = await s.AvailableAsync(id, q.ItemTypeId, ct).ConfigureAwait(false);
            return Results.Ok(new { serials, lots });
        });
        duty.MapGet("/available", async ([AsParameters] DutyUnitAvailableQuery q, DutyQueries s, CancellationToken ct) =>
        {
            var (serials, lots) = await s.AvailableForUnitAsync(q.UnitId, q.ItemTypeId, ct).ConfigureAwait(false);
            return Results.Ok(new { serials, lots });
        });
        duty.MapPost("/issues", (PrepareDutyIssue cmd, DutyService s, CancellationToken ct) => s.PrepareIssueAsync(cmd, ct));
        duty.MapGet("/issue-lines", ([AsParameters] DutyListQuery q, DutyQueries s, CancellationToken ct) =>
            s.IssueLinesAsync(q.UnitId, string.IsNullOrWhiteSpace(q.Status) ? null : q.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), ct));
        duty.MapPost("/issue-lines/{id:guid}/verify-issue", async (Guid id, VerifyDutyLineRequest r, DutyService s, CancellationToken ct) =>
            Results.Ok(new CodeResponse(await s.VerifyIssueAsync(id, r, ct).ConfigureAwait(false))));
        duty.MapPost("/issue-lines/{id:guid}/acknowledge", async (Guid id, AcknowledgeDutyRequest r, DutyService s, CancellationToken ct) =>
        {
            await s.AcknowledgeAsync(id, r, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        duty.MapPost("/returns", (PrepareDutyReturn cmd, DutyService s, CancellationToken ct) => s.PrepareReturnAsync(cmd, ct));
        duty.MapPost("/direct-issues", (DirectDutyIssue cmd, DutyService s, CancellationToken ct) => s.DirectIssueAsync(cmd, ct));
        duty.MapPost("/direct-returns", (DirectDutyReturn cmd, DutyService s, CancellationToken ct) => s.DirectReturnAsync(cmd, ct));
        duty.MapPost("/issue-lines/{id:guid}/verify-return", async (Guid id, VerifyDutyLineRequest r, DutyService s, CancellationToken ct) =>
            Results.Ok(new CodeResponse(await s.VerifyReturnAsync(id, r, ct).ConfigureAwait(false))));
        duty.MapPost("/issue-lines/{id:guid}/defect", async (Guid id, DutyDefectRequest r, DutyService s, CancellationToken ct) =>
            Results.Ok(new { defectId = await s.ReportDefectAsync(new ReportDutyDefect(id, r.Description, r.DefectTypeValueId), ct).ConfigureAwait(false) }));
        duty.MapGet("/handovers", ([AsParameters] UnitQuery q, DutyQueries s, CancellationToken ct) => s.HandoversAsync(q.UnitId, ct));
        duty.MapPost("/handovers", async (RecordDutyHandover cmd, DutyService s, CancellationToken ct) => Results.Ok(new { id = await s.RecordHandoverAsync(cmd, ct).ConfigureAwait(false) }));
        duty.MapPost("/handovers/{id:guid}/verify", async (Guid id, DutyService s, CancellationToken ct) =>
        {
            await s.VerifyHandoverAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        duty.MapGet("/day-close/sheet", ([AsParameters] DutyDayQuery q, DutyService s, IClock clock, IAdministrationReader admin, CancellationToken ct) =>
            DutySheetAsync(q, s, clock, admin, ct));
        duty.MapPost("/day-close", async (CloseDutyDay cmd, DutyService s, CancellationToken ct) => Results.Ok(new { id = await s.CloseDayAsync(cmd, ct).ConfigureAwait(false) }));
        duty.MapGet("/day-closes", ([AsParameters] UnitQuery q, DutyQueries s, CancellationToken ct) => s.DayClosesAsync(q.UnitId, ct));
        duty.MapGet("/day-closes/{id:guid}", async (Guid id, DutyQueries s, CancellationToken ct) =>
        {
            var (close, lines) = await s.DayCloseAsync(id, ct).ConfigureAwait(false);
            return Results.Ok(new { close, lines });
        });
        duty.MapPost("/overdue-check", ([AsParameters] UnitQuery q, DutyService s, CancellationToken ct) => s.RunOverdueCheckAsync(q.UnitId, ct));
        duty.MapGet("/documents/{kind}", async (string kind, [AsParameters] DutyDocumentQuery q, DutyQueries s, DocumentBarcodes barcodes, CancellationToken ct) =>
            Results.Content(await barcodes.AddAsync(await s.DocumentAsync(kind, q.UnitId, q.Id, q.Date, ct).ConfigureAwait(false), ct).ConfigureAwait(false), "text/html; charset=utf-8"));

        var portals = api.MapGroup("/portals").WithTags("Portals");
        portals.MapGet("/hav", ([AsParameters] UnitQuery q, PermanentIssueQueries s, CancellationToken ct) => s.HavDashboardAsync(q.UnitId, ct));
        portals.MapGet("/issue-desk", ([AsParameters] UnitQuery q, PermanentIssueQueries s, CancellationToken ct) => s.DeskAsync(q.UnitId, ct));
        portals.MapGet("/ammunition", ([AsParameters] UnitQuery q, PermanentIssueQueries s, CancellationToken ct) => s.AmmunitionPortalAsync(q.UnitId, ct));

        var soldiers = api.MapGroup("/soldiers").WithTags("Soldiers");
        soldiers.MapGet("/{id:guid}", (Guid id, DetailQueries s, CancellationToken ct) => s.PersonProfileAsync(id, ct));
        soldiers.MapPost("/", (CreateSoldier cmd, SoldierService s, CancellationToken ct) => s.CreateAsync(cmd, ct));
        soldiers.MapPut("/{id:guid}", async (Guid id, UpdateSoldier cmd, SoldierService s, CancellationToken ct) =>
        {
            await s.UpdateAsync(id, cmd, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        soldiers.MapPost("/{id:guid}/transfer", async (Guid id, TransferRequest r, SoldierService s, CancellationToken ct) =>
        {
            await s.TransferAsync(id, r.UnitId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        soldiers.MapPost("/{id:guid}/resubmit", async (Guid id, SoldierService s, CancellationToken ct) =>
        {
            await s.ResubmitAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });

        api.MapGet("/catalogue/item-types/{id:guid}/image", async (Guid id, ItemImageService s, CancellationToken ct) =>
        {
            var image = await s.GetAsync(id, ct).ConfigureAwait(false);
            return Results.File(image.Content, image.ContentType);
        }).WithTags("Catalogue");
        api.MapPut("/catalogue/item-types/{id:guid}/image", async (Guid id, ImageRequest r, ItemImageService s, CancellationToken ct) =>
        {
            await s.SetAsync(id, r.Content, r.SourceNote, ct).ConfigureAwait(false);
            return Results.NoContent();
        }).WithTags("Catalogue");

        var wf = api.MapGroup("/workflow").WithTags("Workflow");
        wf.MapGet("/guidance", (string subjectType, Guid subjectId, WorkflowQueries s, CancellationToken ct) => s.GuidanceAsync(subjectType, subjectId, ct));
        wf.MapGet("/tasks", (WorkflowQueries s, CancellationToken ct) => s.TasksAsync(ct));
    }

    private static void MapMaintenance(RouteGroupBuilder api)
    {
        var mnt = api.MapGroup("/maintenance").WithTags("Maintenance");
        mnt.MapPost("/sop-starter", async (SopStarterService s, CancellationToken ct) => Results.Ok(await s.LoadAsync(ct).ConfigureAwait(false)));
        mnt.MapGet("/inspection-types", (DetailQueries s, CancellationToken ct) => s.InspectionTypesAsync(ct));
        mnt.MapGet("/templates", (DetailQueries s, CancellationToken ct) => s.TemplatesAsync(ct));
        mnt.MapGet("/schedules", ([AsParameters] ListQuery q, DetailQueries s, CancellationToken ct) => s.SchedulesAsync(q.UnitId ?? Guid.Empty, ct));
        mnt.MapGet("/inspections/{id:guid}", (Guid id, DetailQueries s, CancellationToken ct) => s.InspectionAsync(id, ct));
        mnt.MapPost("/inspection-types", async (InspectionTypeRequest r, MaintenanceService s, CancellationToken ct) => Id(await s.CreateInspectionTypeAsync(r.TypeCode, r.Name, r.FrequencyMonths, ct).ConfigureAwait(false)));
        mnt.MapPost("/templates", async (TemplateRequest r, MaintenanceService s, CancellationToken ct) => Id(await s.CreateTemplateAsync(r.TemplateCode, r.InspectionTypeId, r.ItemCategoryId, r.Name, ct).ConfigureAwait(false)));
        mnt.MapPost("/templates/{id:guid}/items", async (Guid id, ChecklistItemRequest r, MaintenanceService s, CancellationToken ct) =>
            Id(await s.AddChecklistItemAsync(id, r.ParameterText, r.ResponseTypeCode, r.IsMandatory, ct).ConfigureAwait(false)));
        mnt.MapPost("/templates/{id:guid}/activate", async (Guid id, ActivateRequest r, MaintenanceService s, CancellationToken ct) =>
        {
            await s.ActivateTemplateAsync(id, r.EffectiveFrom, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        mnt.MapPost("/schedules", async (ScheduleRequest r, MaintenanceService s, CancellationToken ct) =>
            Id(await s.CreateScheduleAsync(r.InspectionTypeId, r.UnitId, r.StoreId, r.ItemCategoryId, r.NextDueDate, ct).ConfigureAwait(false)));
        mnt.MapGet("/inspections", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.InspectionsAsync(q.Filter, q.Page, ct));
        mnt.MapPost("/inspections", async (CreateInspection cmd, MaintenanceService s, CancellationToken ct) => Id(await s.CreateInspectionAsync(cmd, ct).ConfigureAwait(false)));
        mnt.MapPost("/inspections/{id:guid}/items", async (Guid id, InspectionItemRequest r, MaintenanceService s, CancellationToken ct) =>
            Id(await s.RecordInspectionItemAsync(id, r.SerializedItemId, r.LotId, r.ResultCode, r.Responses ?? [], r.Remarks, ct).ConfigureAwait(false)));
        mnt.MapPost("/inspections/{id:guid}/submit", async (Guid id, MaintenanceService s, CancellationToken ct) =>
            Results.Ok(new CodeResponse(await s.SubmitInspectionAsync(id, ct).ConfigureAwait(false))));
        mnt.MapGet("/defects", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.DefectsAsync(q.Filter, q.Page, ct));
        mnt.MapPost("/defects", async (ReportDefect cmd, MaintenanceService s, CancellationToken ct) => Id(await s.ReportDefectAsync(cmd, ct).ConfigureAwait(false)));
        mnt.MapGet("/cases", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.CasesAsync(q.Filter, q.Page, ct));
        mnt.MapPost("/cases", async (OpenCaseRequest r, MaintenanceService s, CancellationToken ct) => Id(await s.OpenCaseAsync(r.SerializedItemId, r.DefectIds, ct).ConfigureAwait(false)));
        mnt.MapPost("/cases/{id:guid}/entries", async (Guid id, CaseEntryRequest r, MaintenanceService s, CancellationToken ct) =>
        {
            await s.AddCaseEntryAsync(id, r.EntryAt, r.PersonId, r.EntryText, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        mnt.MapPost("/cases/{id:guid}/return-to-service", async (Guid id, OutcomeRequest r, MaintenanceService s, CancellationToken ct) =>
            Id(await s.RequestReturnToServiceAsync(id, r.OutcomeRemarks, ct).ConfigureAwait(false)));
        mnt.MapGet("/firings", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.FiringsAsync(q.Filter, q.Page, ct));
        mnt.MapPost("/firings", async (StartFiringRequest r, TrainingService s, CancellationToken ct) =>
            Id(await s.StartAsync(r.UnitId, r.TrainingDate, r.Purpose, r.TrainingOrderReference, ct).ConfigureAwait(false)));
        mnt.MapPost("/firings/{id:guid}/pre-inspection", async (Guid id, LinkDocumentRequest r, TrainingService s, CancellationToken ct) =>
        {
            await s.RecordPreInspectionAsync(id, r.DocumentId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        mnt.MapPost("/firings/{id:guid}/issue", async (Guid id, LinkDocumentRequest r, TrainingService s, CancellationToken ct) =>
        {
            await s.LinkIssueAsync(id, r.DocumentId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        mnt.MapPost("/firings/{id:guid}/close", async (Guid id, CloseFiringRequest r, TrainingService s, CancellationToken ct) =>
            Results.Ok(new CodeResponse(await s.CloseAsync(id, r.ReturnDocumentId, r.PostInspectionId, ct).ConfigureAwait(false))));
        mnt.MapPost("/condemnations", async (ProposeCondemnationRequest r, MaintenanceService s, CancellationToken ct) =>
            Id(await s.ProposeCondemnationAsync(r.SerializedItemId, r.Reason, ct).ConfigureAwait(false)));
        mnt.MapPost("/cases/{id:guid}/close-not-rectifiable", async (Guid id, OutcomeRequest r, MaintenanceService s, CancellationToken ct) =>
        {
            await s.CloseNotRectifiableAsync(id, r.OutcomeRemarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
    }

    private static void MapReconciliation(RouteGroupBuilder api)
    {
        var rec = api.MapGroup("/reconciliation").WithTags("Reconciliation");
        rec.MapGet("/private-arms", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.PrivateArmsAsync(q.Filter, q.Page, ct));
        rec.MapGet("/handovers", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.HandoversAsync(q.Filter, q.Page, ct));
        rec.MapGet("/verifications", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.VerificationsAsync(q.Filter, q.Page, ct));
        rec.MapGet("/verifications/{id:guid}", (Guid id, DetailQueries s, CancellationToken ct) => s.VerificationAsync(id, ct));
        rec.MapPost("/documents", async (ProposeDocumentRequest r, DocumentLibraryService s, CancellationToken ct) =>
            Id(await s.ProposeAsync(r.UnitId, r.DocumentCode, r.Title, r.CategoryCode, r.Summary, r.IssuedOn, r.ReviewDueOn, ct).ConfigureAwait(false)));
        rec.MapPost("/private-arms", async (RegisterPrivateArmRequest r, PrivateArmsService s, CancellationToken ct) =>
            Id(await s.RegisterAsync(r.UnitId, r.OwnerPersonId, r.Description, r.SerialNumber, r.LicenceReference, ct).ConfigureAwait(false)));
        rec.MapPost("/private-arms/{id:guid}/deposit", async (Guid id, HandoverDecisionRequest r, PrivateArmsService s, CancellationToken ct) =>
        {
            await s.DepositAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/private-arms/{id:guid}/withdraw", async (Guid id, HandoverDecisionRequest r, PrivateArmsService s, CancellationToken ct) =>
        {
            await s.WithdrawAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/handovers", async (InitiateHandoverRequest r, HandoverService s, CancellationToken ct) =>
            Id(await s.InitiateAsync(r.UnitId, r.AppointmentId, r.OutgoingPersonId, r.IncomingPersonId, r.AuthorityReference, ct).ConfigureAwait(false)));
        rec.MapPost("/handovers/{id:guid}/verification", async (Guid id, LinkDocumentRequest r, HandoverService s, CancellationToken ct) =>
        {
            await s.LinkVerificationAsync(id, r.DocumentId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/handovers/{id:guid}/accept", async (Guid id, HandoverDecisionRequest r, HandoverService s, CancellationToken ct) =>
        {
            await s.AcceptAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/handovers/{id:guid}/dispute", async (Guid id, HandoverDecisionRequest r, HandoverService s, CancellationToken ct) =>
        {
            await s.DisputeAsync(id, r.Remarks ?? string.Empty, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/appointments/{id:guid}/roles/{roleId:guid}", async (Guid id, Guid roleId, AppointmentAccessService s, CancellationToken ct) =>
        {
            await s.AttachRoleAsync(id, roleId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapDelete("/appointments/{id:guid}/roles/{roleId:guid}", async (Guid id, Guid roleId, AppointmentAccessService s, CancellationToken ct) =>
        {
            await s.DetachRoleAsync(id, roleId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/boards", async (OrderBoardRequest r, BoardService s, CancellationToken ct) =>
            Id(await s.OrderAsync(r.UnitId, r.KindCode, r.Purpose, r.OrderReference, r.SubjectType, r.SubjectId, ct).ConfigureAwait(false)));
        rec.MapPost("/boards/{id:guid}/close", async (Guid id, FindingsRequest r, BoardService s, CancellationToken ct) =>
        {
            await s.CloseAsync(id, r.Findings, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/document-closures/{id:guid}/reconcile", async (Guid id, CompleteReviewActionRequest r, DocumentClosureService s, CancellationToken ct) =>
        {
            await s.ReconcileAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/document-closures/{id:guid}/close", async (Guid id, CompleteReviewActionRequest r, DocumentClosureService s, CancellationToken ct) =>
        {
            await s.CloseAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/review-actions", async (RecordReviewActionRequest r, ReviewActionService s, CancellationToken ct) =>
            Id(await s.RecordAsync(r.UnitId, r.ReviewMonth, r.Decision, r.OwnerPersonId, r.TargetDate, ct).ConfigureAwait(false)));
        rec.MapPost("/observations", async (RecordObservationRequest r, ReviewActionService s, CancellationToken ct) =>
            Id(await s.RecordObservationAsync(r.UnitId, r.Observation, r.Risk, r.CorrectiveAction, r.OwnerPersonId, r.DueDate, r.InspectionId, ct).ConfigureAwait(false)));
        rec.MapPost("/review-actions/{id:guid}/review", async (Guid id, ReviewActionService s, CancellationToken ct) =>
        {
            await s.ReviewAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/review-actions/{id:guid}/complete", async (Guid id, CompleteReviewActionRequest r, ReviewActionService s, CancellationToken ct) =>
        {
            await s.CompleteAsync(id, r.Remarks, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/loss-reports", async (ReportLossRequest r, LossReportService s, CancellationToken ct) =>
            Id(await s.ReportAsync(r.UnitId, r.ItemTypeId, r.SerializedItemId, r.Quantity, r.KindCode, r.DiscoveredAt, r.Circumstances, ct).ConfigureAwait(false)));
        rec.MapPost("/loss-reports/{id:guid}/inquiry", async (Guid id, LossReportService s, CancellationToken ct) =>
            Id(await s.RequestInquiryAsync(id, ct).ConfigureAwait(false)));
        rec.MapPost("/loss-reports/{id:guid}/close", async (Guid id, FindingsRequest r, LossReportService s, CancellationToken ct) =>
        {
            await s.CloseAsync(id, r.Findings, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/verifications", async (VerificationRequest r, ReconciliationService s, CancellationToken ct) =>
            Id(await s.StartVerificationAsync(r.UnitId, r.StoreId, r.StartedAt, r.SourceReference, r.Remarks, ct).ConfigureAwait(false)));
        rec.MapPost("/verifications/{id:guid}/members", async (Guid id, MemberRequest r, ReconciliationService s, CancellationToken ct) =>
        {
            await s.AddMemberAsync(id, r.PersonId, r.MemberRole, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/verifications/{id:guid}/counts", async (Guid id, CountRequest r, ReconciliationService s, CancellationToken ct) =>
            Id(await s.RecordCountAsync(id, r.ItemTypeId, r.SerializedItemId, r.LotId, r.CountedQuantity, r.Remarks, ct).ConfigureAwait(false)));
        rec.MapPost("/verifications/{id:guid}/complete", (Guid id, ReconciliationService s, CancellationToken ct) => s.CompleteVerificationAsync(id, ct));
        rec.MapGet("/discrepancies", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.DiscrepanciesAsync(q.Filter, q.Page, ct));
        rec.MapPost("/discrepancies/{id:guid}/notes", async (Guid id, NoteRequest r, ReconciliationService s, CancellationToken ct) =>
        {
            await s.AddNoteAsync(id, r.NoteText, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPut("/discrepancies/{id:guid}/responsible-person", async (Guid id, ResponsiblePersonRequest r, ReconciliationService s, CancellationToken ct) =>
        {
            await s.SetResponsiblePersonAsync(id, r.PersonId, r.PersonnelFlagId, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        rec.MapPost("/discrepancies/{id:guid}/resolution", async (Guid id, ResolutionRequest r, ReconciliationService s, CancellationToken ct) =>
            Results.Ok(new CodeResponse(await s.ProposeResolutionAsync(new ProposeResolution(id, r.ResolutionCode, r.Remarks, r.ResolutionDocumentId), ct).ConfigureAwait(false))));
    }

    private static void MapReports(RouteGroupBuilder api)
    {
        var rpt = api.MapGroup("/reports").WithTags("Reports");
        rpt.MapGet("/", async ([AsParameters] ListQuery q, ReportService s, CancellationToken ct) =>
        {
            var page = q.Page;
            var (items, total) = await s.ListAsync(q.UnitId ?? Guid.Empty, q.Kind, page.Skip, Math.Clamp(page.Take, 1, PageRequest.MaxTake), ct).ConfigureAwait(false);
            return Results.Ok(new Page<ReportListItem>(items, total, page.Skip, page.Take));
        });
        rpt.MapPost("/", (GenerateReport cmd, ReportService s, CancellationToken ct) => s.GenerateAsync(cmd, ct));
        rpt.MapGet("/{id:guid}", (Guid id, ReportService s, CancellationToken ct) => s.GetAsync(id, ct));
        rpt.MapPost("/{id:guid}/regenerate", (Guid id, RegenerateRequest r, ReportService s, CancellationToken ct) => s.RegenerateAsync(id, r.OutputFormat, ct));
        rpt.MapGet("/{id:guid}/file", async (Guid id, ReportService s, CancellationToken ct) =>
        {
            var file = await s.GetFileAsync(id, ct).ConfigureAwait(false);
            return Results.File(file.Content, file.ContentType, file.FileName);
        });
    }

    private static void MapAdministration(RouteGroupBuilder api)
    {
        var adm = api.MapGroup("/admin").WithTags("Administration");
        adm.MapGet("/settings", (AdministrationService s, CancellationToken ct) => s.GetSettingsAsync(ct));
        adm.MapPut("/settings/{key}", async (string key, SettingRequest r, AdministrationService s, CancellationToken ct) =>
        {
            await s.SetSettingAsync(key, r.Value, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        api.MapGet("/lookups", (AdministrationService s, CancellationToken ct) => s.GetLookupListsAsync(ct)).WithTags("Administration");
        adm.MapPost("/lookup-values", async (CreateLookupValue cmd, AdministrationService s, CancellationToken ct) => Id(await s.CreateLookupValueAsync(cmd, ct).ConfigureAwait(false)));
        adm.MapPut("/lookup-values/{id:guid}/active", async (Guid id, ActiveRequest r, AdministrationService s, CancellationToken ct) =>
        {
            await s.SetLookupValueActiveAsync(id, r.IsActive, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        api.MapGet("/terms/{language}", (string language, AdministrationService s, CancellationToken ct) => s.GetTermsAsync(language, ct)).WithTags("Administration");
        adm.MapPut("/terms/{language}/{key}", async (string language, string key, TermRequest r, AdministrationService s, CancellationToken ct) =>
        {
            await s.SetTermAsync(key, language, r.Text, ct).ConfigureAwait(false);
            return Results.NoContent();
        });

        adm.MapGet("/audit", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.AuditEntriesAsync(q.Filter, q.Page, ct));
        adm.MapGet("/security-events", ([AsParameters] ListQuery q, ListQueries s, CancellationToken ct) => s.SecurityEventsAsync(q.Filter, q.Page, ct));
        adm.MapGet("/ledger-integrity", (LedgerIntegrityService s, CancellationToken ct) => s.CheckAsync(ct));
        adm.MapPost("/ledger-integrity/rebuild", async (LedgerIntegrityService s, CancellationToken ct) => Results.Ok(new { rebuilt = await s.RebuildAsync(ct).ConfigureAwait(false) }));

        adm.MapGet("/backups", (BackupService s, CancellationToken ct) => s.ListAsync(ct));
        adm.MapPost("/backups", (BackupService s, CancellationToken ct) => s.CreateAsync(ct));
        adm.MapPost("/backups/{fileName}/verify", (string fileName, BackupService s, CancellationToken ct) => s.VerifyAsync(fileName, ct));
        adm.MapPost("/backups/restore", (RestoreRequest r, BackupService s, CancellationToken ct) => s.RestoreAsync(r.FileName, r.ConfirmFileName, ct));
    }
}
