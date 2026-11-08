namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record CreateCropSeasonResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public string SeasonName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateOnly StartDate { get; init; }
    public DateOnly? EndDate { get; init; }
    public Guid InitialSeasonalStageId { get; init; }
    public Guid BaselineLifecycleId { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public CreateCropSeasonResponseDto()
    {
    }

    public CreateCropSeasonResponseDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
