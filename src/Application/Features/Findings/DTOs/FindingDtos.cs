using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Findings.DTOs;

public sealed record CreateFindingRequest
{
    public DateOnly? RecordedDate { get; init; }
    public string? AffectedScope { get; init; }
    public Guid? AffectedZoneId { get; init; }
    public Guid? AffectedRowId { get; init; }
    public Guid? AffectedPlantId { get; init; }
    public Guid? InspectionResultId { get; init; }
    public string? Description { get; init; }
    public string? Notes { get; init; }
}

public sealed record AddFindingObservationRequest
{
    public DateOnly? ObservationDate { get; init; }
    public string? Observation { get; init; }
    public string? RowVersion { get; init; }
}

public sealed record ResolveFindingRequest
{
    public DateOnly? ResolvedDate { get; init; }
    public string? ConcludingObservation { get; init; }
    public string? RowVersion { get; init; }
}

public sealed record CorrectivePlannedResourceInput(
    Guid? InventoryItemId,
    decimal? PlannedQuantity);

public sealed record CreateCorrectiveCareTaskRequest
{
    public DateOnly? ExecutionDate { get; init; }
    public string? ChosenTreatment { get; init; }
    public string? WorkInstructions { get; init; }
    public string? Notes { get; init; }
    public string? FindingRowVersion { get; init; }
    public IReadOnlyList<CorrectivePlannedResourceInput?>? PlannedResources { get; init; }
}

public sealed class FindingSummaryDto
{
    public Guid Id { get; init; }
    public DateOnly RecordedDate { get; init; }
    public FindingStatus Status { get; init; }
    public InspectionScope AffectedScope { get; init; }
    public Guid? AffectedZoneId { get; init; }
    public Guid? AffectedRowId { get; init; }
    public Guid? AffectedPlantId { get; init; }
    public string TargetDisplayName { get; init; } = string.Empty;
    public string DescriptionSnippet { get; init; } = string.Empty;
    public int ObservationCount { get; init; }
    public bool HasLinkedCorrectiveTasks { get; init; }
    public DateOnly? ResolvedDate { get; init; }
}

public sealed class ObservationItem
{
    public Guid Id { get; init; }
    public DateOnly ObservationDate { get; init; }
    public string Observation { get; init; } = string.Empty;
}

public sealed class LinkedTaskItem
{
    public Guid TaskId { get; init; }
    public string ChosenTreatment { get; init; } = string.Empty;
    public CareTaskStatus Status { get; init; }
    public DateOnly ExecutionDate { get; init; }
}

public sealed class FindingDetailDto
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid MemberOrchardId { get; init; }
    public Guid? InspectionResultId { get; init; }
    public InspectionScope AffectedScope { get; init; }
    public Guid? AffectedZoneId { get; init; }
    public Guid? AffectedRowId { get; init; }
    public Guid? AffectedPlantId { get; init; }
    public string? AncestorZoneName { get; init; }
    public string? AncestorRowName { get; init; }
    public string? AffectedPlantCode { get; init; }
    public string Description { get; init; } = string.Empty;
    public string? Notes { get; init; }
    public FindingStatus Status { get; init; }
    public DateOnly RecordedDate { get; init; }
    public DateOnly? ResolvedDate { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public int TotalObservationCount { get; init; }
    public bool IsObservationListTruncated { get; init; }
    public IReadOnlyList<ObservationItem> Observations { get; init; } = [];
    public int TotalCorrectiveTaskCount { get; init; }
    public bool IsCorrectiveTaskListTruncated { get; init; }
    public IReadOnlyList<LinkedTaskItem> LinkedCorrectiveTasks { get; init; } = [];
    public IReadOnlyList<FindingPhotoItemDto> Photos { get; init; } = [];

    public FindingDetailDto()
    {
    }

    public FindingDetailDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed class FindingPhotoItemDto
{
    public Guid Id { get; init; }
    public string FileName { get; init; } = string.Empty;
    public string ContentType { get; init; } = string.Empty;
    public long FileSize { get; init; }
    public DateTimeOffset UploadedAt { get; init; }
}

public sealed record FindingPhotoAttachmentDto(
    Guid Id,
    Guid FindingId,
    string FileName,
    long FileSize,
    string ContentType,
    int Width,
    int Height,
    DateTimeOffset UploadedAt);

public sealed record FindingPhotoStreamDto(
    Stream ContentStream,
    string ContentType,
    string FileName,
    long FileSize);

public sealed class FindingObservationDto
{
    private readonly Func<string>? _updatedFindingRowVersionProvider;
    private string _updatedFindingRowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid FindingId { get; init; }
    public DateOnly ObservationDate { get; init; }
    public string Observation { get; init; } = string.Empty;

    public string UpdatedFindingRowVersion
    {
        get => _updatedFindingRowVersionProvider is null ? _updatedFindingRowVersion : _updatedFindingRowVersionProvider();
        init => _updatedFindingRowVersion = value;
    }

    public FindingObservationDto()
    {
    }

    public FindingObservationDto(Func<string> updatedFindingRowVersionProvider)
    {
        _updatedFindingRowVersionProvider = updatedFindingRowVersionProvider;
    }
}

public sealed class CorrectiveResourceShortageWarningDto
{
    public Guid InventoryItemId { get; init; }
    public decimal ShortageQuantity { get; init; }
}

public sealed class CareTaskCreatedResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly Func<string>? _updatedFindingRowVersionProvider;
    private string _rowVersion = string.Empty;
    private string _updatedFindingRowVersion = string.Empty;

    public Guid Id { get; init; }
    public CareTaskType TaskType { get; init; }
    public CareTaskStatus Status { get; init; }
    public CareTaskTargetScope TargetScope { get; init; }
    public Guid? TargetZoneId { get; init; }
    public Guid? TargetRowId { get; init; }
    public Guid? TargetPlantId { get; init; }
    public DateOnly ExecutionDate { get; init; }
    public Guid? FindingId { get; init; }
    public string ChosenTreatment { get; init; } = string.Empty;
    public string? WorkInstructions { get; init; }
    public string? Notes { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public string UpdatedFindingRowVersion
    {
        get => _updatedFindingRowVersionProvider is null ? _updatedFindingRowVersion : _updatedFindingRowVersionProvider();
        init => _updatedFindingRowVersion = value;
    }

    public IReadOnlyList<CorrectiveResourceShortageWarningDto> ShortageWarnings { get; init; } = [];

    public CareTaskCreatedResponseDto()
    {
    }

    public CareTaskCreatedResponseDto(
        Func<string> rowVersionProvider,
        Func<string> updatedFindingRowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
        _updatedFindingRowVersionProvider = updatedFindingRowVersionProvider;
    }
}
