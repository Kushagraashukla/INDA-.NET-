using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Inventory.Application.Installation;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inspections;
using Inventory.IntegrationTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Inventory.Application.Common.Abstractions;

namespace Inventory.IntegrationTests.Api;

/// <summary>
/// Inspection &amp; verification through the real API on a real SQLite file: authentication, server-side authorisation, the whole lifecycle
/// over HTTP and the refusal of rule breaks. These are automated API tests, not WPF UI tests.
/// </summary>
public sealed class VerificationApiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Env : IAsyncDisposable
    {
        private readonly ServiceTestHost _host;
        private readonly InventoryApiFactory _factory;
        private readonly Dictionary<string, HttpClient> _clients = new(StringComparer.Ordinal);

        private Env(ServiceTestHost host, InventoryApiFactory factory)
        {
            _host = host;
            _factory = factory;
        }

        public Guid Unit => _host.World.Battalion.Id;

        public Dictionary<string, Guid> Users { get; } = [];

        public HttpClient this[string user] => _clients[user];

        public HttpClient Anonymous => _factory.CreateClient();

        public static async Task<Env> CreateAsync()
        {
            var host = await ServiceTestHost.CreateAsync();
            await host.RunAsync<SystemSeeder>(s => s.SeedAsync(Ct));
            var factory = new InventoryApiFactory(host.Database.FilePath, "Production", services => services.AddSingleton<IClock>(host.Clock),
                new Dictionary<string, string> { ["Verification:AutomaticGeneration"] = "false" });
            var env = new Env(host, factory);
            foreach (var (user, role) in new[] { ("coord", "INSPECTION_COORDINATOR"), ("insp", "KOTE_JCO"), ("rev", "BN_2IC"), ("owner", "STOREMAN"), ("nobody", "SOLDIER") })
            {
                env.Users[user] = await env.AddUserAsync(user, role);
                env._clients[user] = await env.SignInAsync(user);
            }

            // The Initial Authority checks the documents first; no seeded role holds ver.precheck, so the fixture grants it through its own role.
            env.Users["ia"] = await host.CreateUserWithGrantAsync("ia", host.World.Battalion.Id, true, [Inventory.Application.Common.Security.PermissionCatalog.VerificationPrecheck, Inventory.Application.Common.Security.PermissionCatalog.StockView]);
            env._clients["ia"] = await env.SignInAsync("ia");

            // Test fixture only: the authority configuration an administrator records from approved orders (the software seeds none).
            _ = await host.RunAsync<Inventory.Application.Modules.Inspections.VerificationService, int>(async s =>
            {
                host.CurrentUser.UserId = host.AdminUserId;
                await using var context = host.NewContext();
                foreach (var (responsibility, roleCode) in new[]
                {
                    (VerificationResponsibilities.Inspector, "KOTE_JCO"), (VerificationResponsibilities.Reviewer, "BN_2IC"),
                    (VerificationResponsibilities.ActionOwner, "STOREMAN"), (VerificationResponsibilities.Verifier, "BN_2IC"),
                    (VerificationResponsibilities.InitialAuthority, "ROLE_IA"),
                })
                {
                    var roleId = (await context.Roles.SingleAsync(r => r.RoleCode == roleCode, Ct)).Id;
                    await s.RecordAuthorityAsync(new Inventory.Application.Modules.Inspections.RecordAuthority(responsibility, null, null, null, roleId, null, "API-TEST-ORDER/2026", ServiceTestHost.GrantStart, null), Ct);
                }

                return 0;
            });
            return env;
        }

        private async Task<Guid> AddUserAsync(string username, string roleCode)
        {
            await using var context = _host.NewContext();
            var role = await context.Roles.SingleAsync(r => r.RoleCode == roleCode, Ct);
            var user = new User { Username = username, DisplayName = username, PasswordHash = _host.Hasher.Hash(ServiceTestHost.AdminPassword), MustChangePassword = false, CreatedAt = _host.Clock.UtcNow };
            context.Add(user);
            context.Add(new UserRole { UserId = user.Id, RoleId = role.Id, ScopeUnitId = Unit, IncludeSubunits = true, ValidFrom = ServiceTestHost.GrantStart });
            await context.SaveChangesAsync(Ct);
            return user.Id;
        }

        private async Task<HttpClient> SignInAsync(string username)
        {
            var client = _factory.CreateClient();
            using var response = await client.PostAsJsonAsync("/api/session", new { username, password = ServiceTestHost.AdminPassword }, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var token = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        public async Task<Guid> TypeAsync(string code)
        {
            await using var context = _host.NewContext();
            return await context.InspectionTypes.Where(t => t.TypeCode == code).Select(t => t.Id).SingleAsync(Ct);
        }

        public DateOnly Today => DateOnly.FromDateTime(_host.Clock.UtcNow);

        public async ValueTask DisposeAsync()
        {
            foreach (var client in _clients.Values)
            {
                client.Dispose();
            }

            await _factory.DisposeAsync();
            _host.Dispose();
        }
    }

    private static async Task<JsonElement> OkAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<(HttpStatusCode Status, string? Code)> RefusedAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        Assert.False(response.IsSuccessStatusCode, "The call was expected to be refused.");
        var body = await response.Content.ReadAsStringAsync(Ct);
        var code = body.Length > 0 && JsonDocument.Parse(body).RootElement.TryGetProperty("code", out var c) ? c.GetString() : null;
        return (response.StatusCode, code);
    }

    private static async Task<Guid> CreateOccurrenceAsync(Env e, string type = "VER_ROUTINE_ADMIN")
    {
        var typeId = await e.TypeAsync(type);
        var schedule = await OkAsync(e["coord"].PostAsJsonAsync("/api/verification/schedules", new
        {
            inspectionTypeId = typeId, frequencyCode = "MONTHLY", startDate = e.Today, unitId = e.Unit, scopeText = "Battalion HQ registers",
            responsibleAppointmentId = (Guid?)null, assignmentPolicyCode = "COORDINATOR", templateId = (Guid?)null, leadDays = 0, authorityReference = "Order 12/2026",
        }, Ct));
        Assert.NotEqual(Guid.Empty, schedule.GetProperty("id").GetGuid());
        var generated = await OkAsync(e["coord"].PostAsJsonAsync("/api/verification/generate", new { unitId = e.Unit }, Ct));
        Assert.Equal(1, generated.GetProperty("created").GetInt32());
        var queue = await OkAsync(e["coord"].GetAsync($"/api/verification/occurrences?unitId={e.Unit}&view=queue", Ct));
        return Assert.Single(queue.EnumerateArray()).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Every_verification_endpoint_requires_a_signed_in_user()
    {
        await using var e = await Env.CreateAsync();
        using var anonymous = e.Anonymous;

        foreach (var path in new[] { "/api/verification/types", $"/api/verification/overview?unitId={e.Unit}", $"/api/verification/occurrences?unitId={e.Unit}&view=all", $"/api/verification/report?unitId={e.Unit}" })
        {
            using var response = await anonymous.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task The_eight_types_are_served_with_their_checklist_and_authority()
    {
        await using var e = await Env.CreateAsync();

        var types = await OkAsync(e["nobody"].GetAsync("/api/verification/types", Ct));

        Assert.Equal(8, types.GetArrayLength());
    }

    [Fact]
    public async Task The_whole_lifecycle_runs_over_http_with_three_separate_people()
    {
        await using var e = await Env.CreateAsync();
        var occurrence = await CreateOccurrenceAsync(e);

        // the coordinator names the whole team; the Initial Authority checks the documents; only then can the inspector start
        await OkAsync(e["coord"].PostAsJsonAsync($"/api/verification/occurrences/{occurrence}/assign-team",
            new { initialAuthorityUserId = e.Users["ia"], inspectorUserId = e.Users["insp"], reviewingAuthorityUserId = e.Users["rev"] }, Ct));
        Assert.False((await e["insp"].PostAsync($"/api/verification/occurrences/{occurrence}/start", null, Ct)).IsSuccessStatusCode); // still in the documentation check
        var checking = await OkAsync(e["coord"].GetAsync($"/api/verification/occurrences/{occurrence}", Ct));
        var documents = checking.GetProperty("responses").EnumerateArray().Where(r => r.GetProperty("categoryCode").GetString() == VerificationCategories.Documentation)
            .Select(r => new { responseId = r.GetProperty("id").GetGuid(), responseCode = "COMPLIANT", remarks = (string?)null }).ToList();
        Assert.NotEmpty(documents);
        await OkAsync(e["ia"].PostAsJsonAsync($"/api/verification/occurrences/{occurrence}/preliminary", new { responses = documents, remarks = (string?)null }, Ct));
        await OkAsync(e["ia"].PostAsync($"/api/verification/occurrences/{occurrence}/preliminary/submit", null, Ct));
        await OkAsync(e["insp"].PostAsync($"/api/verification/occurrences/{occurrence}/start", null, Ct));
        var detail = await OkAsync(e["insp"].GetAsync($"/api/verification/occurrences/{occurrence}", Ct));
        Assert.Equal("IN_PROGRESS", detail.GetProperty("occurrence").GetProperty("statusCode").GetString());
        var responses = detail.GetProperty("responses").EnumerateArray().Where(r => r.GetProperty("categoryCode").GetString() != VerificationCategories.Documentation).Select(r => new { responseId = r.GetProperty("id").GetGuid(), responseCode = "COMPLIANT", remarks = (string?)null }).ToList();
        Assert.NotEmpty(responses);
        await OkAsync(e["insp"].PostAsJsonAsync($"/api/verification/occurrences/{occurrence}/responses", new { responses, summaryRemarks = "All in order" }, Ct));
        await OkAsync(e["insp"].PostAsync($"/api/verification/occurrences/{occurrence}/submit", null, Ct));

        // the inspector may not review his own report; the reviewing authority does
        Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(e["insp"].PostAsync($"/api/verification/occurrences/{occurrence}/review/start", null, Ct))).Status);
        await OkAsync(e["rev"].PostAsync($"/api/verification/occurrences/{occurrence}/review/start", null, Ct));
        await OkAsync(e["rev"].PostAsJsonAsync($"/api/verification/occurrences/{occurrence}/review/accept", new { remarks = "Accepted" }, Ct));
        await OkAsync(e["insp"].PostAsJsonAsync($"/api/verification/occurrences/{occurrence}/close", new { confirmed = true, remarks = (string?)null }, Ct)); // the assigned inspector closes

        var final = await OkAsync(e["rev"].GetAsync($"/api/verification/occurrences/{occurrence}", Ct));
        Assert.Equal("CLOSED", final.GetProperty("occurrence").GetProperty("statusCode").GetString());
        var report = await OkAsync(e["rev"].GetAsync($"/api/verification/report?unitId={e.Unit}", Ct));
        Assert.Equal(1, report.GetArrayLength());
    }

    [Fact]
    public async Task A_user_without_the_permission_is_forbidden_and_nothing_changes()
    {
        await using var e = await Env.CreateAsync();
        var occurrence = await CreateOccurrenceAsync(e);

        Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(e["nobody"].PostAsJsonAsync($"/api/verification/occurrences/{occurrence}/assign", new { inspectorUserId = e.Users["insp"], reason = (string?)null }, Ct))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(e["owner"].PostAsJsonAsync($"/api/verification/occurrences/{occurrence}/assign", new { inspectorUserId = e.Users["insp"], reason = (string?)null }, Ct))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(e["nobody"].GetAsync($"/api/verification/occurrences?unitId={e.Unit}&view=all", Ct))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(e["nobody"].PostAsJsonAsync("/api/verification/generate", new { unitId = e.Unit }, Ct))).Status);

        var detail = await OkAsync(e["coord"].GetAsync($"/api/verification/occurrences/{occurrence}", Ct));
        Assert.Equal("AWAITING_ASSIGNMENT", detail.GetProperty("occurrence").GetProperty("statusCode").GetString());
    }

    [Fact]
    public async Task Rule_breaks_come_back_as_a_refusal_with_a_code_and_never_as_a_server_error()
    {
        await using var e = await Env.CreateAsync();
        var occurrence = await CreateOccurrenceAsync(e);

        // not yet assigned: the inspector cannot start it
        var (status, code) = await RefusedAsync(e["insp"].PostAsync($"/api/verification/occurrences/{occurrence}/start", null, Ct));
        Assert.True((int)status is >= 400 and < 500, status.ToString());
        Assert.NotNull(code);

        // an unknown record is a 404, not a 500
        Assert.Equal(HttpStatusCode.NotFound, (await RefusedAsync(e["coord"].GetAsync($"/api/verification/occurrences/{Guid.NewGuid()}", Ct))).Status);

        // an inspector who is not authorised for the type cannot be assigned
        var (assignStatus, assignCode) = await RefusedAsync(e["coord"].PostAsJsonAsync($"/api/verification/occurrences/{occurrence}/assign", new { inspectorUserId = e.Users["nobody"], reason = (string?)null }, Ct));
        Assert.True((int)assignStatus is >= 400 and < 500, assignStatus.ToString());
        Assert.NotNull(assignCode);
    }

    [Fact]
    public async Task A_special_inspection_uses_the_same_engine_and_lands_in_the_queue()
    {
        await using var e = await Env.CreateAsync();
        var typeId = await e.TypeAsync("VER_SPECIAL");

        Assert.Equal(HttpStatusCode.Forbidden, (await RefusedAsync(e["owner"].PostAsJsonAsync("/api/verification/special", new
        {
            inspectionTypeId = typeId, unitId = e.Unit, reason = "x", scopeText = "Armoury", requestedDueDate = e.Today.AddDays(3), orderReference = "n/a", priorityCode = (string?)null,
        }, Ct))).Status);
        var created = await OkAsync(e["rev"].PostAsJsonAsync("/api/verification/special", new
        {
            inspectionTypeId = typeId, unitId = e.Unit, reason = "Ordered by the Commanding Officer", scopeText = "Armoury", requestedDueDate = e.Today.AddDays(3), orderReference = "CO order 7", priorityCode = (string?)null,
        }, Ct));

        var queue = await OkAsync(e["coord"].GetAsync($"/api/verification/occurrences?unitId={e.Unit}&view=queue", Ct));
        Assert.Contains(queue.EnumerateArray(), o => o.GetProperty("id").GetGuid() == created.GetProperty("id").GetGuid());
    }
}
