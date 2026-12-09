using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Identity;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Accounts, password security, sign-in with lockout, roles and scoped grants.</summary>
public sealed class IdentityServiceTests
{
    private const string Initial = "Initial-Pass-1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<Guid> CreateUserAsync(ServiceTestHost host, string username = "clerk", Guid? personId = null) =>
        host.RunAsync<UserAccountService, Guid>(s => s.CreateUserAsync(new CreateUser(username, "Clerk", Initial, personId), Ct));

    private static Task<LoginResult> LoginAsync(ServiceTestHost host, string username, string password) =>
        host.RunAsync<AuthenticationService, LoginResult>(s => s.LoginAsync(username, password, Ct));

    [Fact]
    public async Task New_user_gets_a_salted_hash_never_the_plaintext_and_must_change_the_password()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var first = await CreateUserAsync(host, "clerk1");
        var second = await CreateUserAsync(host, "clerk2");

        await using var read = host.NewContext();
        var users = await read.Users.Where(u => u.Id == first || u.Id == second).ToListAsync(Ct);
        Assert.All(users, u =>
        {
            Assert.DoesNotContain(Initial, u.PasswordHash!, StringComparison.Ordinal);
            Assert.StartsWith("PBKDF2-SHA512$", u.PasswordHash, StringComparison.Ordinal);
            Assert.Equal(PasswordCheck.Success, host.Hasher.Verify(u.PasswordHash!, Initial));
            Assert.True(u.MustChangePassword);
            Assert.Equal(host.Clock.UtcNow, u.CreatedAt);
        });
        Assert.NotEqual(users[0].PasswordHash, users[1].PasswordHash);
    }

    [Fact]
    public async Task Account_creation_validates_username_password_and_person_link()
    {
        using var host = await ServiceTestHost.CreateAsync();
        await CreateUserAsync(host, "clerk", host.World.Rifleman.Id);

        async Task<string> CodeOf(CreateUser command) =>
            (await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<UserAccountService, Guid>(s => s.CreateUserAsync(command, Ct)))).Code;

        Assert.Equal("idn.user.duplicate_username", await CodeOf(new CreateUser("CLERK", "X", Initial, null)));
        Assert.Equal("idn.user.reserved", await CodeOf(new CreateUser("System", "X", Initial, null)));
        Assert.Equal("idn.password.length", await CodeOf(new CreateUser("short", "X", "abc", null)));
        Assert.Equal("idn.user.person_linked", await CodeOf(new CreateUser("other", "X", Initial, host.World.Rifleman.Id)));
    }

    [Fact]
    public async Task Sign_in_succeeds_case_insensitively_and_records_the_time()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var id = await CreateUserAsync(host);

        var result = await LoginAsync(host, "CLERK", Initial);

        Assert.Equal(LoginOutcome.Succeeded, result.Outcome);
        Assert.Equal(id, result.UserId);
        Assert.True(result.MustChangePassword);
        await using var read = host.NewContext();
        Assert.Equal(host.Clock.UtcNow, (await read.Users.SingleAsync(u => u.Id == id, Ct)).LastLoginAt);
    }

    [Fact]
    public async Task Unknown_user_wrong_password_and_the_system_actor_are_indistinguishable()
    {
        using var host = await ServiceTestHost.CreateAsync();
        await CreateUserAsync(host);
        await using (var context = host.NewContext())
        {
            context.Users.Add(new User { Username = User.SystemUsername, DisplayName = "System", IsSystem = true, StatusCode = UserStatuses.Disabled, CreatedAt = host.Clock.UtcNow });
            await context.SaveChangesAsync(Ct);
        }

        Assert.Equal(LoginOutcome.InvalidCredentials, (await LoginAsync(host, "nobody", Initial)).Outcome);
        Assert.Equal(LoginOutcome.InvalidCredentials, (await LoginAsync(host, "clerk", "Wrong-Pass-1")).Outcome);
        Assert.Equal(LoginOutcome.InvalidCredentials, (await LoginAsync(host, "system", Initial)).Outcome);
        Assert.Equal(LoginOutcome.InvalidCredentials, (await LoginAsync(host, "clerk", string.Empty)).Outcome);
    }

    [Fact]
    public async Task Repeated_failures_lock_the_account_until_the_lockout_ends()
    {
        using var host = await ServiceTestHost.CreateAsync();
        await host.SetSettingAsync(SettingKeys.LockoutThreshold, "3");
        await host.SetSettingAsync(SettingKeys.LockoutMinutes, "10");
        await CreateUserAsync(host);

        Assert.Equal(LoginOutcome.InvalidCredentials, (await LoginAsync(host, "clerk", "Wrong-1")).Outcome);
        Assert.Equal(LoginOutcome.InvalidCredentials, (await LoginAsync(host, "clerk", "Wrong-2")).Outcome);
        var locked = await LoginAsync(host, "clerk", "Wrong-3");
        Assert.Equal(LoginOutcome.LockedOut, locked.Outcome);
        Assert.Equal(host.Clock.UtcNow.AddMinutes(10), locked.LockedUntil);

        Assert.Equal(LoginOutcome.LockedOut, (await LoginAsync(host, "clerk", Initial)).Outcome);

        host.Clock.UtcNow = host.Clock.UtcNow.AddMinutes(11);
        Assert.Equal(LoginOutcome.Succeeded, (await LoginAsync(host, "clerk", Initial)).Outcome);
    }

    [Fact]
    public async Task Disabled_account_cannot_sign_in_even_with_the_right_password()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var id = await CreateUserAsync(host);

        await host.RunAsync<UserAccountService>(s => s.SetStatusAsync(id, UserStatuses.Disabled, Ct));

        Assert.Equal(LoginOutcome.Disabled, (await LoginAsync(host, "clerk", Initial)).Outcome);
    }

    [Fact]
    public async Task Password_change_requires_the_current_password_and_clears_the_change_requirement()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var id = await CreateUserAsync(host);

        var wrong = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<AuthenticationService>(s => s.ChangePasswordAsync(id, "Wrong-Pass-1", "Brand-New-Pass-1", Ct)));
        var same = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<AuthenticationService>(s => s.ChangePasswordAsync(id, Initial, Initial, Ct)));
        Assert.Equal("idn.password.current_wrong", wrong.Code);
        Assert.Equal("idn.password.unchanged", same.Code);

        await host.RunAsync<AuthenticationService>(s => s.ChangePasswordAsync(id, Initial, "Brand-New-Pass-1", Ct));

        Assert.Equal(LoginOutcome.InvalidCredentials, (await LoginAsync(host, "clerk", Initial)).Outcome);
        var result = await LoginAsync(host, "clerk", "Brand-New-Pass-1");
        Assert.Equal(LoginOutcome.Succeeded, result.Outcome);
        Assert.False(result.MustChangePassword);
    }

    [Fact]
    public async Task Reset_password_lifts_the_lockout_and_requires_a_change()
    {
        using var host = await ServiceTestHost.CreateAsync();
        await host.SetSettingAsync(SettingKeys.LockoutThreshold, "1");
        var id = await CreateUserAsync(host);
        await host.RunAsync<AuthenticationService>(s => s.ChangePasswordAsync(id, Initial, "Changed-Pass-1", Ct));
        Assert.Equal(LoginOutcome.LockedOut, (await LoginAsync(host, "clerk", "Wrong")).Outcome);

        await host.RunAsync<UserAccountService>(s => s.ResetPasswordAsync(id, "Temporary-Pass-1", Ct));

        var result = await LoginAsync(host, "clerk", "Temporary-Pass-1");
        Assert.Equal(LoginOutcome.Succeeded, result.Outcome);
        Assert.True(result.MustChangePassword);
    }

    [Fact]
    public async Task Outdated_hash_is_replaced_at_sign_in()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var id = await CreateUserAsync(host);
        var weak = new Inventory.Infrastructure.Security.Pbkdf2PasswordHasher(1_000).Hash(Initial);
        await using (var context = host.NewContext())
        {
            (await context.Users.SingleAsync(u => u.Id == id, Ct)).PasswordHash = weak;
            await context.SaveChangesAsync(Ct);
        }

        Assert.Equal(LoginOutcome.Succeeded, (await LoginAsync(host, "clerk", Initial)).Outcome);

        await using var read = host.NewContext();
        var hash = (await read.Users.SingleAsync(u => u.Id == id, Ct)).PasswordHash!;
        Assert.NotEqual(weak, hash);
        Assert.Equal(PasswordCheck.Success, host.Hasher.Verify(hash, Initial));
    }

    [Fact]
    public async Task Permission_catalogue_seeding_is_idempotent()
    {
        using var host = await ServiceTestHost.CreateAsync();

        var added = await host.RunAsync<PermissionCatalogSeeder, int>(s => s.SeedAsync(Ct));

        Assert.Equal(0, added);
        await using var read = host.NewContext();
        Assert.Equal(
            PermissionCatalog.All.Select(p => p.Code).Order(StringComparer.Ordinal),
            (await read.Permissions.Select(p => p.PermissionCode).ToListAsync(Ct)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Role_grant_gives_scoped_authority_and_ending_it_removes_it()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var userId = await CreateUserAsync(host);
        await host.RunAsync<AuthenticationService>(s => s.ChangePasswordAsync(userId, Initial, "Changed-Pass-1", Ct));
        var roleId = await host.RunAsync<RoleService, Guid>(s => s.CreateRoleAsync(new CreateRole("COY_CLERK", "Company clerk", null), Ct));
        await host.RunAsync<RoleService>(s => s.GrantPermissionAsync(roleId, PermissionCatalog.OrganizationManage, Ct));
        var grantId = await host.RunAsync<RoleService, Guid>(s => s.GrantRoleAsync(new GrantRole(userId, roleId, w.AlphaCompany.Id, true, ServiceTestHost.GrantStart, null), Ct));

        host.CurrentUser.UserId = userId;
        await host.RunAsync<OrganizationService, Guid>(s => s.CreateAppointmentAsync(new CreateAppointment(w.AlphaCompany.Id, "COY_CDR", "Company Commander", null), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            host.RunAsync<RoleService, Guid>(s => s.GrantRoleAsync(new GrantRole(userId, roleId, w.BravoCompany.Id, true, ServiceTestHost.GrantStart, null), Ct)));

        host.CurrentUser.UserId = host.AdminUserId;
        await host.RunAsync<RoleService>(s => s.EndRoleGrantAsync(grantId, new DateOnly(2026, 1, 14), Ct));
        host.CurrentUser.UserId = userId;
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            host.RunAsync<OrganizationService, Guid>(s => s.CreateAppointmentAsync(new CreateAppointment(w.AlphaCompany.Id, "2IC", "Second in command", null), Ct)));
    }

    [Fact]
    public async Task Revoked_permission_no_longer_authorizes()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var userId = await host.CreateUserWithGrantAsync("org_clerk", w.Battalion.Id, true, [PermissionCatalog.OrganizationManage]);
        await using (var context = host.NewContext())
        {
            var roleId = await context.UserRoles.Where(g => g.UserId == userId).Select(g => g.RoleId).SingleAsync(Ct);
            await host.RunAsync<RoleService>(s => s.RevokePermissionAsync(roleId, PermissionCatalog.OrganizationManage, Ct));
        }

        host.CurrentUser.UserId = userId;
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            host.RunAsync<OrganizationService, Guid>(s => s.CreateAppointmentAsync(new CreateAppointment(w.Battalion.Id, "ADJT", "Adjutant", null), Ct)));
    }

    [Fact]
    public async Task System_actor_cannot_be_modified_or_granted_roles()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var system = new User { Username = User.SystemUsername, DisplayName = "System", IsSystem = true, StatusCode = UserStatuses.Disabled, CreatedAt = host.Clock.UtcNow };
        await using (var context = host.NewContext())
        {
            context.Users.Add(system);
            await context.SaveChangesAsync(Ct);
        }

        var reset = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<UserAccountService>(s => s.ResetPasswordAsync(system.Id, "Temporary-Pass-1", Ct)));
        var roleId = await host.RunAsync<RoleService, Guid>(s => s.CreateRoleAsync(new CreateRole("R", "R", null), Ct));
        var grant = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<RoleService, Guid>(s =>
            s.GrantRoleAsync(new GrantRole(system.Id, roleId, host.World.Battalion.Id, true, ServiceTestHost.GrantStart, null), Ct)));
        Assert.Equal("idn.user.system", reset.Code);
        Assert.Equal("idn.user.system", grant.Code);
    }
}
