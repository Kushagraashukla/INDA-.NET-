using System.Security.Cryptography;
using System.Text.Json;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Infrastructure.Persistence;

namespace Inventory.Infrastructure.Common;

/// <summary>
/// Filesystem-backed evidence store placed under <c>&lt;database-dir&gt;/evidence/&lt;actionId&gt;/</c>.
/// Each file is stored under a generated GUID filename with a companion JSON manifest and SHA-256
/// digest; client filenames are sanitized and never used as paths. Only PDF, PNG, JPEG and plain
/// text files up to 5 MB are accepted (detected by content signature, not caller-declared type).
/// </summary>
internal sealed class FileObservationEvidenceStore(DatabaseFileLocation location) : IObservationEvidenceStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];

    private string RootDirectory => Path.Combine(location.Directory, "evidence");

    private string ActionDirectory(Guid actionId) => Path.Combine(RootDirectory, actionId.ToString("N"));

    public async Task<ObservationEvidenceItem> SaveAsync(
        Guid actionId,
        string fileName,
        byte[] content,
        string? remarks,
        Guid uploadedByUserId,
        DateTime uploadedAt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length is <= 0 or > IObservationEvidenceStore.MaxBytes)
        {
            throw new BusinessRuleException("rec.evidence.size", "The evidence file must be between 1 byte and 5 MB.");
        }

        var safeName = SanitizeFileName(fileName);
        var contentType = DetectContentType(safeName, content)
            ?? throw new BusinessRuleException("rec.evidence.type", "Only PDF, PNG, JPEG or plain text (.txt) evidence files are accepted.");

        var id = Guid.CreateVersion7();
        var hash = Convert.ToHexStringLower(SHA256.HashData(content));
        var cleanRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        var item = new ObservationEvidenceItem(
            id, actionId, safeName, contentType, content.LongLength, hash, cleanRemarks, uploadedByUserId, uploadedAt.ToUniversalTime());

        var dir = ActionDirectory(actionId);
        Directory.CreateDirectory(dir);
        var dataPath = Path.Combine(dir, $"{id:N}.bin");
        var dataPartial = dataPath + ".partial";
        var metaPath = Path.Combine(dir, $"{id:N}.json");
        var metaPartial = metaPath + ".partial";

        await File.WriteAllBytesAsync(dataPartial, content, cancellationToken).ConfigureAwait(false);
        File.Move(dataPartial, dataPath, overwrite: true);
        await File.WriteAllTextAsync(metaPartial, JsonSerializer.Serialize(item, Json), cancellationToken).ConfigureAwait(false);
        File.Move(metaPartial, metaPath, overwrite: true);
        return item;
    }

    public async Task<IReadOnlyList<ObservationEvidenceItem>> ListAsync(Guid actionId, CancellationToken cancellationToken)
    {
        var dir = ActionDirectory(actionId);
        if (!Directory.Exists(dir))
        {
            return [];
        }

        var items = new List<ObservationEvidenceItem>();
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            var json = await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);
            if (JsonSerializer.Deserialize<ObservationEvidenceItem>(json, Json) is { } item)
            {
                items.Add(item);
            }
        }

        return [.. items.OrderBy(i => i.UploadedAt).ThenBy(i => i.Id)];
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ObservationEvidenceItem>>> ListByActionsAsync(
        IReadOnlyCollection<Guid> actionIds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, IReadOnlyList<ObservationEvidenceItem>>();
        foreach (var actionId in actionIds.Distinct())
        {
            var items = await ListAsync(actionId, cancellationToken).ConfigureAwait(false);
            if (items.Count > 0)
            {
                result[actionId] = items;
            }
        }

        return result;
    }

    public async Task<ObservationEvidenceFile?> GetAsync(Guid actionId, Guid evidenceId, CancellationToken cancellationToken)
    {
        var dir = ActionDirectory(actionId);
        var metaPath = Path.Combine(dir, $"{evidenceId:N}.json");
        var dataPath = Path.Combine(dir, $"{evidenceId:N}.bin");
        if (!File.Exists(metaPath) || !File.Exists(dataPath))
        {
            return null;
        }

        var item = JsonSerializer.Deserialize<ObservationEvidenceItem>(await File.ReadAllTextAsync(metaPath, cancellationToken).ConfigureAwait(false), Json);
        if (item is null)
        {
            return null;
        }

        var content = await File.ReadAllBytesAsync(dataPath, cancellationToken).ConfigureAwait(false);
        var actualHash = Convert.ToHexStringLower(SHA256.HashData(content));
        if (!string.Equals(actualHash, item.ContentSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException("rec.evidence.hash", "The stored evidence file does not match its recorded checksum.");
        }

        return new ObservationEvidenceFile(item, content);
    }

    private static string SanitizeFileName(string fileName)
    {
        var name = Path.GetFileName(string.IsNullOrWhiteSpace(fileName) ? "evidence.bin" : fileName.Trim());
        var cleaned = new string([.. name.Where(ch => !char.IsControl(ch) && ch is not ('<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*'))]).Trim();
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            cleaned = "evidence.bin";
        }

        return cleaned.Length > 120 ? cleaned[^120..] : cleaned;
    }

    private static string? DetectContentType(string fileName, byte[] content)
    {
        var span = content.AsSpan();
        if (span.StartsWith(PdfMagic))
        {
            return "application/pdf";
        }

        if (span.StartsWith(PngMagic))
        {
            return "image/png";
        }

        if (span.StartsWith(JpegMagic))
        {
            return "image/jpeg";
        }

        if (fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && !span.Contains((byte)0))
        {
            return "text/plain";
        }

        return null;
    }
}

