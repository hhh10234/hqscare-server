namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record ApplySeasonalCarePlanResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid CropSeasonId { get; init; }
    public Guid PlanId { get; init; }
    public int LifecycleVersion { get; init; }
    public DateOnly AppliedDate { get; init; }
    public CropSeasonStageDto ActiveStage { get; init; } = null!;
    public IReadOnlyList<string> Warnings { get; init; } = [];

    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public ApplySeasonalCarePlanResponseDto()
    {
    }

    public ApplySeasonalCarePlanResponseDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
