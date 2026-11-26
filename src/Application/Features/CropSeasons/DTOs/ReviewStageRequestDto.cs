namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record ReviewStageRequestDto
{
    public DateOnly? ReviewDate { get; init; }
    public string? FieldObservations { get; init; }
    public string? Decision { get; init; }
    public string? Reason { get; init; }
    public DateOnly? NextReviewDate { get; init; }
    public IReadOnlyDictionary<Guid, DateOnly>? NextStageOneTimeDates { get; init; }
    public string? RowVersion { get; init; }
}
