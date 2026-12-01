using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Inspections.DTOs;

public sealed record CreateInspectionRequest
{
    public DateOnly? InspectionDate { get; init; }
    public string? Scope { get; init; }
    public Guid? TargetZoneId { get; init; }
    public Guid? TargetRowId { get; init; }
    public Guid? TargetPlantId { get; init; }
    public Guid? PlannedCareActionId { get; init; }
    public string? Result { get; init; }
    public string? Notes { get; init; }
}

public sealed class InspectionSummaryDto
{
    public Guid Id { get; init; }
    public DateOnly InspectionDate { get; init; }
    public InspectionScope Scope { get; init; }
    public Guid? TargetZoneId { get; init; }
    public Guid? TargetRowId { get; init; }
    public Guid? TargetPlantId { get; init; }
    public string TargetDisplayName { get; init; } = string.Empty;
    public InspectionOutcome Result { get; init; }
    public bool HasPlannedCareAction { get; init; }
    public string? NotesSnippet { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class InspectionDetailDto
{
    private readonly Func<DateTimeOffset>? _createdAtProvider;
    private DateTimeOffset _createdAt;

    public Guid Id { get; init; }
    public Guid MemberOrchardId { get; init; }
    public DateOnly InspectionDate { get; init; }
    public InspectionScope Scope { get; init; }
    public Guid? TargetZoneId { get; init; }
    public Guid? TargetRowId { get; init; }
    public Guid? TargetPlantId { get; init; }
    public string? AncestorZoneName { get; init; }
    public string? AncestorRowName { get; init; }
    public string? TargetPlantCode { get; init; }
    public Guid? PlannedCareActionId { get; init; }
    public InspectionOutcome Result { get; init; }
    public string? Notes { get; init; }

    public DateTimeOffset CreatedAt
    {
        get => _createdAtProvider is null ? _createdAt : _createdAtProvider();
        init => _createdAt = value;
    }

    public InspectionDetailDto()
    {
    }

    public InspectionDetailDto(Func<DateTimeOffset> createdAtProvider)
    {
        _createdAtProvider = createdAtProvider;
    }
}
