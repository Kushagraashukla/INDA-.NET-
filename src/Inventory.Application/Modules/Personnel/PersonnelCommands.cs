namespace Inventory.Application.Modules.Personnel;

public sealed record RegisterPerson(
    string PersonnelNumber,
    string FullName,
    string? FullNameLocal,
    Guid? RankValueId,
    Guid? CategoryValueId,
    string? Remarks);

public sealed record StartPosting(Guid PersonId, Guid UnitId, string PostingTypeCode, DateOnly FromDate, string? Remarks);

public sealed record AssignAppointmentHolder(Guid AppointmentId, Guid PersonId, DateOnly FromDate, bool IsActing);

public sealed record CreateTeam(Guid UnitId, string TeamCode, string Name, Guid? LeaderPersonId);

public sealed record RaiseFlag(Guid PersonId, Guid FlagTypeValueId, string Reason);
