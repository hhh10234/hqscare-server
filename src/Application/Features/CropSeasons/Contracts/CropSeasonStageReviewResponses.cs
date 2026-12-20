namespace HQSCare.Application.Features.CropSeasons.Contracts;

public sealed record NextActivatedStageResponse
{
    public Guid StageId { get; init; }
    public string StageName { get; init; } = string.Empty;
    public int StageOrder { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateOnly StartDate { get; init; }
    public DateOnly ExpectedReviewDate { get; init; }
    public int ExpectedCaresCount { get; init; }
    public IReadOnlyList<Guid> PendingCareTaskIds { get; init; } = [];
}

public sealed record ReviewStageResponse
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
    public NextActivatedStageResponse? NextActivatedStage { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public ReviewStageResponse()
    {
    }

    public ReviewStageResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
