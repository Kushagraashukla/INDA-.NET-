using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;

namespace Inventory.Application.Modules.Demands;

/// <summary>Print-ready W6 documents. Every value comes from the recorded request; nothing is typed in at print time.</summary>
public sealed class TransferQueries(TransferService service, IIdentityData identity, IAdministrationReader administration, IClock clock)
{
    /// <summary>The dispatch voucher or the temporary transfer record of a request id, or the pending list of a unit id.</summary>
    public async Task<string> DocumentAsync(string kind, Guid id, CancellationToken cancellationToken)
    {
        Guard.Rule(TransferDocumentKinds.All.Contains(kind), "trf.document.kind", "This is not a document of the transfer workflow.");
        var offset = await administration.GetUtcOffsetAsync(cancellationToken).ConfigureAwait(false);
        if (kind == TransferDocumentKinds.PendingList)
        {
            var pending = await service.ListAsync(new TransferFilter(id, null, true), cancellationToken).ConfigureAwait(false);
            return TransferDocuments.PendingList(pending, clock.UtcNow, offset);
        }

        var request = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
        Guard.Rule(request.DispatchDocumentId is not null, "trf.document.no_voucher", "The dispatch voucher exists once the Kote NCO has prepared it.");
        var people = new TransferPeople(
            await NameAsync(request.RequestedByUserId, cancellationToken).ConfigureAwait(false),
            await NameAsync(request.ApprovedByUserId, cancellationToken).ConfigureAwait(false),
            await NameAsync(request.PreparedByUserId, cancellationToken).ConfigureAwait(false),
            await NameAsync(request.VerifiedByUserId, cancellationToken).ConfigureAwait(false),
            await NameAsync(request.CarrierRecordedByUserId, cancellationToken).ConfigureAwait(false),
            await NameAsync(request.ReceivedByUserId, cancellationToken).ConfigureAwait(false),
            await NameAsync(request.AccountedByUserId, cancellationToken).ConfigureAwait(false));
        return kind == TransferDocumentKinds.TemporaryRecord
            ? TransferDocuments.TemporaryRecord(request, people, offset)
            : TransferDocuments.DispatchVoucher(request, people, offset);
    }

    private async Task<string?> NameAsync(Guid? userId, CancellationToken ct) =>
        userId is { } id ? (await identity.FindUserAsync(id, ct).ConfigureAwait(false))?.DisplayName : null;
}
