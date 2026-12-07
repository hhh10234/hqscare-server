using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record VarietyLifecycleVersionDto
{
    public Guid Id { get; init; }
    public string ProtocolCode { get; init; } = string.Empty;
    public int Version { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public bool IsCurrent { get; init; }
    public ProtocolLifecycleStatus Status { get; init; }
    public string? ChangeSummary { get; init; }
    public string? ApproverFullName { get; init; }
    public string? ApproverTechnicalTitle { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
