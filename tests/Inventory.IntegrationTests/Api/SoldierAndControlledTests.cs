using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Installation;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Transactions;
using Inventory.IntegrationTests.Application;
using Inventory.IntegrationTests.Application.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Api;

/// <summary>
/// Soldier records with verification, transfers and history; safeguards on controlled items; catalogue
/// pictures; and the upgrade that moves Havildar work to the Company NCO. Real API, real SQLite file.
/// </summary>
public sealed class SoldierAndControlledTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Api(WorkflowWorld world) : IAsyncDisposable
    {
        public WorkflowWorld World { get; } = world;

        public InventoryApiFactory Factory { get; } = new(world.Host.Database.FilePath, "Production", services => services.AddSingleton<IClock>(world.Host.Clock));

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

    private static async Task<string?> CodeAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        Assert.False(response.IsSuccessStatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return problem.TryGetProperty("code", out var code) ? code.GetString() : response.StatusCode.ToString();
    }

    private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        return response.StatusCode;
    }

    /// <summary>The seeded rule: Company JCO verifies, Company Commander authorises (the installer adds it on API start).</summary>
    private static async Task GrantSeededProfileAsync(WorkflowWorld w, string username, string roleCode, Guid unitId)
    {
        await using var context = w.Host.NewContext();
        var role = await context.Roles.SingleAsync(r => r.RoleCode == roleCode, Ct);
        var user = new User { Username = username, DisplayName = username, PasswordHash = w.Host.Hasher.Hash(ServiceTestHost.AdminPassword), MustChangePassword = false, CreatedAt = w.Now };
        context.Add(user);
        context.Add(new UserRole { UserId = user.Id, RoleId = role.Id, ScopeUnitId = unitId, IncludeSubunits = true, ValidFrom = ServiceTestHost.GrantStart });
        await context.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_soldier_is_verified_before_being_on_strength_then_edited_transferred_and_kept_when_deactivated()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        _ = api.Factory.CreateClient(); // starts the host, which seeds profiles and the PER.REGISTRATION rule
        await GrantSeededProfileAsync(w, "nco", "COY_NCO", w.Core.AlphaCompany.Id);
        await GrantSeededProfileAsync(w, "jco", "COY_JCO", w.Core.AlphaCompany.Id);
        await GrantSeededProfileAsync(w, "cdr", "COY_COMMANDER", w.Core.AlphaCompany.Id);
        await w.ReceiveAsync(w.Helmets(5));
        using var nco = await api.SignInAsync("nco");
        using var jco = await api.SignInAsync("jco");
        using var cdr = await api.SignInAsync("cdr");

        var body = new { unitId = w.Core.AlphaCompany.Id, personnelNumber = "SLD-001", fullName = "Test Soldier" };
        var created = await OkAsync(nco.PostAsJsonAsync("/api/soldiers", body, Ct));
        var personId = created.GetProperty("personId").GetGuid();
        var requestId = created.GetProperty("approvalRequestId").GetGuid();
        Assert.Equal("per.person.duplicate_number", await CodeAsync(nco.PostAsJsonAsync("/api/soldiers", body, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(nco.PostAsJsonAsync("/api/soldiers", new { unitId = w.Core.BravoCompany.Id, personnelNumber = "SLD-002", fullName = "Other" }, Ct)));

        // Not yet verified: the maker cannot verify, and nothing can be issued to the record.
        Assert.NotEqual(HttpStatusCode.OK, await StatusAsync(nco.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true }, Ct)));
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<AssignmentService, AssignmentCreated>(s => s.IssueAsync(
            new IssueOnAssignment(w.Core.Battalion.Id, w.Core.Store.Id, personId, null, w.Earlier, new DateOnly(2026, 1, 15), [w.Helmets(1)]), Ct)));
        Assert.Equal("per.person.not_verified", refused.Code);
        var list = await OkAsync(nco.GetAsync($"/api/personnel?unitId={w.Core.AlphaCompany.Id}&search=SLD-001", Ct));
        Assert.Equal("PENDING", list.GetProperty("items")[0].GetProperty("registrationStatus").GetString());

        await OkAsync(jco.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true }, Ct));
        await OkAsync(cdr.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true }, Ct));
        var guidance = await OkAsync(nco.GetAsync($"/api/workflow/guidance?subjectType=per_person&subjectId={personId}", Ct));
        Assert.All(guidance.GetProperty("steps").EnumerateArray(), s => Assert.Equal("DONE", s.GetProperty("state").GetString()));

        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(nco.PutAsJsonAsync($"/api/soldiers/{personId}", new { fullName = "Test Soldier Updated" }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(nco.PostAsJsonAsync($"/api/soldiers/{personId}/transfer", new { unitId = w.Core.BravoCompany.Id }, Ct)));
        using var admin = await api.SignInAsync("admin");
        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(admin.PostAsJsonAsync($"/api/soldiers/{personId}/transfer", new { unitId = w.Core.BravoCompany.Id }, Ct)));
        var profile = await OkAsync(admin.GetAsync($"/api/soldiers/{personId}", Ct));
        Assert.Equal(w.Core.BravoCompany.Id, profile.GetProperty("unitId").GetGuid());
        Assert.Equal(2, profile.GetProperty("postings").GetArrayLength()); // the earlier posting is kept
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(nco.GetAsync($"/api/soldiers/{personId}", Ct))); // no longer in the NCO's company

        // On the day of the transfer the soldier is listed once, in the new unit only.
        var all = await OkAsync(admin.GetAsync($"/api/personnel?unitId={w.Core.Battalion.Id}&search=SLD-001", Ct));
        var row = Assert.Single(all.GetProperty("items").EnumerateArray().ToList());
        Assert.Equal(w.Core.BravoCompany.Id, row.GetProperty("postedUnitId").GetGuid());
        Assert.Equal(0, (await OkAsync(admin.GetAsync($"/api/personnel?unitId={w.Core.AlphaCompany.Id}&search=SLD-001", Ct))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Controlled_items_need_an_authority_reference_and_a_second_person_even_where_the_matrix_would_not()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        _ = api.Factory.CreateClient(); // starts the host, which seeds the default approver role
        var rifle = await w.RegisterRifleAsync("CTRL-1");
        await using (var context = w.Host.NewContext())
        {
            (await context.Settings.SingleAsync(s => s.SettingKey == SettingKeys.ControlledItemSafeguards, Ct)).SettingValue = "true";
            await context.SaveChangesAsync(Ct);
        }

        var receipt = new CreateDocument(DocumentKinds.Receipt, w.Core.Battalion.Id, w.Earlier, [w.Rifle(rifle)], ToStoreId: w.Core.Store.Id, OwnerUnitId: w.Core.Battalion.Id);
        var draft = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(receipt, Ct));
        var missing = await Assert.ThrowsAsync<BusinessRuleException>(() => w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(draft.DocumentId, Ct)));
        Assert.Equal("trx.controlled.authority", missing.Code);

        var authorised = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(receipt with { AuthorityReference = "AUTH/1" }, Ct));
        var result = await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(authorised.DocumentId, Ct));
        Assert.Equal(DocumentStatuses.Submitted, result.StatusCode); // the test matrix needs no approval, the safeguard does
        Assert.NotNull(result.ApprovalRequestId);
        Assert.Empty(await w.HoldingsAsync(w.Core.Rifle.Id)); // nothing on charge until a second person approves
    }

    [Fact]
    public async Task Catalogue_pictures_must_be_real_images_with_a_source_and_only_catalogue_managers_upload_them()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await w.Host.CreateUserWithGrantAsync("viewer", w.Core.Battalion.Id, includeSubunits: true, [PermissionCatalog.StockView]);
        using var admin = await api.SignInAsync("admin");
        using var viewer = await api.SignInAsync("viewer");
        var url = $"/api/catalogue/item-types/{w.Core.Helmet.Id}/image";
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(viewer.GetAsync(url, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(viewer.PutAsJsonAsync(url, new { content = png, sourceNote = "x" }, Ct)));
        Assert.Equal("inv.image.type", await CodeAsync(admin.PutAsJsonAsync(url, new { content = "<svg/>"u8.ToArray(), sourceNote = "x" }, Ct)));
        Assert.Equal("inv.image.size", await CodeAsync(admin.PutAsJsonAsync(url, new { content = png.Concat(new byte[1_048_576]).ToArray(), sourceNote = "x" }, Ct)));
        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(admin.PutAsJsonAsync(url, new { content = png, sourceNote = "Own photograph" }, Ct)));
        using var file = await viewer.GetAsync(url, Ct);
        Assert.Equal("image/png", file.Content.Headers.ContentType!.MediaType);
        Assert.Equal(png, await file.Content.ReadAsByteArrayAsync(Ct));
        await using var context = w.Host.NewContext();
        Assert.DoesNotContain(await context.AuditEntries.Where(a => a.TableName == "inv_item_image").Select(a => a.ChangesJson).ToListAsync(Ct), json => json.Contains("iVBORw", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Upgrading_an_installation_moves_havildar_grants_to_the_company_nco_and_keeps_history()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        _ = api.Factory.CreateClient();
        Guid userId;
        await using (var context = w.Host.NewContext())
        {
            var role = new Role { RoleCode = "COY_HAVILDAR", Name = "Havildar", PortalCode = PortalCodes.Company };
            var user = new User { Username = "old.hav", DisplayName = "old.hav", PasswordHash = "x", CreatedAt = w.Now };
            context.AddRange(role, user);
            context.Add(new UserRole { UserId = user.Id, RoleId = role.Id, ScopeUnitId = w.Core.AlphaCompany.Id, IncludeSubunits = true, ValidFrom = ServiceTestHost.GrantStart });
            await context.SaveChangesAsync(Ct);
            userId = user.Id;
        }

        await w.Run<SystemSeeder, int>(s => s.SeedAsync(Ct));
        Assert.Equal(0, await w.Run<SystemSeeder, int>(s => s.SeedAsync(Ct))); // idempotent

        await using var after = w.Host.NewContext();
        var grants = await after.UserRoles.Where(g => g.UserId == userId).Join(after.Roles, g => g.RoleId, r => r.Id, (g, r) => new { r.RoleCode, r.IsActive, g.ValidTo }).ToListAsync(Ct);
        Assert.Equal(2, grants.Count); // nothing deleted
        Assert.Contains(grants, g => g is { RoleCode: "COY_NCO", ValidTo: null });
        Assert.Contains(grants, g => g.RoleCode == "COY_HAVILDAR" && !g.IsActive && g.ValidTo is not null);
    }
}
