using Inventory.Application.Modules.Identity;
using Inventory.Domain.Modules.Audit;
using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Audit trail (T57), security events (T58), no-delete policy and sessions.</summary>
public sealed class AuditSecurityTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_business_change_of_a_use_case_is_audited_under_one_correlation_id_but_the_ledger_is_not()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var docId = await w.ReceiveAsync(w.Helmets(5));
        var key = docId.ToString().ToUpperInvariant();

        await using var context = w.Host.NewContext();
        var documentRows = await context.AuditEntries.Where(e => e.TableName == "trx_document" && e.RecordId == key).OrderBy(e => e.EntryId).ToListAsync(Ct);
        Assert.Equal([AuditActions.Insert, AuditActions.Update], documentRows.Select(e => e.ActionCode).Distinct());
        Assert.All(documentRows, e => Assert.Equal(("admin", w.AdminUserId), (e.ActorUsername, e.ActorUserId!.Value)));
        Assert.Contains(documentRows, e => e.ChangesJson.Contains("\"status_code\":[\"DRAFT\",\"POSTED\"]", StringComparison.Ordinal));

        // Creating the draft inserted the header, its line and the number series in one use case.
        var create = documentRows.First();
        var createdTables = await context.AuditEntries.Where(e => e.CorrelationId == create.CorrelationId).Select(e => e.TableName).Distinct().ToListAsync(Ct);
        Assert.Equal(["trx_document", "trx_document_line", "trx_document_series"], createdTables.Order());
        Assert.NotEqual(create.CorrelationId, documentRows.Last().CorrelationId);
        Assert.False(await context.AuditEntries.AnyAsync(e => e.TableName == "trx_ledger_entry" || e.TableName == "inv_holding", Ct));
    }

    [Fact]
    public async Task Password_changes_are_audited_without_the_hash_and_raise_a_security_event()
    {
        using var w = await WorkflowWorld.CreateAsync();

        await w.Run<AuthenticationService>(s => s.ChangePasswordAsync(w.AdminUserId, ServiceTestHost.AdminPassword, "Changed-Pass-2026!", Ct));

        await using var context = w.Host.NewContext();
        var change = await context.AuditEntries.Where(e => e.TableName == "idn_user" && e.ActionCode == AuditActions.Update).OrderBy(e => e.EntryId).LastAsync(Ct);
        Assert.Contains("\"password_hash\":[\"***\",\"***\"]", change.ChangesJson, StringComparison.Ordinal);
        var hash = await context.Users.Where(u => u.Id == w.AdminUserId).Select(u => u.PasswordHash).SingleAsync(Ct);
        Assert.False(await context.AuditEntries.AnyAsync(e => e.ChangesJson.Contains(hash!), Ct));
        Assert.True(await context.SecurityEvents.AnyAsync(e => e.EventTypeCode == SecurityEventTypes.PasswordChanged && e.UserId == w.AdminUserId, Ct));
    }

    [Fact]
    public async Task Logins_failures_and_lockout_are_recorded_as_security_events()
    {
        using var w = await WorkflowWorld.CreateAsync();
        Task<LoginResult> Login(string password) => w.Run<AuthenticationService, LoginResult>(s => s.LoginAsync("checker", password, Ct));

        Assert.Equal(LoginOutcome.Succeeded, (await Login(ServiceTestHost.AdminPassword)).Outcome);
        for (var i = 0; i < 10 && (await Login("Wrong-Pass-1")).Outcome != LoginOutcome.LockedOut; i++)
        {
        }

        await using var context = w.Host.NewContext();
        var events = await context.SecurityEvents.Where(e => e.Username == "checker").Select(e => e.EventTypeCode).ToListAsync(Ct);
        Assert.Contains(SecurityEventTypes.LoginSuccess, events);
        Assert.Contains(SecurityEventTypes.LoginFailure, events);
        Assert.Contains(SecurityEventTypes.Lockout, events);
        Assert.Equal(LoginOutcome.LockedOut, (await Login(ServiceTestHost.AdminPassword)).Outcome);
    }

    [Fact]
    public async Task Sessions_resolve_the_user_until_idle_timeout_or_sign_out()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var started = await w.Run<SessionService, SessionStart>(s => s.StartAsync("checker", ServiceTestHost.AdminPassword, Ct));
        Assert.NotNull(started.Token);
        Assert.Null((await w.Run<SessionService, SessionStart>(s => s.StartAsync("checker", "Wrong-Pass-1", Ct))).Token);

        Assert.Equal(w.CheckerUserId, await Resolve(w, started.Token));
        w.Host.Clock.UtcNow = w.Host.Clock.UtcNow.AddMinutes(29);
        Assert.Equal(w.CheckerUserId, await Resolve(w, started.Token));   // activity refreshes the idle timer
        w.Host.Clock.UtcNow = w.Host.Clock.UtcNow.AddMinutes(31);
        Assert.Null(await Resolve(w, started.Token));
        Assert.Null(await Resolve(w, "not-a-token"));

        var again = await w.Run<SessionService, SessionStart>(s => s.StartAsync("checker", ServiceTestHost.AdminPassword, Ct));
        await w.Run<SessionService>(s => s.EndAsync(again.Token, Ct));
        Assert.Null(await Resolve(w, again.Token));
        await using var context = w.Host.NewContext();
        Assert.True(await context.SecurityEvents.AnyAsync(e => e.EventTypeCode == SecurityEventTypes.Logout && e.UserId == w.CheckerUserId, Ct));
    }

    [Fact]
    public async Task Audit_and_security_records_are_append_only_and_master_records_cannot_be_deleted()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(1));
        await w.Run<AuthenticationService, LoginResult>(s => s.LoginAsync("checker", ServiceTestHost.AdminPassword, Ct));
        var db = w.Host.Database;

        foreach (var sql in new[] { "UPDATE aud_entry SET reason = 'x';", "DELETE FROM aud_entry;", "UPDATE aud_security_event SET username = 'x';", "DELETE FROM aud_security_event;" })
        {
            SqliteConstraint.AssertTrigger(await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync(sql, Ct)), SchemaSql.Messages.AppendOnly);
        }

        foreach (var table in new[] { "org_unit", "org_store", "per_person", "inv_item_type", "idn_user", "apr_rule", "trx_accounting_period" })
        {
            SqliteConstraint.AssertTrigger(await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync($"DELETE FROM {table};", Ct)), SchemaSql.Messages.NoDelete);
        }

        await using var context = w.Host.NewContext();
        Assert.Equal(3, await context.Units.CountAsync(Ct));
    }

    private static Task<Guid?> Resolve(WorkflowWorld w, string? token) => w.Run<SessionService, Guid?>(s => s.ResolveAsync(token, Ct));
}
