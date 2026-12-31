using System.Globalization;
using System.Text;
using Inventory.Application.Common.Errors;
using Inventory.Domain.Modules.Demands;
using static Inventory.Application.Common.Documents.OfficialDocument;

namespace Inventory.Application.Modules.Demands;

public static class TransferDocumentKinds
{
    public const string DispatchVoucher = "dispatch-voucher";
    public const string TemporaryRecord = "temporary-record";
    public const string PendingList = "pending-list";

    public static IReadOnlyList<string> All { get; } = [DispatchVoucher, TemporaryRecord, PendingList];
}

/// <summary>Names of the people who acted on a request, for the printed documents.</summary>
public sealed record TransferPeople(string? RaisedBy, string? ApprovedBy, string? PreparedBy, string? VerifiedBy, string? CarrierRecordedBy, string? ReceivedBy, string? AccountedBy);

/// <summary>Print-ready W6 documents built only from the recorded request: the dispatch voucher, the temporary transfer record and the pending list.</summary>
public static class TransferDocuments
{
    private const string Stamp = "dd MMM yyyy HH:mm";

    /// <summary>The status as a person reads it, never the stored code.</summary>
    private static string StatusText(string code) => code switch
    {
        TransferRequestStatuses.Raised => "Raised, waiting for the CO",
        TransferRequestStatuses.Approved => "Approved",
        TransferRequestStatuses.Rejected => "Rejected",
        TransferRequestStatuses.Prepared => "Voucher prepared, waiting for verification",
        TransferRequestStatuses.Verified => "Voucher verified, waiting for the carrier",
        TransferRequestStatuses.InTransit => "In transit",
        TransferRequestStatuses.Transferred => "Transferred, waiting for the account entry",
        TransferRequestStatuses.ReturnedToKote => "Returned to the Kote",
        TransferRequestStatuses.LostInTransit => "Lost in transit (discrepancy open)",
        TransferRequestStatuses.Closed => "Closed",
        TransferRequestStatuses.Cancelled => "Cancelled",
        _ => code,
    };

    public static string DispatchVoucher(TransferRequestView r, TransferPeople people, TimeSpan utcOffset = default)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(people);
        var b = Open($"Dispatch voucher {r.TransferNumber}");
        Heading(b, "Transfer / dispatch voucher", $"{r.TransferNumber} - {r.DispatchNumber ?? "voucher not yet drafted"}");
        Rows(
            b,
            ("From", r.FromStoreName), ("To", r.ToStoreName), ("Authority", r.AuthorityReference), ("Carrier", r.CarrierName), ("Status", StatusText(r.StatusCode)),
            ("Kind", r.IsTemporary ? $"Temporary - to be back by {r.ExpectedReturnOn?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)}" : "Permanent"),
            ("Raised by (Quartermaster)", people.RaisedBy), ("Raised", Time(r.RequestedAt, utcOffset)),
            ("Approved by (CO)", people.ApprovedBy), ("Approved", Time(r.ApprovedAt, utcOffset)),
            ("Prepared by (Kote NCO)", people.PreparedBy), ("Verified by (Kote JCO)", people.VerifiedBy), ("Verified", Time(r.VerifiedAt, utcOffset)),
            ("Carrier took custody", Time(r.CarrierSignedAt, utcOffset)), ("Carrier reference", r.CarrierSignReference),
            ("Received by consignee", r.ConsigneeName), ("Received", Time(r.ReceivedAt, utcOffset)),
            ("Account entry by (Quartermaster)", people.AccountedBy), ("Accounted", Time(r.AccountedAt, utcOffset)), ("Remarks", r.Remarks ?? r.StatusReason));
        Table(
            b, ["No", "Item", "Serial", "Lot", "Quantity"],
            r.Lines.Select(l => new[] { l.LineNo.ToString(CultureInfo.InvariantCulture), l.ItemName ?? "—", l.SerialNumber ?? "—", l.LotNumber ?? "—", l.Quantity.ToString(CultureInfo.InvariantCulture) }));
        Signatures(b, "Kote NCO", "Kote JCO", "Carrier", "Consignee");
        return Close(b);
    }

    public static string TemporaryRecord(TransferRequestView r, TransferPeople people, TimeSpan utcOffset = default)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(people);
        Guard.Rule(r.IsTemporary, "trf.document.not_temporary", "The temporary transfer record is for a temporary transfer.");
        var b = Open($"Temporary transfer record {r.TransferNumber}");
        Heading(b, "Temporary transfer record", r.TransferNumber);
        Rows(
            b,
            ("Items go from", r.FromStoreName), ("Items go to", r.ToStoreName), ("Authority", r.AuthorityReference), ("Carrier", r.CarrierName),
            ("Must be back by", r.ExpectedReturnOn?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)), ("Status", StatusText(r.StatusCode)),
            ("Position", r.IsOverdue ? "OVERDUE - not yet back" : r.StatusCode == TransferRequestStatuses.Closed ? "Away" : StatusText(r.StatusCode)),
            ("Received by consignee", r.ConsigneeName), ("Received", Time(r.ReceivedAt, utcOffset)), ("Account entry by", people.AccountedBy));
        Table(b, ["No", "Item", "Serial", "Lot", "Quantity"], r.Lines.Select(l => new[] { l.LineNo.ToString(CultureInfo.InvariantCulture), l.ItemName ?? "—", l.SerialNumber ?? "—", l.LotNumber ?? "—", l.Quantity.ToString(CultureInfo.InvariantCulture) }));
        Signatures(b, "Quartermaster", "Consignee");
        return Close(b);
    }

    public static string PendingList(IReadOnlyList<TransferRequestSummary> pending, DateTime generatedAt, TimeSpan utcOffset = default)
    {
        ArgumentNullException.ThrowIfNull(pending);
        var b = Open("Transfer pending list");
        Heading(b, "Transfer pending list", $"As at {Time(generatedAt, utcOffset)}");
        Table(
            b, ["Number", "Status", "From", "To", "Carrier", "Temporary until", "Flag"],
            pending.Select(p => new[]
            {
                p.TransferNumber, StatusText(p.StatusCode), p.FromStoreName ?? "—", p.ToStoreName ?? "—", p.CarrierName,
                p.IsTemporary ? p.ExpectedReturnOn?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) ?? "—" : "—",
                p.IsOverdue ? "OVERDUE" : p.AckOverdue ? "NO ACKNOWLEDGEMENT" : string.Empty,
            }));
        if (pending.Count == 0)
        {
            b.Append("<p>No transfer is pending.</p>");
        }

        return Close(b);
    }

    private static string Time(DateTime? at, TimeSpan offset) =>
        at is { } value
            ? value.Add(offset).ToString(Stamp, CultureInfo.InvariantCulture) + (offset == TimeSpan.Zero ? " UTC" : " UTC" + (offset < TimeSpan.Zero ? "-" : "+") + offset.Duration().ToString("hh\\:mm", CultureInfo.InvariantCulture))
            : "—";

}
