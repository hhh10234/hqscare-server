using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record VarietyLifecycleSummaryDto
{
    public Guid Id { get; init; }
    public Guid VarietyId { get; init; }
    public string VarietyName { get; init; } = string.Empty;
    public string FruitTypeName { get; init; } = string.Empty;
    public string ProtocolCode { get; init; } = string.Empty;
    public string ProtocolName { get; init; } = string.Empty;
    public int CurrentVersion { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public ProtocolLifecycleStatus Status { get; init; }
    public string StandardCode { get; init; } = string.Empty;
    public ProtocolScopeType ScopeType { get; init; }
    public int AdoptedOrchardCount { get; init; }
    public int TotalAssignedOrchardCount { get; init; }
    public int StageCount { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}
