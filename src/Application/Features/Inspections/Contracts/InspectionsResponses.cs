using System.Text.Json.Serialization;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Inspections.Contracts;

public sealed class InspectionSummaryResponse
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

public sealed class InspectionDetailResponse
{
    private readonly Func<DateTimeOffset>? _createdAtProvider;
    private readonly Func<string>? _rowVersionProvider;
    private DateTimeOffset _createdAt;
    private string _rowVersion = string.Empty;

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
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }
    public bool HasFindings { get; init; }

    /// <summary>The 20 most recent corrections, newest first. Included on detail reads.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CorrectionHistoryEntryResponse>? RecentCorrections { get; init; }

    public DateTimeOffset CreatedAt
    {
        get => _createdAtProvider is null ? _createdAt : _createdAtProvider();
        init => _createdAt = value;
    }

    public InspectionDetailResponse()
    {
    }

    public InspectionDetailResponse(Func<DateTimeOffset> createdAtProvider, Func<string>? rowVersionProvider = null)
    {
        _createdAtProvider = createdAtProvider;
        _rowVersionProvider = rowVersionProvider;
    }
}
