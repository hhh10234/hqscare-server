namespace HQSCare.Application.Features.CropSeasons.Contracts;

public sealed record CreateCropSeasonResponse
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

    public CreateCropSeasonResponse()
    {
    }

    public CreateCropSeasonResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record CropSeasonDetailResponse
{
    public bool AwaitingAcknowledgment { get; init; }
    public Guid Id { get; init; }
    public Guid MemberOrchardId { get; init; }
    public Guid ZoneId { get; init; }
    public string ZoneName { get; init; } = string.Empty;
    public Guid VarietyId { get; init; }
    public string VarietyName { get; init; } = string.Empty;
    public string SeasonName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateOnly StartDate { get; init; }
    public DateOnly? EndDate { get; init; }
    public Guid CurrentLifecycleStageId { get; init; }
    public string CurrentLifecycleStageName { get; init; } = string.Empty;
    public Guid BaselineLifecycleId { get; init; }
    public int BaselineLifecycleVersion { get; init; }
    public Guid InitialSeasonalStageId { get; init; }
    public bool HasCarePlan { get; init; }
    public bool CanEditSetup { get; init; }
    public bool CanCancel { get; init; }
    public bool CanClose { get; init; }
    public decimal? ExpectedYieldKg { get; init; }
    public DateOnly? ExpectedHarvestFrom { get; init; }
    public DateOnly? ExpectedHarvestTo { get; init; }
    public IReadOnlyList<CropSeasonStageResponse> Stages { get; init; } = [];
    public string RowVersion { get; init; } = string.Empty;
}

public sealed record CropSeasonStageResponse
{
    public Guid StageId { get; init; }
    public string StageName { get; init; } = string.Empty;
    public int StageOrder { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateOnly? StartDate { get; init; }
    public DateOnly ExpectedReviewDate { get; init; }
    public IReadOnlyList<ExpectedCareResponse> ExpectedCares { get; init; } = [];
}

public sealed record CropSeasonSummaryResponse
{
    public Guid Id { get; init; }
    public string OrchardName { get; init; } = string.Empty;
    public string SeasonName { get; init; } = string.Empty;
    public Guid ZoneId { get; init; }
    public string ZoneName { get; init; } = string.Empty;
    public string VarietyName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateOnly StartDate { get; init; }
    public DateOnly? EndDate { get; init; }
    public bool HasCarePlan { get; init; }
    public string? ActiveStageName { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}
