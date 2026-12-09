using System.Net;
using System.Net.Http;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;

namespace Inventory.Desktop.Tests;

[Collection(SharedUiState.Name)]
public sealed class ApiClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Authenticated_calls_carry_the_bearer_token_and_writes_carry_the_idempotency_key()
    {
        var handler = new StubHandler(_ => StubHandler.Json(new { documentId = Guid.NewGuid(), documentNumber = "RCT/1" }));
        var world = new ClientWorld(handler);
        world.ApiSession.Start("secret-session");

        await world.Api.CreateDocumentAsync(new CreateDocument("RECEIPT", Guid.NewGuid(), DateTime.UtcNow, []), Ct, "attempt-1:create");

        var request = Assert.Single(handler.Requests);
        Assert.Equal("Bearer secret-session", request.Headers["Authorization"]);
        Assert.Equal("attempt-1:create", request.Headers[ApiClient.IdempotencyHeader]);
        Assert.Contains("\"documentKindCode\":\"RECEIPT\"", request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Problem_details_become_an_api_exception_with_kind_title_code_and_trace_id()
    {
        var handler = new StubHandler(_ => StubHandler.Problem(HttpStatusCode.BadRequest, "The effective time cannot be in the future.", "trx.effective.future", "00-abc-01"));
        var world = new ClientWorld(handler);

        var error = await Assert.ThrowsAsync<ApiException>(() => world.Api.SubmitDocumentAsync(Guid.NewGuid(), Ct));

        Assert.Equal(ApiErrorKind.Rule, error.Kind);
        Assert.Equal("The effective time cannot be in the future.", error.Title);
        Assert.Equal("trx.effective.future", error.Code);
        Assert.Equal("00-abc-01", error.TraceId);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, ApiErrorKind.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, ApiErrorKind.NotFound)]
    [InlineData(HttpStatusCode.Conflict, ApiErrorKind.Conflict)]
    [InlineData(HttpStatusCode.InternalServerError, ApiErrorKind.Server)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ApiErrorKind.Server)]
    public async Task Status_codes_map_to_error_kinds(HttpStatusCode status, ApiErrorKind expected)
    {
        var world = new ClientWorld(new StubHandler(_ => StubHandler.Problem(status, "x")));

        var error = await Assert.ThrowsAsync<ApiException>(() => world.Api.UnitsAsync(Ct));

        Assert.Equal(expected, error.Kind);
    }

    [Fact]
    public async Task A_401_on_an_authenticated_call_ends_the_local_session()
    {
        var world = new ClientWorld(new StubHandler(_ => StubHandler.Problem(HttpStatusCode.Unauthorized, "Sign in first.")));
        world.ApiSession.Start("expired");
        var expired = false;
        world.ApiSession.Expired += (_, _) => expired = true;

        var error = await Assert.ThrowsAsync<ApiException>(() => world.Api.UnitsAsync(Ct));

        Assert.Equal(ApiErrorKind.Unauthorized, error.Kind);
        Assert.True(expired);
        Assert.False(world.ApiSession.HasToken);
    }

    [Fact]
    public async Task A_failed_sign_in_does_not_raise_session_expiry()
    {
        var world = new ClientWorld(new StubHandler(_ => StubHandler.Problem(HttpStatusCode.Unauthorized, "Sign-in failed.")));
        var expired = false;
        world.ApiSession.Expired += (_, _) => expired = true;

        await Assert.ThrowsAsync<ApiException>(() => world.Api.SignInAsync("someone", "wrong", Ct));

        Assert.False(expired);
    }

    [Fact]
    public async Task An_unreachable_service_is_reported_as_a_network_failure()
    {
        var world = new ClientWorld(new StubHandler(_ => throw new HttpRequestException("connection refused")));

        var error = await Assert.ThrowsAsync<ApiException>(() => world.Api.HealthAsync(Ct));

        Assert.Equal(ApiErrorKind.Network, error.Kind);
    }

    [Fact]
    public void List_queries_include_only_the_parameters_that_are_set()
    {
        var unit = Guid.Parse("11111111-2222-3333-4444-555555555555");

        var path = ApiClient.WithQuery("api/documents", new ListQuery(Skip: 50, Take: 25, Sort: "createdAt", Desc: true, UnitId: unit, Status: "SUBMITTED", Search: " RCT/7 "));

        Assert.Equal("api/documents?skip=50&take=25&sort=createdAt&desc=true&unitId=11111111-2222-3333-4444-555555555555&status=SUBMITTED&search=RCT%2F7", path);
    }

    private static readonly UnitListItem Top = new(Guid.NewGuid(), null, Guid.NewGuid(), "HQ", "Headquarters", null, true);
    private static readonly UnitListItem Alpha = new(Guid.NewGuid(), Top.Id, Guid.NewGuid(), "A", "Alpha", null, true);
    private static readonly UnitListItem Bravo = new(Guid.NewGuid(), Top.Id, Guid.NewGuid(), "B", "Bravo", null, true);
    private static readonly UnitListItem AlphaOne = new(Guid.NewGuid(), Alpha.Id, Guid.NewGuid(), "A1", "Alpha One", null, true);
    private static readonly IReadOnlyList<UnitListItem> Units = [Top, Alpha, Bravo, AlphaOne];

    private static SessionProfile Profile(params ProfileGrant[] grants) => new(Guid.NewGuid(), "u", "User", null, false, grants);

    private static ProfileGrant Grant(UnitListItem scope, bool subunits, params string[] permissions) =>
        new("R", "Role", scope.Id, subunits, new DateOnly(2026, 1, 1), null, permissions);

    [Fact]
    public void Access_follows_the_api_scope_rule_unit_and_optionally_the_units_below_it()
    {
        var profile = Profile(Grant(Alpha, subunits: true, "inv.stock.view", "trx.document.create"), Grant(Bravo, subunits: false, "apr.decide"));

        Assert.Contains(Capability.RecordStock, CapabilityProbe.Resolve(profile, AlphaOne, Units)); // inherited from Alpha
        Assert.Contains(Capability.StockView, CapabilityProbe.Resolve(profile, Alpha, Units));
        Assert.DoesNotContain(Capability.StockView, CapabilityProbe.Resolve(profile, Bravo, Units)); // sibling
        Assert.DoesNotContain(Capability.StockView, CapabilityProbe.Resolve(profile, Top, Units));   // never upwards
        Assert.Contains(Capability.ApprovalDecide, CapabilityProbe.Resolve(profile, Bravo, Units));
        Assert.DoesNotContain(Capability.ApprovalDecide, CapabilityProbe.Resolve(profile, AlphaOne, Units));
    }

    [Fact]
    public void Installation_wide_access_needs_a_grant_on_a_top_unit_including_its_subunits()
    {
        var subunitOnly = Profile(Grant(Alpha, subunits: true, "idn.user.manage", "mnt.record"));
        var topWithout = Profile(Grant(Top, subunits: false, "idn.user.manage"));
        var topWide = Profile(Grant(Top, subunits: true, "idn.user.manage", "mnt.record"));

        Assert.DoesNotContain(Capability.UserManage, CapabilityProbe.Resolve(subunitOnly, Alpha, Units));
        Assert.DoesNotContain(Capability.MaintenanceView, CapabilityProbe.Resolve(subunitOnly, Alpha, Units));
        Assert.DoesNotContain(Capability.UserManage, CapabilityProbe.Resolve(topWithout, Top, Units));
        Assert.Contains(Capability.UserManage, CapabilityProbe.Resolve(topWide, Bravo, Units));
        Assert.Contains(Capability.MaintenanceView, CapabilityProbe.Resolve(topWide, Bravo, Units));
    }

    [Fact]
    public void Recording_stock_needs_both_document_creation_and_stock_view()
    {
        var viewOnly = Profile(Grant(Alpha, subunits: false, "inv.stock.view"));
        var createOnly = Profile(Grant(Alpha, subunits: false, "trx.document.create"));

        Assert.DoesNotContain(Capability.RecordStock, CapabilityProbe.Resolve(viewOnly, Alpha, Units));
        Assert.DoesNotContain(Capability.RecordStock, CapabilityProbe.Resolve(createOnly, Alpha, Units));
    }

    [Fact]
    public void The_first_unit_is_the_last_used_one_or_the_highest_granted_unit()
    {
        var profile = Profile(Grant(AlphaOne, subunits: false, "inv.stock.view"), Grant(Bravo, subunits: false, "apr.decide"));

        Assert.Equal(Bravo.Id, CapabilityProbe.ChooseInitialUnit(profile, Units, null)!.Id);
        Assert.Equal(AlphaOne.Id, CapabilityProbe.ChooseInitialUnit(profile, Units, AlphaOne.Id)!.Id);
        Assert.Equal(Top.Id, CapabilityProbe.ChooseInitialUnit(Profile(), Units, null)!.Id);
    }
    [Fact]
    public void Units_are_ordered_top_down_from_the_root()
    {
        var root = new UnitListItem(Guid.NewGuid(), null, Guid.NewGuid(), "HQ", "Headquarters", null, true);
        var b = new UnitListItem(Guid.NewGuid(), root.Id, Guid.NewGuid(), "B", "B Unit", null, true);
        var a = new UnitListItem(Guid.NewGuid(), root.Id, Guid.NewGuid(), "A", "A Unit", null, true);
        var a1 = new UnitListItem(Guid.NewGuid(), a.Id, Guid.NewGuid(), "A1", "A One", null, true);

        var ordered = CapabilityProbe.TopDown([a1, b, root, a]).Select(u => u.UnitCode).ToList();

        Assert.Equal(["HQ", "A", "B", "A1"], ordered);
    }
}
