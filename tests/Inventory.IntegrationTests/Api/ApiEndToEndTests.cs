using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Security;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Transactions;
using Inventory.IntegrationTests.Application;
using Inventory.IntegrationTests.Application.Workflows;
using Inventory.IntegrationTests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Api;

/// <summary>
/// End-to-end through HTTP: the real API host over a migrated SQLite file holding the workflow
/// test world, with the test clock. Covers sign-in, 401/403, organizational scope, issue / return /
/// replacement, approval, maintenance, reconciliation, reports, admin lists, backups and
/// duplicate-submit protection.
/// </summary>
public sealed class ApiEndToEndTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Api : IAsyncDisposable
    {
        private Api(WorkflowWorld world)
        {
            World = world;
            Factory = new InventoryApiFactory(world.Host.Database.FilePath, "Production", services =>
            {
                services.AddSingleton<IClock>(world.Host.Clock);
            });
        }

        public WorkflowWorld World { get; }

        public InventoryApiFactory Factory { get; }

        public static async Task<Api> CreateAsync() => new(await WorkflowWorld.CreateAsync());

        public async Task<HttpClient> SignInAsync(string username, string password = ServiceTestHost.AdminPassword)
        {
            var client = Factory.CreateClient();
            using var response = await client.PostAsJsonAsync("/api/session", new { username, password }, Ct);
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

    private static Guid IdOf(JsonElement element, string property = "id") => element.GetProperty(property).GetGuid();

    [Fact]
    public async Task Protected_routes_need_a_session_and_failed_sign_in_reveals_nothing()
    {
        await using var api = await Api.CreateAsync();
        using var anonymous = api.Factory.CreateClient();

        using var noSession = await anonymous.GetAsync("/api/organization/units", Ct);
        using var badPassword = await anonymous.PostAsJsonAsync("/api/session", new { username = "admin", password = "wrong-password" }, Ct);
        using var unknownUser = await anonymous.PostAsJsonAsync("/api/session", new { username = "nobody", password = "wrong-password" }, Ct);
        using var signedIn = await api.SignInAsync("admin");
        var units = await OkAsync(signedIn.GetAsync("/api/organization/units", Ct));

        Assert.Equal(HttpStatusCode.Unauthorized, noSession.StatusCode);
        Assert.Equal("application/problem+json", noSession.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.Unauthorized, badPassword.StatusCode);
        static async Task<string?> TitleAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("title").GetString();
        Assert.Equal(await TitleAsync(badPassword), await TitleAsync(unknownUser));
        Assert.Equal(unknownUser.StatusCode, badPassword.StatusCode);
        Assert.True(units.GetArrayLength() >= 3);

        await OkAsync(signedIn.DeleteAsync("/api/session", Ct));
        using var afterSignOut = await signedIn.GetAsync("/api/organization/units", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, afterSignOut.StatusCode);
    }

    [Fact]
    public async Task Permissions_and_organizational_scope_are_enforced_and_errors_are_problem_details()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await w.Host.CreateUserWithGrantAsync("viewer", w.Core.AlphaCompany.Id, includeSubunits: true, [PermissionCatalog.StockView]);
        using var viewer = await api.SignInAsync("viewer");
        using var admin = await api.SignInAsync("admin");

        using var inScope = await viewer.GetAsync($"/api/documents?unitId={w.Core.AlphaCompany.Id}", Ct);
        using var outOfScope = await viewer.GetAsync($"/api/documents?unitId={w.Core.Battalion.Id}", Ct);
        using var adminOnly = await viewer.GetAsync("/api/admin/settings", Ct);
        using var backups = await viewer.PostAsync("/api/admin/backups", null, Ct);
        using var badSort = await admin.GetAsync($"/api/documents?unitId={w.Core.Battalion.Id}&sort=password", Ct);
        using var badTake = await admin.GetAsync($"/api/documents?unitId={w.Core.Battalion.Id}&take=5000", Ct);
        using var missing = await admin.GetAsync($"/api/documents/{Guid.NewGuid()}", Ct);
        var problem = await badSort.Content.ReadFromJsonAsync<JsonElement>(Ct);

        Assert.Equal(HttpStatusCode.OK, inScope.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, outOfScope.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, adminOnly.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, backups.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badSort.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badTake.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("list.sort", problem.GetProperty("code").GetString());
        Assert.True(problem.TryGetProperty("traceId", out _));
        Assert.DoesNotContain("   at ", problem.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Receipt_issue_return_and_replacement_through_the_api()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        using var client = await api.SignInAsync("admin");

        var receipt = await OkAsync(client.PostAsJsonAsync("/api/documents", new
        {
            documentKindCode = DocumentKinds.Receipt, unitId = w.Core.Battalion.Id, effectiveAt = w.Earlier,
            lines = new[] { new { itemTypeId = w.Core.Helmet.Id, quantity = 10 } }, toStoreId = w.Core.Store.Id, ownerUnitId = w.Core.Battalion.Id,
        }, Ct));
        var posted = await OkAsync(client.PostAsync($"/api/documents/{IdOf(receipt, "documentId")}/submit", null, Ct));
        Assert.Equal(DocumentStatuses.Posted, posted.GetProperty("statusCode").GetString());

        async Task<JsonElement> IssueAsync(int quantity)
        {
            var issued = await OkAsync(client.PostAsJsonAsync("/api/assignments", new
            {
                unitId = w.Core.Battalion.Id, fromStoreId = w.Core.Store.Id, personId = w.Core.Rifleman.Id, effectiveAt = w.Earlier,
                startDate = "2026-01-15", lines = new[] { new { itemTypeId = w.Core.Helmet.Id, quantity } },
            }, Ct));
            await OkAsync(client.PostAsync($"/api/documents/{IdOf(issued, "issueDocumentId")}/submit", null, Ct));
            return issued;
        }

        var first = await IssueAsync(3);
        var issueDocument = await OkAsync(client.GetAsync($"/api/documents/{IdOf(first, "issueDocumentId")}", Ct));
        var issueLine = IdOf(issueDocument.GetProperty("lines")[0]);
        var returned = await OkAsync(client.PostAsJsonAsync($"/api/assignments/{IdOf(first, "assignmentId")}/returns", new
        {
            effectiveAt = w.Earlier.AddMinutes(10), lines = new[] { new { issueLineId = issueLine, quantity = 3, returnConditionValueId = w.DefectCondition.Id } },
        }, Ct));
        await OkAsync(client.PostAsync($"/api/documents/{IdOf(returned, "documentId")}/submit", null, Ct));
        await IssueAsync(3); // the replacement is a separate issue

        var assignments = await OkAsync(client.GetAsync($"/api/assignments?unitId={w.Core.Battalion.Id}&sort=assignmentNumber", Ct));
        var statuses = assignments.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("statusCode").GetString()).ToList();
        Assert.Equal([AssignmentStatuses.Closed, AssignmentStatuses.Active], statuses);
        var position = await OkAsync(client.GetAsync($"/api/stock/stores/{w.Core.Store.Id}/position", Ct));
        Assert.Contains("7", position.ToString(), StringComparison.Ordinal);
        var documents = await OkAsync(client.GetAsync($"/api/documents?unitId={w.Core.Battalion.Id}&status=POSTED&take=2&sort=effectiveAt&desc=true", Ct));
        Assert.Equal(4, documents.GetProperty("total").GetInt32());
        Assert.Equal(2, documents.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Approval_by_a_different_checker_posts_the_document_through_the_api()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await w.RequireApprovalAsync(DocumentKinds.ActionCode(DocumentKinds.Receipt));
        using var maker = await api.SignInAsync("admin");
        using var checker = await api.SignInAsync("checker");

        var receipt = await OkAsync(maker.PostAsJsonAsync("/api/documents", new
        {
            documentKindCode = DocumentKinds.Receipt, unitId = w.Core.Battalion.Id, effectiveAt = w.Earlier,
            lines = new[] { new { itemTypeId = w.Core.Helmet.Id, quantity = 4 } }, toStoreId = w.Core.Store.Id, ownerUnitId = w.Core.Battalion.Id,
        }, Ct));
        var documentId = IdOf(receipt, "documentId");
        var submitted = await OkAsync(maker.PostAsync($"/api/documents/{documentId}/submit", null, Ct));
        var requestId = submitted.GetProperty("approvalRequestId").GetGuid();
        var pending = await OkAsync(checker.GetAsync($"/api/approvals?unitId={w.Core.Battalion.Id}&status=PENDING", Ct));
        using var selfApproval = await maker.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true }, Ct);
        await OkAsync(checker.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true, remarks = "checked" }, Ct));
        var document = await OkAsync(maker.GetAsync($"/api/documents/{documentId}", Ct));

        Assert.Equal(1, pending.GetProperty("total").GetInt32());
        Assert.True(selfApproval.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.BadRequest);
        Assert.Equal(DocumentStatuses.Posted, document.GetProperty("document").GetProperty("statusCode").GetString());
    }

    [Fact]
    public async Task Maintenance_and_reconciliation_through_the_api()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        var rifle = await w.RegisterRifleAsync("R-100");
        await w.ReceiveAsync(w.Rifle(rifle), w.Helmets(5));
        using var client = await api.SignInAsync("admin");

        var defect = await OkAsync(client.PostAsJsonAsync("/api/maintenance/defects", new
        {
            serializedItemId = rifle, description = "Sight loose", detectedAt = w.Earlier.AddMinutes(30), sourceCode = "OTHER",
        }, Ct));
        var maintenanceCase = await OkAsync(client.PostAsJsonAsync("/api/maintenance/cases", new { serializedItemId = rifle, defectIds = new[] { IdOf(defect) } }, Ct));
        await OkAsync(client.PostAsJsonAsync($"/api/maintenance/cases/{IdOf(maintenanceCase)}/entries", new { entryAt = w.Earlier.AddMinutes(40), entryText = "Examined" }, Ct));
        var cases = await OkAsync(client.GetAsync("/api/maintenance/cases", Ct));

        var verification = await OkAsync(client.PostAsJsonAsync("/api/reconciliation/verifications", new
        {
            unitId = w.Core.Battalion.Id, storeId = w.Core.Store.Id, startedAt = w.Earlier.AddMinutes(45),
        }, Ct));
        var verificationId = IdOf(verification);
        await OkAsync(client.PostAsJsonAsync($"/api/reconciliation/verifications/{verificationId}/counts", new { itemTypeId = w.Core.Helmet.Id, countedQuantity = 4 }, Ct));
        await OkAsync(client.PostAsJsonAsync($"/api/reconciliation/verifications/{verificationId}/counts", new { itemTypeId = w.Core.Rifle.Id, serializedItemId = rifle, countedQuantity = 1 }, Ct));
        var discrepancyIds = await OkAsync(client.PostAsync($"/api/reconciliation/verifications/{verificationId}/complete", null, Ct));
        var discrepancies = await OkAsync(client.GetAsync($"/api/reconciliation/discrepancies?unitId={w.Core.Battalion.Id}", Ct));

        Assert.Equal(1, cases.GetProperty("total").GetInt32());
        Assert.Equal(1, discrepancyIds.GetArrayLength());
        Assert.Equal(-1, discrepancies.GetProperty("items")[0].GetProperty("quantityDifference").GetInt32());
    }

    [Fact]
    public async Task Reports_are_generated_listed_and_downloaded_unchanged_through_the_api()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await w.ReceiveAsync(w.Helmets(12));
        using var client = await api.SignInAsync("admin");

        var generated = await OkAsync(client.PostAsJsonAsync("/api/reports", new { reportCode = "PARADE_STATE", unitId = w.Core.Battalion.Id, outputFormat = "PDF" }, Ct));
        var reportId = IdOf(generated, "reportId");
        using var file = await client.GetAsync($"/api/reports/{reportId}/file", Ct);
        var bytes = await file.Content.ReadAsByteArrayAsync(Ct);
        var list = await OkAsync(client.GetAsync($"/api/reports?unitId={w.Core.Battalion.Id}", Ct));
        var details = await OkAsync(client.GetAsync($"/api/reports/{reportId}", Ct));
        var excel = await OkAsync(client.PostAsJsonAsync($"/api/reports/{reportId}/regenerate", new { outputFormat = "XLSX" }, Ct));

        Assert.Equal("application/pdf", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal(generated.GetProperty("contentSha256").GetString(), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant());
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        Assert.False(details.GetProperty("affectedByLaterEntries").GetBoolean());
        Assert.EndsWith(".xlsx", excel.GetProperty("fileName").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repeated_submit_with_the_same_idempotency_key_runs_once()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        using var client = await api.SignInAsync("admin");
        var body = new
        {
            documentKindCode = DocumentKinds.Receipt, unitId = w.Core.Battalion.Id, effectiveAt = w.Earlier,
            lines = new[] { new { itemTypeId = w.Core.Helmet.Id, quantity = 1 } }, toStoreId = w.Core.Store.Id, ownerUnitId = w.Core.Battalion.Id,
        };

        async Task<HttpResponseMessage> SendAsync(string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
            request.Headers.Add("Idempotency-Key", "receipt-1");
            return await client.SendAsync(request, Ct);
        }

        using var first = await SendAsync("/api/documents");
        using var second = await SendAsync("/api/documents");
        using var otherRoute = await SendAsync("/api/assignments");

        Assert.Equal(await first.Content.ReadAsStringAsync(Ct), await second.Content.ReadAsStringAsync(Ct));
        Assert.True(second.Headers.Contains("Idempotent-Replay"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, otherRoute.StatusCode);
        await using var db = w.Host.NewContext();
        Assert.Equal(1, await db.Documents.CountAsync(d => d.DocumentKindCode == DocumentKinds.Receipt, Ct));
    }

    [Fact]
    public async Task Administration_audit_security_events_backups_and_password_change_through_the_api()
    {
        await using var api = await Api.CreateAsync();
        using var client = await api.SignInAsync("admin");

        await OkAsync(client.PutAsJsonAsync("/api/admin/settings/BACKDATE_MAX_DAYS", new { value = "5" }, Ct));
        using var invalid = await client.PutAsJsonAsync("/api/admin/settings/BACKDATE_MAX_DAYS", new { value = "-1" }, Ct);
        using var networkBackup = await client.PutAsJsonAsync("/api/admin/settings/BACKUP_TARGET_PATH", new { value = @"\\server\share\backups" }, Ct);
        using var readOnly = await client.PutAsJsonAsync("/api/admin/settings/INSTALLATION_ID", new { value = Guid.NewGuid().ToString() }, Ct);
        var audit = await OkAsync(client.GetAsync("/api/admin/audit?kind=adm_setting", Ct));
        var events = await OkAsync(client.GetAsync($"/api/admin/security-events?kind={SecurityEventTypes.LoginSuccess}", Ct));
        var backup = await OkAsync(client.PostAsync("/api/admin/backups", null, Ct));
        var verified = await OkAsync(client.PostAsync($"/api/admin/backups/{backup.GetProperty("fileName").GetString()}/verify", null, Ct));
        var integrity = await OkAsync(client.GetAsync("/api/admin/ledger-integrity", Ct));
        await OkAsync(client.PostAsJsonAsync("/api/session/password", new { currentPassword = ServiceTestHost.AdminPassword, newPassword = "New-Admin-Pass-2" }, Ct));
        using var oldPassword = await api.Factory.CreateClient().PostAsJsonAsync("/api/session", new { username = "admin", password = ServiceTestHost.AdminPassword }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, readOnly.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, networkBackup.StatusCode);
        Assert.True(audit.GetProperty("total").GetInt32() >= 1);
        Assert.True(events.GetProperty("total").GetInt32() >= 1);
        Assert.DoesNotContain("password", events.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.True(verified.GetProperty("isValid").GetBoolean());
        Assert.Equal(0, integrity.GetArrayLength());
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
    }

    [Fact]
    public async Task Fresh_install_setup_and_restart_through_the_api()
    {
        using var folder = TemporaryDatabase.CreateMissing();
        var settings = new Dictionary<string, string> { ["Database:AllowCreate"] = "true" };
        await using (var factory = new InventoryApiFactory(folder.FilePath, "Production", settings: settings))
        {
            using var client = factory.CreateClient();
            var status = await OkAsync(client.GetAsync("/api/setup", Ct));
            Assert.True(status.GetProperty("setupPending").GetBoolean());
            var token = await File.ReadAllTextAsync(Path.Combine(folder.Directory, "setup-token.txt"), Ct);
            using var wrong = await client.PostAsJsonAsync("/api/setup", Setup("wrong"), Ct);
            await OkAsync(client.PostAsJsonAsync("/api/setup", Setup(token), Ct));
            using var again = await client.PostAsJsonAsync("/api/setup", Setup(token), Ct);
            using var login = await client.PostAsJsonAsync("/api/session", new { username = "admin1", password = InstallationHost.Password }, Ct);

            Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        // Clean shutdown leaves a sound file; a restart applies nothing and needs no setup.
        SqliteConnection.ClearAllPools();
        await using (var restarted = new InventoryApiFactory(folder.FilePath, "Production"))
        {
            using var client = restarted.CreateClient();
            var status = await OkAsync(client.GetAsync("/api/setup", Ct));
            Assert.False(status.GetProperty("setupPending").GetBoolean());
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health", Ct)).StatusCode);
        }

        SqliteConnection.ClearAllPools();
        await using var connection = new SqliteConnection($"Data Source={folder.FilePath};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        Assert.Equal("ok", await command.ExecuteScalarAsync(Ct));
    }

    private static object Setup(string token) => new
    {
        setupToken = token, rootLevelCode = "BDE", rootLevelName = "Brigade", rootUnitCode = "HQ", rootUnitName = "Headquarters",
        administratorUsername = "admin1", administratorDisplayName = "Administrator", administratorPassword = InstallationHost.Password,
        accountingStartDate = "2026-12-01", firstPeriodEndDate = "2026-12-31",
    };
}
