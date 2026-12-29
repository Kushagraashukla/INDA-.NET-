using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;
using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

/// <summary>Print-ready W3 documents. Every value comes from the recorded request; nothing is typed in at print time.</summary>
public sealed class ReturnQueries(ReturnRequestService service, IIdentityData identity, IAdministrationReader administration)
{
    /// <summary>The return voucher (any request that has been received) for a request id, or the clearance certificate for a person id (only when nothing is outstanding).</summary>
    public async Task<string> DocumentAsync(string kind, Guid id, CancellationToken cancellationToken)
    {
        Guard.Rule(ReturnDocumentKinds.All.Contains(kind), "ret.document.kind", "This is not a document of the return workflow.");
        if (kind == ReturnDocumentKinds.ClearanceCertificate)
        {
            var offset = await administration.GetUtcOffsetAsync(cancellationToken).ConfigureAwait(false);
            var status = await service.ClearanceAsync(id, cancellationToken).ConfigureAwait(false);
            Guard.Rule(status.Cleared, "ret.clearance.outstanding", "The clearance certificate is not available while any item issued to the soldier is outstanding.");
            return ReturnDocuments.ClearanceCertificate(status, offset);
        }

        var request = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
        Guard.Rule(
            request.StatusCode is not (ReturnRequestStatuses.Requested or ReturnRequestStatuses.Presented or ReturnRequestStatuses.Cancelled),
            "ret.document.not_received",
            "The return voucher exists once the items have been received.");
        var voucherOffset = await administration.GetUtcOffsetAsync(cancellationToken).ConfigureAwait(false);
        return ReturnDocuments.ReturnVoucher(
            request,
            new ReturnVoucherPeople(
                await NameAsync(request.RequestedByUserId, cancellationToken).ConfigureAwait(false),
                await NameAsync(request.ReceivedByUserId, cancellationToken).ConfigureAwait(false),
                await NameAsync(request.VerifiedByUserId, cancellationToken).ConfigureAwait(false),
                await NameAsync(request.AccountedByUserId, cancellationToken).ConfigureAwait(false)),
            voucherOffset);
    }

    private async Task<string?> NameAsync(Guid? userId, CancellationToken cancellationToken) =>
        userId is { } id ? (await identity.FindUserAsync(id, cancellationToken).ConfigureAwait(false))?.DisplayName : null;
}
