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
    public Guid? DefaultInputProductId { get; init; }
    public string? DefaultInputProductName { get; init; }
    public string? DefaultInputProductRegistrationCode { get; init; }
    public VietGapPermittedStatus? DefaultInputProductVietGapStatus { get; init; }
    public int? PreHarvestIntervalDays { get; init; }
    public decimal? DefaultQuantity { get; init; }
    public CareEnforcementLevel EnforcementLevel { get; init; }
    public string? VietGapCriterionCode { get; init; }
    public int AllowedToleranceDays { get; init; }
    public string? RecommendedDosage { get; init; }
    public int? PreHarvestCutoffDays { get; init; }
    public string? ProtocolProductBasis { get; init; }
}
