using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Receipts;
using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Which destination stores the registration of existing weapons offers and accepts, resolved from the organization tree and the user's grants.</summary>
public sealed class WeaponStoreHierarchyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Stores(Guid Battalion, Guid Alpha, Guid Bravo);

    /// <summary>The core world has the battalion store only; add one active store for each company, as a configured installation would have.</summary>
    private static async Task<Stores> WithCompanyStoresAsync(ServiceTestHost host, bool bravo = true)
    {
        var w = host.World;
        await using var c = host.NewContext();
        var a = new Store { StoreCode = "A_COY", Name = "Alpha Company Store", UnitId = w.AlphaCompany.Id, LocationId = w.Site.Id, StoreTypeValueId = w.Central.Id, CustodianAppointmentId = w.Quartermaster.Id };
        var b = new Store { StoreCode = "B_COY", Name = "Bravo Company Store", UnitId = w.BravoCompany.Id, LocationId = w.Site.Id, StoreTypeValueId = w.Central.Id, CustodianAppointmentId = w.Quartermaster.Id };
        c.Stores.Add(a);
        if (bravo)
        {
            c.Stores.Add(b);
        }

        await c.SaveChangesAsync(Ct);
        return new Stores(w.Store.Id, a.Id, b.Id);
    }

    private static Task<WeaponStoreChoices> Choices(ServiceTestHost host, Guid unit) =>
        host.RunAsync<WeaponRegistrationQueries, WeaponStoreChoices>(q => q.StoresAsync(unit, Ct));

    private static Task<Guid> Nco(ServiceTestHost host, string name, Guid unit, bool subunits) =>
        host.CreateUserWithGrantAsync(name, unit, subunits, [PermissionCatalog.StockView, PermissionCatalog.ReceiptEnter]);

    [Fact]
    public async Task A_battalion_jco_is_offered_the_battalion_store_and_every_company_store_from_master_data()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var s = await WithCompanyStoresAsync(host);
        host.CurrentUser.UserId = await host.CreateUserWithGrantAsync("h-jco", host.World.Battalion.Id, true, [PermissionCatalog.ReceiptCustody]);

        var result = await Choices(host, host.World.Battalion.Id);

        Assert.Equal(new[] { s.Battalion, s.Alpha, s.Bravo }.Order(), result.Stores.Select(o => o.StoreId).Order());
        Assert.Equal(["Central Store", "Alpha Company Store", "Bravo Company Store"], result.Stores.Select(o => o.Name));
        Assert.Equal("Battalion", result.Stores[0].LevelName);
        Assert.All(result.Stores.Skip(1), o => Assert.Equal("Company", o.LevelName));
        Assert.Empty(result.UnitsWithoutStore);
    }

    [Fact]
    public async Task Names_come_from_master_data_so_a_renamed_store_is_shown_renamed()
    {
        using var host = await ServiceTestHost.CreateAsync();
        await WithCompanyStoresAsync(host);
        await using (var c = host.NewContext())
        {
            (await c.Stores.SingleAsync(x => x.StoreCode == "B_COY", Ct)).Name = "Second Company Armoury";
            await c.SaveChangesAsync(Ct);
        }

        host.CurrentUser.UserId = await Nco(host, "h-nco", host.World.Battalion.Id, true);

        Assert.Contains("Second Company Armoury", (await Choices(host, host.World.Battalion.Id)).Stores.Select(o => o.Name));
    }

    [Fact]
    public async Task A_battalion_nco_whose_grant_includes_subunits_sees_the_same_scope_and_one_without_subunits_sees_only_the_battalion_store()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var s = await WithCompanyStoresAsync(host);
        var wide = await Nco(host, "wide", host.World.Battalion.Id, true);
        var narrow = await Nco(host, "narrow", host.World.Battalion.Id, false);

        host.CurrentUser.UserId = wide;
        Assert.Equal(3, (await Choices(host, host.World.Battalion.Id)).Stores.Count);

        host.CurrentUser.UserId = narrow;
        Assert.Equal([s.Battalion], (await Choices(host, host.World.Battalion.Id)).Stores.Select(o => o.StoreId));
    }

    [Fact]
    public async Task A_company_user_sees_only_their_own_company_store_not_a_sibling_or_the_battalion_store()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var s = await WithCompanyStoresAsync(host);
        host.CurrentUser.UserId = await Nco(host, "coy", host.World.AlphaCompany.Id, true);

        Assert.Equal([s.Alpha], (await Choices(host, host.World.AlphaCompany.Id)).Stores.Select(o => o.StoreId));
        // Asking for the battalion's list does not widen it: only the unit the user holds authority in is offered.
        Assert.Equal([s.Alpha], (await Choices(host, host.World.Battalion.Id)).Stores.Select(o => o.StoreId));
    }

    [Fact]
    public async Task The_backend_refuses_a_destination_the_user_is_not_authorized_for_even_when_the_id_is_sent_directly()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var s = await WithCompanyStoresAsync(host);
        host.CurrentUser.UserId = await Nco(host, "coy2", host.World.AlphaCompany.Id, true);
        var w = host.World;
        var lines = new[] { new WeaponRegistrationLineInput(w.Rifle.Id, "H-1", "SERVICEABLE") };

        // Sibling company store, asked for under the user's own unit: outside the unit's tree.
        await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(
            x => x.SubmitAsync(new SubmitWeaponRegistration(w.AlphaCompany.Id, s.Bravo, w.AlphaCompany.Id, "A", null, null, lines, "k1"), Ct)));
        // Battalion store and sibling store, asked for under the battalion: no authority there.
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(
            x => x.SubmitAsync(new SubmitWeaponRegistration(w.Battalion.Id, s.Battalion, w.AlphaCompany.Id, "A", null, null, lines, "k2"), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(
            x => x.SubmitAsync(new SubmitWeaponRegistration(w.Battalion.Id, s.Bravo, w.AlphaCompany.Id, "A", null, null, lines, "k3"), Ct)));
        await using var c = host.NewContext();
        Assert.Equal(0, await c.WeaponRegistrations.CountAsync(Ct));
    }

    [Fact]
    public async Task An_inactive_store_is_not_offered_and_is_refused_as_a_destination()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var s = await WithCompanyStoresAsync(host);
        await using (var c = host.NewContext())
        {
            (await c.Stores.SingleAsync(x => x.Id == s.Bravo, Ct)).IsActive = false;
            await c.SaveChangesAsync(Ct);
        }

        host.CurrentUser.UserId = await Nco(host, "inact", host.World.Battalion.Id, true);
        var w = host.World;

        Assert.DoesNotContain(s.Bravo, (await Choices(host, w.Battalion.Id)).Stores.Select(o => o.StoreId));
        var code = (await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(
            x => x.SubmitAsync(new SubmitWeaponRegistration(w.Battalion.Id, s.Bravo, w.BravoCompany.Id, "A", null, null, [new WeaponRegistrationLineInput(w.Rifle.Id, "I-1", "SERVICEABLE")], "k"), Ct)))).Code;
        Assert.Equal("rcp.registration.store_inactive", code);
    }

    [Fact]
    public async Task A_unit_without_a_store_is_reported_by_name_instead_of_being_invented()
    {
        using var host = await ServiceTestHost.CreateAsync();
        await WithCompanyStoresAsync(host, bravo: false);
        host.CurrentUser.UserId = await Nco(host, "gap", host.World.Battalion.Id, true);

        var result = await Choices(host, host.World.Battalion.Id);

        Assert.Equal(["Bravo Company"], result.UnitsWithoutStore);
        Assert.Equal(2, result.Stores.Count);
        await using var c = host.NewContext();
        Assert.False(await c.Stores.AnyAsync(x => x.UnitId == host.World.BravoCompany.Id, Ct));
    }

    [Fact]
    public async Task Registering_into_a_company_store_leaves_its_ownership_and_unit_untouched()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var s = await WithCompanyStoresAsync(host);
        var w = host.World;
        host.CurrentUser.UserId = await Nco(host, "own", w.Battalion.Id, true);

        var created = await host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(x => x.SubmitAsync(new SubmitWeaponRegistration(
            w.Battalion.Id, s.Bravo, w.BravoCompany.Id, "Order", null, null, [new WeaponRegistrationLineInput(w.Rifle.Id, "B-1", "SERVICEABLE")], "own-1"), Ct));

        await using var c = host.NewContext();
        var row = await c.WeaponRegistrations.AsNoTracking().SingleAsync(r => r.Id == created.Id, Ct);
        Assert.Equal((s.Bravo, w.BravoCompany.Id), (row.StoreId, row.OwnerUnitId));
        Assert.Equal(w.BravoCompany.Id, (await c.Stores.AsNoTracking().SingleAsync(x => x.Id == s.Bravo, Ct)).UnitId);
    }
}
