namespace HQSCare.Application.Features.Orchards.Contracts;

public sealed record ConfigurePlantPositionsResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid RowId { get; init; }
    public string Mode { get; init; } = string.Empty;
    public int TotalPositions { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public IReadOnlyList<PlantPositionTotalStateResponse> Positions { get; init; } = [];

    public ConfigurePlantPositionsResponse()
    {
    }

    public ConfigurePlantPositionsResponse(
        Guid rowId,
        string mode,
        int totalPositions,
        string rowVersion,
        IReadOnlyList<PlantPositionTotalStateResponse> positions)
    {
        RowId = rowId;
        Mode = mode;
        TotalPositions = totalPositions;
        _rowVersion = rowVersion;
        Positions = positions;
    }

    public ConfigurePlantPositionsResponse(
        Guid rowId,
        string mode,
        int totalPositions,
        Func<string> rowVersionProvider,
        IReadOnlyList<PlantPositionTotalStateResponse> positions)
    {
        RowId = rowId;
        Mode = mode;
        TotalPositions = totalPositions;
        _rowVersionProvider = rowVersionProvider;
        Positions = positions;
    }
}

public sealed record DeletePlantPositionResponse(
    Guid PositionId,
    string DeletionMode,
    int RemainingPositionCount);

public sealed record FarPlantPositionResponse(
    Guid PositionId,
    int PositionCode,
    GeoJsonPoint Coordinates,
    double DistanceMeters
);

public sealed record PlantPositionBoundingBoxResponse(
    double MinLongitude,
    double MinLatitude,
    double MaxLongitude,
    double MaxLatitude);

public sealed record PlantPositionListItemResponse(
    Guid Id,
    int PositionCode,
    PositionCoordinates Coordinates,
    bool HasPlant,
    string RowVersion);

public sealed record PlantPositionListResponse(
    Guid RowId,
    int RowCount,
    IReadOnlyList<PlantPositionListItemResponse> Positions);

public sealed record PlantPositionPreviewResponse(
    string Mode,
    int Count,
    string LayoutSnapshotToken,
    IReadOnlyList<PositionPreviewResponse> Positions,
    int SurplusCount,
    IReadOnlyList<Guid> SurplusPositionIds,
    bool CannotReduceDueToHistory,
    bool CannotRegenerateDueToPlants,
    PlantPositionBoundingBoxResponse? BoundingBox);

public sealed record PlantPositionResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public int PositionCode { get; init; }
    public PositionCoordinates Coordinates { get; init; } = null!;

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public bool HasPlant { get; init; }

    public PlantPositionResponse()
    {
    }

    public PlantPositionResponse(
        Guid id,
        int positionCode,
        PositionCoordinates coordinates,
        string rowVersion,
        bool hasPlant)
    {
        Id = id;
        PositionCode = positionCode;
        Coordinates = coordinates;
        _rowVersion = rowVersion;
        HasPlant = hasPlant;
    }

    public PlantPositionResponse(
        Guid id,
        int positionCode,
        PositionCoordinates coordinates,
        Func<string> rowVersionProvider,
        bool hasPlant)
    {
        Id = id;
        PositionCode = positionCode;
        Coordinates = coordinates;
        _rowVersionProvider = rowVersionProvider;
        HasPlant = hasPlant;
    }
}

public sealed record PlantPositionTotalStateResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public int PositionCode { get; init; }
    public PositionCoordinates Coordinates { get; init; } = null!;

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public bool HasPlant { get; init; }
    public string ActionTaken { get; init; } = string.Empty;

    public PlantPositionTotalStateResponse()
    {
    }

    public PlantPositionTotalStateResponse(
        Guid id,
        int positionCode,
        PositionCoordinates coordinates,
        string rowVersion,
        bool hasPlant,
        string actionTaken)
    {
        Id = id;
        PositionCode = positionCode;
        Coordinates = coordinates;
        _rowVersion = rowVersion;
        HasPlant = hasPlant;
        ActionTaken = actionTaken;
    }

    public PlantPositionTotalStateResponse(
        Guid id,
        int positionCode,
        PositionCoordinates coordinates,
        Func<string> rowVersionProvider,
        bool hasPlant,
        string actionTaken)
    {
        Id = id;
        PositionCode = positionCode;
        Coordinates = coordinates;
        _rowVersionProvider = rowVersionProvider;
        HasPlant = hasPlant;
        ActionTaken = actionTaken;
    }
}

public sealed record PositionPreviewResponse(
    int PositionCode,
    PositionCoordinates Coordinates,
    double MeasureAlongRow,
    string ExpectedAction,
    Guid? ExistingPositionId);
