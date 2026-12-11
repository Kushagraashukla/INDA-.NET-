using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Transactions;
using Inventory.IntegrationTests.Application;
using Inventory.IntegrationTests.Application.Workflows;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Api;

/// <summary>
/// Routes added for the desktop client: the signed-in user's profile, requester names in scope,
/// read-only document access for approvers, serial registration by receiving-unit makers,
/// outstanding return quantities, teams, approval rules/requests and maintenance reference data.
/// </summary>
public sealed class DesktopSupportEndpointsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Api : IAsyncDisposable
    {
        private Api(WorkflowWorld world)
        {
            World = world;
            Factory = new InventoryApiFactory(world.Host.Database.FilePath, "Production", services => services.AddSingleton<IClock>(world.Host.Clock));
        }

        public WorkflowWorld World { get; }

        public InventoryApiFactory Factory { get; }

        public static async Task<Api> CreateAsync() => new(await WorkflowWorld.CreateAsync());

        public async Task<HttpClient> SignInAsync(string username)
        {
            var client = Factory.CreateClient();
            using var response = await client.PostAsJsonAsync("/api/session", new { username, password = ServiceTestHost.AdminPassword }, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var token = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            World.Dispose();
        }
    }

    private static async Task<JsonElement> OkAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        return response.StatusCode;
    }

    [Fact]
    public async Task Malformed_requests_are_refused_as_bad_requests_without_internal_detail()
    {
        await using var api = await Api.CreateAsync();
        using var admin = await api.SignInAsync("admin");
        using var content = new StringContent("{\"levelTypeId\":\"not-a-guid\",\"parentUnitId\":[1]}", System.Text.Encoding.UTF8, "application/json");

        using var response = await admin.PostAsync("/api/organization/units", content, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Inventory.Application", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Me_returns_the_users_own_grants_and_permissions_only()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await w.Host.CreateUserWithGrantAsync("clerk", w.Core.AlphaCompany.Id, includeSubunits: false, [PermissionCatalog.StockView, PermissionCatalog.DocumentCreate]);
        using var clerk = await api.SignInAsync("clerk");
        using var anonymous = api.Factory.CreateClient();

        var me = await OkAsync(clerk.GetAsync("/api/session/me", Ct));

        Assert.Equal("clerk", me.GetProperty("username").GetString());
        var grant = Assert.Single(me.GetProperty("grants").EnumerateArray().ToList());
        Assert.Equal(w.Core.AlphaCompany.Id, grant.GetProperty("scopeUnitId").GetGuid());
        Assert.False(grant.GetProperty("includeSubunits").GetBoolean());
        Assert.Equal([PermissionCatalog.StockView, PermissionCatalog.DocumentCreate], grant.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(anonymous.GetAsync("/api/session/me", Ct)));
    }

    [Fact]
    public async Task Approvers_read_the_submitted_record_and_requester_name_but_never_decide_their_own()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await w.RequireApprovalAsync(DocumentKinds.ActionCode(DocumentKinds.Receipt));
        await w.Host.CreateUserWithGrantAsync("maker", w.Core.Battalion.Id, includeSubunits: true, [PermissionCatalog.DocumentCreate, PermissionCatalog.StockView]);
        await w.Host.CreateUserWithGrantAsync("outsider", w.Core.BravoCompany.Id, includeSubunits: false, [PermissionCatalog.ApprovalDecide]);
        using var maker = await api.SignInAsync("maker");
        using var checker = await api.SignInAsync("checker"); // apr.decide only (WorkflowWorld), no stock permission
        using var outsider = await api.SignInAsync("outsider");

        var created = await OkAsync(maker.PostAsJsonAsync("/api/documents", new
        {
            documentKindCode = DocumentKinds.Receipt, unitId = w.Core.Battalion.Id, effectiveAt = w.Host.Clock.UtcNow.AddHours(-1),
            lines = new[] { new { itemTypeId = w.Core.Helmet.Id, quantity = 4 } }, toStoreId = w.Core.Store.Id, ownerUnitId = w.Core.Battalion.Id,
        }, Ct));
        var documentId = created.GetProperty("documentId").GetGuid();
        var submitted = await OkAsync(maker.PostAsync($"/api/documents/{documentId}/submit", null, Ct));
        var requestId = submitted.GetProperty("approvalRequestId").GetGuid();

        var document = await OkAsync(checker.GetAsync($"/api/documents/{documentId}", Ct));
        var queue = await OkAsync(checker.GetAsync($"/api/approvals?unitId={w.Core.Battalion.Id}&status=PENDING", Ct));
        var request = await OkAsync(checker.GetAsync($"/api/approvals/{requestId}", Ct));

        Assert.Equal(4, document.GetProperty("lines")[0].GetProperty("quantity").GetInt32());
        Assert.Equal("maker", queue.GetProperty("items")[0].GetProperty("makerName").GetString());
        Assert.Equal("maker", request.GetProperty("request").GetProperty("makerName").GetString());
        Assert.Single(request.GetProperty("steps").EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(outsider.GetAsync($"/api/documents/{documentId}", Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(outsider.GetAsync($"/api/approvals/{requestId}", Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(outsider.GetAsync($"/api/approvals?unitId={w.Core.Battalion.Id}", Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(checker.PutAsJsonAsync($"/api/documents/{documentId}/lines", Array.Empty<object>(), Ct)));

        using var own = await maker.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true }, Ct);
        Assert.NotEqual(HttpStatusCode.OK, own.StatusCode); // makers hold no apr.decide; self-approval is impossible either way
    }

    [Fact]
    public async Task Receiving_makers_may_register_serials_and_lots_for_existing_items_only_in_their_unit()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await w.Host.CreateUserWithGrantAsync("storekeeper", w.Core.AlphaCompany.Id, includeSubunits: false, [PermissionCatalog.DocumentCreate]);
        using var storekeeper = await api.SignInAsync("storekeeper");

        var registered = await OkAsync(storekeeper.PostAsJsonAsync("/api/catalogue/serialized-items", new { itemTypeId = w.Core.Rifle.Id, serialNumber = "NEW-001", receivingUnitId = w.Core.AlphaCompany.Id }, Ct));
        var lot = await OkAsync(storekeeper.PostAsJsonAsync("/api/catalogue/lots", new { itemTypeId = w.Core.Cartridge.Id, lotNumber = "LOT-NEW", receivingUnitId = w.Core.AlphaCompany.Id }, Ct));
        using var duplicate = await storekeeper.PostAsJsonAsync("/api/catalogue/serialized-items", new { itemTypeId = w.Core.Rifle.Id, serialNumber = "NEW-001", receivingUnitId = w.Core.AlphaCompany.Id }, Ct);
        using var wrongTracking = await storekeeper.PostAsJsonAsync("/api/catalogue/serialized-items", new { itemTypeId = w.Core.Helmet.Id, serialNumber = "H-1", receivingUnitId = w.Core.AlphaCompany.Id }, Ct);
        var duplicateProblem = await duplicate.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var trackingProblem = await wrongTracking.Content.ReadFromJsonAsync<JsonElement>(Ct);

        Assert.NotEqual(Guid.Empty, registered.GetProperty("id").GetGuid());
        Assert.NotEqual(Guid.Empty, lot.GetProperty("id").GetGuid());
        Assert.Equal("inv.serialized_item.duplicate_serial", duplicateProblem.GetProperty("code").GetString());
        Assert.Equal("inv.serialized_item.type", trackingProblem.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(storekeeper.PostAsJsonAsync("/api/catalogue/serialized-items", new { itemTypeId = w.Core.Rifle.Id, serialNumber = "NEW-002" }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(storekeeper.PostAsJsonAsync("/api/catalogue/serialized-items", new { itemTypeId = w.Core.Rifle.Id, serialNumber = "NEW-003", receivingUnitId = w.Core.BravoCompany.Id }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(storekeeper.PostAsJsonAsync("/api/catalogue/item-types", new { categoryId = Guid.NewGuid(), itemCode = "X", nomenclature = "X", trackingModeCode = "QUANTITY", unitOfMeasureValueId = Guid.NewGuid() }, Ct)));
    }

    [Fact]
    public async Task Assignment_lines_report_what_is_still_outstanding_after_a_partial_return()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await w.ReceiveAsync(w.Helmets(10));
        var assignment = await w.IssueToRiflemanAsync(w.Helmets(3));
        var issueLine = (await w.LinesAsync(assignment.IssueDocumentId)).Single();
        var ret = await w.Host.RunAsync<AssignmentService, DocumentCreated>(s => s.CreateReturnAsync(assignment.AssignmentId, w.Host.Clock.UtcNow, [new ReturnLineInput(issueLine.Id, 1)], Ct));
        await w.Host.RunAsync<DocumentService, SubmissionResult>(s => s.SubmitAsync(ret.DocumentId, Ct));
        using var admin = await api.SignInAsync("admin");

        var lines = await OkAsync(admin.GetAsync($"/api/assignments/{assignment.AssignmentId}/lines", Ct));

        var line = lines[0];
        Assert.Equal(3, line.GetProperty("issued").GetInt32());
        Assert.Equal(1, line.GetProperty("returned").GetInt32());
        Assert.Equal(2, line.GetProperty("outstanding").GetInt32());
    }

    [Fact]
    public async Task Reference_lists_for_teams_rules_and_maintenance_follow_their_read_permissions()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await w.Host.CreateUserWithGrantAsync("viewer", w.Core.AlphaCompany.Id, includeSubunits: false, [PermissionCatalog.StockView]);
        using var admin = await api.SignInAsync("admin");
        using var viewer = await api.SignInAsync("viewer");

        var rules = await OkAsync(admin.GetAsync("/api/approvals/rules", Ct));
        var types = await OkAsync(viewer.GetAsync("/api/maintenance/inspection-types", Ct));
        var templates = await OkAsync(viewer.GetAsync("/api/maintenance/templates", Ct));
        var schedules = await OkAsync(viewer.GetAsync($"/api/maintenance/schedules?unitId={w.Core.AlphaCompany.Id}", Ct));
        var teams = await OkAsync(admin.GetAsync($"/api/personnel/teams?unitId={w.Core.Battalion.Id}", Ct));

        Assert.Contains(rules.EnumerateArray(), r => r.GetProperty("actionCode").GetString() == "TRX.RECEIPT");
        Assert.Equal(JsonValueKind.Array, types.ValueKind);
        Assert.Equal(JsonValueKind.Array, templates.ValueKind);
        Assert.Equal(JsonValueKind.Array, schedules.ValueKind);
        Assert.Equal(JsonValueKind.Array, teams.ValueKind);
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(viewer.GetAsync("/api/approvals/rules", Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(viewer.GetAsync($"/api/maintenance/schedules?unitId={w.Core.BravoCompany.Id}", Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(viewer.GetAsync($"/api/personnel/teams?unitId={w.Core.AlphaCompany.Id}", Ct)));
    }
}
