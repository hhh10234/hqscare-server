using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class Finding : BaseAuditableEntity
{
    private readonly List<FindingObservation> _observations = [];

    public Error GetReadOnlyError() =>
        Status == FindingStatus.Cancelled ? FindingErrors.AlreadyCancelled : FindingErrors.AlreadyResolved;

    private Finding()
    {
    }

    private Finding(
        Guid id,
        Guid memberOrchardId,
        Guid? inspectionResultId,
        InspectionScope affectedScope,
        Guid? affectedZoneId,
        Guid? affectedRowId,
        Guid? affectedPlantId,
        DateOnly recordedDate,
        string description,
        string? notes)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        InspectionResultId = inspectionResultId;
        AffectedScope = affectedScope;
        AffectedZoneId = affectedZoneId;
        AffectedRowId = affectedRowId;
        AffectedPlantId = affectedPlantId;
        RecordedDate = recordedDate;
        Description = description.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        Status = FindingStatus.OpenMonitoring;
        ResolvedDate = null;
    }

    public const int MaxDescriptionLength = 1000;
    public const int MaxNotesLength = 1000;

    public Guid MemberOrchardId { get; private set; }

    public Guid? InspectionResultId { get; private set; }

    public InspectionScope AffectedScope { get; private set; }

    public Guid? AffectedZoneId { get; private set; }

    public Guid? AffectedRowId { get; private set; }

    public Guid? AffectedPlantId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    public FindingStatus Status { get; private set; } = FindingStatus.OpenMonitoring;

    public DateOnly RecordedDate { get; private set; }

    public DateOnly? ResolvedDate { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public MemberOrchard? MemberOrchard { get; private set; }

    public InspectionResult? InspectionResult { get; private set; }

    public Zone? AffectedZone { get; private set; }

    public PlantingRow? AffectedRow { get; private set; }

    public Plant? AffectedPlant { get; private set; }

    public IReadOnlyCollection<FindingObservation> Observations => _observations.AsReadOnly();

    public Result CorrectDescription(string description, string? notes)
    {
        if (Status is FindingStatus.Resolved or FindingStatus.Cancelled)
        {
            return Result.Failure(GetReadOnlyError());
        }

        Description = description.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return Result.Success();
    }

    public Result Cancel(bool hasCorrectiveTasks)
    {
        if (Status is FindingStatus.Resolved or FindingStatus.Cancelled)
        {
            return Result.Failure(GetReadOnlyError());
        }

        if (hasCorrectiveTasks)
        {
            return Result.Failure(FindingErrors.CancelHasTasks);
        }

        Status = FindingStatus.Cancelled;
        return Result.Success();
    }

    public static Result<Finding> Create(
        Guid memberOrchardId,
        DateOnly recordedDate,
        InspectionScope affectedScope,
        string description,
        string? notes = null,
        Guid? affectedZoneId = null,
        Zone? affectedZone = null,
        Guid? affectedRowId = null,
        PlantingRow? affectedRow = null,
        Zone? affectedRowZone = null,
        Guid? affectedPlantId = null,
        Plant? affectedPlant = null,
        Guid? inspectionResultId = null,
        InspectionResult? inspectionResult = null)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return Result.Failure<Finding>(FindingErrors.ObservationRequired);
        }

        if (!Enum.IsDefined(affectedScope))
        {
            return Result.Failure<Finding>(FindingErrors.InvalidScope);
        }

        int targetCount = (affectedZoneId.HasValue ? 1 : 0)
            + (affectedRowId.HasValue ? 1 : 0)
            + (affectedPlantId.HasValue ? 1 : 0);

        if (targetCount != 1)
        {
            return Result.Failure<Finding>(FindingErrors.InvalidScope);
        }

        switch (affectedScope)
        {
            case InspectionScope.Zone:
                if (!affectedZoneId.HasValue || affectedRowId.HasValue || affectedPlantId.HasValue)
                {
                    return Result.Failure<Finding>(FindingErrors.InvalidScope);
                }

                if (affectedZone is null)
                {
                    return Result.Failure<Finding>(FindingErrors.InvalidScope);
                }

                if (affectedZone.Id != affectedZoneId.Value)
                {
                    return Result.Failure<Finding>(FindingErrors.InvalidScope);
                }

                if (affectedZone.MemberOrchardId != memberOrchardId)
                {
                    return Result.Failure<Finding>(FindingErrors.CrossOrchardTarget);
                }

                break;

            case InspectionScope.Row:
                if (!affectedRowId.HasValue || affectedZoneId.HasValue || affectedPlantId.HasValue)
                {
                    return Result.Failure<Finding>(FindingErrors.InvalidScope);
                }

                if (affectedRow is null || affectedRow.Id != affectedRowId.Value)
                {
                    return Result.Failure<Finding>(FindingErrors.InvalidScope);
                }

                if (!CareTaskTargetValidation.IsRow(affectedRow, affectedRowId, memberOrchardId, affectedRowZone))
                {
                    return Result.Failure<Finding>(FindingErrors.CrossOrchardTarget);
                }

                break;

            case InspectionScope.Plant:
                if (!affectedPlantId.HasValue || affectedZoneId.HasValue || affectedRowId.HasValue)
                {
                    return Result.Failure<Finding>(FindingErrors.InvalidScope);
                }

                if (affectedPlant is null || affectedPlant.Id != affectedPlantId.Value)
                {
                    return Result.Failure<Finding>(FindingErrors.InvalidScope);
                }

                if (!CareTaskTargetValidation.IsPlant(affectedPlant, affectedPlantId, memberOrchardId))
                {
                    return Result.Failure<Finding>(FindingErrors.CrossOrchardTarget);
                }

                break;

            default:
                return Result.Failure<Finding>(FindingErrors.InvalidScope);
        }

        if (inspectionResultId.HasValue || inspectionResult is not null)
        {
            if (inspectionResult is null || inspectionResult.Id != inspectionResultId)
            {
                return Result.Failure<Finding>(FindingErrors.InvalidScope);
            }

            if (inspectionResult.MemberOrchardId != memberOrchardId)
            {
                return Result.Failure<Finding>(FindingErrors.CrossOrchardTarget);
            }
        }

        var normalizedDesc = description.Trim();
        if (normalizedDesc.Length > MaxDescriptionLength)
        {
            normalizedDesc = normalizedDesc[..MaxDescriptionLength];
        }

        var normalizedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (normalizedNotes is not null && normalizedNotes.Length > MaxNotesLength)
        {
            normalizedNotes = normalizedNotes[..MaxNotesLength];
        }

        return Result.Success(new Finding(
            Guid.NewGuid(),
            memberOrchardId,
            inspectionResultId,
            affectedScope,
            affectedZoneId,
            affectedRowId,
            affectedPlantId,
            recordedDate,
            normalizedDesc,
            normalizedNotes));
    }

    public Result<FindingObservation> AddObservation(DateOnly observationDate, string observation)
    {
        if (Status is FindingStatus.Resolved or FindingStatus.Cancelled)
        {
            return Result.Failure<FindingObservation>(GetReadOnlyError());
        }

        var obsResult = FindingObservation.Create(Id, observationDate, observation);
        if (obsResult.IsFailure)
        {
            return Result.Failure<FindingObservation>(obsResult.Error);
        }

        _observations.Add(obsResult.Value);
        return Result.Success(obsResult.Value);
    }

    public Result MarkUnderTreatment()
    {
        if (Status is FindingStatus.Resolved or FindingStatus.Cancelled)
        {
            return Result.Failure(GetReadOnlyError());
        }

        Status = FindingStatus.UnderTreatment;
        return Result.Success();
    }

    public Result MarkOpenMonitoring()
    {
        if (Status is FindingStatus.Resolved or FindingStatus.Cancelled)
        {
            return Result.Failure(GetReadOnlyError());
        }

        Status = FindingStatus.OpenMonitoring;
        return Result.Success();
    }

    public Result Resolve(DateOnly resolvedDate, string? concludingObservation = null)
    {
        if (Status is FindingStatus.Resolved or FindingStatus.Cancelled)
        {
            return Result.Failure(GetReadOnlyError());
        }

        if (!string.IsNullOrWhiteSpace(concludingObservation))
        {
            var obsResult = FindingObservation.Create(Id, resolvedDate, concludingObservation);
            if (obsResult.IsFailure)
            {
                return Result.Failure(obsResult.Error);
            }

            _observations.Add(obsResult.Value);
        }

        Status = FindingStatus.Resolved;
        ResolvedDate = resolvedDate;
        return Result.Success();
    }
}
