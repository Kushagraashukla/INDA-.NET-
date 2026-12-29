using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Receipts;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Receipts;

/// <summary>
/// Registration of weapons that already physically exist in a store: the Kote NCO enters them, the Kote JCO verifies the whole list, and only after
/// the JCO has approved, printed and confirmed the physically signed verification document are the items posted to stock (an opening-balance
/// document through the ordinary posting engine, with Asset IDs and barcodes from the shared identity service). Nothing here adds stock earlier.
/// </summary>
/// <remarks>
/// Authorization reuses the existing Kote permissions: <c>rcp.enter</c> (NCO) to register, <c>rcp.custody</c> (JCO) to verify, approve and post.
/// Read-only visibility for officers uses <c>rpt.generate</c>. Separation of duties (the submitter cannot approve or post) is enforced here.
/// </remarks>
public sealed class WeaponRegistrationService(
    IWeaponRegistrationData data,
    IReceiptData receipts,
    IInventoryData inventory,
    IOrganizationData organization,
    IAccessControl access,
    IRecordNumbers numbers,
    CatalogueService catalogue,
    AssetIdentityService assetIdentity,
    DocumentService documents,
    WeaponRegistrationQueries queries,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public const string JcoRole = "KOTE_JCO";

    /// <summary>Roles told about completed registrations (the same audience that may read them: those who generate reports for the unit).</summary>
    public static readonly string[] OfficerRoles = ["BN_CO", "KOTE_CO", "BN_2IC", "QUARTERMASTER"];

    public Task<WeaponRegistrationCreated> SubmitAsync(SubmitWeaponRegistration command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
            var key = string.IsNullOrWhiteSpace(command.SubmissionKey) ? null : command.SubmissionKey.Trim();
            if (key is not null && await data.FindBySubmissionKeyAsync(user, key, ct).ConfigureAwait(false) is { } earlier)
            {
                return new WeaponRegistrationCreated(earlier.Id, earlier.RegistrationNumber, true);
            }

            await access.DemandAsync(PermissionCatalog.ReceiptEnter, command.UnitId, ct).ConfigureAwait(false);
            await CheckHeaderAsync(command.UnitId, command.StoreId, command.OwnerUnitId, ct).ConfigureAwait(false);
            await CheckLinesAsync(command.Lines, Guid.Empty, ct).ConfigureAwait(false);

            var now = clock.UtcNow;
            var registration = new WeaponRegistration
            {
                RegistrationNumber = await numbers.NextAsync(RecordSeries.WeaponRegistration, now.Year, ct).ConfigureAwait(false),
                UnitId = command.UnitId,
                StoreId = command.StoreId,
                OwnerUnitId = command.OwnerUnitId,
                AuthorityReference = Guard.Required(command.AuthorityReference, "The authority / order reference"),
                VoucherReference = Guard.Optional(command.VoucherReference),
                Remarks = Guard.Optional(command.Remarks),
                SubmissionKey = key,
                SubmittedByUserId = user,
                SubmittedByName = await data.UserDisplayNameAsync(user, ct).ConfigureAwait(false),
                SubmittedByRole = await data.RoleNamesOfUserAsync(user, ct).ConfigureAwait(false),
                SubmittedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
            };
            data.Add(registration);
            AddLines(registration.Id, command.Lines);
            AddEvent(registration, WeaponRegistrationEvents.Submitted, user, registration.SubmittedByName, $"{command.Lines.Count} weapon(s)");
            await NotifyRolesAsync(registration, [JcoRole], $"WREG-SUBMIT:{registration.Id}:1", "New existing weapon registration requires verification.",
                $"{registration.RegistrationNumber}: {command.Lines.Count} weapon(s) submitted by {registration.SubmittedByName}.", ct).ConfigureAwait(false);
            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            return new WeaponRegistrationCreated(registration.Id, registration.RegistrationNumber, false);
        }, cancellationToken);
    }

    /// <summary>The submitting NCO corrects a returned registration and sends it back to the JCO; the earlier submission stays in the history.</summary>
    public Task CorrectAsync(Guid registrationId, CorrectWeaponRegistration command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var registration = await RequireAsync(registrationId, ct).ConfigureAwait(false);
            var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
            Guard.Rule(registration.SubmittedByUserId == user, "rcp.registration.not_owner", "Only the NCO who submitted this registration can correct it.");
            Guard.Rule(registration.StatusCode == WeaponRegistrationStatuses.Returned, "rcp.registration.state", "Only a registration returned for correction can be changed.");
            await access.DemandAsync(PermissionCatalog.ReceiptEnter, registration.UnitId, ct).ConfigureAwait(false);
            await CheckHeaderAsync(registration.UnitId, command.StoreId, command.OwnerUnitId, ct).ConfigureAwait(false);
            await CheckLinesAsync(command.Lines, registration.Id, ct).ConfigureAwait(false);

            foreach (var old in await data.LinesAsync(registration.Id, ct).ConfigureAwait(false))
            {
                data.Remove(old);
            }

            AddLines(registration.Id, command.Lines);
            registration.StoreId = command.StoreId;
            registration.OwnerUnitId = command.OwnerUnitId;
            registration.AuthorityReference = Guard.Required(command.AuthorityReference, "The authority / order reference");
            registration.VoucherReference = Guard.Optional(command.VoucherReference);
            registration.Remarks = Guard.Optional(command.Remarks);
            registration.Revision++;
            registration.StatusCode = WeaponRegistrationStatuses.PendingVerification;
            registration.DecisionByUserId = null;
            registration.DecisionAt = null;
            registration.UpdatedAt = clock.UtcNow;
            AddEvent(registration, WeaponRegistrationEvents.Resubmitted, user, registration.SubmittedByName, $"Revision {registration.Revision}: {command.Lines.Count} weapon(s)");
            await NotifyRolesAsync(registration, [JcoRole], $"WREG-SUBMIT:{registration.Id}:{registration.Revision}", "New existing weapon registration requires verification.",
                $"{registration.RegistrationNumber} (revision {registration.Revision}) was corrected by {registration.SubmittedByName}.", ct).ConfigureAwait(false);
            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);
    }

    public Task ApproveAsync(Guid registrationId, WeaponRegistrationDecision decision, CancellationToken cancellationToken) =>
        DecideAsync(registrationId, decision, WeaponRegistrationStatuses.Approved, WeaponRegistrationEvents.Approved, requireRemarks: false, cancellationToken);

    public Task RejectAsync(Guid registrationId, WeaponRegistrationDecision decision, CancellationToken cancellationToken) =>
        DecideAsync(registrationId, decision, WeaponRegistrationStatuses.Rejected, WeaponRegistrationEvents.Rejected, requireRemarks: true, cancellationToken);

    public Task ReturnAsync(Guid registrationId, WeaponRegistrationDecision decision, CancellationToken cancellationToken) =>
        DecideAsync(registrationId, decision, WeaponRegistrationStatuses.Returned, WeaponRegistrationEvents.Returned, requireRemarks: true, cancellationToken);

    private Task DecideAsync(Guid registrationId, WeaponRegistrationDecision decision, string newStatus, string eventCode, bool requireRemarks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var registration = await RequireAsync(registrationId, ct).ConfigureAwait(false);
            var store = await RequireStoreAsync(registration.StoreId, ct).ConfigureAwait(false);
            await access.DemandAsync(PermissionCatalog.ReceiptCustody, store.UnitId, ct).ConfigureAwait(false);
            var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
            Guard.Rule(registration.SubmittedByUserId != user, "rcp.registration.self_decision", "You submitted this registration, so you cannot verify it. Another JCO must.");
            Guard.Rule(registration.StatusCode == WeaponRegistrationStatuses.PendingVerification, "rcp.registration.state", "This registration is not waiting for verification.");
            var remarks = Guard.Optional(decision.Remarks);
            Guard.Rule(!requireRemarks || remarks is not null, "rcp.registration.remarks", "Give the reason in the remarks.");

            var now = clock.UtcNow;
            registration.StatusCode = newStatus;
            registration.DecisionByUserId = user;
            registration.DecisionAt = now;
            registration.DecisionRemarks = remarks;
            registration.UpdatedAt = now;
            var actor = await data.UserDisplayNameAsync(user, ct).ConfigureAwait(false);
            AddEvent(registration, eventCode, user, actor, remarks);
            if (newStatus == WeaponRegistrationStatuses.Approved)
            {
                await NotifyRolesAsync(registration, [JcoRole], $"WREG-APPROVED:{registration.Id}", "Registration approved. Print, sign and confirm the verification document to post stock.",
                    $"{registration.RegistrationNumber} was approved by {actor}.", ct).ConfigureAwait(false);
            }
            else
            {
                var title = newStatus == WeaponRegistrationStatuses.Returned ? "Registration returned for correction." : "Registration rejected.";
                await NotifyUserAsync(registration, registration.SubmittedByUserId, $"WREG-{eventCode}:{registration.Id}:{registration.Revision}", title,
                    $"{registration.RegistrationNumber}: {remarks}", ct).ConfigureAwait(false);
            }

            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// The printable verification document. Generating it for an approved registration is recorded (who, when); it is the document the JCO prints and
    /// signs by hand. Posted registrations can be reprinted by anyone who may read them.
    /// </summary>
    public async Task<string> GenerateDocumentAsync(Guid registrationId, CancellationToken cancellationToken)
    {
        var detail = await queries.GetAsync(registrationId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(detail.StatusCode is WeaponRegistrationStatuses.Approved or WeaponRegistrationStatuses.Posted, "rcp.registration.document_state",
            "The verification document is available after the JCO has approved the registration.");
        if (detail.StatusCode == WeaponRegistrationStatuses.Approved)
        {
            Guard.Rule(detail.Actions.Contains(WeaponRegistrationActions.Print), "rcp.registration.document_access", "Only the verifying JCO can generate the document before posting.");
            detail = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var registration = await RequireAsync(registrationId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                registration.DocumentGeneratedByUserId ??= user;
                registration.DocumentGeneratedAt ??= now;
                registration.UpdatedAt = now;
                AddEvent(registration, WeaponRegistrationEvents.DocumentGenerated, user, await data.UserDisplayNameAsync(user, ct).ConfigureAwait(false), null);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return await queries.GetAsync(registrationId, ct).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
        }

        return WeaponRegistrationDocument.Render(detail);
    }

    /// <summary>
    /// "Confirm signed verification and post to stock": records that the printed document has been signed by hand (the application cannot verify a
    /// signature) and posts the items. Everything happens in one transaction; a repeat after success changes nothing.
    /// </summary>
    public Task<WeaponRegistrationCreated> ConfirmSignedAndPostAsync(Guid registrationId, ConfirmSignedRegistration command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var registration = await RequireAsync(registrationId, ct).ConfigureAwait(false);
            if (registration.StatusCode == WeaponRegistrationStatuses.Posted)
            {
                return new WeaponRegistrationCreated(registration.Id, registration.RegistrationNumber, true);
            }

            var store = await RequireStoreAsync(registration.StoreId, ct).ConfigureAwait(false);
            await access.DemandAsync(PermissionCatalog.ReceiptCustody, store.UnitId, ct).ConfigureAwait(false);
            Guard.Rule(store.IsActive, "rcp.registration.store_inactive", $"Store {store.StoreCode} is no longer active, so stock cannot be posted there.");
            var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
            Guard.Rule(registration.SubmittedByUserId != user, "rcp.registration.self_decision", "You submitted this registration, so you cannot post it. Another JCO must.");
            Guard.Rule(registration.StatusCode == WeaponRegistrationStatuses.Approved, "rcp.registration.state", "Only an approved registration can be posted.");
            Guard.Rule(registration.DocumentGeneratedAt is not null, "rcp.registration.print_first", "Open and print the verification document first, have it signed, then confirm.");
            Guard.Rule(store.CustodianAppointmentId is not null, "rcp.registration.store_custodian",
                $"Store {store.StoreCode} has no custodian appointment. Ask the administrator to set the store's custodian, then confirm again.");

            var now = clock.UtcNow;
            var actor = await data.UserDisplayNameAsync(user, ct).ConfigureAwait(false);
            var lines = (await data.LinesAsync(registration.Id, ct).ConfigureAwait(false)).OrderBy(l => l.LineNo).ToList();
            var inputs = new List<DocumentLineInput>();
            foreach (var line in lines)
            {
                var type = Guard.Found(await inventory.FindItemTypeAsync(line.ItemTypeId, ct).ConfigureAwait(false), "Item type", line.ItemTypeId);
                Guard.Rule(!await inventory.SerialNumberExistsAsync(type.Id, line.SerialNumber, ct).ConfigureAwait(false), "rcp.registration.serial_exists",
                    $"Serial '{line.SerialNumber}' ({type.ItemCode}) has been registered since this was submitted. Return the registration for correction.");
                var itemId = await catalogue.RegisterSerializedItemCoreAsync(type.Id, line.SerialNumber, null, null, null, ct).ConfigureAwait(false);
                var item = Guard.Found(await inventory.FindSerializedItemAsync(itemId, ct).ConfigureAwait(false), "Serialized item", itemId);
                if (line.ConditionCode == WeaponRegistrationConditions.Unserviceable)
                {
                    item.ServiceabilityCode = Serviceabilities.Unserviceable;
                }

                line.SerializedItemId = itemId;
                inputs.Add(new DocumentLineInput(type.Id, 1, SerializedItemId: itemId));
            }

            var document = await documents.CreateDraftAsync(new CreateDocument(
                DocumentKinds.OpeningBalance, registration.UnitId, now, inputs, ToStoreId: registration.StoreId, OwnerUnitId: registration.OwnerUnitId,
                SourceReference: registration.VoucherReference ?? registration.RegistrationNumber, AuthorityReference: registration.AuthorityReference,
                Remarks: $"Registration {registration.RegistrationNumber} of existing weapons"), user, ct).ConfigureAwait(false);
            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            await documents.PostDraftCoreAsync(document.Id, user, ct).ConfigureAwait(false);
            await assetIdentity.EnsureForItemsAsync(lines.Select(l => l.SerializedItemId!.Value), ct).ConfigureAwait(false);

            registration.SignedConfirmedByUserId = user;
            registration.SignedConfirmedAt = now;
            registration.SignedNote = Guard.Optional(command.Note);
            registration.PostedAt = now;
            registration.PostedDocumentId = document.Id;
            registration.StatusCode = WeaponRegistrationStatuses.Posted;
            registration.UpdatedAt = now;
            AddEvent(registration, WeaponRegistrationEvents.SignedConfirmed, user, actor, registration.SignedNote ?? "Printed verification document confirmed as signed by hand");
            AddEvent(registration, WeaponRegistrationEvents.Posted, user, actor, $"{lines.Count} weapon(s) posted to {store.Name}");
            await NotifyUserAsync(registration, registration.SubmittedByUserId, $"WREG-POSTED:{registration.Id}", "Your weapon registration has been approved and posted to stock.",
                $"{registration.RegistrationNumber}: {lines.Count} weapon(s) are now in {store.Name}.", ct).ConfigureAwait(false);
            await NotifyRolesAsync(registration, OfficerRoles, $"WREG-OFFICERS:{registration.Id}", "New weapons registered in the software.",
                $"{registration.RegistrationNumber}: {lines.Count} weapon(s) already held in {store.Name} were registered.", ct).ConfigureAwait(false);
            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            return new WeaponRegistrationCreated(registration.Id, registration.RegistrationNumber, false);
        }, cancellationToken);
    }

    // ------------------------------------------------------------------ helpers

    private async Task<WeaponRegistration> RequireAsync(Guid id, CancellationToken ct) =>
        Guard.Found(await data.FindAsync(id, ct).ConfigureAwait(false), "Weapon registration", id);

    private async Task<Domain.Modules.Organization.Store> RequireStoreAsync(Guid storeId, CancellationToken ct) =>
        Guard.Found(await organization.FindStoreAsync(storeId, ct).ConfigureAwait(false), "Store", storeId);

    /// <summary>The destination must be an active store of the working unit or one below it, the NCO must be authorized there, and the store needs its custodian appointment.</summary>
    private async Task CheckHeaderAsync(Guid unitId, Guid storeId, Guid ownerUnitId, CancellationToken ct)
    {
        var store = await RequireStoreAsync(storeId, ct).ConfigureAwait(false);
        Guard.Rule(store.IsActive, "rcp.registration.store_inactive", $"Store {store.StoreCode} is not active.");
        Guard.Rule(store.UnitId == unitId || (await organization.GetAncestorIdsAsync(store.UnitId, ct).ConfigureAwait(false)).Contains(unitId),
            "rcp.registration.store_scope", "That store does not belong to your unit or a unit under it.");
        await access.DemandAsync(PermissionCatalog.ReceiptEnter, store.UnitId, ct).ConfigureAwait(false);
        var owner = Guard.Found(await organization.FindUnitAsync(ownerUnitId, ct).ConfigureAwait(false), "Unit", ownerUnitId);
        Guard.Rule(owner.IsActive, "rcp.registration.owner_inactive", $"{owner.Name} is not an active unit.");
        await access.DemandAsync(PermissionCatalog.ReceiptEnter, ownerUnitId, ct).ConfigureAwait(false);
        Guard.Rule(store.CustodianAppointmentId is not null, "rcp.registration.store_custodian",
            $"{store.Name} has no custodian appointment, so stock cannot be posted there. Ask the administrator to set the store's custodian first.");
    }

    private async Task CheckLinesAsync(IReadOnlyList<WeaponRegistrationLineInput> lines, Guid exceptRegistrationId, CancellationToken ct)
    {
        Guard.Rule(lines is { Count: > 0 }, "rcp.registration.lines", "Add at least one weapon.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var n = 0;
        foreach (var line in lines)
        {
            n++;
            var type = Guard.Found(await inventory.FindItemTypeAsync(line.ItemTypeId, ct).ConfigureAwait(false), "Item type", line.ItemTypeId);
            Guard.Rule(type.IsActive, "rcp.registration.inactive", $"Weapon {n}: '{type.ItemCode}' is not active.");
            Guard.Rule(type.IsSerialized, "rcp.registration.not_serialized", $"Weapon {n}: '{type.ItemCode}' is not an individually tracked item, so it cannot be registered by serial number.");
            var serial = Guard.Required(line.SerialNumber, $"Weapon {n}: the serial number");
            Guard.Rule(serial.Length <= 100, "rcp.registration.serial_length", $"Weapon {n}: the serial number is too long.");
            Guard.Rule(WeaponRegistrationConditions.IsKnown(line.ServiceabilityCode), "rcp.registration.condition",
                $"Weapon {n}: the condition must be serviceable or unserviceable.");
            Guard.Rule(seen.Add($"{type.Id}|{serial}"), "rcp.registration.duplicate_in_batch", $"Serial '{serial}' ({type.ItemCode}) is entered twice.");
            Guard.Rule(!await inventory.SerialNumberExistsAsync(type.Id, serial, ct).ConfigureAwait(false), "rcp.registration.serial_exists",
                $"Serial '{serial}' ({type.ItemCode}) is already registered in the inventory.");
            Guard.Rule(!await data.SerialOnOpenRegistrationAsync(type.Id, serial, exceptRegistrationId, ct).ConfigureAwait(false), "rcp.registration.serial_pending",
                $"Serial '{serial}' ({type.ItemCode}) is already on another registration that has not been completed.");
        }
    }

    private void AddLines(Guid registrationId, IReadOnlyList<WeaponRegistrationLineInput> lines)
    {
        var no = 0;
        foreach (var line in lines)
        {
            no++;
            data.Add(new WeaponRegistrationLine
            {
                RegistrationId = registrationId, LineNo = no, ItemTypeId = line.ItemTypeId, SerialNumber = line.SerialNumber.Trim(), ConditionCode = line.ServiceabilityCode,
            });
        }
    }

    private void AddEvent(WeaponRegistration registration, string code, Guid actorUserId, string actorName, string? remarks) =>
        data.Add(new WeaponRegistrationEvent
        {
            RegistrationId = registration.Id, EventCode = code, ActorUserId = actorUserId, ActorName = actorName, OccurredAt = clock.UtcNow, Remarks = remarks,
        });

    private async Task NotifyRolesAsync(WeaponRegistration registration, string[] roles, string dedupeKey, string title, string message, CancellationToken ct)
    {
        if (await receipts.NotificationExistsAsync(dedupeKey, ct).ConfigureAwait(false))
        {
            return;
        }

        var day = DateOnly.FromDateTime(clock.UtcNow);
        var recipients = new HashSet<Guid>();
        foreach (var role in roles)
        {
            recipients.UnionWith(await receipts.RoleHolderUserIdsAsync(role, registration.UnitId, day, ct).ConfigureAwait(false));
        }

        AddNotification(registration, recipients, dedupeKey, title, message);
    }

    private async Task NotifyUserAsync(WeaponRegistration registration, Guid userId, string dedupeKey, string title, string message, CancellationToken ct)
    {
        if (await receipts.NotificationExistsAsync(dedupeKey, ct).ConfigureAwait(false))
        {
            return;
        }

        AddNotification(registration, [userId], dedupeKey, title, message);
    }

    private void AddNotification(WeaponRegistration registration, IEnumerable<Guid> recipients, string dedupeKey, string title, string message)
    {
        var notification = new Notification
        {
            NotificationTypeCode = NotificationTypes.General, SeverityCode = NotificationSeverities.Info, UnitId = registration.UnitId, Title = title, Message = message,
            SubjectType = WeaponRegistrationQueries.SubjectType, SubjectId = registration.Id.ToString(), DedupeKey = dedupeKey, CreatedAt = clock.UtcNow,
        };
        receipts.Add(notification);
        foreach (var recipient in recipients)
        {
            receipts.Add(new NotificationRecipient { NotificationId = notification.Id, UserId = recipient });
        }
    }
}
