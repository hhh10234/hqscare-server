namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record ReviewStageResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid StageReviewId { get; init; }
    public Guid CropSeasonId { get; init; }
    public Guid CropSeasonStageId { get; init; }
    public DateOnly ReviewDate { get; init; }
    public string FieldObservations { get; init; } = string.Empty;
    public string Decision { get; init; } = string.Empty;
    public string? Reason { get; init; }
    public DateOnly? NextReviewDate { get; init; }
    public string CurrentStageStatus { get; init; } = string.Empty;
    public NextActivatedStageDto? NextActivatedStage { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public ReviewStageResponseDto()
    {
    }

    public ReviewStageResponseDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
