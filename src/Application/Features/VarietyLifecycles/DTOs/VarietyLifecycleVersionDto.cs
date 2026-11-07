namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record VarietyLifecycleVersionDto
{
    public Guid Id { get; init; }
    public int Version { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public bool IsCurrent { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
