using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record ProtocolAdoptionSummaryDto
{
    public Guid Id { get; init; }
    public Guid MemberOrchardId { get; init; }
    public string OrchardName { get; init; } = string.Empty;
    public ProtocolAdoptionStatus AdoptionStatus { get; init; }
    public DateTimeOffset AssignedAt { get; init; }
    public DateTimeOffset? AcknowledgedAt { get; init; }
    public Guid? FirstAppliedCropSeasonId { get; init; }
}

public sealed record ProtocolAdoptionDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid VarietyLifecycleId { get; init; }
    public Guid MemberOrchardId { get; init; }
    public string OrchardName { get; init; } = string.Empty;
    public ProtocolAdoptionStatus AdoptionStatus { get; init; }
    public DateTimeOffset AssignedAt { get; init; }
    public DateTimeOffset? AcknowledgedAt { get; init; }
    public Guid? FirstAppliedCropSeasonId { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public ProtocolAdoptionDto()
    {
    }

    public ProtocolAdoptionDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record VarietyLifecycleDetailDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid VarietyId { get; init; }
    public string VarietyName { get; init; } = string.Empty;
    public string FruitTypeName { get; init; } = string.Empty;
    public string ProtocolCode { get; init; } = string.Empty;
    public string ProtocolName { get; init; } = string.Empty;
    public int Version { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public bool IsCurrent { get; init; }
    public ProtocolLifecycleStatus Status { get; init; }
    public string StandardCode { get; init; } = string.Empty;
    public string StandardVersion { get; init; } = string.Empty;
    public string? TechnicalReference { get; init; }
    public ProtocolScopeType ScopeType { get; init; }
    public string? ApproverFullName { get; init; }
    public string? ApproverTechnicalTitle { get; init; }
    public string? ApproverCredentialRef { get; init; }
    public DateTimeOffset? ApprovedAt { get; init; }
    public string? ChangeSummary { get; init; }
    public Guid? CurrentOrchardAdoptionId { get; init; }
    public ProtocolAdoptionStatus? CurrentOrchardAdoptionStatus { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }
    public IReadOnlyList<ProtocolAdoptionSummaryDto> Adoptions { get; init; } = [];
    public IReadOnlyList<LifecycleStageDto> Stages { get; init; } = [];

    public VarietyLifecycleDetailDto()
    {
    }

    public VarietyLifecycleDetailDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
