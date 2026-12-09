namespace Inventory.Application.Common.Errors;

/// <summary>A referenced record does not exist.</summary>
public sealed class NotFoundException(string entity, Guid id)
    : Exception($"{entity} '{id}' was not found.")
{
    public string Entity { get; } = entity;

    public Guid Id { get; } = id;
}
