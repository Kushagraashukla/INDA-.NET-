namespace Inventory.Application.Modules.Reconciliation;

/// <summary>Stored evidence file attached to an inspection observation (Annex C).</summary>
public sealed record ObservationEvidenceItem(
    Guid Id,
    Guid ActionId,
    string FileName,
    string ContentType,
    long ByteLength,
    string ContentSha256,
    string? Remarks,
    Guid UploadedByUserId,
    DateTime UploadedAt);

/// <summary>Evidence metadata together with its SHA-256-verified bytes.</summary>
public sealed record ObservationEvidenceFile(ObservationEvidenceItem Metadata, byte[] Content);

/// <summary>
/// Offline store for corrective-action evidence files uploaded against Annex C observations.
/// Kept behind a port so Application stays free of filesystem concerns (ADR-01).
/// </summary>
public interface IObservationEvidenceStore
{
    const int MaxBytes = 5 * 1024 * 1024;

    Task<ObservationEvidenceItem> SaveAsync(
        Guid actionId,
        string fileName,
        byte[] content,
        string? remarks,
        Guid uploadedByUserId,
        DateTime uploadedAt,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ObservationEvidenceItem>> ListAsync(Guid actionId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, IReadOnlyList<ObservationEvidenceItem>>> ListByActionsAsync(
        IReadOnlyCollection<Guid> actionIds,
        CancellationToken cancellationToken);

    Task<ObservationEvidenceFile?> GetAsync(Guid actionId, Guid evidenceId, CancellationToken cancellationToken);
}

