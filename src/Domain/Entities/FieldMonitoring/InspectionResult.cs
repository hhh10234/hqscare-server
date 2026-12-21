using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using DomainResult = HQSCare.Domain.Common.Result;

namespace HQSCare.Domain.Entities;

public sealed class InspectionResult : BaseAuditableEntity
{
    private InspectionResult()
    {
    }

    private InspectionResult(
        Guid id,
        Guid memberOrchardId,
        DateOnly inspectionDate,
        InspectionScope scope,
        Guid? targetZoneId,
        Guid? targetRowId,
        Guid? targetPlantId,
        Guid? plannedCareActionId,
        InspectionOutcome result,
        string? notes)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        InspectionDate = inspectionDate;
        Scope = scope;
        TargetZoneId = targetZoneId;
        TargetRowId = targetRowId;
        TargetPlantId = targetPlantId;
        PlannedCareActionId = plannedCareActionId;
        Result = result;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    public const int MaxNotesLength = 1000;

    public Guid MemberOrchardId { get; private set; }

    public DateOnly InspectionDate { get; private set; }

    public InspectionScope Scope { get; private set; }

    public Guid? TargetZoneId { get; private set; }

    public Guid? TargetRowId { get; private set; }

    public Guid? TargetPlantId { get; private set; }

    public Guid? PlannedCareActionId { get; private set; }

    public InspectionOutcome Result { get; private set; }

    public string? Notes { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public MemberOrchard? MemberOrchard { get; private set; }

    public Zone? TargetZone { get; private set; }

    public PlantingRow? TargetRow { get; private set; }

    public Plant? TargetPlant { get; private set; }

    public CareAction? PlannedCareAction { get; private set; }

    public Result Correct(InspectionResult proposed, bool hasFindings)
    {
        if (hasFindings && (InspectionDate != proposed.InspectionDate || Scope != proposed.Scope
            || TargetZoneId != proposed.TargetZoneId || TargetRowId != proposed.TargetRowId
            || TargetPlantId != proposed.TargetPlantId || PlannedCareActionId != proposed.PlannedCareActionId
            || Result != proposed.Result))
        {
            return DomainResult.Failure(InspectionResultErrors.LinkedFieldsLocked);
        }

        InspectionDate = proposed.InspectionDate;
        Scope = proposed.Scope;
        TargetZoneId = proposed.TargetZoneId;
        TargetRowId = proposed.TargetRowId;
        TargetPlantId = proposed.TargetPlantId;
        PlannedCareActionId = proposed.PlannedCareActionId;
        Result = proposed.Result;
        Notes = proposed.Notes;
        return DomainResult.Success();
    }

    public static Result<InspectionResult> Create(
        Guid memberOrchardId,
        DateOnly inspectionDate,
        InspectionScope scope,
        InspectionOutcome result,
        DateOnly todayInVietnam,
        Guid? targetZoneId = null,
        Zone? targetZone = null,
        Guid? targetRowId = null,
        PlantingRow? targetRow = null,
        Zone? targetRowZone = null,
        Guid? targetPlantId = null,
        Plant? targetPlant = null,
        Guid? plannedCareActionId = null,
        CareAction? plannedCareAction = null,
        string? notes = null)
    {
        if (inspectionDate > todayInVietnam)
        {
            return DomainResult.Failure<InspectionResult>(InspectionResultErrors.FutureDateNotAllowed);
        }

        if (!Enum.IsDefined(scope))
        {
            return DomainResult.Failure<InspectionResult>(InspectionResultErrors.InvalidScope);
        }

        if (!Enum.IsDefined(result))
        {
            return DomainResult.Failure<InspectionResult>(InspectionResultErrors.InvalidScope);
        }

        switch (scope)
        {
            case InspectionScope.Zone:
                if (!targetZoneId.HasValue || targetRowId.HasValue || targetPlantId.HasValue)
                {
                    return DomainResult.Failure<InspectionResult>(InspectionResultErrors.InvalidScope);
                }

                if (targetZone is null || targetZone.Id != targetZoneId.Value)
                {
                    return DomainResult.Failure<InspectionResult>(InspectionResultErrors.InvalidScope);
                }

                if (targetZone.MemberOrchardId != memberOrchardId)
                {
                    return DomainResult.Failure<InspectionResult>(InspectionResultErrors.CrossOrchardTarget);
                }

                break;

            case InspectionScope.Row:
                if (!targetRowId.HasValue || targetZoneId.HasValue || targetPlantId.HasValue)
                {
                    return DomainResult.Failure<InspectionResult>(InspectionResultErrors.InvalidScope);
                }

                if (targetRow is null || targetRow.Id != targetRowId.Value)
                {
                    return DomainResult.Failure<InspectionResult>(InspectionResultErrors.InvalidScope);
                }

                if (!CareTaskTargetValidation.IsRow(targetRow, targetRowId, memberOrchardId, targetRowZone))
                {
                    return DomainResult.Failure<InspectionResult>(InspectionResultErrors.CrossOrchardTarget);
                }

                break;

            case InspectionScope.Plant:
                if (!targetPlantId.HasValue || targetZoneId.HasValue || targetRowId.HasValue)
                {
                    return DomainResult.Failure<InspectionResult>(InspectionResultErrors.InvalidScope);
                }

                if (targetPlant is null || targetPlant.Id != targetPlantId.Value)
                {
                    return DomainResult.Failure<InspectionResult>(InspectionResultErrors.InvalidScope);
                }

                if (!CareTaskTargetValidation.IsPlant(targetPlant, targetPlantId, memberOrchardId))
                {
                    return DomainResult.Failure<InspectionResult>(InspectionResultErrors.CrossOrchardTarget);
                }

                break;

            default:
                return DomainResult.Failure<InspectionResult>(InspectionResultErrors.InvalidScope);
        }

        if ((plannedCareActionId.HasValue || plannedCareAction is not null) &&
            (plannedCareAction is null || plannedCareAction.Id != plannedCareActionId))
        {
            return DomainResult.Failure<InspectionResult>(InspectionResultErrors.InvalidScope);
        }

        var normalizedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (normalizedNotes is not null && normalizedNotes.Length > MaxNotesLength)
        {
            normalizedNotes = normalizedNotes[..MaxNotesLength];
        }

        return DomainResult.Success(new InspectionResult(
            Guid.NewGuid(),
            memberOrchardId,
            inspectionDate,
            scope,
            targetZoneId,
            targetRowId,
            targetPlantId,
            plannedCareActionId,
            result,
            normalizedNotes));
    }
}
