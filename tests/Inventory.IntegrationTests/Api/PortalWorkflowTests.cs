using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Transactions;
using Inventory.IntegrationTests.Application;
using Inventory.IntegrationTests.Application.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Api;

/// <summary>
/// Portal profiles, the demand chain, dispatch and receipt against a dispatch, and the technical
/// acceptance gate, through the real API on a real SQLite file. Every rule is enforced server-side:
/// the tests call the API directly, as a client that ignores the screens would.
/// </summary>
public sealed class PortalWorkflowTests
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

        /// <summary>Signs in and selects the user's only profile (one portal grant).</summary>
        public async Task<HttpClient> SignInWithProfileAsync(string username)
        {
            var client = await SignInAsync(username);
            var me = await OkAsync(client.GetAsync("/api/session/me", Ct));
            var grant = me.GetProperty("grants").EnumerateArray().Single(g => g.GetProperty("portalCode").ValueKind == JsonValueKind.String);
            Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(client.PutAsJsonAsync("/api/session/profile", new { userRoleId = grant.GetProperty("userRoleId").GetGuid() }, Ct)));
            return client;
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            World.Dispose();
        }
    }

    /// <summary>Creates (or reuses) a portal role and grants it to the user (created when missing); returns the grant id.</summary>
    private static async Task<Guid> GrantProfileAsync(WorkflowWorld w, string username, string roleCode, string portal, Guid scopeUnitId, params string[] permissions)
    {
        await using var context = w.Host.NewContext();
        var user = await context.Users.SingleOrDefaultAsync(u => u.Username == username, Ct);
        if (user is null)
        {
            user = new User { Username = username, DisplayName = username, PasswordHash = w.Host.Hasher.Hash(ServiceTestHost.AdminPassword), MustChangePassword = false, CreatedAt = w.Now };
            context.Add(user);
        }

        var role = await context.Roles.SingleOrDefaultAsync(r => r.RoleCode == roleCode, Ct);
        if (role is null)
        {
            role = new Role { RoleCode = roleCode, Name = roleCode, PortalCode = portal };
            context.Add(role);
            foreach (var permission in await context.Permissions.Where(p => permissions.Contains(p.PermissionCode)).ToListAsync(Ct))
            {
                context.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
            }
        }

        var grant = new UserRole { UserId = user.Id, RoleId = role.Id, ScopeUnitId = scopeUnitId, IncludeSubunits = true, ValidFrom = ServiceTestHost.GrantStart };
        context.Add(grant);
        await context.SaveChangesAsync(Ct);
        return grant.Id;
    }

    private static readonly (string User, string Role, string Portal, string Action)[] Chain =
    [
        ("cdr", "COY_COMMANDER", PortalCodes.Company, StepActions.Approve),
        ("qm", "QUARTERMASTER", PortalCodes.Quartermaster, StepActions.Verify),
        ("sm", "BN_SUB_MAJOR", PortalCodes.BattalionCommand, StepActions.Verify),
        ("adjt", "BN_ADJUTANT", PortalCodes.BattalionCommand, StepActions.Prepare),
        ("twoic", "BN_2IC", PortalCodes.BattalionCommand, StepActions.Review),
        ("co", "BN_CO", PortalCodes.BattalionCommand, StepActions.Approve),
        ("bde", "BDE_AUTHORITY", PortalCodes.Brigade, StepActions.Authorise),
    ];

    /// <summary>The demand chain of the client brief as a rule at the battalion, each step held by a separate person.</summary>
    private static async Task SetUpChainAsync(WorkflowWorld w)
    {
        await GrantProfileAsync(w, "hav", "COY_HAVILDAR", PortalCodes.Company, w.Core.AlphaCompany.Id, PermissionCatalog.DemandRaise);
        foreach (var (user, role, portal, _) in Chain)
        {
            var scope = portal == PortalCodes.Company ? w.Core.AlphaCompany.Id : w.Core.Battalion.Id;
            await GrantProfileAsync(w, user, role, portal, scope, PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView);
        }

        await using var context = w.Host.NewContext();
        var rule = new ApprovalRule { ActionCode = ApprovalActions.Demand, ScopeUnitId = w.Core.Battalion.Id, RequiresApproval = true, EffectiveFrom = new DateOnly(2026, 1, 1) };
        context.Add(rule);
        var stepNo = 0;
        foreach (var (_, role, _, action) in Chain)
        {
            var roleId = await context.Roles.Where(r => r.RoleCode == role).Select(r => r.Id).SingleAsync(Ct);
            context.Add(new ApprovalRuleStep { RuleId = rule.Id, StepNo = ++stepNo, RequiredRoleId = roleId, StepActionCode = action });
        }

        await context.SaveChangesAsync(Ct);
    }

    private static object DemandBody(WorkflowWorld w, int helmets) => new
    {
        unitId = w.Core.AlphaCompany.Id, purpose = "Replacement of worn equipment",
        lines = new[] { new { itemTypeId = w.Core.Helmet.Id, quantity = helmets }, new { itemTypeId = w.Core.Rifle.Id, quantity = 1 } },
    };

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

    private static async Task<string?> CodeAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        Assert.False(response.IsSuccessStatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return problem.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    [Fact]
    public async Task Profiles_apply_one_at_a_time_and_only_the_users_own_grants_can_be_selected()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        var nco = await GrantProfileAsync(w, "dual", "COY_NCO", PortalCodes.Company, w.Core.AlphaCompany.Id, PermissionCatalog.DemandRaise, PermissionCatalog.StockView);
        var jco = await GrantProfileAsync(w, "dual", "COY_JCO", PortalCodes.Company, w.Core.AlphaCompany.Id, PermissionCatalog.ApprovalDecide);
        var someoneElses = await GrantProfileAsync(w, "other", "COY_COMMANDER", PortalCodes.Company, w.Core.AlphaCompany.Id, PermissionCatalog.ApprovalDecide);
        using var dual = await api.SignInAsync("dual");

        // No profile selected: portal grants are not in force.
        var me = await OkAsync(dual.GetAsync("/api/session/me", Ct));
        Assert.All(me.GetProperty("grants").EnumerateArray(), g => Assert.False(g.GetProperty("inForce").GetBoolean()));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(dual.PostAsJsonAsync("/api/demands", DemandBody(w, 2), Ct)));

        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(dual.PutAsJsonAsync("/api/session/profile", new { userRoleId = nco }, Ct)));
        var created = await OkAsync(dual.PostAsJsonAsync("/api/demands", DemandBody(w, 2), Ct));
        Assert.StartsWith("DMD/", created.GetProperty("demandNumber").GetString(), StringComparison.Ordinal);
        me = await OkAsync(dual.GetAsync("/api/session/me", Ct));
        Assert.Equal(nco, me.GetProperty("activeUserRoleId").GetGuid());

        // Another person's grant can never be selected; the JCO profile cannot raise demands.
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(dual.PutAsJsonAsync("/api/session/profile", new { userRoleId = someoneElses }, Ct)));
        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(dual.PutAsJsonAsync("/api/session/profile", new { userRoleId = jco }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(dual.PostAsJsonAsync("/api/demands", DemandBody(w, 1), Ct)));

        await using var context = w.Host.NewContext();
        var switches = await context.SecurityEvents.AsNoTracking().Where(e => e.EventTypeCode == SecurityEventTypes.ProfileSwitched).ToListAsync(Ct);
        Assert.Equal(2, switches.Count);
        Assert.All(switches, e => Assert.Equal("dual", e.Username));
    }

    [Fact]
    public async Task Demand_moves_through_every_stage_in_order_with_returns_and_without_skipping_or_self_decision()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await SetUpChainAsync(w);
        using var hav = await api.SignInWithProfileAsync("hav");
        var clients = new Dictionary<string, HttpClient>(StringComparer.Ordinal);
        foreach (var (user, _, _, _) in Chain)
        {
            clients[user] = await api.SignInWithProfileAsync(user);
        }

        var demandId = (await OkAsync(hav.PostAsJsonAsync("/api/demands", DemandBody(w, 4), Ct))).GetProperty("demandId").GetGuid();
        var submitted = await OkAsync(hav.PostAsync($"/api/demands/{demandId}/submit", null, Ct));
        var requestId = submitted.GetProperty("approvalRequestId").GetGuid();
        Assert.Equal("dmd.demand.not_editable", await CodeAsync(hav.PostAsync($"/api/demands/{demandId}/submit", null, Ct))); // a retried submit adds nothing

        // Guidance comes from the request: step 1 belongs to the Company Commander in the Company portal.
        var guidance = await OkAsync(hav.GetAsync($"/api/workflow/guidance?subjectType=dmd_demand&subjectId={demandId}", Ct));
        Assert.Equal(("DECIDE", 1, 7, "APPROVE", "COY_COMMANDER", "COMPANY", false),
            (guidance.GetProperty("nextActionCode").GetString(), guidance.GetProperty("stepNo").GetInt32(), guidance.GetProperty("stepCount").GetInt32(),
             guidance.GetProperty("stepActionCode").GetString(), guidance.GetProperty("requiredRoleCode").GetString(), guidance.GetProperty("portalCode").GetString(),
             guidance.GetProperty("canActNow").GetBoolean()));

        // No stage can be skipped, and the maker decides nothing.
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(clients["qm"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(clients["co"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true }, Ct)));
        Assert.NotEqual(HttpStatusCode.OK, await StatusAsync(hav.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true }, Ct)));

        var cdrTasks = await OkAsync(clients["cdr"].GetAsync("/api/workflow/tasks", Ct));
        Assert.Contains(cdrTasks.EnumerateArray(), t => t.GetProperty("subjectId").GetGuid() == demandId && t.GetProperty("canActNow").GetBoolean());
        await OkAsync(clients["cdr"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "APPROVED" }, Ct));

        // The QM returns it for correction (a reason is required); the maker corrects and resubmits.
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(clients["qm"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "RETURNED" }, Ct)));
        await OkAsync(clients["qm"].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "RETURNED", remarks = "Quantity exceeds the authorisation" }, Ct));
        Assert.Equal("RETURNED", (await OkAsync(hav.GetAsync($"/api/demands/{demandId}", Ct))).GetProperty("demand").GetProperty("statusCode").GetString());
        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(hav.PutAsJsonAsync($"/api/demands/{demandId}", new
        {
            purpose = "Replacement of worn equipment", lines = new[] { new { itemTypeId = w.Core.Helmet.Id, quantity = 2 } },
        }, Ct)));
        requestId = (await OkAsync(hav.PostAsync($"/api/demands/{demandId}/submit", null, Ct))).GetProperty("approvalRequestId").GetGuid();

        foreach (var (user, _, _, action) in Chain)
        {
            var mine = await OkAsync(clients[user].GetAsync($"/api/workflow/guidance?subjectType=dmd_demand&subjectId={demandId}", Ct));
            Assert.True(mine.GetProperty("canActNow").GetBoolean(), $"{user} should be able to act");
            Assert.Equal(action, mine.GetProperty("stepActionCode").GetString());
            await OkAsync(clients[user].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "APPROVED" }, Ct));
        }

        var detail = await OkAsync(hav.GetAsync($"/api/demands/{demandId}", Ct));
        Assert.Equal("APPROVED", detail.GetProperty("demand").GetProperty("statusCode").GetString());
        Assert.Equal(14, detail.GetProperty("stages").GetArrayLength()); // both requests keep their seven-step snapshot
        Assert.Equal(["CREATED", "SUBMITTED", "RETURNED", "SUBMITTED", "APPROVED"], detail.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("eventCode").GetString()!));
        Assert.Equal("Quantity exceeds the authorisation", detail.GetProperty("stages").EnumerateArray().Single(s => s.GetProperty("decisionCode").GetString() == "RETURNED").GetProperty("remarks").GetString());
        var done = await OkAsync(hav.GetAsync($"/api/workflow/guidance?subjectType=dmd_demand&subjectId={demandId}", Ct));
        Assert.Equal(("DISPATCH", "BRIGADE"), (done.GetProperty("nextActionCode").GetString(), done.GetProperty("portalCode").GetString()));

        foreach (var client in clients.Values)
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task Guidance_offers_a_switch_to_the_users_own_profile_but_one_person_still_decides_only_one_step()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await SetUpChainAsync(w);
        var commanderProfile = await GrantProfileAsync(w, "qm", "COY_COMMANDER", PortalCodes.Company, w.Core.AlphaCompany.Id);
        using var hav = await api.SignInWithProfileAsync("hav");
        using var qm = await api.SignInAsync("qm");
        var me = await OkAsync(qm.GetAsync("/api/session/me", Ct));
        var qmProfile = me.GetProperty("grants").EnumerateArray().Single(g => g.GetProperty("roleCode").GetString() == "QUARTERMASTER").GetProperty("userRoleId").GetGuid();
        await OkAsync(qm.PutAsJsonAsync("/api/session/profile", new { userRoleId = qmProfile }, Ct));
        var demandId = (await OkAsync(hav.PostAsJsonAsync("/api/demands", DemandBody(w, 1), Ct))).GetProperty("demandId").GetGuid();
        var requestId = (await OkAsync(hav.PostAsync($"/api/demands/{demandId}/submit", null, Ct))).GetProperty("approvalRequestId").GetGuid();

        var guidance = await OkAsync(qm.GetAsync($"/api/workflow/guidance?subjectType=dmd_demand&subjectId={demandId}", Ct));
        Assert.False(guidance.GetProperty("canActNow").GetBoolean());
        Assert.Equal(commanderProfile, guidance.GetProperty("switchToUserRoleId").GetGuid());
        Assert.Equal("idn.profile.switch_required", guidance.GetProperty("reasonCode").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(qm.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true }, Ct))); // never automatic

        await OkAsync(qm.PutAsJsonAsync("/api/session/profile", new { userRoleId = commanderProfile }, Ct));
        await OkAsync(qm.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "APPROVED" }, Ct));
        await OkAsync(qm.PutAsJsonAsync("/api/session/profile", new { userRoleId = qmProfile }, Ct));

        // Back in the QM profile, the same person may not also verify: steps need distinct people.
        var next = await OkAsync(qm.GetAsync($"/api/workflow/guidance?subjectType=dmd_demand&subjectId={demandId}", Ct));
        Assert.Equal(("VERIFY", false, "apr.distinct_approvers"),
            (next.GetProperty("stepActionCode").GetString(), next.GetProperty("canActNow").GetBoolean(), next.GetProperty("reasonCode").GetString()));
        Assert.Equal("apr.distinct_approvers", await CodeAsync(qm.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { approve = true }, Ct)));
    }

    [Fact]
    public async Task A_maker_who_alone_holds_the_first_stage_cannot_submit_and_self_approval_stays_impossible()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await SetUpChainAsync(w);
        // The only Company Commander may also raise demands (policy choice under review): submission must be refused.
        await using (var context = w.Host.NewContext())
        {
            var cdrRole = await context.Roles.SingleAsync(r => r.RoleCode == "COY_COMMANDER", Ct);
            var raise = await context.Permissions.SingleAsync(p => p.PermissionCode == PermissionCatalog.DemandRaise, Ct);
            context.Add(new RolePermission { RoleId = cdrRole.Id, PermissionId = raise.Id });
            await context.SaveChangesAsync(Ct);
        }

        using var cdr = await api.SignInWithProfileAsync("cdr");
        var demandId = (await OkAsync(cdr.PostAsJsonAsync("/api/demands", DemandBody(w, 1), Ct))).GetProperty("demandId").GetGuid();

        Assert.Equal("dmd.demand.no_independent_approver", await CodeAsync(cdr.PostAsync($"/api/demands/{demandId}/submit", null, Ct)));
        var detail = await OkAsync(cdr.GetAsync($"/api/demands/{demandId}", Ct));
        Assert.Equal("DRAFT", detail.GetProperty("demand").GetProperty("statusCode").GetString()); // rolled back, nothing half-submitted
        Assert.Empty(detail.GetProperty("stages").EnumerateArray());
    }

    [Fact]
    public async Task Eligibility_and_guidance_are_not_disclosed_to_outsiders()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await SetUpChainAsync(w);
        await w.Host.CreateUserWithGrantAsync("outsider", w.Core.BravoCompany.Id, includeSubunits: true, [PermissionCatalog.StockView]);
        using var hav = await api.SignInWithProfileAsync("hav");
        using var outsider = await api.SignInAsync("outsider");
        var demandId = (await OkAsync(hav.PostAsJsonAsync("/api/demands", DemandBody(w, 1), Ct))).GetProperty("demandId").GetGuid();
        var requestId = (await OkAsync(hav.PostAsync($"/api/demands/{demandId}/submit", null, Ct))).GetProperty("approvalRequestId").GetGuid();

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(outsider.GetAsync($"/api/approvals/{requestId}/eligibility", Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(outsider.GetAsync($"/api/workflow/guidance?subjectType=dmd_demand&subjectId={demandId}", Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(outsider.GetAsync($"/api/demands/{demandId}", Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(outsider.GetAsync($"/api/demands?unitId={w.Core.AlphaCompany.Id}", Ct)));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(outsider.GetAsync($"/api/workflow/guidance?subjectType=apr_request&subjectId={requestId}", Ct)));
        Assert.DoesNotContain((await OkAsync(outsider.GetAsync("/api/workflow/tasks", Ct))).EnumerateArray(), t => t.GetProperty("subjectId").GetGuid() == demandId);
    }

    [Fact]
    public async Task Defects_and_repair_cases_are_scoped_to_the_unit_that_owns_the_item()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        var rifle = await w.RegisterRifleAsync("R-SCOPE-1");
        await w.ReceiveAsync(w.Rifle(rifle)); // owned by the battalion
        await w.Host.CreateUserWithGrantAsync("bravoarm", w.Core.BravoCompany.Id, includeSubunits: true, [PermissionCatalog.MaintenanceRecord]);
        await w.Host.CreateUserWithGrantAsync("bnarm", w.Core.Battalion.Id, includeSubunits: true, [PermissionCatalog.MaintenanceRecord]);
        using var bravo = await api.SignInAsync("bravoarm");
        using var battalion = await api.SignInAsync("bnarm");
        var defect = new { serializedItemId = rifle, description = "Sling swivel loose", detectedAt = w.Earlier, sourceCode = "OTHER" };

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(bravo.PostAsJsonAsync("/api/maintenance/defects", defect, Ct)));
        var defectId = (await OkAsync(battalion.PostAsJsonAsync("/api/maintenance/defects", defect, Ct))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(bravo.PostAsJsonAsync("/api/maintenance/cases", new { serializedItemId = rifle, defectIds = new[] { defectId } }, Ct)));
        await OkAsync(battalion.PostAsJsonAsync("/api/maintenance/cases", new { serializedItemId = rifle, defectIds = new[] { defectId } }, Ct));
    }

    [Fact]
    public async Task Rejected_demand_is_closed_and_keeps_its_history()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        await SetUpChainAsync(w);
        using var hav = await api.SignInWithProfileAsync("hav");
        using var cdr = await api.SignInWithProfileAsync("cdr");
        var demandId = (await OkAsync(hav.PostAsJsonAsync("/api/demands", DemandBody(w, 1), Ct))).GetProperty("demandId").GetGuid();
        var requestId = (await OkAsync(hav.PostAsync($"/api/demands/{demandId}/submit", null, Ct))).GetProperty("approvalRequestId").GetGuid();

        await OkAsync(cdr.PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision = "REJECTED", remarks = "Not required" }, Ct));

        Assert.Equal("dmd.demand.not_editable", await CodeAsync(hav.PutAsJsonAsync($"/api/demands/{demandId}", new { purpose = "x", lines = new[] { new { itemTypeId = w.Core.Helmet.Id, quantity = 1 } } }, Ct)));
        var detail = await OkAsync(hav.GetAsync($"/api/demands/{demandId}", Ct));
        Assert.Equal("REJECTED", detail.GetProperty("demand").GetProperty("statusCode").GetString());
        Assert.Equal(["CREATED", "SUBMITTED", "REJECTED"], detail.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("eventCode").GetString()!));
    }

    [Fact]
    public async Task Dispatch_is_received_once_with_acknowledgement_and_onward_movement_waits_for_technical_acceptance()
    {
        await using var api = await Api.CreateAsync();
        var w = api.World;
        var rifle = await w.RegisterRifleAsync("R-DISPATCH-1");
        await w.ReceiveAsync(w.Rifle(rifle), w.Helmets(10));
        await w.Host.CreateUserWithGrantAsync("coyclerk", w.Core.AlphaCompany.Id, includeSubunits: true, [PermissionCatalog.DocumentCreate, PermissionCatalog.DocumentPost, PermissionCatalog.StockView]);
        await w.Host.CreateUserWithGrantAsync("bravo", w.Core.BravoCompany.Id, includeSubunits: true, [PermissionCatalog.DocumentCreate]);
        using var admin = await api.SignInAsync("admin");
        using var clerk = await api.SignInAsync("coyclerk");
        using var bravo = await api.SignInAsync("bravo");

        var dispatchId = (await OkAsync(admin.PostAsJsonAsync("/api/documents", new
        {
            documentKindCode = DocumentKinds.Transfer, unitId = w.Core.Battalion.Id, effectiveAt = w.Earlier, fromStoreId = w.Core.Store.Id, toStoreId = w.CompanyStore.Id,
            ownerUnitId = w.Core.Battalion.Id, presenceCode = HoldingPresences.InTransit, authorityReference = "DEMO/AUTH/1",
            lines = new object[] { new { itemTypeId = w.Core.Rifle.Id, quantity = 1, serializedItemId = rifle }, new { itemTypeId = w.Core.Helmet.Id, quantity = 4 } },
        }, Ct))).GetProperty("documentId").GetGuid();
        Assert.Equal("POSTED", (await OkAsync(admin.PostAsync($"/api/documents/{dispatchId}/submit", null, Ct))).GetProperty("statusCode").GetString());

        // In transit: still in the sending store, nothing created at the destination.
        var inTransit = Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id));
        Assert.Equal((w.Core.Store.Id, HoldingPresences.InTransit), (inTransit.StoreId, inTransit.PresenceCode));
        Assert.DoesNotContain(await w.HoldingsAsync(w.Core.Helmet.Id), h => h.StoreId == w.CompanyStore.Id);

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(bravo.PostAsJsonAsync("/api/documents/dispatch-receipts", new { dispatchDocumentId = dispatchId, effectiveAt = w.Earlier }, Ct)));
        var receiptId = (await OkAsync(clerk.PostAsJsonAsync("/api/documents/dispatch-receipts", new { dispatchDocumentId = dispatchId, effectiveAt = w.Earlier }, Ct))).GetProperty("documentId").GetGuid();
        Assert.Equal("trx.dispatch.received", await CodeAsync(clerk.PostAsJsonAsync("/api/documents/dispatch-receipts", new { dispatchDocumentId = dispatchId, effectiveAt = w.Earlier }, Ct)));
        Assert.Equal("trx.document.lines_fixed", await CodeAsync(clerk.PutAsJsonAsync($"/api/documents/{receiptId}/lines", new[] { new { itemTypeId = w.Core.Helmet.Id, quantity = 3 } }, Ct)));
        Assert.Equal("trx.acknowledge.required", await CodeAsync(clerk.PostAsync($"/api/documents/{receiptId}/submit", null, Ct)));
        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(clerk.PostAsync($"/api/documents/{receiptId}/acknowledge", null, Ct)));
        Assert.Equal("POSTED", (await OkAsync(clerk.PostAsync($"/api/documents/{receiptId}/submit", null, Ct))).GetProperty("statusCode").GetString());

        var received = Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id));
        Assert.Equal((w.CompanyStore.Id, HoldingPresences.InStore, w.CompanyQuartermaster.Id, w.Core.Battalion.Id),
            (received.StoreId, received.PresenceCode, received.CustodianAppointmentId, received.OwnerUnitId));
        Assert.Equal(6 + 4, (await w.HoldingsAsync(w.Core.Helmet.Id)).Sum(h => h.Quantity)); // moved, never created
        var detail = await OkAsync(clerk.GetAsync($"/api/documents/{receiptId}", Ct));
        Assert.Equal(dispatchId, detail.GetProperty("dispatchDocumentId").GetGuid());
        Assert.Equal("coyclerk", detail.GetProperty("acknowledgedByName").GetString());
        var integrity = await w.Run<LedgerIntegrityService, IReadOnlyList<HoldingDifference>>(s => s.CheckAsync(Ct));
        Assert.Empty(integrity);
        await using (var context = w.Host.NewContext())
        {
            Assert.Equal(ChargeStatuses.OnCharge, (await context.SerializedItems.SingleAsync(s => s.Id == rifle, Ct)).ChargeStatusCode);
        }

        // Technical acceptance gate (fail-safe on): the received rifle cannot be issued; quantity-only helmets can.
        var guidance = await OkAsync(clerk.GetAsync($"/api/workflow/guidance?subjectType=trx_document&subjectId={receiptId}", Ct));
        Assert.Equal(("ACCEPT", true, "mnt.acceptance.pending"),
            (guidance.GetProperty("nextActionCode").GetString(), guidance.GetProperty("blocked").GetBoolean(), guidance.GetProperty("reasonCode").GetString()));
        var refused = await Assert.ThrowsAsync<Inventory.Application.Common.Errors.BusinessRuleException>(() => IssueAsync(w, w.Rifle(rifle)));
        Assert.Equal("mnt.acceptance.pending", refused.Code);

        // Reports from the same records: the receipt awaits acceptance; the register shows dispatch, receipt and who acknowledged it.
        var pendingReport = await ReportTextAsync(w, Inventory.Application.Modules.Reporting.ReportCodes.AcceptancePending);
        Assert.Contains((await w.DocumentAsync(receiptId)).DocumentNumber, pendingReport, StringComparison.Ordinal);
        var register = await ReportTextAsync(w, Inventory.Application.Modules.Reporting.ReportCodes.DispatchRegister);
        Assert.Contains((await w.DocumentAsync(dispatchId)).DocumentNumber, register, StringComparison.Ordinal);
        Assert.Contains((await w.DocumentAsync(receiptId)).DocumentNumber, register, StringComparison.Ordinal);
        Assert.Contains("coyclerk", register, StringComparison.Ordinal);

        // Quantity-only items: blocked while the policy is unresolved (fail-safe), allowed once an administrator decides.
        var quantity = await Assert.ThrowsAsync<Inventory.Application.Common.Errors.BusinessRuleException>(() => IssueAsync(w, w.Helmets(1)));
        Assert.Equal("mnt.acceptance.quantity_policy", quantity.Code);
        await SetSettingAsync(w, SettingKeys.TechnicalAcceptanceQuantityPolicy, QuantityAcceptancePolicies.NotApplicable);

        await IssueAsync(w, w.Helmets(1));

        var typeId = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionTypeAsync("ACCEPT", "Technical acceptance", null, Ct));
        await SetSettingAsync(w, SettingKeys.TechnicalAcceptanceInspectionType, "ACCEPT");
        await using (var context = w.Host.NewContext())
        {

            await context.SaveChangesAsync(Ct);
        }

        var inspectionId = await w.Run<MaintenanceService, Guid>(s => s.CreateInspectionAsync(new CreateInspection(typeId, w.Core.AlphaCompany.Id, w.Now, StoreId: w.CompanyStore.Id), Ct));
        await w.Run<MaintenanceService, Guid>(s => s.RecordInspectionItemAsync(inspectionId, rifle, null, InspectionResults.Satisfactory, [], null, Ct));
        Assert.Equal(InspectionStatuses.Approved, await w.Run<MaintenanceService, string>(s => s.SubmitInspectionAsync(inspectionId, Ct)));

        await IssueAsync(w, w.Rifle(rifle));
        Assert.Equal(w.Core.Rifleman.Id, Assert.Single(await w.HoldingsAsync(w.Core.Rifle.Id)).AssignedPersonId);
    }

    /// <summary>All text of the report rendered as Excel (cells are inline strings and numbers).</summary>
    private static async Task<string> ReportTextAsync(WorkflowWorld w, string code)
    {
        var generated = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportGenerated>(
            s => s.GenerateAsync(new Inventory.Application.Modules.Reporting.GenerateReport(code, w.Core.Battalion.Id, Inventory.Domain.Modules.Reporting.ReportFormats.Xlsx), Ct));
        var file = await w.Run<Inventory.Application.Modules.Reporting.ReportService, Inventory.Application.Modules.Reporting.ReportFile>(s => s.GetFileAsync(generated.ReportId, Ct));
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(file.Content), System.IO.Compression.ZipArchiveMode.Read);
        var text = new System.Text.StringBuilder();
        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith("xl/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open());
            text.Append(await reader.ReadToEndAsync(Ct));
        }

        return text.ToString();
    }

    private static async Task SetSettingAsync(WorkflowWorld w, string key, string value)
    {
        await using var context = w.Host.NewContext();
        var setting = await context.Settings.SingleOrDefaultAsync(s => s.SettingKey == key, Ct);
        if (setting is null)
        {
            context.Settings.Add(new Setting { SettingKey = key, SettingValue = value, ValueTypeCode = SettingValueTypes.String });
        }
        else
        {
            setting.SettingValue = value;
        }

        await context.SaveChangesAsync(Ct);
    }

    private static async Task IssueAsync(WorkflowWorld w, DocumentLineInput line)
    {
        var created = await w.Run<AssignmentService, AssignmentCreated>(s => s.IssueAsync(
            new IssueOnAssignment(w.Core.AlphaCompany.Id, w.CompanyStore.Id, w.Core.Rifleman.Id, null, w.Now, new DateOnly(2026, 1, 15), [line]), Ct));
        await w.Run<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.IssueDocumentId, Ct));
    }
}
