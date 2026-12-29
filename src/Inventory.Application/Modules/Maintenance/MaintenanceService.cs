using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Personnel;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Maintenance;

/// <summary>Persistence port of the Maintenance module (tracked entities).</summary>
public interface IMaintenanceData
{
    Task<InspectionType?> FindInspectionTypeAsync(Guid id, CancellationToken cancellationToken);

    Task<InspectionType?> FindInspectionTypeByCodeAsync(string typeCode, CancellationToken cancellationToken);

    Task<ChecklistTemplate?> FindTemplateAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChecklistTemplate>> GetTemplateVersionsAsync(string templateCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChecklistItem>> GetChecklistItemsAsync(Guid templateId, CancellationToken cancellationToken);

    Task<InspectionSchedule?> FindScheduleAsync(Guid id, CancellationToken cancellationToken);

    Task<Inspection?> FindInspectionAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<InspectionItem>> GetInspectionItemsAsync(Guid inspectionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<InspectionResponse>> GetResponsesAsync(Guid inspectionItemId, CancellationToken cancellationToken);

    Task<InspectionItem?> FindInspectionItemAsync(Guid id, CancellationToken cancellationToken);

    Task<Defect?> FindDefectAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Defect>> GetCaseDefectsAsync(Guid caseId, CancellationToken cancellationToken);

    Task<MaintenanceCase?> FindCaseAsync(Guid id, CancellationToken cancellationToken);

    Task<Condemnation?> FindCondemnationAsync(Guid id, CancellationToken cancellationToken);

    Task<TrainingFiring?> FindFiringAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The proposal for the item that is awaiting approval or approved (at most one).</summary>
    Task<Condemnation?> FindLiveCondemnationAsync(Guid serializedItemId, CancellationToken cancellationToken);

    void Add(object entity);
}

public sealed record ChecklistResponseInput(Guid ChecklistItemId, string? ResponseCode, string? ResponseText = null, string? Remarks = null);

public sealed record CreateInspection(
    Guid InspectionTypeId,
    Guid UnitId,
    DateTime InspectedAt,
    Guid? TemplateId = null,
    Guid? ScheduleId = null,
    Guid? StoreId = null,
    Guid? InspectorPersonId = null,
    Guid? SupervisorPersonId = null,
    string? SourceReference = null,
    string? Remarks = null);

public sealed record ReportDefect(
    Guid SerializedItemId,
    string Description,
    DateTime DetectedAt,
    string SourceCode,
    Guid? SourceDocumentLineId = null,
    Guid? SourceInspectionItemId = null,
    Guid? DefectTypeValueId = null,
    Guid? ReportedByPersonId = null);

/// <summary>
/// Maintenance and inspection records (DATABASE_DESIGN §4.9, CR-12): configurable inspection types,
/// versioned checklists (editable only as drafts), periodic schedules, inspections with checklist
/// answers and approval, defects and repair cases with an approved return to service. Administrative
/// records only: no technical or handling procedures are stored or seeded.
/// </summary>
public sealed class MaintenanceService(
    IMaintenanceData data,
    IInventoryData inventory,
    ITransactionData transactions,
    IAccessControl access,
    IPersonnelData personnel,
    ApprovalService approvals,
    IRecordNumbers numbers,
    IAdministrationReader administration,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public async Task<Guid> CreateInspectionTypeAsync(string typeCode, string name, int? frequencyMonths, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.MaintenanceManage, cancellationToken).ConfigureAwait(false);
        Guard.Rule(frequencyMonths is null or > 0, "mnt.type.frequency", "The frequency must be a positive number of months.");
        var type = new InspectionType
        {
            TypeCode = Guard.Required(typeCode, "Type code"),
            Name = Guard.Required(name, "Name"),
            FrequencyMonths = frequencyMonths,
            IsEventBased = frequencyMonths is null,
        };
        data.Add(type);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return type.Id;
    }

    /// <summary>New DRAFT template; an existing code gets the next version, so past answers keep their version.</summary>
    public async Task<Guid> CreateTemplateAsync(string templateCode, Guid inspectionTypeId, Guid? itemCategoryId, string name, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.MaintenanceManage, cancellationToken).ConfigureAwait(false);
        var code = Guard.Required(templateCode, "Template code");
        Guard.Found(await data.FindInspectionTypeAsync(inspectionTypeId, cancellationToken).ConfigureAwait(false), "Inspection type", inspectionTypeId);
        var versions = await data.GetTemplateVersionsAsync(code, cancellationToken).ConfigureAwait(false);
        var template = new ChecklistTemplate
        {
            TemplateCode = code,
            VersionNo = versions.Count == 0 ? 1 : versions.Max(v => v.VersionNo) + 1,
            InspectionTypeId = inspectionTypeId,
            ItemCategoryId = itemCategoryId,
            Name = Guard.Required(name, "Name"),
        };
        data.Add(template);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return template.Id;
    }

    public async Task<Guid> AddChecklistItemAsync(Guid templateId, string parameterText, string responseTypeCode, bool isMandatory, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.MaintenanceManage, cancellationToken).ConfigureAwait(false);
        var template = Guard.Found(await data.FindTemplateAsync(templateId, cancellationToken).ConfigureAwait(false), "Checklist template", templateId);
        Guard.Rule(template.StatusCode == TemplateStatuses.Draft, "mnt.template.not_draft", "Only a draft template can be changed; create a new version.");
        Guard.Rule(ChecklistResponseTypes.All.Contains(responseTypeCode), "mnt.checklist.response_type", "Unknown response type.");
        var items = await data.GetChecklistItemsAsync(templateId, cancellationToken).ConfigureAwait(false);
        var item = new ChecklistItem
        {
            TemplateId = templateId,
            ItemNo = items.Count == 0 ? 1 : items.Max(i => i.ItemNo) + 1,
            ParameterText = Guard.Required(parameterText, "Parameter"),
            ResponseTypeCode = responseTypeCode,
            IsMandatory = isMandatory,
        };
        data.Add(item);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return item.Id;
    }

    /// <summary>DRAFT → ACTIVE; the previously active version of the same code is retired.</summary>
    public async Task ActivateTemplateAsync(Guid templateId, DateOnly effectiveFrom, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.MaintenanceManage, cancellationToken).ConfigureAwait(false);
        var template = Guard.Found(await data.FindTemplateAsync(templateId, cancellationToken).ConfigureAwait(false), "Checklist template", templateId);
        Guard.Rule(template.StatusCode == TemplateStatuses.Draft, "mnt.template.not_draft", "Only a draft template can be activated.");
        Guard.Rule((await data.GetChecklistItemsAsync(templateId, cancellationToken).ConfigureAwait(false)).Count > 0, "mnt.template.empty", "A template needs at least one parameter.");
        foreach (var active in (await data.GetTemplateVersionsAsync(template.TemplateCode, cancellationToken).ConfigureAwait(false))
                     .Where(v => v.StatusCode == TemplateStatuses.Active))
        {
            active.StatusCode = TemplateStatuses.Retired;
        }

        template.StatusCode = TemplateStatuses.Active;
        template.EffectiveFrom = effectiveFrom;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid> CreateScheduleAsync(Guid inspectionTypeId, Guid unitId, Guid? storeId, Guid? itemCategoryId, DateOnly nextDueDate, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.MaintenanceManage, unitId, cancellationToken).ConfigureAwait(false);
        var type = Guard.Found(await data.FindInspectionTypeAsync(inspectionTypeId, cancellationToken).ConfigureAwait(false), "Inspection type", inspectionTypeId);
        Guard.Rule(!type.IsEventBased, "mnt.schedule.event_based", "Event-based inspection types cannot be scheduled.");
        var schedule = new InspectionSchedule
        {
            InspectionTypeId = inspectionTypeId, UnitId = unitId, StoreId = storeId, ItemCategoryId = itemCategoryId, NextDueDate = nextDueDate,
        };
        data.Add(schedule);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return schedule.Id;
    }

    public Task<Guid> CreateInspectionAsync(CreateInspection command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.MaintenanceRecord, command.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                Guard.Rule(command.InspectedAt.ToUniversalTime() <= now, "mnt.inspection.future", "The inspection time cannot be in the future.");
                Guard.Found(await data.FindInspectionTypeAsync(command.InspectionTypeId, ct).ConfigureAwait(false), "Inspection type", command.InspectionTypeId);
                if (command.TemplateId is { } templateId)
                {
                    var template = Guard.Found(await data.FindTemplateAsync(templateId, ct).ConfigureAwait(false), "Checklist template", templateId);
                    Guard.Rule(template.StatusCode == TemplateStatuses.Active, "mnt.template.not_active", "Only an active checklist template can be used.");
                    // SOP 7.1 is the shared checklist across all SOP section 7 inspection types unless a type-specific checklist is used.
                    Guard.Rule(
                        template.InspectionTypeId == command.InspectionTypeId || template.TemplateCode == SopStarterService.TemplateCode,
                        "mnt.template.type",
                        "The template belongs to another inspection type.");
                }

                if (command.ScheduleId is { } scheduleId)
                {
                    var schedule = Guard.Found(await data.FindScheduleAsync(scheduleId, ct).ConfigureAwait(false), "Schedule", scheduleId);
                    Guard.Rule(schedule.InspectionTypeId == command.InspectionTypeId, "mnt.schedule.type", "The schedule is for another inspection type.");
                }

                var year = (await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false)).Year;
                var inspection = new Inspection
                {
                    InspectionNumber = await numbers.NextAsync(RecordSeries.Inspection, year, ct).ConfigureAwait(false),
                    InspectionTypeId = command.InspectionTypeId,
                    TemplateId = command.TemplateId,
                    ScheduleId = command.ScheduleId,
                    UnitId = command.UnitId,
                    StoreId = command.StoreId,
                    InspectedAt = command.InspectedAt.ToUniversalTime(),
                    CreatedAt = now,
                    InspectorPersonId = command.InspectorPersonId,
                    SupervisorPersonId = command.SupervisorPersonId,
                    RecordedByUserId = user,
                    SourceReference = Guard.Optional(command.SourceReference),
                    Remarks = Guard.Optional(command.Remarks),
                };
                data.Add(inspection);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return inspection.Id;
            },
            cancellationToken);
    }

    /// <summary>Records one item or lot of a DRAFT inspection with its checklist answers.</summary>
    public async Task<Guid> RecordInspectionItemAsync(
        Guid inspectionId, Guid? serializedItemId, Guid? lotId, string resultCode, IReadOnlyList<ChecklistResponseInput> responses, string? remarks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(responses);
        var inspection = Guard.Found(await data.FindInspectionAsync(inspectionId, cancellationToken).ConfigureAwait(false), "Inspection", inspectionId);
        await access.DemandAsync(PermissionCatalog.MaintenanceRecord, inspection.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(inspection.StatusCode == InspectionStatuses.Draft, "mnt.inspection.not_draft", "Only a draft inspection can be changed.");
        Guard.Rule((serializedItemId is null) != (lotId is null), "mnt.inspection.subject", "Record either a serialized item or a lot.");
        Guard.Rule(InspectionResults.All.Contains(resultCode), "mnt.inspection.result", "Unknown inspection result.");

        var parameters = inspection.TemplateId is { } templateId
            ? (await data.GetChecklistItemsAsync(templateId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id)
            : [];
        var item = new InspectionItem { InspectionId = inspectionId, SerializedItemId = serializedItemId, LotId = lotId, ResultCode = resultCode, Remarks = Guard.Optional(remarks) };
        data.Add(item);
        foreach (var response in responses)
        {
            Guard.Rule(parameters.TryGetValue(response.ChecklistItemId, out var parameter), "mnt.response.parameter", "The parameter is not on the inspection's checklist.");
            Guard.Rule(IsValidAnswer(parameter!, response), "mnt.response.value", $"Parameter {parameter!.ItemNo}: the answer does not fit its response type.");
            data.Add(new InspectionResponse
            {
                InspectionItemId = item.Id,
                ChecklistItemId = response.ChecklistItemId,
                ResponseCode = response.ResponseCode,
                ResponseText = Guard.Optional(response.ResponseText),
                Remarks = Guard.Optional(response.Remarks),
            });
        }

        if (resultCode != InspectionResults.NotInspected)
        {
            var answered = responses.Select(r => r.ChecklistItemId).ToHashSet();
            var missing = parameters.Values.Where(p => p.IsMandatory && !answered.Contains(p.Id)).Select(p => p.ItemNo).ToList();
            Guard.Rule(missing.Count == 0, "mnt.response.mandatory", $"Mandatory parameters not answered: {string.Join(", ", missing)}.");
        }

        // W11 to W4: an item found defective at an inspection is reported as a defect straight away, so the Kote NCO sees it on the
        // Faulty item and repair desk (W4 "when: ... or an inspection finds one"). An issued item is taken back through W3 first.
        if (resultCode == InspectionResults.Defective && serializedItemId is { } defectiveItemId)
        {
            data.Add(new Defect
            {
                DefectNumber = await numbers.NextAsync(RecordSeries.Defect, clock.UtcNow.Year, cancellationToken).ConfigureAwait(false),
                SerializedItemId = defectiveItemId,
                Description = Guard.Optional(remarks) ?? $"Found defective at inspection {inspection.InspectionNumber}.",
                DetectedAt = inspection.InspectedAt.ToUniversalTime(),
                SourceCode = DefectSources.Inspection,
                SourceInspectionItemId = item.Id,
            });
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return item.Id;
    }

    /// <summary>Submits a DRAFT inspection for approval (<c>MNT.INSPECTION</c>); approved at once when no approval applies.</summary>
    public Task<string> SubmitInspectionAsync(Guid inspectionId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var inspection = Guard.Found(await data.FindInspectionAsync(inspectionId, ct).ConfigureAwait(false), "Inspection", inspectionId);
                await access.DemandAsync(PermissionCatalog.MaintenanceRecord, inspection.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(inspection.StatusCode == InspectionStatuses.Draft, "mnt.inspection.not_draft", "Only a draft inspection can be submitted.");
                Guard.Rule((await data.GetInspectionItemsAsync(inspectionId, ct).ConfigureAwait(false)).Count > 0, "mnt.inspection.empty", "Record at least one item first.");
                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.Inspection, ApprovalSubjects.Inspection, inspection.Id, inspection.InspectionNumber, inspection.UnitId, user),
                    ct).ConfigureAwait(false);
                if (request is null)
                {
                    await InspectionApprovalHandler.ApproveAsync(data, inspection, ct).ConfigureAwait(false);
                }
                else
                {
                    inspection.StatusCode = InspectionStatuses.Submitted;
                    inspection.ApprovalRequestId = request.Id;
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return inspection.StatusCode;
            },
            cancellationToken);

    /// <summary>Records a defect on a serialized item from a duty/return line, an inspection item or another source.</summary>
    public Task<Guid> ReportDefectAsync(ReportDefect command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var item = Guard.Found(await inventory.FindSerializedItemAsync(command.SerializedItemId, ct).ConfigureAwait(false), "Serialized item", command.SerializedItemId);
                Guard.Rule(DefectSources.All.Contains(command.SourceCode), "mnt.defect.source", "Unknown defect source.");
                Guard.Rule(
                    (command.SourceCode == DefectSources.DutyReturn) == (command.SourceDocumentLineId is not null)
                    && (command.SourceCode == DefectSources.Inspection) == (command.SourceInspectionItemId is not null),
                    "mnt.defect.source",
                    "Give the source line or inspection item that matches the source.");
                Guid unitId;
                Guid? holderPersonId = null;
                if (command.SourceDocumentLineId is { } lineId)
                {
                    var line = Guard.Found(await transactions.FindLineAsync(lineId, ct).ConfigureAwait(false), "Document line", lineId);
                    var document = await transactions.FindDocumentAsync(line.DocumentId, ct).ConfigureAwait(false);
                    Guard.Rule(line.SerializedItemId == item.Id, "mnt.defect.source_item", "The source line is for another item.");
                    Guard.Rule(
                        document?.DocumentKindCode is DocumentKinds.DutyIn or DocumentKinds.Return,
                        "mnt.defect.source_kind",
                        "A returned-item defect must reference a duty-in or return line.");
                    unitId = document!.UnitId;
                }
                else if (command.SourceInspectionItemId is { } inspectionItemId)
                {
                    var inspectionItem = Guard.Found(await data.FindInspectionItemAsync(inspectionItemId, ct).ConfigureAwait(false), "Inspection item", inspectionItemId);
                    Guard.Rule(inspectionItem.SerializedItemId == item.Id, "mnt.defect.source_item", "The inspection item is for another item.");
                    unitId = (await data.FindInspectionAsync(inspectionItem.InspectionId, ct).ConfigureAwait(false))!.UnitId;
                }
                else
                {
                    // Other sources: the unit that owns the item now (from the holdings projection), so a unit's own
                    // maintenance staff can report it; an item with no holding needs installation-wide rights.
                    var holding = (await transactions.FindHoldingsAsync(new HoldingQuery(item.ItemTypeId, item.Id, null), ct).ConfigureAwait(false)).FirstOrDefault();
                    unitId = holding?.OwnerUnitId ?? Guid.Empty;
                    holderPersonId = holding?.AssignedPersonId;
                }

                if (unitId == Guid.Empty)
                {
                    await access.DemandInstallationWideAsync(PermissionCatalog.MaintenanceRecord, ct).ConfigureAwait(false);
                }
                else
                {
                    await DemandReportAsync(unitId, holderPersonId, ct).ConfigureAwait(false);
                }

                var defect = new Defect
                {
                    DefectNumber = await numbers.NextAsync(RecordSeries.Defect, clock.UtcNow.Year, ct).ConfigureAwait(false),
                    SerializedItemId = item.Id,
                    DefectTypeValueId = command.DefectTypeValueId,
                    Description = Guard.Required(command.Description, "Description"),
                    DetectedAt = command.DetectedAt.ToUniversalTime(),
                    SourceCode = command.SourceCode,
                    SourceDocumentLineId = command.SourceDocumentLineId,
                    SourceInspectionItemId = command.SourceInspectionItemId,
                    ReportedByPersonId = command.ReportedByPersonId,
                };
                data.Add(defect);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return defect.Id;
            },
            cancellationToken);
    }

    /// <summary>
    /// Opens a repair case for an item (one open case per item) and links open defects; the item is
    /// marked UNDER_MAINTENANCE until the case closes.
    /// </summary>
    public Task<Guid> OpenCaseAsync(Guid serializedItemId, IReadOnlyList<Guid> defectIds, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await DemandForItemAsync(serializedItemId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var item = Guard.Found(await inventory.FindSerializedItemAsync(serializedItemId, ct).ConfigureAwait(false), "Serialized item", serializedItemId);
                var now = clock.UtcNow;
                var maintenanceCase = new MaintenanceCase
                {
                    CaseNumber = await numbers.NextAsync(RecordSeries.MaintenanceCase, now.Year, ct).ConfigureAwait(false),
                    SerializedItemId = item.Id,
                    OpenedAt = now,
                    OpenedByUserId = user,
                };
                data.Add(maintenanceCase);
                foreach (var defectId in defectIds)
                {
                    var defect = Guard.Found(await data.FindDefectAsync(defectId, ct).ConfigureAwait(false), "Defect", defectId);
                    Guard.Rule(defect.SerializedItemId == item.Id && defect.StatusCode == DefectStatuses.Open, "mnt.case.defect", "Only open defects of this item can be linked.");
                    defect.CaseId = maintenanceCase.Id;
                    defect.StatusCode = DefectStatuses.InMaintenance;
                }

                item.ServiceabilityCode = Serviceabilities.UnderMaintenance;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return maintenanceCase.Id;
            },
            cancellationToken);

    /// <summary>Appends an administrative history entry (no technical procedures); an OPEN case becomes IN_PROGRESS.</summary>
    public async Task AddCaseEntryAsync(Guid caseId, DateTime entryAt, Guid? personId, string entryText, CancellationToken cancellationToken)
    {
        var maintenanceCase = Guard.Found(await data.FindCaseAsync(caseId, cancellationToken).ConfigureAwait(false), "Maintenance case", caseId);
        await DemandForItemAsync(maintenanceCase.SerializedItemId, cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        Guard.Rule(maintenanceCase.StatusCode is CaseStatuses.Open or CaseStatuses.InProgress, "mnt.case.not_open", "Entries can only be added while the case is open.");
        data.Add(new CaseEntry
        {
            CaseId = caseId, EntryAt = entryAt.ToUniversalTime(), PersonId = personId, EntryText = Guard.Required(entryText, "Entry"),
            RecordedByUserId = user, CreatedAt = clock.UtcNow,
        });
        maintenanceCase.StatusCode = CaseStatuses.InProgress;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Asks for return to service (<c>MNT.RETURN_TO_SERVICE</c>); the case closes serviceable only when another user approves.</summary>
    public Task<Guid> RequestReturnToServiceAsync(Guid caseId, string outcomeRemarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var maintenanceCase = Guard.Found(await data.FindCaseAsync(caseId, ct).ConfigureAwait(false), "Maintenance case", caseId);
                await DemandForItemAsync(maintenanceCase.SerializedItemId, ct, PermissionCatalog.MaintenanceCertify).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(maintenanceCase.StatusCode is CaseStatuses.Open or CaseStatuses.InProgress, "mnt.case.not_open", "The case is not open.");
                var unitId = await UnitOfItemAsync(maintenanceCase.SerializedItemId, ct).ConfigureAwait(false);
                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.ReturnToService, ApprovalSubjects.MaintenanceCase, maintenanceCase.Id, maintenanceCase.CaseNumber, unitId, user),
                    ct).ConfigureAwait(false);
                Guard.Rule(request is not null, "mnt.case.approval_required", "Return to service always needs an approval rule that requires approval.");
                maintenanceCase.StatusCode = CaseStatuses.AwaitingApproval;
                maintenanceCase.ReturnToServiceRequestId = request!.Id;
                maintenanceCase.OutcomeRemarks = Guard.Required(outcomeRemarks, "Outcome");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return request.Id;
            },
            cancellationToken);

    /// <summary>Closes a case as not rectifiable: the item becomes UNSERVICEABLE and its defects NOT_RECTIFIABLE.</summary>
    public async Task CloseNotRectifiableAsync(Guid caseId, string outcomeRemarks, CancellationToken cancellationToken)
    {
        var maintenanceCase = Guard.Found(await data.FindCaseAsync(caseId, cancellationToken).ConfigureAwait(false), "Maintenance case", caseId);
        await DemandForItemAsync(maintenanceCase.SerializedItemId, cancellationToken, PermissionCatalog.MaintenanceCertify).ConfigureAwait(false);
        Guard.Rule(maintenanceCase.StatusCode is CaseStatuses.Open or CaseStatuses.InProgress, "mnt.case.not_open", "The case is not open.");
        maintenanceCase.StatusCode = CaseStatuses.ClosedNotRectifiable;
        maintenanceCase.ClosedAt = clock.UtcNow;
        maintenanceCase.OutcomeRemarks = Guard.Required(outcomeRemarks, "Outcome");
        await CaseApprovalHandler.CloseAsync(data, inventory, maintenanceCase, Serviceabilities.Unserviceable, DefectStatuses.NotRectifiable, cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// W-06: proposes condemnation of an unserviceable item. Only a technical authority (<c>mnt.certify</c>) may propose; the
    /// decision goes through the approval chain (<c>MNT.CONDEMNATION</c>) and cannot be made by the proposer.
    /// </summary>
    public Task<Guid> ProposeCondemnationAsync(Guid serializedItemId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await DemandForItemAsync(serializedItemId, ct, PermissionCatalog.MaintenanceCertify).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var item = Guard.Found(await inventory.FindSerializedItemAsync(serializedItemId, ct).ConfigureAwait(false), "Serialized item", serializedItemId);
                Guard.Rule(item.ServiceabilityCode == Serviceabilities.Unserviceable, "mnt.condemn.serviceable", "Only an unserviceable item can be proposed for condemnation.");
                Guard.Rule(await data.FindLiveCondemnationAsync(item.Id, ct).ConfigureAwait(false) is null, "mnt.condemn.exists", "This item already has a condemnation proposal.");
                var unitId = await UnitOfItemAsync(item.Id, ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                var condemnation = new Condemnation
                {
                    CondemnationNumber = await numbers.NextAsync(RecordSeries.Condemnation, now.Year, ct).ConfigureAwait(false),
                    SerializedItemId = item.Id,
                    Reason = Guard.Required(reason, "Reason"),
                    ProposedAt = now,
                    ProposedByUserId = user,
                };
                data.Add(condemnation);
                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.Condemnation, ApprovalSubjects.Condemnation, condemnation.Id, condemnation.CondemnationNumber, unitId, user),
                    ct).ConfigureAwait(false);
                Guard.Rule(request is not null, "mnt.condemn.approval_required", "Condemnation always needs an approval rule that requires approval.");
                condemnation.ApprovalRequestId = request!.Id;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return condemnation.Id;
            },
            cancellationToken);

    /// <summary>Scope of an item for approval: the owner unit of its current holding.</summary>
    /// <summary>Maintenance rights on the unit that owns the item now; installation-wide when the item is held nowhere.</summary>
    /// <summary>
    /// Anyone in the chain may report a defect (W4 step 1). <c>mnt.record</c> or <c>mnt.defect.report</c> on the unit that owns the item,
    /// or <c>mnt.defect.report</c> on the unit the soldier it is issued to is posted in (the Company Havildar reports a soldier's item,
    /// which the issuing battalion owns).
    /// </summary>
    private async Task DemandReportAsync(Guid ownerUnitId, Guid? holderPersonId, CancellationToken cancellationToken)
    {
        foreach (var permission in new[] { PermissionCatalog.DefectReport, PermissionCatalog.MaintenanceRecord })
        {
            try
            {
                await access.DemandAsync(permission, ownerUnitId, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (AccessDeniedException)
            {
                // try the next permission, then the soldier's own unit
            }
        }

        if (holderPersonId is { } person && await personnel.GetCurrentUnitIdAsync(person, cancellationToken).ConfigureAwait(false) is { } postedIn)
        {
            await access.DemandAsync(PermissionCatalog.DefectReport, postedIn, cancellationToken).ConfigureAwait(false);
            return;
        }

        await access.DemandAsync(PermissionCatalog.MaintenanceRecord, ownerUnitId, cancellationToken).ConfigureAwait(false);
    }

    private async Task DemandForItemAsync(Guid serializedItemId, CancellationToken cancellationToken, string permission = PermissionCatalog.MaintenanceRecord)
    {
        var item = Guard.Found(await inventory.FindSerializedItemAsync(serializedItemId, cancellationToken).ConfigureAwait(false), "Serialized item", serializedItemId);
        var holding = (await transactions.FindHoldingsAsync(new HoldingQuery(item.ItemTypeId, serializedItemId, null), cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (holding is null)
        {
            await access.DemandInstallationWideAsync(permission, cancellationToken).ConfigureAwait(false);
            return;
        }

        await access.DemandAsync(permission, holding.OwnerUnitId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Guid> UnitOfItemAsync(Guid serializedItemId, CancellationToken cancellationToken)
    {
        var item = await inventory.FindSerializedItemAsync(serializedItemId, cancellationToken).ConfigureAwait(false);
        var holdings = await transactions.FindHoldingsAsync(new HoldingQuery(item!.ItemTypeId, serializedItemId, null), cancellationToken).ConfigureAwait(false);
        return holdings.Count > 0
            ? holdings[0].OwnerUnitId
            : throw new BusinessRuleException("mnt.case.not_held", "The item is not held anywhere, so its approving unit is unknown.");
    }

    private static bool IsValidAnswer(ChecklistItem parameter, ChecklistResponseInput response) => parameter.ResponseTypeCode switch
    {
        ChecklistResponseTypes.PassFail => response.ResponseCode is ChecklistResponses.Pass or ChecklistResponses.Fail,
        ChecklistResponseTypes.PassFailNa => response.ResponseCode is not null && ChecklistResponses.All.Contains(response.ResponseCode),
        _ => response.ResponseCode is null && !string.IsNullOrWhiteSpace(response.ResponseText),
    };
}

/// <summary>Approved inspection → APPROVED and its schedule advanced by the type's frequency; rejected → REJECTED.</summary>
public sealed class InspectionApprovalHandler(IMaintenanceData data) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.Inspection;

    public async Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var inspection = Guard.Found(await data.FindInspectionAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Inspection", request.SubjectId);
        await ApproveAsync(data, inspection, cancellationToken).ConfigureAwait(false);
    }

    public async Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var inspection = Guard.Found(await data.FindInspectionAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Inspection", request.SubjectId);
        inspection.StatusCode = InspectionStatuses.Rejected;
    }

    internal static async Task ApproveAsync(IMaintenanceData data, Inspection inspection, CancellationToken cancellationToken)
    {
        inspection.StatusCode = InspectionStatuses.Approved;
        if (inspection.ScheduleId is { } scheduleId
            && await data.FindScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false) is { } schedule
            && await data.FindInspectionTypeAsync(schedule.InspectionTypeId, cancellationToken).ConfigureAwait(false) is { FrequencyMonths: { } months })
        {
            schedule.NextDueDate = schedule.NextDueDate.AddMonths(months);
        }
    }
}

/// <summary>Approved condemnation → APPROVED (the authority for a write-off); rejected → REJECTED so a new proposal can be made.</summary>
public sealed class CondemnationApprovalHandler(IMaintenanceData data, IClock clock) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.Condemnation;

    public Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken) => DecideAsync(request, CondemnationStatuses.Approved, cancellationToken);

    public Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken) => DecideAsync(request, CondemnationStatuses.Rejected, cancellationToken);

    private async Task DecideAsync(ApprovalRequest request, string status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var condemnation = Guard.Found(await data.FindCondemnationAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Condemnation", request.SubjectId);
        condemnation.StatusCode = status;
        condemnation.DecidedAt = clock.UtcNow;
    }
}

/// <summary>Approved return to service → CLOSED_SERVICEABLE, item SERVICEABLE, defects RECTIFIED; rejected → back IN_PROGRESS.</summary>
public sealed class CaseApprovalHandler(IMaintenanceData data, IInventoryData inventory, IClock clock) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.MaintenanceCase;

    public async Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var maintenanceCase = Guard.Found(await data.FindCaseAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Maintenance case", request.SubjectId);
        maintenanceCase.StatusCode = CaseStatuses.ClosedServiceable;
        maintenanceCase.ClosedAt = clock.UtcNow;
        await CloseAsync(data, inventory, maintenanceCase, Serviceabilities.Serviceable, DefectStatuses.Rectified, cancellationToken).ConfigureAwait(false);
    }

    public async Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var maintenanceCase = Guard.Found(await data.FindCaseAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Maintenance case", request.SubjectId);
        maintenanceCase.StatusCode = CaseStatuses.InProgress;
    }

    internal static async Task CloseAsync(
        IMaintenanceData data, IInventoryData inventory, MaintenanceCase maintenanceCase, string serviceability, string defectStatus, CancellationToken cancellationToken)
    {
        var item = await inventory.FindSerializedItemAsync(maintenanceCase.SerializedItemId, cancellationToken).ConfigureAwait(false);
        item!.ServiceabilityCode = serviceability;
        foreach (var defect in await data.GetCaseDefectsAsync(maintenanceCase.Id, cancellationToken).ConfigureAwait(false))
        {
            defect.StatusCode = defectStatus;
        }
    }
}
