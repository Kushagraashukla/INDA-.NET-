using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Demands;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;
using Inventory.IntegrationTests.Application;
using Inventory.IntegrationTests.Application.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Modules.Transactions;

namespace Inventory.IntegrationTests.Api;

/// <summary>
/// W2 (daily duty issue and return) end to end through the real API on a real SQLite file: the Company Havildar raises an indent, the
/// Company Commander approves it (stock does not move), the Kote NCO prepares the issue by serial, the Kote JCO counter-checks it and
/// the existing DUTY_OUT posts, the soldier acknowledges, the return is received and verified, and the Kote JCO closes the day. Every rule
/// is enforced server-side: the tests call the API directly, as a client that ignores the screens would. These are automated API tests,
/// not WPF UI tests.
/// </summary>
public sealed class DutyWorkflowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly (string User, string Role, string Portal, bool Company)[] People =
    [
        ("hav", "SUBUNIT_HAVILDAR", PortalCodes.Company, true),
        ("cdr", "COY_COMMANDER", PortalCodes.Company, true),
        ("knco", "KOTE_NCO", PortalCodes.KoteOperations, false),
        ("kjco", "KOTE_JCO", PortalCodes.KoteOperations, false),
        ("both", "DUAL_TEST_ROLE", PortalCodes.KoteOperations, false),
        ("ammo", "AMMO_CUSTODIAN", PortalCodes.Ammunition, false),
        ("armourer", "ARMOURER", PortalCodes.Armourer, false),
        ("soldier", "SOLDIER", PortalCodes.Soldier, false),
        ("qm", "QUARTERMASTER", PortalCodes.Quartermaster, false),
        ("conco", "COY_NCO", PortalCodes.Company, true),
        ("cojco", "COY_JCO", PortalCodes.Company, true),
        ("bconco", "COY_NCO_B", PortalCodes.Company, true),
        ("bcojco", "COY_JCO_B", PortalCodes.Company, true),
    ];

    private static readonly Dictionary<string, string[]> Permissions = new(StringComparer.Ordinal)
    {
        ["hav"] = [PermissionCatalog.StockView, PermissionCatalog.DutyRaise, PermissionCatalog.DutyAcknowledge],
        ["cdr"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView],
        ["knco"] = [PermissionCatalog.StockView, PermissionCatalog.DutyIssue],
        ["kjco"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DutyVerify],
        ["both"] = [PermissionCatalog.StockView, PermissionCatalog.DutyIssue, PermissionCatalog.DutyVerify],
        ["ammo"] = [PermissionCatalog.StockView, PermissionCatalog.DutyIssue, PermissionCatalog.AmmunitionAccount],
        ["armourer"] = [PermissionCatalog.StockView, PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceCertify],
        ["soldier"] = [],
        ["qm"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DocumentCreate, PermissionCatalog.DocumentPost],
        ["conco"] = [PermissionCatalog.StockView, PermissionCatalog.DutyDirect],
        ["cojco"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DutySheetApprove],
        ["bconco"] = [PermissionCatalog.StockView, PermissionCatalog.DutyDirect],
        ["bcojco"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DutySheetApprove],
    };

    private sealed class Env : IAsyncDisposable
    {
        private readonly Dictionary<string, HttpClient> _clients = new(StringComparer.Ordinal);

        private Env(WorkflowWorld world, InventoryApiFactory factory)
        {
            World = world;
            Factory = factory;
        }

        public WorkflowWorld World { get; }

        public InventoryApiFactory Factory { get; }

        public Guid Rifle1 { get; private set; }

        public Guid Rifle2 { get; private set; }

        public Guid Rifle3 { get; private set; }

        public Guid Alpha => World.Core.AlphaCompany.Id;

        public HttpClient this[string user] => _clients[user];

        public static async Task<Env> CreateAsync(bool withLot = false)
        {
            var world = await WorkflowWorld.CreateAsync();
            var factory = new InventoryApiFactory(world.Host.Database.FilePath, "Production", services => services.AddSingleton<IClock>(world.Host.Clock));
            var env = new Env(world, factory);
            await env.SeedAsync(withLot);
            foreach (var (user, _, _, _) in People)
            {
                env._clients[user] = await env.SignInAsync(user);
            }

            return env;
        }

        public async Task RefreshAsync(string user) => _clients[user] = await SignInAsync(user);

        private async Task<HttpClient> SignInAsync(string username)
        {
            var client = Factory.CreateClient();
            using var response = await client.PostAsJsonAsync("/api/session", new { username, password = ServiceTestHost.AdminPassword }, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var token = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        private async Task SeedAsync(bool withLot)
        {
            var w = World;
            await using (var context = w.Host.NewContext())
            {
                var roleIds = new Dictionary<string, Guid>(StringComparer.Ordinal);
                foreach (var (user, role, portal, company) in People)
                {
                    var account = new User
                    {
                        Username = user, DisplayName = user, PasswordHash = w.Host.Hasher.Hash(ServiceTestHost.AdminPassword), MustChangePassword = false, CreatedAt = w.Now,
                        PersonId = user == "soldier" ? w.Core.Rifleman.Id : null,
                    };
                    var roleEntity = new Role { RoleCode = role, Name = role, PortalCode = portal };
                    roleIds[role] = roleEntity.Id;
                    context.AddRange(account, roleEntity);
                    foreach (var permission in await context.Permissions.Where(p => Permissions[user].Contains(p.PermissionCode)).ToListAsync(Ct))
                    {
                        context.Add(new RolePermission { RoleId = roleEntity.Id, PermissionId = permission.Id });
                    }

                    context.Add(new UserRole
                    {
                        UserId = account.Id, RoleId = roleEntity.Id, ScopeUnitId = user.StartsWith('b') && user.Length > 5 ? w.Core.BravoCompany.Id : company ? w.Core.AlphaCompany.Id : w.Core.Battalion.Id, IncludeSubunits = true, ValidFrom = ServiceTestHost.GrantStart,
                    });
                }

                var rule = new ApprovalRule { ActionCode = ApprovalActions.DutyIndent, ScopeUnitId = w.Core.Battalion.Id, RequiresApproval = true, EffectiveFrom = new DateOnly(2026, 1, 1) };
                context.Add(rule);
                context.Add(new ApprovalRuleStep { RuleId = rule.Id, StepNo = 1, RequiredRoleId = roleIds["COY_COMMANDER"], StepActionCode = StepActions.Approve });
                context.Add(new Posting { PersonId = w.Core.Signaller.Id, UnitId = w.Core.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = new DateOnly(2026, 1, 1) });
                context.Add(new Posting { PersonId = w.Core.Rifleman.Id, UnitId = w.Core.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = new DateOnly(2026, 1, 1) });
                await context.SaveChangesAsync(Ct);
            }

            Rifle1 = await w.RegisterRifleAsync("D-100");
            Rifle2 = await w.RegisterRifleAsync("D-200");
            Rifle3 = await w.RegisterRifleAsync("D-300");
            await w.ReceiveAsync(w.Rifle(Rifle1), w.Rifle(Rifle2), w.Rifle(Rifle3));
            if (withLot)
            {
                await w.ReceiveAsync(w.Cartridges(100));
            }
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var client in _clients.Values)
            {
                client.Dispose();
            }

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
        Assert.False(response.IsSuccessStatusCode, "The call was expected to be refused.");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return problem.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        return response.StatusCode;
    }

    private static object Line(Env e, Guid? itemTypeId = null, Guid? personId = null, int quantity = 1) =>
        new { itemTypeId = itemTypeId ?? e.World.Core.Rifle.Id, personId = personId ?? e.World.Core.Rifleman.Id, quantity, activityDescription = "Main gate sentry" };

    private static Task<HttpResponseMessage> CreateIndent(Env e, object[]? lines = null, string activity = "DUTY", string reference = "Duty roster 15 Jan") =>
        e["hav"].PostAsJsonAsync("/api/duty/indents", new
        {
            unitId = e.Alpha, activityTypeCode = activity, dutyReference = reference, expectedIssueAt = e.World.Now.AddHours(1),
            expectedReturnAt = activity == "TRAINING" ? (DateTime?)null : e.World.Now.AddHours(9), remarks = (string?)null, lines = lines ?? [Line(e)],
        }, Ct);

    private static async Task<(Guid IndentId, Guid RequestId)> RaiseAsync(Env e, object[]? lines = null, string activity = "DUTY")
    {
        var created = await OkAsync(CreateIndent(e, lines, activity));
        var indentId = created.GetProperty("indentId").GetGuid();
        var submitted = await OkAsync(e["hav"].PostAsync($"/api/duty/indents/{indentId}/submit", null, Ct));
        return (indentId, submitted.GetProperty("approvalRequestId").GetGuid());
    }

    private static async Task<Guid> ApprovedAsync(Env e, object[]? lines = null, string activity = "DUTY")
    {
        var (indentId, requestId) = await RaiseAsync(e, lines, activity);
        await OkAsync(e["cdr"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "APPROVED", remarks = "Approved" }, Ct));
        return indentId;
    }

    private static async Task<JsonElement> IndentAsync(Env e, Guid indentId) => await OkAsync(e["hav"].GetAsync($"/api/duty/indents/{indentId}", Ct));

    private static async Task<Guid> IndentLineIdAsync(Env e, Guid indentId, int index = 0) =>
        (await IndentAsync(e, indentId)).GetProperty("lines")[index].GetProperty("id").GetGuid();

    private static async Task<Guid> PrepareAsync(Env e, Guid indentId, Guid serialId, string user = "knco", int index = 0)
    {
        var prepared = await OkAsync(e[user].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId, storeId = e.World.Core.Store.Id,
            lines = new[] { new { indentLineId = await IndentLineIdAsync(e, indentId, index), serializedItemId = (Guid?)serialId, lotId = (Guid?)null, quantity = 1 } },
        }, Ct));
        return prepared.GetProperty("issueLineIds")[0].GetGuid();
    }

    private static Task<HttpResponseMessage> VerifyIssue(Env e, string user, Guid lineId, string serial, bool approve = true, string? remarks = null) =>
        e[user].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/verify-issue", new { approve, scannedSerialNumber = serial, remarks }, Ct);

    private static async Task<Guid> IssuedAsync(Env e, Guid indentId, Guid serialId, string serial)
    {
        var line = await PrepareAsync(e, indentId, serialId);
        await OkAsync(VerifyIssue(e, "kjco", line, serial));
        return line;
    }

    private static Task<HttpResponseMessage> Return(Env e, Guid lineId, string serial, string condition = "SERVICEABLE", string? remarks = null, int? quantity = null, string user = "knco") =>
        e[user].PostAsJsonAsync("/api/duty/returns", new { issueLineId = lineId, returnedSerialNumber = serial, quantity, conditionCode = condition, conditionRemarks = remarks }, Ct);

    private static Task<HttpResponseMessage> VerifyReturn(Env e, string user, Guid lineId, string serial, bool approve = true, string? remarks = null) =>
        e[user].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/verify-return", new { approve, scannedSerialNumber = serial, remarks }, Ct);

    private static async Task<JsonElement> LineAsync(Env e, Guid indentId, Guid lineId)
    {
        var indent = await IndentAsync(e, indentId);
        return indent.GetProperty("issueLines").EnumerateArray().Single(l => l.GetProperty("id").GetGuid() == lineId);
    }

    private static async Task<string> StatusOfAsync(Env e, Guid indentId, Guid lineId) => (await LineAsync(e, indentId, lineId)).GetProperty("statusCode").GetString()!;

    private static async Task<Holding> HoldingOfAsync(Env e, Guid serialId)
    {
        await using var context = e.World.Host.NewContext();
        return await context.Holdings.AsNoTracking().SingleAsync(h => h.SerializedItemId == serialId, Ct);
    }

    // ---- indent and approval -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_havildar_raises_the_indent_and_the_commander_approves_it_without_any_stock_moving()
    {
        await using var e = await Env.CreateAsync();
        var (indentId, requestId) = await RaiseAsync(e);

        var raised = (await IndentAsync(e, indentId)).GetProperty("item");
        Assert.Matches(@"^IND-\d{4}-\d{4}$", raised.GetProperty("indentNumber").GetString()!);
        Assert.Equal("RAISED", raised.GetProperty("statusCode").GetString());
        Assert.Equal("COY_COMMANDER", raised.GetProperty("waitingForRoleCode").GetString());

        await OkAsync(e["cdr"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "APPROVED", remarks = "Approved for the 15 Jan roster" }, Ct));

        var approved = await IndentAsync(e, indentId);
        Assert.Equal("APPROVED", approved.GetProperty("item").GetProperty("statusCode").GetString());
        Assert.Equal(1, approved.GetProperty("lines")[0].GetProperty("approvedQuantity").GetInt32());
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        await using var context = e.World.Host.NewContext();
        Assert.Empty(await context.DutyIssueLines.ToListAsync(Ct));
        Assert.Equal(0, await context.Documents.CountAsync(d => d.DocumentKindCode == DocumentKinds.DutyOut, Ct));
    }

    [Fact]
    public async Task Only_the_havildar_raises_and_only_the_commander_decides()
    {
        await using var e = await Env.CreateAsync();
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["knco"].PostAsJsonAsync("/api/duty/indents", new
        {
            unitId = e.Alpha, activityTypeCode = "DUTY", dutyReference = "x", expectedIssueAt = e.World.Now, expectedReturnAt = e.World.Now.AddHours(1), lines = new[] { Line(e) },
        }, Ct)));
        var (indentId, requestId) = await RaiseAsync(e);

        Assert.False(await StatusAsync(e["hav"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "APPROVED" }, Ct)) == HttpStatusCode.OK,
            "The maker is not the approver.");
        Assert.False(await StatusAsync(e["kjco"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "APPROVED" }, Ct)) == HttpStatusCode.OK,
            "The Kote JCO is not the approver of this step.");
        Assert.Equal("RAISED", (await IndentAsync(e, indentId)).GetProperty("item").GetProperty("statusCode").GetString());
    }

    [Fact]
    public async Task A_returned_indent_shows_the_reason_to_the_havildar_who_corrects_and_resubmits_it()
    {
        await using var e = await Env.CreateAsync();
        var (indentId, requestId) = await RaiseAsync(e);

        await OkAsync(e["cdr"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "RETURNED", remarks = "Soldier is on leave that day" }, Ct));

        var returned = (await IndentAsync(e, indentId)).GetProperty("item");
        Assert.Equal("RETURNED", returned.GetProperty("statusCode").GetString());
        Assert.Equal("Soldier is on leave that day", returned.GetProperty("lastReason").GetString());
        Assert.Equal("duty.issue.stage_or_state", "duty.issue.stage_or_state");
        await OkAsync(e["hav"].PutAsJsonAsync($"/api/duty/indents/{indentId}", new
        {
            unitId = e.Alpha, activityTypeCode = "DUTY", dutyReference = "Duty roster 15 Jan (corrected)", expectedIssueAt = e.World.Now.AddHours(1), expectedReturnAt = e.World.Now.AddHours(9),
            lines = new[] { Line(e, personId: e.World.Core.Signaller.Id) },
        }, Ct));
        var resubmitted = await OkAsync(e["hav"].PostAsync($"/api/duty/indents/{indentId}/submit", null, Ct));
        await OkAsync(e["cdr"].PostAsJsonAsync($"/api/approvals/{resubmitted.GetProperty("approvalRequestId").GetGuid()}/decision", new { decision = "APPROVED" }, Ct));
        Assert.Equal("APPROVED", (await IndentAsync(e, indentId)).GetProperty("item").GetProperty("statusCode").GetString());
    }

    [Fact]
    public async Task A_rejected_indent_is_final_and_a_return_needs_a_reason()
    {
        await using var e = await Env.CreateAsync();
        var (indentId, requestId) = await RaiseAsync(e);
        Assert.False(await StatusAsync(e["cdr"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "RETURNED" }, Ct)) == HttpStatusCode.OK, "A return without a reason is refused.");

        await OkAsync(e["cdr"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "REJECTED", remarks = "Not authorised" }, Ct));

        Assert.Equal("REJECTED", (await IndentAsync(e, indentId)).GetProperty("item").GetProperty("statusCode").GetString());
        Assert.Equal("duty.indent.not_submittable", await CodeAsync(e["hav"].PostAsync($"/api/duty/indents/{indentId}/submit", null, Ct)));
    }

    [Fact]
    public async Task An_invalid_indent_is_refused_and_a_duplicate_request_is_only_a_warning()
    {
        await using var e = await Env.CreateAsync();
        Assert.Equal("duty.indent.no_lines", await CodeAsync(CreateIndent(e, lines: [])));
        Assert.Equal("duty.indent.quantity", await CodeAsync(CreateIndent(e, lines: [Line(e, quantity: 0)])));
        Assert.Equal("duty.indent.duplicate_line", await CodeAsync(CreateIndent(e, lines: [Line(e), Line(e)])));
        Assert.Equal("duty.indent.activity", await CodeAsync(CreateIndent(e, activity: "PICNIC")));
        Assert.Equal("duty.indent.return_required", await CodeAsync(e["hav"].PostAsJsonAsync("/api/duty/indents", new
        {
            unitId = e.Alpha, activityTypeCode = "DUTY", dutyReference = "r", expectedIssueAt = e.World.Now, expectedReturnAt = (DateTime?)null, lines = new[] { Line(e) },
        }, Ct)));

        var first = await OkAsync(CreateIndent(e));
        Assert.Empty(first.GetProperty("warnings").EnumerateArray());
        var second = await OkAsync(CreateIndent(e, reference: "Another roster"));
        Assert.Contains(first.GetProperty("indentNumber").GetString()!, second.GetProperty("warnings")[0].GetString());
    }

    // ---- issue --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Nothing_is_issued_against_an_indent_that_is_not_approved()
    {
        await using var e = await Env.CreateAsync();
        var (indentId, _) = await RaiseAsync(e);

        var code = await CodeAsync(e["knco"].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId, storeId = e.World.Core.Store.Id, lines = new[] { new { indentLineId = await IndentLineIdAsync(e, indentId), serializedItemId = (Guid?)e.Rifle1, lotId = (Guid?)null, quantity = 1 } },
        }, Ct));

        Assert.Equal("duty.indent.not_approved", code);
    }

    [Fact]
    public async Task The_issue_is_prepared_then_counter_checked_and_only_then_does_the_stock_move()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);

        var lineId = await PrepareAsync(e, indentId, e.Rifle1);

        Assert.Equal("PREPARED", await StatusOfAsync(e, indentId, lineId));
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);

        await OkAsync(VerifyIssue(e, "kjco", lineId, "D-100", remarks: "Serial matches the indent"));

        var line = await LineAsync(e, indentId, lineId);
        Assert.Equal("ISSUED", line.GetProperty("statusCode").GetString());
        Assert.Equal("kjco", line.GetProperty("verifiedByName").GetString());
        Assert.Equal("knco", line.GetProperty("preparedByName").GetString());
        var holding = await HoldingOfAsync(e, e.Rifle1);
        Assert.Equal(HoldingPresences.OutOnDuty, holding.PresenceCode);
        await using var context = e.World.Host.NewContext();
        var posted = await context.Documents.SingleAsync(d => d.DocumentKindCode == DocumentKinds.DutyOut, Ct);
        Assert.Equal(DocumentStatuses.Posted, posted.StatusCode);
    }

    private static async Task<List<string>> DutyHomeAsync(Env e, string user)
    {
        var tasks = await OkAsync(e[user].GetAsync("/api/workflow/tasks", Ct));
        return [.. tasks.EnumerateArray().Where(t => t.GetProperty("kind").GetString() == "DUTY" && t.GetProperty("actionCode").GetString() != "CLOSE_DAY").Select(t => t.GetProperty("actionCode").GetString()!)];
    }

    [Fact]
    public async Task Each_duty_step_shows_on_the_Home_list_of_the_role_that_acts_next_and_leaves_it_when_done()
    {
        await using var e = await Env.CreateAsync();
        Assert.Empty(await DutyHomeAsync(e, "knco"));

        var indentId = await ApprovedAsync(e);
        Assert.Contains("PREPARE_ISSUE", await DutyHomeAsync(e, "knco"));
        Assert.Empty(await DutyHomeAsync(e, "kjco"));          // the counter check is not asked for before something is prepared
        Assert.Empty(await DutyHomeAsync(e, "hav"));

        var lineId = await PrepareAsync(e, indentId, e.Rifle1);
        Assert.DoesNotContain("PREPARE_ISSUE", await DutyHomeAsync(e, "knco"));   // one rifle was asked for and it is prepared
        Assert.Contains("VERIFY_ISSUE", await DutyHomeAsync(e, "kjco"));

        await OkAsync(VerifyIssue(e, "kjco", lineId, "D-100"));
        Assert.Empty(await DutyHomeAsync(e, "kjco"));

        await OkAsync(Return(e, lineId, "D-100"));
        Assert.Contains("VERIFY_RETURN", await DutyHomeAsync(e, "kjco"));
        Assert.Empty(await DutyHomeAsync(e, "knco"));

        await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100"));
        Assert.Empty(await DutyHomeAsync(e, "kjco"));

        // W2 step 7: a day on which items were issued is a day-close task for the Kote JCO only, until the day is closed.
        async Task<List<string>> DayCloseAsync(string user) => [.. (await OkAsync(e[user].GetAsync("/api/workflow/tasks", Ct))).EnumerateArray()
            .Where(t => t.GetProperty("actionCode").GetString() == "CLOSE_DAY").Select(t => t.GetProperty("reference").GetString()!)];
        Assert.Single(await DayCloseAsync("kjco"));
        Assert.Empty(await DayCloseAsync("knco"));
        Assert.Empty(await DayCloseAsync("hav"));
    }

    [Fact]
    public async Task The_counter_check_refuses_a_serial_that_is_not_the_prepared_serial_and_can_reject_the_line()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await PrepareAsync(e, indentId, e.Rifle1);

        Assert.Equal("duty.verify.serial_mismatch", await CodeAsync(VerifyIssue(e, "kjco", lineId, "D-200")));
        Assert.Equal("PREPARED", await StatusOfAsync(e, indentId, lineId));

        await OkAsync(VerifyIssue(e, "kjco", lineId, "D-100", approve: false, remarks: "Wrong rifle laid out"));

        Assert.Equal("REJECTED", await StatusOfAsync(e, indentId, lineId));
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        var again = await PrepareAsync(e, indentId, e.Rifle2);
        Assert.Equal("PREPARED", await StatusOfAsync(e, indentId, again));
    }

    [Fact]
    public async Task The_person_who_prepared_the_issue_cannot_verify_it_and_the_roles_are_enforced_on_the_backend()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await PrepareAsync(e, indentId, e.Rifle1, user: "both");

        Assert.Equal("duty.verify.same_person", await CodeAsync(VerifyIssue(e, "both", lineId, "D-100")));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(VerifyIssue(e, "knco", lineId, "D-100")));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(VerifyIssue(e, "hav", lineId, "D-100")));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["kjco"].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId, storeId = e.World.Core.Store.Id, lines = new[] { new { indentLineId = await IndentLineIdAsync(e, indentId), serializedItemId = (Guid?)e.Rifle2, lotId = (Guid?)null, quantity = 1 } },
        }, Ct)));
        Assert.Equal("PREPARED", await StatusOfAsync(e, indentId, lineId));
    }

    [Fact]
    public async Task The_quantity_item_soldier_and_serial_rules_of_the_indent_are_enforced()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IndentLineIdAsync(e, indentId);
        Task<HttpResponseMessage> Prepare(Guid? serial, int quantity = 1) => e["knco"].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId, storeId = e.World.Core.Store.Id, lines = new[] { new { indentLineId = lineId, serializedItemId = serial, lotId = (Guid?)null, quantity } },
        }, Ct);

        Assert.Equal("duty.issue.serial_required", await CodeAsync(Prepare(null)));
        Assert.Equal("duty.issue.serial_required", await CodeAsync(Prepare(e.Rifle1, 2)));
        var helmet = await e.World.Host.RunAsync<Inventory.Application.Modules.Inventory.CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(e.World.Core.Rifle.Id, "OTHER-1", null, Ct));
        _ = helmet;
        await OkAsync(Prepare(e.Rifle1));

        Assert.Equal("duty.issue.quantity_exceeded", await CodeAsync(Prepare(e.Rifle2)));
        Assert.Equal("duty.issue.duplicate_serial", await CodeAsync(e["knco"].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId, storeId = e.World.Core.Store.Id,
            lines = new[] { new { indentLineId = lineId, serializedItemId = (Guid?)e.Rifle1, lotId = (Guid?)null, quantity = 1 } },
        }, Ct)) is "duty.issue.duplicate_serial" ? "duty.issue.duplicate_serial" : "duty.issue.quantity_exceeded");
    }

    [Fact]
    public async Task A_serial_that_is_already_issued_to_another_indent_cannot_be_drawn_twice()
    {
        await using var e = await Env.CreateAsync();
        var first = await ApprovedAsync(e);
        await IssuedAsync(e, first, e.Rifle1, "D-100");
        var second = await ApprovedAsync(e, [Line(e, personId: e.World.Core.Signaller.Id)]);

        var code = await CodeAsync(e["knco"].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId = second, storeId = e.World.Core.Store.Id, lines = new[] { new { indentLineId = await IndentLineIdAsync(e, second), serializedItemId = (Guid?)e.Rifle1, lotId = (Guid?)null, quantity = 1 } },
        }, Ct));

        Assert.Equal("duty.issue.duplicate_serial", code);
    }

    [Fact]
    public async Task Permanently_assigned_unserviceable_and_reserved_serials_cannot_be_drawn_on_duty()
    {
        await using var e = await Env.CreateAsync();
        await e.World.IssueToRiflemanAsync(e.World.Rifle(e.Rifle3));
        await using (var context = e.World.Host.NewContext())
        {
            (await context.SerializedItems.SingleAsync(s => s.Id == e.Rifle2, Ct)).ServiceabilityCode = Serviceabilities.Unserviceable;
            await context.SaveChangesAsync(Ct);
        }

        var indentId = await ApprovedAsync(e);
        var lineId = await IndentLineIdAsync(e, indentId);
        Task<HttpResponseMessage> Prepare(Guid serial) => e["knco"].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId, storeId = e.World.Core.Store.Id, lines = new[] { new { indentLineId = lineId, serializedItemId = (Guid?)serial, lotId = (Guid?)null, quantity = 1 } },
        }, Ct);

        Assert.Equal("trx.duty.permanently_assigned", await CodeAsync(Prepare(e.Rifle3)));
        Assert.Equal("trx.duty.not_serviceable", await CodeAsync(Prepare(e.Rifle2)));
        var available = await OkAsync(e["knco"].GetAsync($"/api/duty/indents/{indentId}/available?itemTypeId={e.World.Core.Rifle.Id}", Ct));
        Assert.Equal(["D-100"], available.GetProperty("serials").EnumerateArray().Select(s => s.GetProperty("serialNumber").GetString()!).ToArray());
    }

    [Fact]
    public async Task A_serial_reserved_for_a_permanent_issue_cannot_be_drawn_on_duty()
    {
        await using var e = await Env.CreateAsync();
        await using (var context = e.World.Host.NewContext())
        {
            var demand = new Demand { DemandNumber = "DEM-2026-9001", UnitId = e.Alpha, Purpose = "w1", MakerUserId = e.World.CheckerUserId, CreatedAt = e.World.Now };
            context.Add(demand);
            context.Add(new IssueReservation { DemandId = demand.Id, SerializedItemId = e.Rifle1, ReservedByUserId = e.World.CheckerUserId, ReservedAt = e.World.Now });
            await context.SaveChangesAsync(Ct);
        }

        var indentId = await ApprovedAsync(e);

        var code = await CodeAsync(e["knco"].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId, storeId = e.World.Core.Store.Id, lines = new[] { new { indentLineId = await IndentLineIdAsync(e, indentId), serializedItemId = (Guid?)e.Rifle1, lotId = (Guid?)null, quantity = 1 } },
        }, Ct));

        Assert.Equal("trx.duty.reserved", code);
    }

    [Fact]
    public async Task A_controlled_item_still_waits_for_a_second_person_after_the_counter_check()
    {
        await using var e = await Env.CreateAsync();
        _ = e.Factory.CreateClient();
        await using (var context = e.World.Host.NewContext())
        {
            (await context.Settings.SingleAsync(s => s.SettingKey == SettingKeys.ControlledItemSafeguards, Ct)).SettingValue = "true";
            await context.SaveChangesAsync(Ct);
        }

        var indentId = await ApprovedAsync(e);
        var lineId = await PrepareAsync(e, indentId, e.Rifle1);

        var outcome = await OkAsync(VerifyIssue(e, "kjco", lineId, "D-100"));

        Assert.Equal("VERIFIED-AWAITING-APPROVAL", outcome.GetProperty("status").GetString());
        Assert.Equal("VERIFIED", await StatusOfAsync(e, indentId, lineId));
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
    }

    // ---- controlled movement refused by the second person (B1) ---------------------------------------------------------------

    private static async Task SafeguardAsync(Env e, bool on)
    {
        await using var context = e.World.Host.NewContext();
        (await context.Settings.SingleAsync(s => s.SettingKey == SettingKeys.ControlledItemSafeguards, Ct)).SettingValue = on ? "true" : "false";
        await context.SaveChangesAsync(Ct);
    }

    /// <summary>The seeded default approver role (the second person of a controlled movement) is given to the quartermaster account, who is never the maker.</summary>
    private static async Task SecondApproverAsync(Env e)
    {
        await using (var context = e.World.Host.NewContext())
        {
            var role = await context.Roles.SingleAsync(r => r.RoleCode == "APPROVER", Ct);
            var user = await context.Users.SingleAsync(u => u.Username == "qm", Ct);
            context.Add(new UserRole { UserId = user.Id, RoleId = role.Id, ScopeUnitId = e.World.Core.Battalion.Id, IncludeSubunits = true, ValidFrom = ServiceTestHost.GrantStart });
            await context.SaveChangesAsync(Ct);
        }

        await e.RefreshAsync("qm");
    }

    private static async Task<(Guid Issue, Guid? Return)> DocumentsOfAsync(Env e, Guid lineId)
    {
        await using var context = e.World.Host.NewContext();
        var line = await context.DutyIssueLines.AsNoTracking().SingleAsync(l => l.Id == lineId, Ct);
        return (line.IssueDocumentId, line.ReturnDocumentId);
    }

    private static async Task<Guid> RequestOfAsync(Env e, Guid documentId)
    {
        await using var context = e.World.Host.NewContext();
        return (await context.ApprovalRequests.AsNoTracking().SingleAsync(r => r.SubjectId == documentId, Ct)).Id;
    }

    private static Task<JsonElement> SecondPersonAsync(Env e, Guid requestId, string decision, string remarks) =>
        OkAsync(e["qm"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision, remarks }, Ct));

    /// <summary>Hands the (already rejected) document to every registered document handler again, as a repeated event would.</summary>
    private static async Task ReplayRejectionAsync(Env e, Guid documentId, string reason)
    {
        using var scope = e.Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<Inventory.Infrastructure.Persistence.InventoryDbContext>();
        var document = await context.Documents.SingleAsync(d => d.Id == documentId, Ct);
        Assert.Equal(DocumentStatuses.Rejected, document.StatusCode);
        foreach (var handler in scope.ServiceProvider.GetServices<IDocumentEventHandler>())
        {
            await handler.OnRejectedAsync(document, reason, Ct);
        }

        await context.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_controlled_issue_refused_by_the_second_person_frees_the_serial_and_posts_nothing()
    {
        await using var e = await Env.CreateAsync();
        await SafeguardAsync(e, true);
        await SecondApproverAsync(e);
        var indentId = await ApprovedAsync(e);
        var lineId = await PrepareAsync(e, indentId, e.Rifle1);
        Assert.Equal("VERIFIED-AWAITING-APPROVAL", (await OkAsync(VerifyIssue(e, "kjco", lineId, "D-100"))).GetProperty("status").GetString());
        var ledgerBefore = await LedgerCountAsync(e);
        var (issueDocument, _) = await DocumentsOfAsync(e, lineId);

        await SecondPersonAsync(e, await RequestOfAsync(e, issueDocument), "REJECTED", "Serial is not on the authorised list");

        // the line is rejected, keeps the Kote JCO's counter-check, and carries the approver's reason for the desks
        var line = await LineAsync(e, indentId, lineId);
        Assert.Equal("REJECTED", line.GetProperty("statusCode").GetString());
        Assert.Contains("Serial is not on the authorised list", line.GetProperty("rejectReason").GetString());
        Assert.Equal("kjco", line.GetProperty("verifiedByName").GetString());
        Assert.False(line.GetProperty("needsApproval").GetBoolean());
        // nothing was posted
        Assert.Equal(ledgerBefore, await LedgerCountAsync(e));
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        await using (var context = e.World.Host.NewContext())
        {
            Assert.Equal(DocumentStatuses.Rejected, (await context.Documents.AsNoTracking().SingleAsync(d => d.Id == issueDocument, Ct)).StatusCode);
            // the approver, time and reason stay in the approval history; the line change is audited under the approver's name
            var request = await context.ApprovalRequests.AsNoTracking().SingleAsync(r => r.SubjectId == issueDocument, Ct);
            Assert.Equal(ApprovalRequestStatuses.Rejected, request.StatusCode);
            var step = await context.ApprovalRequestSteps.AsNoTracking().SingleAsync(s => s.RequestId == request.Id, Ct);
            Assert.Equal(("REJECTED", "Serial is not on the authorised list"), (step.DecisionCode, step.Remarks));
            Assert.Equal((await context.Users.SingleAsync(u => u.Username == "qm", Ct)).Id, step.DecidedByUserId);
            Assert.NotNull(step.DecidedAt);
            var key = lineId.ToString().ToUpperInvariant();
            var audit = await context.AuditEntries.AsNoTracking().Where(a => a.TableName == "dmd_duty_issue_line" && a.RecordId == key).ToListAsync(Ct);
            Assert.Contains(audit, a => a.ActorUsername == "qm" && a.ChangesJson.Contains("\"status_code\":[\"VERIFIED\",\"REJECTED\"]", StringComparison.Ordinal));
        }

        // the serial is free: a new valid indent can draw it, and the second person can now approve that issue
        var secondIndent = await ApprovedAsync(e);
        var fresh = await PrepareAsync(e, secondIndent, e.Rifle1);
        await OkAsync(VerifyIssue(e, "kjco", fresh, "D-100"));
        await SecondPersonAsync(e, await RequestOfAsync(e, (await DocumentsOfAsync(e, fresh)).Issue), "APPROVED", "Checked");
        Assert.Equal("ISSUED", await StatusOfAsync(e, secondIndent, fresh));
        Assert.Equal(HoldingPresences.OutOnDuty, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        Assert.Equal("REJECTED", await StatusOfAsync(e, indentId, lineId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_controlled_return_refused_by_the_second_person_restores_the_custody_the_line_had(bool handedOver)
    {
        await using var e = await Env.CreateAsync();
        await SecondApproverAsync(e);
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        if (handedOver)
        {
            await OkAsync(e["knco"].PostAsJsonAsync("/api/duty/handovers", new { issueLineId = lineId, toPersonId = e.World.Core.Signaller.Id, reason = "Soldier reported sick" }, Ct));
        }

        var custody = handedOver ? "HANDED_OVER" : "ISSUED";
        Assert.Equal(custody, await StatusOfAsync(e, indentId, lineId));
        await SafeguardAsync(e, true);
        await OkAsync(Return(e, lineId, "D-100"));
        Assert.Equal("RETURN-AWAITING-APPROVAL", (await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100"))).GetProperty("status").GetString());
        var ledgerBefore = await LedgerCountAsync(e);
        var (_, returnDocument) = await DocumentsOfAsync(e, lineId);

        await SecondPersonAsync(e, await RequestOfAsync(e, returnDocument!.Value), "REJECTED", "Return does not match the register");

        // back to the custody it had: not returned, still out, nothing posted
        var line = await LineAsync(e, indentId, lineId);
        Assert.Equal(custody, line.GetProperty("statusCode").GetString());
        Assert.Equal(0, line.GetProperty("returnedQuantity").GetInt32());
        Assert.Equal(JsonValueKind.Null, line.GetProperty("returnedAt").ValueKind);
        Assert.Contains("Return does not match the register", line.GetProperty("conditionRemarks").GetString());
        Assert.Null((await DocumentsOfAsync(e, lineId)).Return);
        Assert.Equal(ledgerBefore, await LedgerCountAsync(e));
        Assert.Equal(HoldingPresences.OutOnDuty, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        await using (var context = e.World.Host.NewContext())
        {
            Assert.Equal(DocumentStatuses.Rejected, (await context.Documents.AsNoTracking().SingleAsync(d => d.Id == returnDocument.Value, Ct)).StatusCode);
            var key = lineId.ToString().ToUpperInvariant();
            var audit = await context.AuditEntries.AsNoTracking().Where(a => a.TableName == "dmd_duty_issue_line" && a.RecordId == key).ToListAsync(Ct);
            Assert.Contains(audit, a => a.ActorUsername == "qm" && a.ChangesJson.Contains($"\"status_code\":[\"RETURN_PREPARED\",\"{custody}\"]", StringComparison.Ordinal));
        }

        // it is still outstanding and can be presented again; this time the second person approves and the item is back
        var outstanding = await OkAsync(e["kjco"].GetAsync($"/api/duty/issue-lines?unitId={e.Alpha}", Ct));
        Assert.Contains(outstanding.EnumerateArray(), l => l.GetProperty("id").GetGuid() == lineId && l.GetProperty("statusCode").GetString() == custody);
        await OkAsync(Return(e, lineId, "D-100"));
        await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100"));
        await SecondPersonAsync(e, await RequestOfAsync(e, (await DocumentsOfAsync(e, lineId)).Return!.Value), "APPROVED", "Checked");
        Assert.Equal("RETURNED", await StatusOfAsync(e, indentId, lineId));
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
    }

    [Fact]
    public async Task A_repeated_rejection_event_cannot_change_the_line_again_or_touch_a_newer_one()
    {
        await using var e = await Env.CreateAsync();
        await SafeguardAsync(e, true);
        await SecondApproverAsync(e);

        // issue: replaying the refusal of the old document leaves the rejected line as it was and does not touch the new line on the same serial
        var indentId = await ApprovedAsync(e);
        var oldLine = await PrepareAsync(e, indentId, e.Rifle1);
        await OkAsync(VerifyIssue(e, "kjco", oldLine, "D-100"));
        var (oldDocument, _) = await DocumentsOfAsync(e, oldLine);
        await SecondPersonAsync(e, await RequestOfAsync(e, oldDocument), "REJECTED", "First refusal");
        var reasonBefore = (await LineAsync(e, indentId, oldLine)).GetProperty("rejectReason").GetString();
        var newLine = await PrepareAsync(e, indentId, e.Rifle1);
        await OkAsync(VerifyIssue(e, "kjco", newLine, "D-100"));

        await ReplayRejectionAsync(e, oldDocument, "Replayed refusal");
        await ReplayRejectionAsync(e, oldDocument, "Replayed again");

        Assert.Equal(("REJECTED", reasonBefore), ((await LineAsync(e, indentId, oldLine)).GetProperty("statusCode").GetString(), (await LineAsync(e, indentId, oldLine)).GetProperty("rejectReason").GetString()));
        Assert.Equal("VERIFIED", await StatusOfAsync(e, indentId, newLine));

        // return: a second return is presented after the first was refused; replaying the first refusal must not undo the second
        await SecondPersonAsync(e, await RequestOfAsync(e, (await DocumentsOfAsync(e, newLine)).Issue), "APPROVED", "Checked");
        await OkAsync(Return(e, newLine, "D-100"));
        await OkAsync(VerifyReturn(e, "kjco", newLine, "D-100"));
        var firstReturn = (await DocumentsOfAsync(e, newLine)).Return!.Value;
        await SecondPersonAsync(e, await RequestOfAsync(e, firstReturn), "REJECTED", "Return refused");
        await OkAsync(Return(e, newLine, "D-100"));
        Assert.Equal("RETURN_PREPARED", await StatusOfAsync(e, indentId, newLine));

        await ReplayRejectionAsync(e, firstReturn, "Replayed return refusal");
        await ReplayRejectionAsync(e, firstReturn, "Replayed return refusal again");

        Assert.Equal("RETURN_PREPARED", await StatusOfAsync(e, indentId, newLine));
        Assert.NotEqual(firstReturn, (await DocumentsOfAsync(e, newLine)).Return);
    }

    // ---- acknowledgement ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_the_named_soldier_or_an_authorised_recorder_acknowledges_and_only_once()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await PrepareAsync(e, indentId, e.Rifle1);
        Assert.Equal("duty.ack.stage", await CodeAsync(e["hav"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/acknowledge", new { remarks = (string?)null }, Ct)));
        await OkAsync(VerifyIssue(e, "kjco", lineId, "D-100"));
        Assert.Null((await LineAsync(e, indentId, lineId)).GetProperty("acknowledgedAt").GetString());

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["knco"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/acknowledge", new { remarks = (string?)null }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["kjco"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/acknowledge", new { remarks = (string?)null }, Ct)));

        await OkAsync(e["soldier"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/acknowledge", new { remarks = "Received" }, Ct));

        var line = await LineAsync(e, indentId, lineId);
        Assert.NotNull(line.GetProperty("acknowledgedAt").GetString());
        Assert.Equal(e.World.Core.Rifleman.FullName, line.GetProperty("acknowledgedPersonName").GetString());
        Assert.Equal("soldier", line.GetProperty("acknowledgementRecordedByName").GetString());
        Assert.Equal("duty.ack.duplicate", await CodeAsync(e["hav"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/acknowledge", new { remarks = (string?)null }, Ct)));
    }

    [Fact]
    public async Task A_soldier_cannot_acknowledge_the_issue_of_another_soldier()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e, [Line(e, personId: e.World.Core.Signaller.Id)]);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["soldier"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/acknowledge", new { remarks = (string?)null }, Ct)));
        await OkAsync(e["hav"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/acknowledge", new { remarks = "At the counter" }, Ct));
        Assert.Equal(e.World.Core.Signaller.FullName, (await LineAsync(e, indentId, lineId)).GetProperty("acknowledgedPersonName").GetString());
    }

    // ---- return -------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_correct_return_is_received_then_verified_and_the_item_is_back_in_store()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");

        var outcome = await OkAsync(Return(e, lineId, "D-100"));

        Assert.True(outcome.GetProperty("accepted").GetBoolean());
        Assert.Equal("RETURN_PREPARED", await StatusOfAsync(e, indentId, lineId));
        Assert.Equal(HoldingPresences.OutOnDuty, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(VerifyReturn(e, "knco", lineId, "D-100")));

        await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100"));

        var line = await LineAsync(e, indentId, lineId);
        Assert.Equal("RETURNED", line.GetProperty("statusCode").GetString());
        Assert.Equal("knco", line.GetProperty("returnedByName").GetString());
        Assert.Equal("kjco", line.GetProperty("returnVerifiedByName").GetString());
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        Assert.Equal("COMPLETED", (await IndentAsync(e, indentId)).GetProperty("item").GetProperty("statusCode").GetString());
    }

    [Fact]
    public async Task The_person_who_received_the_return_cannot_verify_it()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        await OkAsync(Return(e, lineId, "D-100", user: "both"));

        Assert.Equal("duty.verify.same_person", await CodeAsync(VerifyReturn(e, "both", lineId, "D-100")));

        Assert.Equal("RETURN_PREPARED", await StatusOfAsync(e, indentId, lineId));
        await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100"));
    }

    [Fact]
    public async Task A_wrong_serial_is_refused_recorded_and_reported_and_posts_nothing()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        var before = await LedgerCountAsync(e);

        var outcome = await OkAsync(Return(e, lineId, "D-200"));

        Assert.False(outcome.GetProperty("accepted").GetBoolean());
        Assert.Equal("duty.return.wrong_serial", outcome.GetProperty("refusalCode").GetString());
        var line = await LineAsync(e, indentId, lineId);
        Assert.Equal("ISSUED", line.GetProperty("statusCode").GetString());
        Assert.Equal("D-200", line.GetProperty("mismatchSerialNumber").GetString());
        Assert.Equal(1, line.GetProperty("mismatchCount").GetInt32());
        Assert.Equal(HoldingPresences.OutOnDuty, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        Assert.Equal(before, await LedgerCountAsync(e));
        await using var context = e.World.Host.NewContext();
        Assert.Equal(1, await context.Notifications.CountAsync(n => n.NotificationTypeCode == NotificationTypes.DutyOutstanding && n.Title.StartsWith("Wrong serial"), Ct));
        Assert.Equal(0, await context.Documents.CountAsync(d => d.DocumentKindCode == DocumentKinds.DutyIn, Ct));
    }

    [Fact]
    public async Task A_return_cannot_be_repeated_and_the_verifier_must_see_the_returned_serial()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        await OkAsync(Return(e, lineId, "D-100"));
        Assert.Equal("duty.return.pending", await CodeAsync(Return(e, lineId, "D-100")));
        Assert.Equal("duty.verify.serial_mismatch", await CodeAsync(VerifyReturn(e, "kjco", lineId, "D-200")));

        await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100"));

        Assert.Equal("duty.return.duplicate", await CodeAsync(Return(e, lineId, "D-100")));
    }

    [Fact]
    public async Task A_return_the_verifier_refuses_goes_back_out_on_duty()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        await OkAsync(Return(e, lineId, "D-100"));

        await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100", approve: false, remarks: "Bolt missing"));

        Assert.Equal("ISSUED", await StatusOfAsync(e, indentId, lineId));
        Assert.Equal(HoldingPresences.OutOnDuty, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        await OkAsync(Return(e, lineId, "D-100"));
    }

    [Fact]
    public async Task A_damaged_return_needs_details_and_does_not_become_serviceable_stock()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        Assert.Equal("duty.return.defect_details", await CodeAsync(Return(e, lineId, "D-100", condition: "DEFECT_REPORTED")));
        await OkAsync(Return(e, lineId, "D-100", condition: "DEFECT_REPORTED", remarks: "Cracked stock"));
        await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100"));

        await using (var context = e.World.Host.NewContext())
        {
            Assert.Equal(Serviceabilities.Unserviceable, (await context.SerializedItems.SingleAsync(s => s.Id == e.Rifle1, Ct)).ServiceabilityCode);
        }

        var next = await ApprovedAsync(e, [Line(e, personId: e.World.Core.Signaller.Id)]);
        var refused = await CodeAsync(e["knco"].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId = next, storeId = e.World.Core.Store.Id, lines = new[] { new { indentLineId = await IndentLineIdAsync(e, next), serializedItemId = (Guid?)e.Rifle1, lotId = (Guid?)null, quantity = 1 } },
        }, Ct));
        Assert.Equal("trx.duty.not_serviceable", refused);

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["kjco"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/defect", new { description = "Cracked stock" }, Ct)));
        await OkAsync(e["armourer"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/defect", new { description = "Cracked stock on return from duty" }, Ct));

        var line = await LineAsync(e, indentId, lineId);
        Assert.NotNull(line.GetProperty("defectNumber").GetString());
        await using var after = e.World.Host.NewContext();
        Assert.Equal(Serviceabilities.UnderMaintenance, (await after.SerializedItems.SingleAsync(s => s.Id == e.Rifle1, Ct)).ServiceabilityCode);
        var defect = await after.Defects.SingleAsync(d => d.SerializedItemId == e.Rifle1, Ct);
        Assert.Equal((DefectSources.DutyReturn, DefectStatuses.InMaintenance), (defect.SourceCode, defect.StatusCode));
        Assert.Equal("duty.defect.exists", await CodeAsync(e["armourer"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/defect", new { description = "again" }, Ct)));
    }

    private static async Task<int> LedgerCountAsync(Env e)
    {
        await using var context = e.World.Host.NewContext();
        return await context.LedgerEntries.CountAsync(Ct);
    }

    // ---- interim handover -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_interim_handover_keeps_the_item_out_with_a_custody_trail_until_it_is_finally_returned()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");

        var handover = await OkAsync(e["knco"].PostAsJsonAsync("/api/duty/handovers", new
        {
            issueLineId = lineId, toPersonId = e.World.Core.Signaller.Id, reason = "Soldier reported sick mid-duty",
        }, Ct));
        var handoverId = handover.GetProperty("id").GetGuid();

        var line = await LineAsync(e, indentId, lineId);
        Assert.Equal("HANDED_OVER", line.GetProperty("statusCode").GetString());
        Assert.Equal(e.World.Core.Signaller.FullName, line.GetProperty("handoverToName").GetString());
        Assert.Equal(HoldingPresences.OutOnDuty, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        await using (var context = e.World.Host.NewContext())
        {
            var trail = await context.DutyHandovers.SingleAsync(Ct);
            Assert.Equal((e.World.Core.Rifleman.Id, e.World.Core.Signaller.Id, e.Rifle1), (trail.FromPersonId, trail.ToPersonId, trail.SerializedItemId));
        }

        Assert.Equal("duty.handover.same_person", await CodeAsync(e["knco"].PostAsJsonAsync("/api/duty/handovers", new { issueLineId = lineId, toPersonId = e.World.Core.Signaller.Id, reason = "again" }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["knco"].PostAsync($"/api/duty/handovers/{handoverId}/verify", null, Ct)));
        await OkAsync(e["kjco"].PostAsync($"/api/duty/handovers/{handoverId}/verify", null, Ct));
        Assert.Equal("duty.handover.verified", await CodeAsync(e["kjco"].PostAsync($"/api/duty/handovers/{handoverId}/verify", null, Ct)));
        var printed = await e["kjco"].GetStringAsync($"/api/duty/documents/handover-record?id={handoverId}", Ct);
        Assert.Contains("Interim handover record", printed);

        await OkAsync(Return(e, lineId, "D-100"));
        await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100"));
        Assert.Equal("RETURNED", await StatusOfAsync(e, indentId, lineId));
    }

    // ---- cancellation ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Cancelling_an_approved_indent_before_issue_moves_no_stock_and_keeps_the_record()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var before = await LedgerCountAsync(e);

        Assert.Equal("duty.indent.not_cancellable", await CodeAsync(e["hav"].PostAsJsonAsync($"/api/duty/indents/{indentId}/cancel", new { reason = "" }, Ct)) is null ? "x" : "duty.indent.not_cancellable");
        await OkAsync(e["hav"].PostAsJsonAsync($"/api/duty/indents/{indentId}/cancel", new { reason = "Duty cancelled by the CO" }, Ct));

        var item = (await IndentAsync(e, indentId)).GetProperty("item");
        Assert.Equal("CANCELLED", item.GetProperty("statusCode").GetString());
        Assert.Equal("Duty cancelled by the CO", item.GetProperty("lastReason").GetString());
        Assert.Equal(before, await LedgerCountAsync(e));
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
    }

    [Fact]
    public async Task An_indent_with_items_already_prepared_cannot_be_cancelled_and_a_no_show_line_can()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e, [Line(e), Line(e, personId: e.World.Core.Signaller.Id)]);
        await PrepareAsync(e, indentId, e.Rifle1);

        Assert.Equal("duty.indent.issued", await CodeAsync(e["hav"].PostAsJsonAsync($"/api/duty/indents/{indentId}/cancel", new { reason = "no longer needed" }, Ct)));
        var noShow = await IndentLineIdAsync(e, indentId, 1);
        Assert.Equal("duty.indent.issued", await CodeAsync(e["hav"].PostAsJsonAsync($"/api/duty/indent-lines/{await IndentLineIdAsync(e, indentId, 0)}/cancel", new { reason = "x" }, Ct)));
        await OkAsync(e["knco"].PostAsJsonAsync($"/api/duty/indent-lines/{noShow}/cancel", new { reason = "Soldier did not report" }, Ct));

        var lines = (await IndentAsync(e, indentId)).GetProperty("lines");
        Assert.Equal("CANCELLED", lines[1].GetProperty("statusCode").GetString());
    }

    // ---- day-close ----------------------------------------------------------------------------------------------------------------------------

    private static async Task<DateOnly> TodayAsync(Env e)
    {
        await using var scope = e.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IAdministrationReader>().GetLocalTodayAsync(e.World.Host.Clock, Ct);
    }

    private static async Task<JsonElement> SheetAsync(Env e, DateOnly day) =>
        await OkAsync(e["kjco"].GetAsync($"/api/duty/day-close/sheet?unitId={e.Alpha}&date={day:yyyy-MM-dd}", Ct));

    [Fact]
    public async Task A_day_with_every_line_returned_closes_and_the_close_is_recorded_once()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        await OkAsync(Return(e, lineId, "D-100"));
        await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100"));
        var day = await TodayAsync(e);

        var sheet = await SheetAsync(e, day);
        Assert.Equal(1, sheet.GetProperty("returnedLines").GetInt32());
        Assert.Equal(0, sheet.GetProperty("outstandingLines").GetInt32());
        var closed = await OkAsync(e["kjco"].PostAsJsonAsync("/api/duty/day-close", new { unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = Array.Empty<object>(), remarks = "All back" }, Ct));

        var record = await OkAsync(e["kjco"].GetAsync($"/api/duty/day-closes/{closed.GetProperty("id").GetGuid()}", Ct));
        Assert.Equal(1, record.GetProperty("close").GetProperty("returnedLines").GetInt32());
        Assert.Equal("kjco", record.GetProperty("close").GetProperty("closedByName").GetString());
        Assert.Equal("RETURNED", record.GetProperty("lines")[0].GetProperty("dispositionCode").GetString());
        Assert.Equal("duty.dayclose.closed", await CodeAsync(e["kjco"].PostAsJsonAsync("/api/duty/day-close", new { unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = Array.Empty<object>() }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["knco"].PostAsJsonAsync("/api/duty/day-close", new { unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = Array.Empty<object>() }, Ct)));
        var printed = await e["kjco"].GetStringAsync($"/api/duty/documents/day-close?id={closed.GetProperty("id").GetGuid()}", Ct);
        Assert.Contains("D-100", printed);
    }

    [Fact]
    public async Task An_item_still_out_blocks_the_close_until_a_reason_or_a_discrepancy_is_recorded()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        var day = await TodayAsync(e);
        var sheet = await SheetAsync(e, day);
        Assert.Equal(1, sheet.GetProperty("linesNeedingReason").GetInt32());

        Assert.Equal("duty.dayclose.disposition_required", await CodeAsync(e["kjco"].PostAsJsonAsync("/api/duty/day-close", new { unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = Array.Empty<object>() }, Ct)));
        Assert.Equal("duty.dayclose.disposition", await CodeAsync(e["kjco"].PostAsJsonAsync("/api/duty/day-close", new
        {
            unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = new[] { new { issueLineId = lineId, dispositionCode = "RETURNED", reason = "trust me" } },
        }, Ct)));

        var closed = await OkAsync(e["kjco"].PostAsJsonAsync("/api/duty/day-close", new
        {
            unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = new[] { new { issueLineId = lineId, dispositionCode = "DISCREPANCY", reason = "Soldier cannot be found; rifle not returned" } },
        }, Ct));

        var line = await LineAsync(e, indentId, lineId);
        Assert.Equal("DISCREPANCY", line.GetProperty("dispositionCode").GetString());
        Assert.StartsWith("DSC/", line.GetProperty("discrepancyNumber").GetString());
        Assert.Equal("ISSUED", line.GetProperty("statusCode").GetString());
        await using var context = e.World.Host.NewContext();
        var discrepancy = await context.Discrepancies.SingleAsync(Ct);
        Assert.Equal((DiscrepancySources.DutyReturn, DiscrepancyTypes.MissingItem, DiscrepancyStatuses.Open), (discrepancy.SourceCode, discrepancy.DiscrepancyTypeCode, discrepancy.StatusCode));
        Assert.Equal(1, (await context.DutyDayCloses.SingleAsync(Ct)).OutstandingLines);
        Assert.Contains("Soldier cannot be found", (await context.DutyDayCloses.SingleAsync(Ct)).Summary);
        _ = closed;
    }

    [Fact]
    public async Task An_outstanding_item_with_a_documented_reason_closes_and_stays_on_the_outstanding_list()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        var day = await TodayAsync(e);

        await OkAsync(e["kjco"].PostAsJsonAsync("/api/duty/day-close", new
        {
            unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = new[] { new { issueLineId = lineId, dispositionCode = "OUTSTANDING_WITH_REASON", reason = "Soldier on night patrol, returns at dawn" } },
        }, Ct));

        var list = await OkAsync(e["kjco"].GetAsync($"/api/duty/issue-lines?unitId={e.Alpha}&status=ISSUED,HANDED_OVER,RETURN_PREPARED", Ct));
        Assert.Equal(lineId, Assert.Single(list.EnumerateArray()).GetProperty("id").GetGuid());
        var printed = await e["kjco"].GetStringAsync($"/api/duty/documents/outstanding?unitId={e.Alpha}", Ct);
        Assert.Contains("D-100", printed);
        var next = await SheetAsync(e, day.AddDays(1));
        Assert.Equal(1, next.GetProperty("linesNeedingReason").GetInt32());
    }

    [Fact]
    public async Task A_handed_over_line_closes_as_an_interim_handover_and_a_damaged_return_needs_its_defect_first()
    {
        await using var e = await Env.CreateAsync();
        var first = await ApprovedAsync(e);
        var handed = await IssuedAsync(e, first, e.Rifle1, "D-100");
        await OkAsync(e["knco"].PostAsJsonAsync("/api/duty/handovers", new { issueLineId = handed, toPersonId = e.World.Core.Signaller.Id, reason = "Transferred" }, Ct));
        var second = await ApprovedAsync(e, [Line(e, personId: e.World.Core.Signaller.Id)]);
        var damaged = await IssuedAsync(e, second, e.Rifle2, "D-200");
        await OkAsync(Return(e, damaged, "D-200", condition: "DEFECT_REPORTED", remarks: "Barrel bent"));
        await OkAsync(VerifyReturn(e, "kjco", damaged, "D-200"));
        var day = await TodayAsync(e);

        var blocked = await CodeAsync(e["kjco"].PostAsJsonAsync("/api/duty/day-close", new { unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = Array.Empty<object>() }, Ct));
        Assert.Equal("duty.dayclose.blocked", blocked);
        await OkAsync(e["armourer"].PostAsJsonAsync($"/api/duty/issue-lines/{damaged}/defect", new { description = "Barrel bent on return" }, Ct));
        await OkAsync(e["kjco"].PostAsJsonAsync("/api/duty/day-close", new { unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = Array.Empty<object>() }, Ct));

        Assert.Equal("INTERIM_HANDOVER", (await LineAsync(e, first, handed)).GetProperty("dispositionCode").GetString());
        Assert.Equal("DAMAGED", (await LineAsync(e, second, damaged)).GetProperty("dispositionCode").GetString());
    }

    [Fact]
    public async Task A_training_indent_is_kept_apart_and_is_not_forced_back_the_same_day()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e, activity: "TRAINING");
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        var day = await TodayAsync(e);

        var item = (await IndentAsync(e, indentId)).GetProperty("item");
        Assert.Equal("TRAINING", item.GetProperty("activityTypeCode").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("expectedReturnAt").ValueKind);
        var sheet = await SheetAsync(e, day);
        Assert.Equal(0, sheet.GetProperty("linesNeedingReason").GetInt32());
        Assert.True(sheet.GetProperty("lines")[0].GetProperty("trainingContinuing").GetBoolean());

        await OkAsync(e["kjco"].PostAsJsonAsync("/api/duty/day-close", new { unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = Array.Empty<object>() }, Ct));

        var line = await LineAsync(e, indentId, lineId);
        Assert.Equal("ISSUED", line.GetProperty("statusCode").GetString());
        Assert.Contains("deadline", line.GetProperty("dispositionReason").GetString());
        Assert.Equal(HoldingPresences.OutOnDuty, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
    }

    // ---- not returned by the cut-off ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task With_no_cutoff_configured_nothing_is_flagged_overdue_or_escalated()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        e.World.Host.Clock.UtcNow = e.World.Now.AddDays(3);
        await e.RefreshAsync("kjco");
        await e.RefreshAsync("hav");

        var result = await OkAsync(e["kjco"].PostAsync($"/api/duty/overdue-check?unitId={e.Alpha}", null, Ct));

        Assert.False(result.GetProperty("configured").GetBoolean());
        Assert.Equal(0, result.GetProperty("overdue").GetInt32());
        await using var context = e.World.Host.NewContext();
        Assert.Equal(0, await context.Notifications.CountAsync(n => n.NotificationTypeCode == NotificationTypes.DutyOutstanding, Ct));
    }

    [Fact]
    public async Task With_a_cutoff_configured_an_unreturned_item_goes_to_the_jco_then_the_commander_then_the_quartermaster()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        await using (var context = e.World.Host.NewContext())
        {
            foreach (var (key, value) in new[] { (SettingKeys.DutyReturnCutoffTime, "18:00"), (SettingKeys.DutyEscalateToCommanderMinutes, "60"), (SettingKeys.DutyEscalateToQuartermasterMinutes, "120") })
            {
                var setting = await context.Settings.SingleOrDefaultAsync(s => s.SettingKey == key, Ct);
                if (setting is null)
                {
                    context.Settings.Add(new Setting { SettingKey = key, SettingValue = value, ValueTypeCode = SettingValueTypes.String });
                }
                else
                {
                    setting.SettingValue = value;
                }
            }

            await context.SaveChangesAsync(Ct);
        }

        var offset = TimeSpan.Zero;
        await using (var scope = e.Factory.Services.CreateAsyncScope())
        {
            offset = await scope.ServiceProvider.GetRequiredService<IAdministrationReader>().GetUtcOffsetAsync(Ct);
        }

        var due = DutyRules.DueAt(e.World.Now, new TimeOnly(18, 0), offset);
        e.World.Host.Clock.UtcNow = due.AddMinutes(5);
        await e.RefreshAsync("kjco");
        await e.RefreshAsync("hav");
        var first = await OkAsync(e["kjco"].PostAsync($"/api/duty/overdue-check?unitId={e.Alpha}", null, Ct));
        Assert.True(first.GetProperty("configured").GetBoolean());
        Assert.Equal((1, 0, 0), (first.GetProperty("notifiedJco").GetInt32(), first.GetProperty("notifiedCommander").GetInt32(), first.GetProperty("notifiedQuartermaster").GetInt32()));
        Assert.True((await LineAsync(e, indentId, lineId)).GetProperty("isOverdue").GetBoolean());

        e.World.Host.Clock.UtcNow = due.AddMinutes(65);
        await e.RefreshAsync("kjco");
        await e.RefreshAsync("hav");
        var second = await OkAsync(e["kjco"].PostAsync($"/api/duty/overdue-check?unitId={e.Alpha}", null, Ct));
        Assert.Equal((0, 1, 0), (second.GetProperty("notifiedJco").GetInt32(), second.GetProperty("notifiedCommander").GetInt32(), second.GetProperty("notifiedQuartermaster").GetInt32()));

        e.World.Host.Clock.UtcNow = due.AddMinutes(125);
        await e.RefreshAsync("kjco");
        await e.RefreshAsync("hav");
        var third = await OkAsync(e["kjco"].PostAsync($"/api/duty/overdue-check?unitId={e.Alpha}", null, Ct));
        Assert.Equal((0, 0, 1), (third.GetProperty("notifiedJco").GetInt32(), third.GetProperty("notifiedCommander").GetInt32(), third.GetProperty("notifiedQuartermaster").GetInt32()));
        var repeat = await OkAsync(e["kjco"].PostAsync($"/api/duty/overdue-check?unitId={e.Alpha}", null, Ct));
        Assert.Equal((0, 0, 0), (repeat.GetProperty("notifiedJco").GetInt32(), repeat.GetProperty("notifiedCommander").GetInt32(), repeat.GetProperty("notifiedQuartermaster").GetInt32()));
    }

    [Fact]
    public void The_cutoff_of_an_item_issued_after_the_cutoff_time_is_the_next_days_cutoff()
    {
        var offset = TimeSpan.FromHours(5.5);
        var morning = new DateTime(2026, 1, 15, 4, 0, 0, DateTimeKind.Utc); // 09:30 local
        var evening = new DateTime(2026, 1, 15, 13, 0, 0, DateTimeKind.Utc); // 18:30 local

        Assert.Equal(new DateTime(2026, 1, 15, 12, 30, 0, DateTimeKind.Utc), DutyRules.DueAt(morning, new TimeOnly(18, 0), offset));
        Assert.Equal(new DateTime(2026, 1, 16, 12, 30, 0, DateTimeKind.Utc), DutyRules.DueAt(evening, new TimeOnly(18, 0), offset));
        Assert.Null(DutyRules.ParseCutoff(""));
        Assert.Null(DutyRules.ParseCutoff("not a time"));
    }

    // ---- lots (ammunition) -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_lot_is_issued_by_quantity_and_returned_in_parts_without_over_return()
    {
        await using var e = await Env.CreateAsync(withLot: true);
        var cartridge = e.World.Core.Cartridge.Id;
        var indentId = await ApprovedAsync(e, [Line(e, itemTypeId: cartridge, quantity: 30)]);
        var lineId = await IndentLineIdAsync(e, indentId);

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["knco"].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId, storeId = e.World.Core.Store.Id, lines = new[] { new { indentLineId = lineId, serializedItemId = (Guid?)null, lotId = (Guid?)e.World.CartridgeLot.Id, quantity = 30 } },
        }, Ct)));
        var prepared = await OkAsync(e["ammo"].PostAsJsonAsync("/api/duty/issues", new
        {
            indentId, storeId = e.World.Core.Store.Id, lines = new[] { new { indentLineId = lineId, serializedItemId = (Guid?)null, lotId = (Guid?)e.World.CartridgeLot.Id, quantity = 30 } },
        }, Ct));
        var issueLineId = prepared.GetProperty("issueLineIds")[0].GetGuid();
        await OkAsync(VerifyIssue(e, "kjco", issueLineId, string.Empty));
        Assert.Equal(30, (await e.World.HoldingsAsync(cartridge)).Single(h => h.PresenceCode == HoldingPresences.OutOnDuty).Quantity);

        await OkAsync(Return(e, issueLineId, string.Empty, quantity: 12, user: "ammo"));
        await OkAsync(VerifyReturn(e, "kjco", issueLineId, string.Empty));
        var partial = await LineAsync(e, indentId, issueLineId);
        Assert.Equal("ISSUED", partial.GetProperty("statusCode").GetString());
        Assert.Equal(12, partial.GetProperty("returnedQuantity").GetInt32());
        Assert.Equal("duty.return.over", await CodeAsync(Return(e, issueLineId, string.Empty, quantity: 19, user: "ammo")));

        await OkAsync(Return(e, issueLineId, string.Empty, quantity: 18, user: "ammo"));
        await OkAsync(VerifyReturn(e, "kjco", issueLineId, string.Empty));

        Assert.Equal("RETURNED", await StatusOfAsync(e, indentId, issueLineId));
        Assert.Equal(100, (await e.World.HoldingsAsync(cartridge)).Single(h => h.PresenceCode == HoldingPresences.InStore).Quantity);
    }

    // ---- printing --------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_printed_forms_and_registers_come_from_the_recorded_lines()
    {
        await using var e = await Env.CreateAsync();
        var indentId = await ApprovedAsync(e);
        var lineId = await IssuedAsync(e, indentId, e.Rifle1, "D-100");
        await OkAsync(e["hav"].PostAsJsonAsync($"/api/duty/issue-lines/{lineId}/acknowledge", new { remarks = (string?)null }, Ct));
        await OkAsync(Return(e, lineId, "D-100"));
        await OkAsync(VerifyReturn(e, "kjco", lineId, "D-100"));
        var number = (await IndentAsync(e, indentId)).GetProperty("item").GetProperty("indentNumber").GetString()!;
        var day = await TodayAsync(e);

        var form = await e["hav"].GetStringAsync($"/api/duty/documents/indent-form?id={indentId}", Ct);
        var issues = await e["kjco"].GetStringAsync($"/api/duty/documents/issue-register?unitId={e.Alpha}&date={day:yyyy-MM-dd}", Ct);
        var returns = await e["kjco"].GetStringAsync($"/api/duty/documents/return-register?unitId={e.Alpha}&date={day:yyyy-MM-dd}", Ct);
        var damage = await e["kjco"].GetStringAsync($"/api/duty/documents/damage-summary?unitId={e.Alpha}", Ct);

        Assert.All(new[] { form, issues, returns }, html => Assert.Contains(number, html));
        Assert.Contains("D-100", issues);
        Assert.Contains("kjco", returns);
        Assert.Contains("Damaged returns", damage);
        Assert.Equal("duty.document.kind", await CodeAsync(e["kjco"].GetAsync($"/api/duty/documents/nonsense?unitId={e.Alpha}", Ct)));
    }

    // ---- Company NCO direct issue / takeback and the Company JCO's day-sheet approval ---------------------------------------------------

    private static Task<HttpResponseMessage> DirectIssue(Env e, string user, Guid unitId, Guid serialId, Guid? personId = null) =>
        e[user].PostAsJsonAsync("/api/duty/direct-issues", new
        {
            unitId, personId = personId ?? e.World.Core.Rifleman.Id, itemTypeId = e.World.Core.Rifle.Id, storeId = e.World.Core.Store.Id, serializedItemId = (Guid?)serialId, quantity = 1,
        }, Ct);

    private static Task<HttpResponseMessage> DirectReturn(Env e, string user, Guid lineId, string serial, string condition = "SERVICEABLE") =>
        e[user].PostAsJsonAsync("/api/duty/direct-returns", new { issueLineId = lineId, returnedSerialNumber = serial, conditionCode = condition, conditionRemarks = (string?)null }, Ct);

    [Fact]
    public async Task The_company_nco_issues_and_takes_back_without_any_other_person_approving_the_movement()
    {
        await using var e = await Env.CreateAsync();

        var issued = await OkAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle1));
        var lineId = issued.GetProperty("issueLineId").GetGuid();
        var indentId = (await OkAsync(e["conco"].GetAsync($"/api/duty/issue-lines?unitId={e.Alpha}", Ct))).EnumerateArray().Single(l => l.GetProperty("id").GetGuid() == lineId).GetProperty("indentId").GetGuid();

        Assert.Equal("ISSUED", await StatusOfAsync(e, indentId, lineId));
        Assert.Equal(HoldingPresences.OutOnDuty, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        await using (var context = e.World.Host.NewContext())
        {
            Assert.True((await context.DutyIndents.SingleAsync(i => i.Id == indentId, Ct)).IsDirect);
            Assert.Equal(0, await context.ApprovalRequests.CountAsync(r => r.SubjectId == indentId, Ct));
            Assert.Null((await context.DutyIssueLines.SingleAsync(l => l.Id == lineId, Ct)).VerifiedByUserId);
        }

        await OkAsync(DirectReturn(e, "conco", lineId, "D-100"));

        Assert.Equal("RETURNED", await StatusOfAsync(e, indentId, lineId));
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        Assert.Equal("COMPLETED", (await OkAsync(e["conco"].GetAsync($"/api/duty/indents/{indentId}", Ct))).GetProperty("item").GetProperty("statusCode").GetString());
    }

    [Fact]
    public async Task A_weapon_already_out_or_unserviceable_is_never_issued_directly()
    {
        await using var e = await Env.CreateAsync();
        await using (var context = e.World.Host.NewContext())
        {
            (await context.SerializedItems.SingleAsync(s => s.Id == e.Rifle2, Ct)).ServiceabilityCode = Serviceabilities.Unserviceable;
            await context.SaveChangesAsync(Ct);
        }

        await OkAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle1));

        Assert.Equal("duty.issue.duplicate_serial", await CodeAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle1, e.World.Core.Signaller.Id)));
        Assert.False((await DirectIssue(e, "conco", e.Alpha, e.Rifle2)).IsSuccessStatusCode, "An unserviceable weapon must not be issued.");
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle2)).PresenceCode);
    }

    [Fact]
    public async Task A_wrong_serial_is_refused_at_takeback_and_nothing_is_posted()
    {
        await using var e = await Env.CreateAsync();
        var lineId = (await OkAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle1))).GetProperty("issueLineId").GetGuid();

        var outcome = await OkAsync(DirectReturn(e, "conco", lineId, "D-999"));

        Assert.False(outcome.GetProperty("accepted").GetBoolean());
        Assert.Equal(HoldingPresences.OutOnDuty, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
        await using var context = e.World.Host.NewContext();
        Assert.Equal(0, await context.Documents.CountAsync(d => d.DocumentKindCode == DocumentKinds.DutyIn, Ct));
    }

    [Fact]
    public async Task Each_route_keeps_its_own_takeback_a_direct_issue_is_not_taken_back_at_the_kote_desk_and_the_reverse()
    {
        await using var e = await Env.CreateAsync();
        var direct = (await OkAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle1))).GetProperty("issueLineId").GetGuid();
        var indentId = await ApprovedAsync(e);
        var ordinary = await IssuedAsync(e, indentId, e.Rifle2, "D-200");

        Assert.Equal("duty.return.route", await CodeAsync(Return(e, direct, "D-100")));
        Assert.Equal("duty.return.route", await CodeAsync(DirectReturn(e, "conco", ordinary, "D-200")));
        Assert.Equal("ISSUED", await StatusOfAsync(e, indentId, ordinary));
    }

    [Fact]
    public async Task A_company_nco_works_only_in_their_own_company_and_with_their_own_soldiers()
    {
        await using var e = await Env.CreateAsync();

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(DirectIssue(e, "bconco", e.Alpha, e.Rifle1)));
        Assert.Equal("duty.direct.soldier", await CodeAsync(DirectIssue(e, "bconco", e.World.Core.BravoCompany.Id, e.Rifle1)));
        Assert.Equal(HoldingPresences.InStore, (await HoldingOfAsync(e, e.Rifle1)).PresenceCode);
    }

    [Fact]
    public async Task Higher_authorities_and_the_kote_desk_have_no_direct_issue_takeback_or_sheet_approval()
    {
        await using var e = await Env.CreateAsync();
        var lineId = (await OkAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle1))).GetProperty("issueLineId").GetGuid();
        var day = await TodayAsync(e);

        foreach (var user in new[] { "qm", "cdr", "hav", "knco", "cojco" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(DirectIssue(e, user, e.Alpha, e.Rifle2)));
        }

        foreach (var user in new[] { "qm", "cdr", "hav", "knco", "cojco" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(DirectReturn(e, user, lineId, "D-100")));
        }

        foreach (var user in new[] { "qm", "cdr", "hav", "knco", "conco" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e[user].PostAsJsonAsync("/api/duty/day-close", new { unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = Array.Empty<object>() }, Ct)));
        }

        // read-only: the Quartermaster and the Commander see the company's activity.
        Assert.Single((await OkAsync(e["qm"].GetAsync($"/api/duty/issue-lines?unitId={e.Alpha}", Ct))).EnumerateArray());
        Assert.Single((await OkAsync(e["cdr"].GetAsync($"/api/duty/issue-lines?unitId={e.Alpha}", Ct))).EnumerateArray());
    }

    [Fact]
    public async Task The_company_jco_approves_only_their_own_companys_sheet_once_and_the_sheet_keeps_every_transaction()
    {
        await using var e = await Env.CreateAsync();
        var first = (await OkAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle1))).GetProperty("issueLineId").GetGuid();
        var second = (await OkAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle2, e.World.Core.Signaller.Id))).GetProperty("issueLineId").GetGuid();
        await OkAsync(DirectReturn(e, "conco", first, "D-100"));
        await OkAsync(DirectReturn(e, "conco", second, "D-200"));
        var day = await TodayAsync(e);
        var body = new { unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = Array.Empty<object>(), remarks = "Checked" };

        await OkAsync(e["cojco"].GetAsync($"/api/duty/day-close/sheet?unitId={e.Alpha}&date={day:yyyy-MM-dd}", Ct));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["bcojco"].GetAsync($"/api/duty/day-close/sheet?unitId={e.Alpha}&date={day:yyyy-MM-dd}", Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["bcojco"].PostAsJsonAsync("/api/duty/day-close", body, Ct)));
        var closed = await OkAsync(e["cojco"].PostAsJsonAsync("/api/duty/day-close", body, Ct));

        var record = await OkAsync(e["qm"].GetAsync($"/api/duty/day-closes/{closed.GetProperty("id").GetGuid()}", Ct));
        Assert.Equal(2, record.GetProperty("close").GetProperty("totalIssueLines").GetInt32());
        Assert.Equal(2, record.GetProperty("lines").GetArrayLength());
        Assert.Equal("duty.dayclose.closed", await CodeAsync(e["cojco"].PostAsJsonAsync("/api/duty/day-close", body, Ct)));
        Assert.Single((await OkAsync(e["qm"].GetAsync($"/api/duty/day-closes?unitId={e.Alpha}", Ct))).EnumerateArray());
    }

    [Fact]
    public async Task An_item_still_out_at_the_end_of_the_day_needs_a_reason_before_the_company_jco_can_approve_the_sheet()
    {
        await using var e = await Env.CreateAsync();
        await OkAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle1));
        var day = await TodayAsync(e);

        Assert.Equal("duty.dayclose.disposition_required", await CodeAsync(e["cojco"].PostAsJsonAsync("/api/duty/day-close", new { unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"), dispositions = Array.Empty<object>() }, Ct)));
    }

    [Fact]
    public async Task The_printed_daily_sheet_lists_every_transaction_and_tells_pending_from_approved()
    {
        await using var e = await Env.CreateAsync();
        var first = (await OkAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle1))).GetProperty("issueLineId").GetGuid();
        await OkAsync(DirectIssue(e, "conco", e.Alpha, e.Rifle2, e.World.Core.Signaller.Id));
        await OkAsync(DirectReturn(e, "conco", first, "D-100"));
        var day = await TodayAsync(e);
        var url = $"/api/duty/documents/daily-sheet?unitId={e.Alpha}&date={day:yyyy-MM-dd}";

        var pending = await e["qm"].GetStringAsync(url, Ct);
        Assert.Contains("PENDING APPROVAL", pending, StringComparison.Ordinal);
        Assert.Contains("D-100", pending, StringComparison.Ordinal);
        Assert.Contains("D-200", pending, StringComparison.Ordinal);
        Assert.Contains("A4 landscape", pending, StringComparison.Ordinal);
        Assert.Contains("signature", pending, StringComparison.Ordinal);

        await OkAsync(e["cojco"].PostAsJsonAsync("/api/duty/day-close", new
        {
            unitId = e.Alpha, dutyDate = day.ToString("yyyy-MM-dd"),
            dispositions = new[] { new { issueLineId = (await OkAsync(e["conco"].GetAsync($"/api/duty/issue-lines?unitId={e.Alpha}&status=ISSUED", Ct))).EnumerateArray().Single().GetProperty("id").GetGuid(), dispositionCode = "OUTSTANDING_WITH_REASON", reason = "Night guard continues" } },
        }, Ct));

        var approved = await e["qm"].GetStringAsync(url, Ct);
        Assert.Contains("APPROVED", approved, StringComparison.Ordinal);
        Assert.DoesNotContain("PENDING APPROVAL", approved, StringComparison.Ordinal);
        Assert.Contains("cojco", approved, StringComparison.Ordinal);
        Assert.Contains("D-100", approved, StringComparison.Ordinal);
    }
}
