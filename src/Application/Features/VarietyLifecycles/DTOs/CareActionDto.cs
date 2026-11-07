using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record CareActionDto
{
    public Guid Id { get; init; }
    public string CareType { get; init; } = string.Empty;
    public CareActionRecurrence Recurrence { get; init; }
    public int? CycleIntervalDays { get; init; }
    public string? Milestone { get; init; }
    public string? Instructions { get; init; }
    public Guid? DefaultInventoryItemId { get; init; }
    public string? DefaultItemName { get; init; }
    public string? UnitCode { get; init; }
    public string? UnitName { get; init; }
    public decimal? DefaultQuantity { get; init; }
}
