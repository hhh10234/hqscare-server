namespace HQSCare.Application.Features.Orchards.Contracts;

public sealed record AutoGenerateRowPreviewItemResponse(
    string RowName,
    GeoJsonLineString RowLineGeometry,
    double LengthMeters,
    IReadOnlyList<PositionCoordinates> Positions);

public sealed record AutoGenerateCreatedRowResponse(
    Guid Id,
    Guid ZoneId,
    string RowName,
    GeoJsonLineString RowLineGeometry,
    string RowVersion,
    int PositionCount)
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = RowVersion;

    public string RowVersion
    {
        get => _rowVersionProvider is not null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public int PositionCount { get; init; } = PositionCount;

    internal AutoGenerateCreatedRowResponse(
        Guid id,
        Guid zoneId,
        string rowName,
        GeoJsonLineString rowLineGeometry,
        Func<string> rowVersionProvider,
        int positionCount)
        : this(id, zoneId, rowName, rowLineGeometry, string.Empty, positionCount)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record ClearRowPositionsResponse(
    Guid RowId,
    int DeletedCount,
    string RowVersion)
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = RowVersion;

    public string RowVersion
    {
        get => _rowVersionProvider is not null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    internal ClearRowPositionsResponse(
        Guid rowId,
        int deletedCount,
        Func<string> rowVersionProvider)
        : this(rowId, deletedCount, string.Empty)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record PlantingRowResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid ZoneId { get; init; }
    public string RowName { get; init; } = string.Empty;
    public GeoJsonLineString RowLineGeometry { get; init; } = null!;

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public PlantingRowResponse()
    {
    }

    public PlantingRowResponse(
        Guid id,
        Guid zoneId,
        string rowName,
        GeoJsonLineString rowLineGeometry,
        string rowVersion)
    {
        Id = id;
        ZoneId = zoneId;
        RowName = rowName;
        RowLineGeometry = rowLineGeometry;
        _rowVersion = rowVersion;
    }

    public PlantingRowResponse(
        Guid id,
        Guid zoneId,
        string rowName,
        GeoJsonLineString rowLineGeometry,
        Func<string> rowVersionProvider)
    {
        Id = id;
        ZoneId = zoneId;
        RowName = rowName;
        RowLineGeometry = rowLineGeometry;
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record PlantingRowNameOptionResponse(Guid Id, Guid ZoneId, string RowName, GeoJsonLineString RowLineGeometry)
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public string RowVersion
    {
        get => _rowVersionProvider?.Invoke() ?? _rowVersion;
        init => _rowVersion = value;
    }

    internal PlantingRowNameOptionResponse(Guid id, Guid zoneId, string rowName, GeoJsonLineString geometry, Func<string> rowVersionProvider)
        : this(id, zoneId, rowName, geometry)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record UpdatePlantingRowResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid ZoneId { get; init; }
    public string RowName { get; init; } = string.Empty;
    public GeoJsonLineString RowLineGeometry { get; init; } = null!;

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public bool HasFarPositions { get; init; }
    public IReadOnlyList<FarPlantPositionResponse> FarPositions { get; init; } = [];

    public UpdatePlantingRowResponse()
    {
    }

    public UpdatePlantingRowResponse(
        Guid id,
        Guid zoneId,
        string rowName,
        GeoJsonLineString rowLineGeometry,
        string rowVersion,
        bool hasFarPositions,
        IReadOnlyList<FarPlantPositionResponse> farPositions)
    {
        Id = id;
        ZoneId = zoneId;
        RowName = rowName;
        RowLineGeometry = rowLineGeometry;
        _rowVersion = rowVersion;
        HasFarPositions = hasFarPositions;
        FarPositions = farPositions;
    }

    public UpdatePlantingRowResponse(
        Guid id,
        Guid zoneId,
        string rowName,
        GeoJsonLineString rowLineGeometry,
        Func<string> rowVersionProvider,
        bool hasFarPositions,
        IReadOnlyList<FarPlantPositionResponse> farPositions)
    {
        Id = id;
        ZoneId = zoneId;
        RowName = rowName;
        RowLineGeometry = rowLineGeometry;
        _rowVersionProvider = rowVersionProvider;
        HasFarPositions = hasFarPositions;
        FarPositions = farPositions;
    }
}
