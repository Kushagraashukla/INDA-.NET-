using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Transactions;
using Inventory.IntegrationTests.Application;
using Inventory.IntegrationTests.Application.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Api;

/// <summary>
/// W1 (permanent issue, Tier B) end to end through the real API on a real SQLite file: HAV raises, the approved chain decides in order,
/// the Kote JCO reserves, the handover (voucher, Armourer, verification, acknowledgement, witness) issues the item and the QM accounts for it.
/// Every rule is enforced server-side: the tests call the API directly, as a client that ignores the screens would.
/// </summary>
public sealed class PermanentIssueWorkflowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly (string User, string Role, string Portal, bool Company)[] People =
    [
        ("hav", "SUBUNIT_HAVILDAR", PortalCodes.Company, true),
        ("coyjco", "COY_JCO", PortalCodes.Company, true),
        ("cdr", "COY_COMMANDER", PortalCodes.Company, true),
        ("kjco", "KOTE_JCO", PortalCodes.KoteOperations, false),
        ("qm", "QUARTERMASTER", PortalCodes.Quartermaster, false),
        ("sm", "BN_SUB_MAJOR", PortalCodes.BattalionCommand, false),
        ("twoic", "BN_2IC", PortalCodes.BattalionCommand, false),
        ("co", "BN_CO", PortalCodes.BattalionCommand, false),
        ("knco", "KOTE_NCO", PortalCodes.KoteOperations, false),
        ("armourer", "ARMOURER", PortalCodes.Armourer, false),
        ("adjt", "BN_ADJUTANT", PortalCodes.Adjutant, false),
        ("deputy", "DEPUTY_JCO", PortalCodes.KoteOperations, false),
    ];

    private static readonly Dictionary<string, string[]> Permissions = new(StringComparer.Ordinal)
    {
        ["hav"] = [PermissionCatalog.StockView, PermissionCatalog.DemandRaise, PermissionCatalog.HandoverWitness],
        ["coyjco"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView],
        ["cdr"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView],
        ["kjco"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DemandReserve, PermissionCatalog.HandoverVerify],
        ["qm"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.HandoverAccount, PermissionCatalog.DocumentCreate, PermissionCatalog.DocumentPost],
        ["sm"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DemandUrgent],
        ["twoic"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView],
        ["co"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView],
        ["knco"] = [PermissionCatalog.StockView, PermissionCatalog.DocumentCreate, PermissionCatalog.AssignmentManage, PermissionCatalog.HandoverPrepare, PermissionCatalog.HandoverAcknowledge],
        ["armourer"] = [PermissionCatalog.StockView, PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceCertify],
        ["deputy"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DemandReserve],
        ["adjt"] = [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.RosterManage],
    };

    private static readonly (string Role, string Action)[] Chain =
    [
        ("COY_JCO", StepActions.Verify), ("COY_COMMANDER", StepActions.Approve), ("KOTE_JCO", StepActions.Verify), ("QUARTERMASTER", StepActions.Verify),
        ("BN_SUB_MAJOR", StepActions.Prepare), ("BN_2IC", StepActions.Review), ("BN_CO", StepActions.Approve),
    ];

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

        public Guid SerialA { get; private set; }

        public Guid SerialB { get; private set; }

        public HttpClient this[string user] => _clients[user];

        public async Task ReSignInAsync(string user)
        {
            _clients[user].Dispose();
            _clients[user] = await SignInAsync(user);
        }

        public static async Task<Env> CreateAsync(bool withAuthorisation = true)
        {
            var world = await WorkflowWorld.CreateAsync();
            var factory = new InventoryApiFactory(world.Host.Database.FilePath, "Production", services => services.AddSingleton<IClock>(world.Host.Clock));
            var env = new Env(world, factory);
            await env.SeedAsync(withAuthorisation);
            foreach (var (user, _, _, _) in People)
            {
                env._clients[user] = await env.SignInAsync(user);
            }

            return env;
        }

        private async Task<HttpClient> SignInAsync(string username)
        {
            var client = Factory.CreateClient();
            using var response = await client.PostAsJsonAsync("/api/session", new { username, password = ServiceTestHost.AdminPassword }, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var token = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        private async Task SeedAsync(bool withAuthorisation)
        {
            var w = World;
            await using (var context = w.Host.NewContext())
            {
                var roleIds = new Dictionary<string, Guid>(StringComparer.Ordinal);
                foreach (var (user, role, portal, company) in People)
                {
                    var account = new User { Username = user, DisplayName = user, PasswordHash = w.Host.Hasher.Hash(ServiceTestHost.AdminPassword), MustChangePassword = false, CreatedAt = w.Now };
                    var roleEntity = new Role { RoleCode = role, Name = role, PortalCode = portal };
                    roleIds[role] = roleEntity.Id;
                    context.AddRange(account, roleEntity);
                    foreach (var permission in await context.Permissions.Where(p => Permissions[user].Contains(p.PermissionCode)).ToListAsync(Ct))
                    {
                        context.Add(new RolePermission { RoleId = roleEntity.Id, PermissionId = permission.Id });
                    }

                    context.Add(new UserRole
                    {
                        UserId = account.Id, RoleId = roleEntity.Id, ScopeUnitId = company ? w.Core.AlphaCompany.Id : w.Core.Battalion.Id, IncludeSubunits = true, ValidFrom = ServiceTestHost.GrantStart,
                    });
                }

                var rule = new ApprovalRule { ActionCode = ApprovalActions.PermanentIssue, ScopeUnitId = w.Core.Battalion.Id, RequiresApproval = true, EffectiveFrom = new DateOnly(2026, 1, 1) };
                context.Add(rule);
                var stepNo = 0;
                foreach (var (role, action) in Chain)
                {
                    context.Add(new ApprovalRuleStep { RuleId = rule.Id, StepNo = ++stepNo, RequiredRoleId = roleIds[role], StepActionCode = action });
                }

                context.Add(new Posting { PersonId = w.Core.Signaller.Id, UnitId = w.Core.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = new DateOnly(2026, 1, 1) });
                context.Add(new Posting { PersonId = w.Core.Rifleman.Id, UnitId = w.Core.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = new DateOnly(2026, 1, 1) });
                if (withAuthorisation)
                {
                    context.Add(new ItemAuthorization { UnitId = w.Core.Battalion.Id, ItemTypeId = w.Core.Rifle.Id, AuthorizedQuantity = 10, EffectiveFrom = new DateOnly(2026, 1, 1), AuthorityReference = "WE/2026" });
                }

                await context.SaveChangesAsync(Ct);
            }

            SerialA = await w.RegisterRifleAsync("R-100");
            SerialB = await w.RegisterRifleAsync("R-200");
            await w.ReceiveAsync(w.Rifle(SerialA), w.Rifle(SerialB));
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

    private static Task<HttpResponseMessage> Decide(Env e, string user, Guid requestId, string decision, string? remarks = null) =>
        e[user].PostAsJsonAsync($"/api/approvals/{requestId}/decision", new { decision, remarks }, Ct);

    private static async Task<(Guid DemandId, Guid RequestId)> RaiseAndSubmitAsync(Env e, Guid? personId = null, string basis = "Authorised scale WE/2026 para 4")
    {
        var created = await OkAsync(e["hav"].PostAsJsonAsync("/api/permanent-issues", new
        {
            unitId = e.World.Core.AlphaCompany.Id, personId = personId ?? e.World.Core.Rifleman.Id, itemTypeId = e.World.Core.Rifle.Id,
            purpose = "Permanent issue of personal weapon", entitlementBasis = basis,
        }, Ct));
        var demandId = created.GetProperty("demandId").GetGuid();
        var submitted = await OkAsync(e["hav"].PostAsync($"/api/permanent-issues/{demandId}/submit", null, Ct));
        return (demandId, submitted.GetProperty("approvalRequestId").GetGuid());
    }

    private static async Task<List<Holding>> HeldByRiflemanAsync(Env e)
    {
        await using var context = e.World.Host.NewContext();
        return await context.Holdings.AsNoTracking().Where(h => h.AssignedPersonId == e.World.Core.Rifleman.Id && h.Quantity > 0).ToListAsync(Ct);
    }

    private static async Task<string> StageAsync(Env e, Guid demandId) =>
        (await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct))).GetProperty("item").GetProperty("stageCode").GetString()!;

    /// <summary>Drives steps 2-8 with every role in order; the Kote JCO reserves in step 4. Returns the request id.</summary>
    private static async Task<Guid> ApproveThroughCoAsync(Env e, Guid demandId, Guid requestId, Guid serialId)
    {
        await OkAsync(Decide(e, "coyjco", requestId, "APPROVED", "Soldier and holdings verified"));
        await OkAsync(Decide(e, "cdr", requestId, "APPROVED"));
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = serialId }, Ct));
        await OkAsync(Decide(e, "qm", requestId, "APPROVED"));
        await OkAsync(Decide(e, "sm", requestId, "APPROVED"));
        await OkAsync(Decide(e, "twoic", requestId, "APPROVED"));
        await OkAsync(Decide(e, "co", requestId, "APPROVED"));
        return requestId;
    }

    [Fact]
    public async Task The_fourteen_steps_run_in_order_to_issue_accounting_and_return_with_no_stage_skipped_or_self_decided()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);

        var detail = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct));
        Assert.StartsWith("DEM-2026-", detail.GetProperty("item").GetProperty("demandNumber").GetString(), StringComparison.Ordinal);
        Assert.Equal("RAISED", await StageAsync(e, demandId));

        // The maker decides nothing, and no later role may jump the queue.
        Assert.NotEqual(HttpStatusCode.OK, await StatusAsync(Decide(e, "hav", requestId, "APPROVED")));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(Decide(e, "co", requestId, "APPROVED")));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(Decide(e, "cdr", requestId, "APPROVED")));

        await OkAsync(Decide(e, "coyjco", requestId, "APPROVED", "Soldier and holdings verified"));
        Assert.Equal("VERIFIED-COY", await StageAsync(e, demandId));
        await OkAsync(Decide(e, "cdr", requestId, "APPROVED"));
        Assert.Equal("COY-APPROVED", await StageAsync(e, demandId));

        // Step 4: only the Kote JCO may reserve; a serial can be reserved once.
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["knco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct)));
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct));
        Assert.Equal("RESERVED", await StageAsync(e, demandId));

        await OkAsync(Decide(e, "qm", requestId, "APPROVED"));
        Assert.Equal("QM-CLEARED", await StageAsync(e, demandId));
        await OkAsync(Decide(e, "sm", requestId, "APPROVED"));
        Assert.Equal("SM-VERIFIED", await StageAsync(e, demandId));
        await OkAsync(Decide(e, "twoic", requestId, "APPROVED"));
        Assert.Equal("2IC-REVIEWED", await StageAsync(e, demandId));

        // Printables follow the recorded steps: no Issue Order, voucher or charge sheet exists before its step.
        Assert.Equal("dmd.document.no_order", await CodeAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}/documents/issue-order", Ct)));
        Assert.Equal("dmd.document.no_voucher", await CodeAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}/documents/issue-voucher", Ct)));

        // The Issue Order is numbered only when the CO approves, and its validity is not invented.
        Assert.Equal(JsonValueKind.Null, (await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct))).GetProperty("order").GetProperty("orderNumber").ValueKind);
        await OkAsync(Decide(e, "co", requestId, "APPROVED"));
        detail = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct));
        Assert.Equal("CO-APPROVED", detail.GetProperty("item").GetProperty("stageCode").GetString());
        Assert.StartsWith("IO-2026-", detail.GetProperty("order").GetProperty("orderNumber").GetString(), StringComparison.Ordinal);
        Assert.Equal("ACTIVE", detail.GetProperty("order").GetProperty("statusCode").GetString());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("order").GetProperty("validUntil").ValueKind);
        Assert.False(detail.GetProperty("order").GetProperty("validityConfigured").GetBoolean());

        // Nothing is issued by approval alone.
        Assert.Empty(await HeldByRiflemanAsync(e));

        // Step 9: the voucher is the Kote NCO's, and the generic submit/cancel paths cannot move it.
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["cdr"].PostAsync($"/api/permanent-issues/{demandId}/voucher", null, Ct)));
        var handoverId = (await OkAsync(e["knco"].PostAsync($"/api/permanent-issues/{demandId}/voucher", null, Ct))).GetGuid();
        Assert.Equal("ISV-DRAFT", await StageAsync(e, demandId));
        detail = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct));
        var documentId = detail.GetProperty("handover").GetProperty("documentId").GetGuid();
        Assert.StartsWith("ISV-2026-", detail.GetProperty("handover").GetProperty("voucherNumber").GetString(), StringComparison.Ordinal);
        Assert.Equal("trx.w1.controlled", await CodeAsync(e["knco"].PostAsync($"/api/documents/{documentId}/submit", null, Ct)));
        Assert.Equal("trx.w1.controlled", await CodeAsync(e["knco"].PostAsJsonAsync($"/api/documents/{documentId}/cancel", new { reason = "x" }, Ct)));

        // Steps are strictly ordered: verification, acknowledgement and witness cannot run before the Armourer.
        Assert.Equal("dmd.handover.stage", await CodeAsync(e["kjco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/verify", new { }, Ct)));
        Assert.Equal("dmd.handover.stage", await CodeAsync(e["hav"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/witness", new { }, Ct)));

        // Step 10: the Armourer confirms; the preparer cannot confirm their own voucher.
        await OkAsync(e["armourer"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/serviceability", new { serviceable = true, remarks = "Bore clear, action tested" }, Ct));
        Assert.Equal("ARMOURER-CONFIRMED", await StageAsync(e, demandId));

        // Step 11: physical verification by someone other than the preparer and the Armourer.
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["knco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/verify", new { }, Ct)));
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/verify", new { remarks = "Item and serial match the voucher" }, Ct));
        Assert.Equal("VERIFIED", await StageAsync(e, demandId));

        // Step 12: the soldier acknowledges at the counter, the HAV witnesses; only then is the item issued.
        Assert.Equal("dmd.handover.stage", await CodeAsync(e["hav"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/witness", new { }, Ct)));
        await OkAsync(e["knco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/acknowledge", new { remarks = "Received at the counter" }, Ct));
        Assert.Equal("ACKNOWLEDGED", await StageAsync(e, demandId));
        Assert.Empty(await HeldByRiflemanAsync(e));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["knco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/witness", new { }, Ct)));
        await OkAsync(e["hav"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/witness", new { remarks = "Witnessed" }, Ct));
        Assert.Equal("ISSUED", await StageAsync(e, demandId));
        var held = await HeldByRiflemanAsync(e);
        Assert.Equal(e.SerialA, Assert.Single(held).SerializedItemId);

        // A second witness call cannot issue it again.
        Assert.Equal("dmd.handover.stage", await CodeAsync(e["hav"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/witness", new { }, Ct)));

        // Step 13: the QM account entry is recorded once; step 14: the item stays outstanding.
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["hav"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/account", new { }, Ct)));
        await OkAsync(e["qm"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/account", new { remarks = "Entered in the primary account" }, Ct));
        Assert.Equal("PENDING-RETURN", await StageAsync(e, demandId));
        Assert.Equal("dmd.handover.stage", await CodeAsync(e["qm"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/account", new { }, Ct)));

        // The full trail names who did what, in order, and an order cannot be reused.
        detail = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct));
        var handover = detail.GetProperty("handover");
        Assert.Equal(["knco", "armourer", "kjco", "knco", "hav", "qm"],
            new[]
            {
                handover.GetProperty("preparedByName").GetString(), handover.GetProperty("armourerName").GetString(), handover.GetProperty("verifiedByName").GetString(),
                handover.GetProperty("acknowledgementRecordedByName").GetString(), handover.GetProperty("witnessName").GetString(), handover.GetProperty("accountedByName").GetString(),
            });
        var decided = detail.GetProperty("stages").EnumerateArray().Select(s => s.GetProperty("decidedByName").GetString()).ToList();
        Assert.Equal(["coyjco", "cdr", "kjco", "qm", "sm", "twoic", "co"], decided);
        Assert.Contains(detail.GetProperty("events").EnumerateArray(), x => x.GetProperty("eventCode").GetString() == "DEMAND_CREATED");

        // The four printable documents carry the recorded facts; the voucher has its three copies.
        var number = detail.GetProperty("item").GetProperty("demandNumber").GetString()!;
        async Task<string> Doc(string kind)
        {
            using var response = await e["hav"].GetAsync($"/api/permanent-issues/{demandId}/documents/{kind}", Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.StartsWith("text/html", response.Content.Headers.ContentType!.MediaType, StringComparison.Ordinal);
            return await response.Content.ReadAsStringAsync(Ct);
        }

        Assert.Contains(number, await Doc("demand-form"), StringComparison.Ordinal);
        Assert.Contains(detail.GetProperty("order").GetProperty("orderNumber").GetString()!, await Doc("issue-order"), StringComparison.Ordinal);
        var voucher = await Doc("issue-voucher");
        Assert.Equal(3, voucher.Split("class=\"title\"").Length - 1);
        Assert.Contains("R-100", voucher, StringComparison.Ordinal);
        Assert.Contains("Soldier copy", voucher, StringComparison.Ordinal);
        Assert.Contains("R-100", await Doc("charge-sheet"), StringComparison.Ordinal);
        Assert.Equal("dmd.document.kind", await CodeAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}/documents/unknown", Ct)));
    }

    /// <summary>The (kind, action) pairs on this user's Home list for one demand.</summary>
    private static async Task<List<string>> HomeAsync(Env e, string user, Guid demandId)
    {
        var number = (await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct))).GetProperty("item").GetProperty("demandNumber").GetString();
        var tasks = await OkAsync(e[user].GetAsync("/api/workflow/tasks", Ct));
        return [.. tasks.EnumerateArray().Where(t => t.GetProperty("reference").GetString() == number)
            .Select(t => $"{t.GetProperty("kind").GetString()}/{t.GetProperty("actionCode").GetString()}")];
    }

    [Fact]
    public async Task Every_step_of_the_issue_shows_on_the_Home_list_of_the_role_that_acts_next_and_leaves_it_when_done()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);

        Assert.Contains("APPROVAL/DECIDE", await HomeAsync(e, "coyjco", demandId));
        await OkAsync(Decide(e, "coyjco", requestId, "APPROVED", "Soldier and holdings verified"));
        Assert.DoesNotContain(await HomeAsync(e, "coyjco", demandId), t => t.StartsWith("APPROVAL", StringComparison.Ordinal));
        await OkAsync(Decide(e, "cdr", requestId, "APPROVED"));

        // The Kote JCO is asked to reserve a serial, not to decide an approval that cannot be decided yet.
        var kjco = await HomeAsync(e, "kjco", demandId);
        Assert.Contains("ISSUE/RESERVE", kjco);
        Assert.DoesNotContain(kjco, t => t.StartsWith("APPROVAL", StringComparison.Ordinal));
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct));
        Assert.DoesNotContain("ISSUE/RESERVE", await HomeAsync(e, "kjco", demandId));

        await OkAsync(Decide(e, "qm", requestId, "APPROVED"));
        await OkAsync(Decide(e, "sm", requestId, "APPROVED"));
        await OkAsync(Decide(e, "twoic", requestId, "APPROVED"));
        await OkAsync(Decide(e, "co", requestId, "APPROVED"));

        // After the CO: the Kote NCO prepares the voucher and nobody else is asked to.
        Assert.Contains("ISSUE/PREPARE_VOUCHER", await HomeAsync(e, "knco", demandId));
        foreach (var other in new[] { "armourer", "kjco", "hav", "qm" })
        {
            Assert.DoesNotContain(await HomeAsync(e, other, demandId), t => t.StartsWith("ISSUE", StringComparison.Ordinal));
        }

        var handoverId = (await OkAsync(e["knco"].PostAsync($"/api/permanent-issues/{demandId}/voucher", null, Ct))).GetGuid();
        Assert.Contains("ISSUE/CONFIRM_SERVICEABILITY", await HomeAsync(e, "armourer", demandId));
        Assert.DoesNotContain(await HomeAsync(e, "knco", demandId), t => t.StartsWith("ISSUE", StringComparison.Ordinal));

        await OkAsync(e["armourer"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/serviceability", new { serviceable = true, remarks = "ok" }, Ct));
        Assert.Contains("ISSUE/VERIFY", await HomeAsync(e, "kjco", demandId));
        Assert.DoesNotContain(await HomeAsync(e, "armourer", demandId), t => t.StartsWith("ISSUE", StringComparison.Ordinal));

        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/verify", new { remarks = "match" }, Ct));
        Assert.Contains("ISSUE/ACKNOWLEDGE", await HomeAsync(e, "knco", demandId));

        await OkAsync(e["knco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/acknowledge", new { remarks = "received" }, Ct));
        Assert.Contains("ISSUE/WITNESS", await HomeAsync(e, "hav", demandId));
        Assert.DoesNotContain(await HomeAsync(e, "knco", demandId), t => t.StartsWith("ISSUE", StringComparison.Ordinal));

        await OkAsync(e["hav"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/witness", new { remarks = "seen" }, Ct));
        Assert.Contains("ISSUE/ACCOUNT", await HomeAsync(e, "qm", demandId));
        Assert.DoesNotContain(await HomeAsync(e, "hav", demandId), t => t.StartsWith("ISSUE", StringComparison.Ordinal));

        await OkAsync(e["qm"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/account", new { remarks = "entered" }, Ct));
        foreach (var user in new[] { "hav", "coyjco", "cdr", "kjco", "knco", "armourer", "qm", "sm", "twoic", "co" })
        {
            Assert.Empty(await HomeAsync(e, user, demandId));   // pending return is the soldier's, nobody has work left on the issue
        }
    }

    [Fact]
    public async Task A_rejection_returns_the_demand_to_the_HAV_with_the_reason_and_frees_the_reserved_serial()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        await OkAsync(Decide(e, "coyjco", requestId, "APPROVED"));
        await OkAsync(Decide(e, "cdr", requestId, "APPROVED"));
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct));

        // A reason is mandatory, and the serial cannot be reserved twice while the reservation is live.
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(Decide(e, "qm", requestId, "REJECTED")));
        var (second, _) = await RaiseAndSubmitAsync(e, e.World.Core.Signaller.Id);
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{second}/reserve", new { serializedItemId = e.SerialA }, Ct)));

        await OkAsync(Decide(e, "qm", requestId, "REJECTED", "Not entitled to a second weapon"));
        var detail = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct));
        Assert.Equal("RETURNED-TO-HAV", detail.GetProperty("item").GetProperty("stageCode").GetString());
        Assert.Contains("Not entitled to a second weapon", detail.GetProperty("item").GetProperty("lastReason").GetString(), StringComparison.Ordinal);
        Assert.Equal("RELEASED", detail.GetProperty("reservation").GetProperty("stateCode").GetString());

        // The released serial is reservable again, and the decided request cannot be decided twice.
        var free = await OkAsync(e["kjco"].GetAsync($"/api/permanent-issues/{demandId}/reservable-serials", Ct));
        Assert.Contains(free.EnumerateArray(), s => s.GetProperty("serialNumber").GetString() == "R-100");
        Assert.NotEqual(HttpStatusCode.OK, await StatusAsync(Decide(e, "sm", requestId, "APPROVED")));
    }

    [Fact]
    public async Task Entitlement_not_within_scale_needs_a_QM_remark()
    {
        await using var e = await Env.CreateAsync(withAuthorisation: false);
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        await OkAsync(Decide(e, "coyjco", requestId, "APPROVED"));
        await OkAsync(Decide(e, "cdr", requestId, "APPROVED"));
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct));
        Assert.Equal("NO_AUTHORISATION", (await OkAsync(e["qm"].GetAsync($"/api/permanent-issues/{demandId}", Ct))).GetProperty("entitlement").GetProperty("statusCode").GetString());
        Assert.NotEqual(HttpStatusCode.OK, await StatusAsync(Decide(e, "qm", requestId, "APPROVED")));
        await OkAsync(Decide(e, "qm", requestId, "APPROVED", "No scale on record; CO to decide"));
        Assert.Equal("QM-CLEARED", await StageAsync(e, demandId));
    }

    [Fact]
    public async Task A_soldier_who_already_holds_the_item_is_flagged_and_the_Company_Commander_must_give_a_remark()
    {
        await using var e = await Env.CreateAsync();
        await e.World.IssueToRiflemanAsync(e.World.Rifle(e.SerialB));
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        var detail = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct));
        Assert.True(detail.GetProperty("item").GetProperty("identicalItemHeld").GetBoolean());
        await OkAsync(Decide(e, "coyjco", requestId, "APPROVED"));
        Assert.NotEqual(HttpStatusCode.OK, await StatusAsync(Decide(e, "cdr", requestId, "APPROVED")));
        await OkAsync(Decide(e, "cdr", requestId, "APPROVED", "Second weapon needed for the range-duty role"));
        Assert.Equal("COY-APPROVED", await StageAsync(e, demandId));
    }

    [Fact]
    public async Task A_return_of_the_issued_item_closes_the_permanent_issue_and_until_then_it_stays_outstanding()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        await ApproveThroughCoAsync(e, demandId, requestId, e.SerialA);
        var handoverId = (await OkAsync(e["knco"].PostAsync($"/api/permanent-issues/{demandId}/voucher", null, Ct))).GetGuid();
        await OkAsync(e["armourer"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/serviceability", new { serviceable = true }, Ct));
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/verify", new { }, Ct));
        await OkAsync(e["knco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/acknowledge", new { }, Ct));
        await OkAsync(e["hav"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/witness", new { }, Ct));
        await OkAsync(e["qm"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/account", new { }, Ct));
        Assert.Equal("PENDING-RETURN", await StageAsync(e, demandId));

        Guid assignmentId;
        Guid issueLineId;
        await using (var context = e.World.Host.NewContext())
        {
            var handover = await context.IssueHandovers.SingleAsync(h => h.Id == handoverId, Ct);
            assignmentId = handover.AssignmentId;
            issueLineId = await context.DocumentLines.Where(l => l.DocumentId == handover.DocumentId).Select(l => l.Id).SingleAsync(Ct);
        }

        var created = await e.World.Host.RunAsync<Inventory.Application.Modules.Assignments.AssignmentService, DocumentCreated>(
            s => s.CreateReturnAsync(assignmentId, e.World.Now, [new Inventory.Application.Modules.Assignments.ReturnLineInput(issueLineId, 1)], Ct));
        await e.World.Host.RunAsync<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));
        Assert.Equal("CLOSED", await StageAsync(e, demandId));
        Assert.Empty(await HeldByRiflemanAsync(e));
    }

    [Fact]
    public async Task Accounting_an_item_that_was_already_returned_does_not_reopen_the_closed_permanent_issue()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        await ApproveThroughCoAsync(e, demandId, requestId, e.SerialA);
        var handoverId = (await OkAsync(e["knco"].PostAsync($"/api/permanent-issues/{demandId}/voucher", null, Ct))).GetGuid();
        await OkAsync(e["armourer"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/serviceability", new { serviceable = true }, Ct));
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/verify", new { }, Ct));
        await OkAsync(e["knco"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/acknowledge", new { }, Ct));
        await OkAsync(e["hav"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/witness", new { }, Ct));
        Assert.Equal("ISSUED", await StageAsync(e, demandId));

        // The item comes back before the Quartermaster has entered it in the account.
        Guid assignmentId;
        Guid issueLineId;
        await using (var context = e.World.Host.NewContext())
        {
            var handover = await context.IssueHandovers.SingleAsync(h => h.Id == handoverId, Ct);
            assignmentId = handover.AssignmentId;
            issueLineId = await context.DocumentLines.Where(l => l.DocumentId == handover.DocumentId).Select(l => l.Id).SingleAsync(Ct);
        }

        var created = await e.World.Host.RunAsync<Inventory.Application.Modules.Assignments.AssignmentService, DocumentCreated>(
            s => s.CreateReturnAsync(assignmentId, e.World.Now, [new Inventory.Application.Modules.Assignments.ReturnLineInput(issueLineId, 1)], Ct));
        await e.World.Host.RunAsync<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));
        Assert.Equal("CLOSED", await StageAsync(e, demandId));

        await OkAsync(e["qm"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/account", new { }, Ct));
        Assert.Equal("CLOSED", await StageAsync(e, demandId));
    }

    [Fact]
    public async Task The_Kote_JCO_cannot_reserve_a_serial_that_is_unserviceable_or_before_the_Company_Commander_approves()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        Assert.NotEqual(HttpStatusCode.OK, await StatusAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct)));
        await OkAsync(Decide(e, "coyjco", requestId, "APPROVED"));
        await OkAsync(Decide(e, "cdr", requestId, "APPROVED"));

        await using (var context = e.World.Host.NewContext())
        {
            var item = await context.SerializedItems.SingleAsync(s => s.Id == e.SerialA, Ct);
            context.Entry(item).Property(nameof(SerializedItem.ServiceabilityCode)).CurrentValue = Serviceabilities.Unserviceable;
            await context.SaveChangesAsync(Ct);
        }

        Assert.NotEqual(HttpStatusCode.OK, await StatusAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct)));
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialB }, Ct));
        var open = await OkAsync(e["kjco"].GetAsync($"/api/permanent-issues/{demandId}/reservable-serials", Ct));
        Assert.DoesNotContain(open.EnumerateArray(), s => s.GetProperty("serialNumber").GetString() == "R-200");
    }

    [Fact]
    public async Task A_faulty_serial_at_the_Armourer_releases_the_reservation_opens_a_defect_and_allows_another_serial()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        await ApproveThroughCoAsync(e, demandId, requestId, e.SerialA);
        var handoverId = (await OkAsync(e["knco"].PostAsync($"/api/permanent-issues/{demandId}/voucher", null, Ct))).GetGuid();

        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(e["armourer"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/serviceability", new { serviceable = false }, Ct)));
        await OkAsync(e["armourer"].PostAsJsonAsync($"/api/issue-handovers/{handoverId}/serviceability", new { serviceable = false, defectDescription = "Cracked firing pin" }, Ct));

        var detail = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct));
        Assert.Equal("CO-APPROVED", detail.GetProperty("item").GetProperty("stageCode").GetString());
        Assert.Equal("RELEASED", detail.GetProperty("reservation").GetProperty("stateCode").GetString());
        Assert.Equal("CANCELLED", detail.GetProperty("handover").GetProperty("statusCode").GetString());
        await using (var context = e.World.Host.NewContext())
        {
            Assert.Equal(1, await context.Defects.CountAsync(d => d.SerializedItemId == e.SerialA, Ct));
        }

        // The order is still valid: another serial is reserved by the Kote JCO and a new voucher is prepared.
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialB }, Ct));
        var second = (await OkAsync(e["knco"].PostAsync($"/api/permanent-issues/{demandId}/voucher", null, Ct))).GetGuid();
        Assert.NotEqual(handoverId, second);
    }

    [Fact]
    public async Task An_order_that_passes_its_validity_expires_and_releases_the_reservation_but_no_validity_is_assumed_when_unset()
    {
        await using var e = await Env.CreateAsync();
        await using (var context = e.World.Host.NewContext())
        {
            var setting = await context.Settings.SingleOrDefaultAsync(s => s.SettingKey == SettingKeys.IssueOrderValidityDays, Ct);
            if (setting is null)
            {
                context.Settings.Add(new Setting { SettingKey = SettingKeys.IssueOrderValidityDays, SettingValue = "3", ValueTypeCode = SettingValueTypes.String });
            }
            else
            {
                setting.SettingValue = "3";
            }

            await context.SaveChangesAsync(Ct);
        }

        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        await ApproveThroughCoAsync(e, demandId, requestId, e.SerialA);
        var detail = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct));
        Assert.True(detail.GetProperty("order").GetProperty("validityConfigured").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, detail.GetProperty("order").GetProperty("validUntil").ValueKind);

        e.World.Host.Clock.UtcNow = e.World.Host.Clock.UtcNow.AddDays(4);
        await e.ReSignInAsync("hav");
        await e.ReSignInAsync("knco");
        detail = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct));
        Assert.Equal("EXPIRED", detail.GetProperty("item").GetProperty("stageCode").GetString());
        Assert.Equal("RELEASED", detail.GetProperty("reservation").GetProperty("stateCode").GetString());
        Assert.Equal("EXPIRED", detail.GetProperty("order").GetProperty("statusCode").GetString());
        Assert.Equal("dmd.handover.stage", await CodeAsync(e["knco"].PostAsync($"/api/permanent-issues/{demandId}/voucher", null, Ct)));
    }

    /// <summary>The HAV tracking list (the grid's source), not the detail view.</summary>
    private static async Task<JsonElement> ListItemAsync(Env e, Guid demandId)
    {
        var list = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues?unitId={e.World.Core.AlphaCompany.Id}&take=50", Ct));
        return list.EnumerateArray().Single(i => i.GetProperty("demandId").GetGuid() == demandId);
    }

    [Fact]
    public async Task A_return_reason_is_shown_to_the_HAV_only_while_the_demand_is_returned_and_not_after_it_is_sent_again()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        await OkAsync(Decide(e, "coyjco", requestId, "REJECTED", "Entitlement basis unclear"));

        var returned = await ListItemAsync(e, demandId);
        Assert.Equal("RETURNED-TO-HAV", returned.GetProperty("stageCode").GetString());
        Assert.Contains("Entitlement basis unclear", returned.GetProperty("lastReason").GetString(), StringComparison.Ordinal);

        await OkAsync(e["hav"].PostAsync($"/api/permanent-issues/{demandId}/submit", null, Ct));
        var resent = await ListItemAsync(e, demandId);
        Assert.Equal("RAISED", resent.GetProperty("stageCode").GetString());
        Assert.Equal(JsonValueKind.Null, resent.GetProperty("lastReason").ValueKind);
    }

    [Fact]
    public async Task An_expired_order_shows_its_expiry_reason_and_not_an_earlier_return_reason()
    {
        await using var e = await Env.CreateAsync();
        await using (var context = e.World.Host.NewContext())
        {
            var setting = await context.Settings.SingleOrDefaultAsync(s => s.SettingKey == SettingKeys.IssueOrderValidityDays, Ct);
            if (setting is null)
            {
                context.Settings.Add(new Setting { SettingKey = SettingKeys.IssueOrderValidityDays, SettingValue = "3", ValueTypeCode = SettingValueTypes.String });
            }
            else
            {
                setting.SettingValue = "3";
            }

            await context.SaveChangesAsync(Ct);
        }

        var (demandId, firstRequest) = await RaiseAndSubmitAsync(e);
        await OkAsync(Decide(e, "coyjco", firstRequest, "REJECTED", "Entitlement basis unclear"));
        var resent = await OkAsync(e["hav"].PostAsync($"/api/permanent-issues/{demandId}/submit", null, Ct));
        await ApproveThroughCoAsync(e, demandId, resent.GetProperty("approvalRequestId").GetGuid(), e.SerialA);

        e.World.Host.Clock.UtcNow = e.World.Host.Clock.UtcNow.AddDays(4);
        await e.ReSignInAsync("hav");
        var expired = await ListItemAsync(e, demandId);
        Assert.Equal("EXPIRED", expired.GetProperty("stageCode").GetString());
        var reason = expired.GetProperty("lastReason").GetString();
        Assert.Contains("passed its validity", reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Entitlement basis unclear", reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Urgent_marking_is_the_Subedar_Majors_alone_and_alerts_the_2IC_and_the_CO()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        await OkAsync(Decide(e, "coyjco", requestId, "APPROVED"));
        await OkAsync(Decide(e, "cdr", requestId, "APPROVED"));
        await OkAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct));
        await OkAsync(Decide(e, "qm", requestId, "APPROVED"));

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["hav"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/urgent", new { remarks = "x" }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["co"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/urgent", new { remarks = "x" }, Ct)));
        await OkAsync(e["sm"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/urgent", new { remarks = "Move before departure" }, Ct));
        Assert.True((await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct))).GetProperty("item").GetProperty("isUrgent").GetBoolean());

        await using var context = e.World.Host.NewContext();
        var issueId = await context.PermanentIssues.Where(i => i.DemandId == demandId).Select(i => i.Id).SingleAsync(Ct);
        var recipients = await (from r in context.NotificationRecipients
                                join n in context.Notifications on r.NotificationId equals n.Id
                                join u in context.Users on r.UserId equals u.Id
                                where n.DedupeKey == $"W1-URGENT:{issueId}"
                                select u.Username).ToListAsync(Ct);
        Assert.Equal(["co", "twoic"], recipients.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_step_with_no_available_holder_is_flagged_and_only_a_named_delegate_with_the_permission_can_decide_it()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, requestId) = await RaiseAndSubmitAsync(e);
        await OkAsync(Decide(e, "coyjco", requestId, "APPROVED"));
        await OkAsync(Decide(e, "cdr", requestId, "APPROVED"));
        Guid kjcoId;
        Guid deputyId;
        Guid havId;
        await using (var context = e.World.Host.NewContext())
        {
            kjcoId = await context.Users.Where(u => u.Username == "kjco").Select(u => u.Id).SingleAsync(Ct);
            deputyId = await context.Users.Where(u => u.Username == "deputy").Select(u => u.Id).SingleAsync(Ct);
            havId = await context.Users.Where(u => u.Username == "hav").Select(u => u.Id).SingleAsync(Ct);
        }

        // The deputy is not a holder of the Kote JCO role, so cannot reserve; a roster needs the roster permission.
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["deputy"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["hav"].PostAsJsonAsync("/api/delegations", new
        {
            absentUserId = kjcoId, delegateUserId = deputyId, scopeUnitId = e.World.Core.Battalion.Id, fromDate = "2026-01-01", toDate = "2026-12-31",
        }, Ct)));

        // On leave and nobody named: the request stays pending and is flagged.
        var noDelegate = await OkAsync(e["adjt"].PostAsJsonAsync("/api/delegations", new
        {
            absentUserId = kjcoId, delegateUserId = (Guid?)null, scopeUnitId = e.World.Core.Battalion.Id, fromDate = "2026-01-01", toDate = "2026-12-31", remarks = "On leave",
        }, Ct));
        var desk = await OkAsync(e["adjt"].GetAsync($"/api/portals/issue-desk?unitId={e.World.Core.Battalion.Id}", Ct));
        var dbg = (await OkAsync(e["adjt"].GetAsync($"/api/permanent-issues?unitId={e.World.Core.Battalion.Id}", Ct))).ToString();
        Assert.True(desk.GetProperty("noDelegateFlagged").EnumerateArray().Any(x => x.GetProperty("demandId").GetGuid() == demandId), dbg);
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["kjco"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct)));

        // A delegate who lacks the permission is refused; a delegate who holds it decides the step.
        await OkAsync(e["adjt"].PostAsync($"/api/delegations/{noDelegate.GetGuid()}/cancel", null, Ct));
        Assert.NotEqual(HttpStatusCode.OK, await StatusAsync(e["adjt"].PostAsJsonAsync("/api/delegations", new
        {
            absentUserId = kjcoId, delegateUserId = havId, scopeUnitId = e.World.Core.Battalion.Id, fromDate = "2026-01-01", toDate = "2026-12-31",
        }, Ct)));
        await OkAsync(e["adjt"].PostAsJsonAsync("/api/delegations", new
        {
            absentUserId = kjcoId, delegateUserId = deputyId, scopeUnitId = e.World.Core.Battalion.Id, fromDate = "2026-01-01", toDate = "2026-12-31", remarks = "Deputy covers",
        }, Ct));
        await OkAsync(e["deputy"].PostAsJsonAsync($"/api/permanent-issues/{demandId}/reserve", new { serializedItemId = e.SerialA }, Ct));
        Assert.Equal("RESERVED", await StageAsync(e, demandId));
        var detail = await OkAsync(e["hav"].GetAsync($"/api/permanent-issues/{demandId}", Ct));
        Assert.Equal("deputy", detail.GetProperty("stages").EnumerateArray().First(x => x.GetProperty("requiredRoleCode").GetString() == "KOTE_JCO").GetProperty("decidedByName").GetString());
    }

    [Fact]
    public async Task The_ammunition_portal_is_closed_to_the_HAV_and_an_unrelated_role_cannot_raise_a_permanent_demand()
    {
        await using var e = await Env.CreateAsync();
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["hav"].GetAsync($"/api/portals/ammunition?unitId={e.World.Core.Battalion.Id}", Ct)));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(e["hav"].GetAsync($"/api/portals/hav?unitId={e.World.Core.AlphaCompany.Id}", Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["armourer"].PostAsJsonAsync("/api/permanent-issues", new
        {
            unitId = e.World.Core.AlphaCompany.Id, personId = e.World.Core.Rifleman.Id, itemTypeId = e.World.Core.Rifle.Id, purpose = "x", entitlementBasis = "y",
        }, Ct)));
    }

    [Fact]
    public async Task A_permanent_demand_cannot_be_moved_by_the_generic_demand_endpoints()
    {
        await using var e = await Env.CreateAsync();
        var (demandId, _) = await RaiseAndSubmitAsync(e);
        Assert.Equal("dmd.permanent.controlled", await CodeAsync(e["hav"].PostAsJsonAsync($"/api/demands/{demandId}/cancel", new { reason = "x" }, Ct)));
        Assert.Equal("dmd.permanent.controlled", await CodeAsync(e["hav"].PostAsync($"/api/demands/{demandId}/submit", null, Ct)));
    }

    [Fact]
    public async Task The_roster_candidate_list_is_for_roster_managers_only_and_lists_holders_of_the_approval_permission()
    {
        await using var e = await Env.CreateAsync();
        var url = $"/api/delegations/candidates?unitId={e.World.Core.Battalion.Id}";
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(e["hav"].GetAsync(url, Ct)));
        var json = await e["adjt"].GetStringAsync(url, Ct);
        using var doc = JsonDocument.Parse(json);
        var names = doc.RootElement.EnumerateArray().Select(x => x.GetProperty("username").GetString()).ToList();
        Assert.Contains("kjco", names);
        Assert.Contains("deputy", names);
        Assert.DoesNotContain("hav", names);
    }
}
