namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record ExpectedCareDto
{
    public Guid ExpectedCareId { get; init; }
    public Guid CareActionId { get; init; }
    public string CareType { get; init; } = string.Empty;
    public string Recurrence { get; init; } = string.Empty;
    public DateOnly ExpectedDate { get; init; }
}
