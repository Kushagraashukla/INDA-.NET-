using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Identity;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Organization use cases: level-rule validation, cycle prevention and scoped authorization.</summary>
public sealed class OrganizationServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<Guid> CreateUnitAsync(ServiceTestHost host, Guid levelTypeId, Guid? parentId, string code) =>
        host.RunAsync<OrganizationService, Guid>(s => s.CreateUnitAsync(new CreateUnit(levelTypeId, parentId, code, code, null, null), Ct));

    [Fact]
    public async Task Unit_is_created_when_the_level_combination_is_allowed()
    {
        using var host = await ServiceTestHost.CreateAsync();

        var id = await CreateUnitAsync(host, host.World.PlatoonLevel.Id, host.World.AlphaCompany.Id, " PL1 ");

        await using var read = host.NewContext();
        var unit = await read.Units.SingleAsync(u => u.Id == id, Ct);
        Assert.Equal("PL1", unit.UnitCode);
        Assert.Equal(host.World.AlphaCompany.Id, unit.ParentUnitId);
    }

    [Fact]
    public async Task Unit_with_a_disallowed_level_combination_is_refused()
    {
        using var host = await ServiceTestHost.CreateAsync();

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateUnitAsync(host, host.World.PlatoonLevel.Id, host.World.Battalion.Id, "PL1"));

        Assert.Equal("org.unit.level_not_allowed", ex.Code);
    }

    [Fact]
    public async Task Duplicate_unit_code_is_refused_ignoring_case()
    {
        using var host = await ServiceTestHost.CreateAsync();

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateUnitAsync(host, host.World.CompanyLevel.Id, host.World.Battalion.Id, "a_coy"));

        Assert.Equal("org.unit.duplicate_code", ex.Code);
    }

    [Fact]
    public async Task Moving_a_unit_under_itself_or_its_descendant_is_refused()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        await host.RunAsync<OrganizationService>(s => s.AllowLevelCombinationAsync(w.PlatoonLevel.Id, w.CompanyLevel.Id, Ct));
        var platoon = await CreateUnitAsync(host, w.PlatoonLevel.Id, w.AlphaCompany.Id, "PL1");

        var underDescendant = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            host.RunAsync<OrganizationService>(s => s.MoveUnitAsync(w.AlphaCompany.Id, platoon, Ct)));
        var underItself = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            host.RunAsync<OrganizationService>(s => s.MoveUnitAsync(w.AlphaCompany.Id, w.AlphaCompany.Id, Ct)));

        Assert.Equal("org.unit.cycle", underDescendant.Code);
        Assert.Equal("org.unit.cycle", underItself.Code);
    }

    [Fact]
    public async Task Unit_can_be_moved_to_another_parent_of_an_allowed_level()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var platoon = await CreateUnitAsync(host, w.PlatoonLevel.Id, w.AlphaCompany.Id, "PL1");

        await host.RunAsync<OrganizationService>(s => s.MoveUnitAsync(platoon, w.BravoCompany.Id, Ct));

        await using var read = host.NewContext();
        Assert.Equal(w.BravoCompany.Id, (await read.Units.SingleAsync(u => u.Id == platoon, Ct)).ParentUnitId);
        Assert.Equal(2, (await read.Units.SingleAsync(u => u.Id == platoon, Ct)).RowVersion);
    }

    [Fact]
    public async Task Changing_a_level_that_breaks_the_childrens_combination_is_refused()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        await CreateUnitAsync(host, w.PlatoonLevel.Id, w.AlphaCompany.Id, "PL1");
        await host.RunAsync<OrganizationService>(s => s.AllowLevelCombinationAsync(w.BattalionLevel.Id, w.PlatoonLevel.Id, Ct));

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            host.RunAsync<OrganizationService>(s => s.ChangeUnitLevelAsync(w.AlphaCompany.Id, w.PlatoonLevel.Id, Ct)));

        Assert.Equal("org.unit.level_not_allowed", ex.Code);
    }

    [Fact]
    public async Task A_level_cannot_be_its_own_parent_level()
    {
        using var host = await ServiceTestHost.CreateAsync();

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            host.RunAsync<OrganizationService>(s => s.AllowLevelCombinationAsync(host.World.CompanyLevel.Id, host.World.CompanyLevel.Id, Ct)));

        Assert.Equal("org.level_rule.same_level", ex.Code);
    }

    [Fact]
    public async Task Store_type_must_come_from_the_store_type_list()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<OrganizationService, Guid>(s =>
            s.CreateStoreAsync(new CreateStore("A_STORE", "Alpha Store", w.AlphaCompany.Id, w.Site.Id, w.Rank.Id, null), Ct)));
        Assert.Equal("org.store.store_type", ex.Code);

        var id = await host.RunAsync<OrganizationService, Guid>(s =>
            s.CreateStoreAsync(new CreateStore("A_STORE", "Alpha Store", w.AlphaCompany.Id, w.Site.Id, w.Central.Id, w.Quartermaster.Id), Ct));
        await using var read = host.NewContext();
        Assert.Equal(w.AlphaCompany.Id, (await read.Stores.SingleAsync(s => s.Id == id, Ct)).UnitId);
    }

    [Fact]
    public async Task Scoped_grant_covers_its_unit_and_sub_units_only()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("alpha_clerk", w.AlphaCompany.Id, includeSubunits: true, [PermissionCatalog.OrganizationManage]);

        await CreateUnitAsync(host, w.PlatoonLevel.Id, w.AlphaCompany.Id, "PL1");
        await Assert.ThrowsAsync<AccessDeniedException>(() => CreateUnitAsync(host, w.PlatoonLevel.Id, w.BravoCompany.Id, "PL2"));
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            host.RunAsync<OrganizationService, Guid>(s => s.CreateLevelTypeAsync(new CreateLevelType("SECTION", "Section", null, 8), Ct)));
    }

    [Fact]
    public async Task Grant_without_sub_units_does_not_reach_lower_units()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("bn_only", w.Battalion.Id, includeSubunits: false, [PermissionCatalog.OrganizationManage]);

        await host.RunAsync<OrganizationService, Guid>(s => s.CreateAppointmentAsync(new CreateAppointment(w.Battalion.Id, "ADJT", "Adjutant", null), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            host.RunAsync<OrganizationService, Guid>(s => s.CreateAppointmentAsync(new CreateAppointment(w.AlphaCompany.Id, "COY_CDR", "Company Commander", null), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            host.RunAsync<OrganizationService, Guid>(s => s.CreateLevelTypeAsync(new CreateLevelType("SECTION", "Section", null, 8), Ct)));
    }

    [Fact]
    public async Task Expired_grant_missing_permission_and_anonymous_caller_are_denied()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var appointment = new CreateAppointment(w.Battalion.Id, "ADJT", "Adjutant", null);

        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("expired", w.Battalion.Id, true, [PermissionCatalog.OrganizationManage], validTo: new DateOnly(2026, 1, 10));
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<OrganizationService, Guid>(s => s.CreateAppointmentAsync(appointment, Ct)));

        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("viewer", w.Battalion.Id, true, [PermissionCatalog.StockView]);
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<OrganizationService, Guid>(s => s.CreateAppointmentAsync(appointment, Ct)));

        host.CurrentUser.UserId = null;
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<OrganizationService, Guid>(s => s.CreateAppointmentAsync(appointment, Ct)));
    }

    [Fact]
    public async Task Disabled_user_and_user_who_must_change_password_are_refused()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var appointment = new CreateAppointment(host.World.Battalion.Id, "ADJT", "Adjutant", null);
        await using (var context = host.NewContext())
        {
            var admin = await context.Users.SingleAsync(u => u.Id == host.AdminUserId, Ct);
            admin.MustChangePassword = true;
            await context.SaveChangesAsync(Ct);
        }

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<OrganizationService, Guid>(s => s.CreateAppointmentAsync(appointment, Ct)));
        Assert.Equal("idn.password.change_required", ex.Code);

        await using (var context = host.NewContext())
        {
            var admin = await context.Users.SingleAsync(u => u.Id == host.AdminUserId, Ct);
            admin.MustChangePassword = false;
            admin.StatusCode = UserStatuses.Disabled;
            await context.SaveChangesAsync(Ct);
        }

        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<OrganizationService, Guid>(s => s.CreateAppointmentAsync(appointment, Ct)));
    }
}
