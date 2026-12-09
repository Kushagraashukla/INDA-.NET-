using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Domain.Modules.Organization;

namespace Inventory.Application.Modules.Organization;

/// <summary>
/// Use cases of the Organization module: hierarchy levels and rules, units (with level-rule
/// validation and cycle prevention, V-11), locations, stores and appointments.
/// </summary>
public sealed class OrganizationService(
    IOrganizationData data,
    IAdministrationReader administration,
    IAccessControl access,
    IUnitOfWork unitOfWork)
{
    public async Task<Guid> CreateLevelTypeAsync(CreateLevelType command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandInstallationWideAsync(PermissionCatalog.OrganizationManage, cancellationToken).ConfigureAwait(false);

        var code = Guard.Required(command.LevelCode, "Level code");
        Guard.Rule(command.RankOrder > 0, "org.level.rank_order", "Rank order must be greater than zero.");
        Guard.Rule(!await data.LevelCodeExistsAsync(code, cancellationToken).ConfigureAwait(false),
            "org.level.duplicate_code", $"Level code '{code}' is already used.");

        var level = new LevelType
        {
            LevelCode = code,
            Name = Guard.Required(command.Name, "Name"),
            NameLocal = Guard.Optional(command.NameLocal),
            RankOrder = command.RankOrder,
        };
        data.Add(level);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return level.Id;
    }

    /// <summary>Allows units of <paramref name="childLevelTypeId"/> directly under units of <paramref name="parentLevelTypeId"/>.</summary>
    public async Task AllowLevelCombinationAsync(Guid parentLevelTypeId, Guid childLevelTypeId, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.OrganizationManage, cancellationToken).ConfigureAwait(false);

        Guard.Rule(parentLevelTypeId != childLevelTypeId, "org.level_rule.same_level", "A level cannot be its own parent level.");
        Guard.Found(await data.FindLevelTypeAsync(parentLevelTypeId, cancellationToken).ConfigureAwait(false), "Level type", parentLevelTypeId);
        Guard.Found(await data.FindLevelTypeAsync(childLevelTypeId, cancellationToken).ConfigureAwait(false), "Level type", childLevelTypeId);
        if (await data.LevelRuleExistsAsync(parentLevelTypeId, childLevelTypeId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        data.Add(new LevelRule { ParentLevelTypeId = parentLevelTypeId, ChildLevelTypeId = childLevelTypeId });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid> CreateUnitAsync(CreateUnit command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ParentUnitId is { } parentId)
        {
            await access.DemandAsync(PermissionCatalog.OrganizationManage, parentId, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await access.DemandInstallationWideAsync(PermissionCatalog.OrganizationManage, cancellationToken).ConfigureAwait(false);
        }

        var code = Guard.Required(command.UnitCode, "Unit code");
        var level = Guard.Found(await data.FindLevelTypeAsync(command.LevelTypeId, cancellationToken).ConfigureAwait(false), "Level type", command.LevelTypeId);
        Guard.Rule(level.IsActive, "org.level.inactive", $"Level '{level.LevelCode}' is not active.");
        if (command.ParentUnitId is { } parentUnitId)
        {
            var parent = Guard.Found(await data.FindUnitAsync(parentUnitId, cancellationToken).ConfigureAwait(false), "Unit", parentUnitId);
            Guard.Rule(parent.IsActive, "org.unit.parent_inactive", $"Parent unit '{parent.UnitCode}' is not active.");
            await EnsureLevelAllowedAsync(parent.LevelTypeId, level.Id, cancellationToken).ConfigureAwait(false);
        }

        Guard.Rule(!await data.UnitCodeExistsAsync(code, cancellationToken).ConfigureAwait(false),
            "org.unit.duplicate_code", $"Unit code '{code}' is already used.");

        var unit = new Unit
        {
            LevelTypeId = level.Id,
            ParentUnitId = command.ParentUnitId,
            UnitCode = code,
            Name = Guard.Required(command.Name, "Name"),
            ShortName = Guard.Optional(command.ShortName),
            NameLocal = Guard.Optional(command.NameLocal),
        };
        data.Add(unit);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return unit.Id;
    }

    /// <summary>
    /// Moves a unit (with its sub-tree) under another parent. Refused when the new parent is the
    /// unit itself or one of its descendants (cycle), or when the level combination is not allowed.
    /// </summary>
    public async Task MoveUnitAsync(Guid unitId, Guid newParentUnitId, CancellationToken cancellationToken)
    {
        var unit = Guard.Found(await data.FindUnitAsync(unitId, cancellationToken).ConfigureAwait(false), "Unit", unitId);
        Guard.Rule(unit.ParentUnitId is not null, "org.unit.move_root", "A top-level unit cannot be moved.");
        await access.DemandAsync(PermissionCatalog.OrganizationManage, unit.ParentUnitId!.Value, cancellationToken).ConfigureAwait(false);
        await access.DemandAsync(PermissionCatalog.OrganizationManage, newParentUnitId, cancellationToken).ConfigureAwait(false);

        var newParent = Guard.Found(await data.FindUnitAsync(newParentUnitId, cancellationToken).ConfigureAwait(false), "Unit", newParentUnitId);
        Guard.Rule(newParent.IsActive, "org.unit.parent_inactive", $"Parent unit '{newParent.UnitCode}' is not active.");

        var ancestors = await data.GetAncestorIdsAsync(newParentUnitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(!UnitHierarchy.WouldCreateCycle(unitId, newParentUnitId, ancestors),
            "org.unit.cycle", "A unit cannot be placed under itself or under one of its own sub-units.");
        await EnsureLevelAllowedAsync(newParent.LevelTypeId, unit.LevelTypeId, cancellationToken).ConfigureAwait(false);

        unit.ParentUnitId = newParentUnitId;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Changes a unit's level; the combinations with its parent and with its children must stay allowed.</summary>
    public async Task ChangeUnitLevelAsync(Guid unitId, Guid levelTypeId, CancellationToken cancellationToken)
    {
        var unit = Guard.Found(await data.FindUnitAsync(unitId, cancellationToken).ConfigureAwait(false), "Unit", unitId);
        await access.DemandAsync(PermissionCatalog.OrganizationManage, unitId, cancellationToken).ConfigureAwait(false);
        var level = Guard.Found(await data.FindLevelTypeAsync(levelTypeId, cancellationToken).ConfigureAwait(false), "Level type", levelTypeId);
        Guard.Rule(level.IsActive, "org.level.inactive", $"Level '{level.LevelCode}' is not active.");

        if (unit.ParentUnitId is { } parentId)
        {
            var parent = Guard.Found(await data.FindUnitAsync(parentId, cancellationToken).ConfigureAwait(false), "Unit", parentId);
            await EnsureLevelAllowedAsync(parent.LevelTypeId, levelTypeId, cancellationToken).ConfigureAwait(false);
        }

        foreach (var childLevel in await data.GetChildLevelTypeIdsAsync(unitId, cancellationToken).ConfigureAwait(false))
        {
            await EnsureLevelAllowedAsync(levelTypeId, childLevel, cancellationToken).ConfigureAwait(false);
        }

        unit.LevelTypeId = levelTypeId;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid> CreateLocationAsync(CreateLocation command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ResponsibleUnitId is { } unitId)
        {
            await access.DemandAsync(PermissionCatalog.OrganizationManage, unitId, cancellationToken).ConfigureAwait(false);
            await RequireActiveUnitAsync(unitId, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await access.DemandInstallationWideAsync(PermissionCatalog.OrganizationManage, cancellationToken).ConfigureAwait(false);
        }

        var code = Guard.Required(command.LocationCode, "Location code");
        Guard.Rule(!await data.LocationCodeExistsAsync(code, cancellationToken).ConfigureAwait(false),
            "org.location.duplicate_code", $"Location code '{code}' is already used.");

        var location = new Location
        {
            LocationCode = code,
            Name = Guard.Required(command.Name, "Name"),
            Description = Guard.Optional(command.Description),
            ResponsibleUnitId = command.ResponsibleUnitId,
        };
        data.Add(location);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return location.Id;
    }

    public async Task<Guid> CreateAppointmentAsync(CreateAppointment command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandAsync(PermissionCatalog.OrganizationManage, command.UnitId, cancellationToken).ConfigureAwait(false);
        await RequireActiveUnitAsync(command.UnitId, cancellationToken).ConfigureAwait(false);

        var code = Guard.Required(command.AppointmentCode, "Appointment code");
        Guard.Rule(!await data.AppointmentCodeExistsAsync(command.UnitId, code, cancellationToken).ConfigureAwait(false),
            "org.appointment.duplicate_code", $"Appointment code '{code}' is already used in this unit.");

        var appointment = new Appointment
        {
            UnitId = command.UnitId,
            AppointmentCode = code,
            Title = Guard.Required(command.Title, "Title"),
            TitleLocal = Guard.Optional(command.TitleLocal),
        };
        data.Add(appointment);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return appointment.Id;
    }

    public async Task<Guid> CreateStoreAsync(CreateStore command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandAsync(PermissionCatalog.OrganizationManage, command.UnitId, cancellationToken).ConfigureAwait(false);
        await RequireActiveUnitAsync(command.UnitId, cancellationToken).ConfigureAwait(false);

        var location = Guard.Found(await data.FindLocationAsync(command.LocationId, cancellationToken).ConfigureAwait(false), "Location", command.LocationId);
        Guard.Rule(location.IsActive, "org.location.inactive", $"Location '{location.LocationCode}' is not active.");
        if (command.StoreTypeValueId is { } storeType)
        {
            Guard.Rule(await administration.IsActiveLookupValueAsync(storeType, LookupLists.StoreType, cancellationToken).ConfigureAwait(false),
                "org.store.store_type", "The store type is not an active value of the STORE_TYPE list.");
        }

        if (command.CustodianAppointmentId is { } appointmentId)
        {
            var appointment = Guard.Found(await data.FindAppointmentAsync(appointmentId, cancellationToken).ConfigureAwait(false), "Appointment", appointmentId);
            Guard.Rule(appointment.IsActive, "org.appointment.inactive", $"Appointment '{appointment.AppointmentCode}' is not active.");
        }

        var code = Guard.Required(command.StoreCode, "Store code");
        Guard.Rule(!await data.StoreCodeExistsAsync(code, cancellationToken).ConfigureAwait(false),
            "org.store.duplicate_code", $"Store code '{code}' is already used.");

        var store = new Store
        {
            StoreCode = code,
            Name = Guard.Required(command.Name, "Name"),
            UnitId = command.UnitId,
            LocationId = command.LocationId,
            StoreTypeValueId = command.StoreTypeValueId,
            CustodianAppointmentId = command.CustodianAppointmentId,
        };
        data.Add(store);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return store.Id;
    }

    private async Task EnsureLevelAllowedAsync(Guid parentLevelTypeId, Guid childLevelTypeId, CancellationToken cancellationToken) =>
        Guard.Rule(await data.LevelRuleExistsAsync(parentLevelTypeId, childLevelTypeId, cancellationToken).ConfigureAwait(false),
            "org.unit.level_not_allowed", "This level is not allowed directly under the parent unit's level (see the level rules).");

    private async Task RequireActiveUnitAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var unit = Guard.Found(await data.FindUnitAsync(unitId, cancellationToken).ConfigureAwait(false), "Unit", unitId);
        Guard.Rule(unit.IsActive, "org.unit.inactive", $"Unit '{unit.UnitCode}' is not active.");
    }
}
