namespace Inventory.Application.Modules.Organization;

public sealed record CreateLevelType(string LevelCode, string Name, string? NameLocal, int RankOrder);

public sealed record CreateUnit(Guid LevelTypeId, Guid? ParentUnitId, string UnitCode, string Name, string? ShortName, string? NameLocal);

public sealed record CreateLocation(string LocationCode, string Name, string? Description, Guid? ResponsibleUnitId);

public sealed record CreateStore(
    string StoreCode,
    string Name,
    Guid UnitId,
    Guid LocationId,
    Guid? StoreTypeValueId,
    Guid? CustodianAppointmentId);

public sealed record CreateAppointment(Guid UnitId, string AppointmentCode, string Title, string? TitleLocal);
