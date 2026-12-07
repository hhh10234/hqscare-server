using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record ExpectedCareDto
{
    public Guid ExpectedCareId { get; init; }
    public Guid CareActionId { get; init; }
    public string CareType { get; init; } = string.Empty;
    public string Recurrence { get; init; } = string.Empty;
    public DateOnly ExpectedDate { get; init; }
    public Guid? PendingCareTaskId { get; init; }
    public CareEnforcementLevel EnforcementLevel { get; init; } = CareEnforcementLevel.Mandatory;
    public Guid? AssignedOwnerUserId { get; init; }
    public DateOnly DueWindowStart { get; init; }
    public DateOnly DueWindowEnd { get; init; }
    public ExpectedCareComplianceStatus ComplianceStatus { get; init; } = ExpectedCareComplianceStatus.Planned;
}
