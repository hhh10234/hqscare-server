namespace HQSCare.Application.Features.Orchards.Contracts;

public sealed record AutoGenerateZoneLayoutPreviewResponse(
    IReadOnlyList<AutoGenerateRowPreviewItemResponse> Rows,
    int TotalRowCount,
    int TotalPositionCount,
    double EffectiveBearingDegrees,
    string ZoneRowVersion);

public sealed record AutoGenerateZoneLayoutResponse(
    Guid ZoneId,
    string ZoneRowVersion,
    int TotalRowCount,
    int TotalPositionCount,
    IReadOnlyList<AutoGenerateCreatedRowResponse> Rows)
{
    private readonly Func<string>? _zoneRowVersionProvider;
    private readonly string _zoneRowVersion = ZoneRowVersion;

    public string ZoneRowVersion
    {
        get => _zoneRowVersionProvider is not null ? _zoneRowVersionProvider() : _zoneRowVersion;
        init => _zoneRowVersion = value;
    }

    public int TotalRowCount { get; init; } = TotalRowCount;

    public int TotalPositionCount { get; init; } = TotalPositionCount;

    public IReadOnlyList<AutoGenerateCreatedRowResponse> Rows { get; init; } = Rows;

    internal AutoGenerateZoneLayoutResponse(
        Guid zoneId,
        Func<string> zoneRowVersionProvider,
        int totalRowCount,
        int totalPositionCount,
        IReadOnlyList<AutoGenerateCreatedRowResponse> rows)
        : this(zoneId, string.Empty, totalRowCount, totalPositionCount, rows)
    {
        _zoneRowVersionProvider = zoneRowVersionProvider;
    }
}

public sealed record RelocateOrchardResponse(
    Guid OrchardId,
    GeoJsonPolygon Boundary,
    string BoundaryRowVersion,
    int RelocatedZoneCount,
    int RelocatedRowCount,
    int RelocatedPositionCount,
    Guid? CapturedPreRelocateVersionId)
{
    private readonly Func<string>? _boundaryRowVersionProvider;
    private readonly string _boundaryRowVersion = BoundaryRowVersion;

    public string BoundaryRowVersion
    {
        get => _boundaryRowVersionProvider is not null ? _boundaryRowVersionProvider() : _boundaryRowVersion;
        init => _boundaryRowVersion = value;
    }

    public int RelocatedZoneCount { get; init; } = RelocatedZoneCount;

    public int RelocatedRowCount { get; init; } = RelocatedRowCount;

    public int RelocatedPositionCount { get; init; } = RelocatedPositionCount;

    public Guid? CapturedPreRelocateVersionId { get; init; } = CapturedPreRelocateVersionId;

    internal RelocateOrchardResponse(
        Guid orchardId,
        GeoJsonPolygon boundary,
        Func<string> boundaryRowVersionProvider,
        int relocatedZoneCount,
        int relocatedRowCount,
        int relocatedPositionCount,
        Guid? capturedPreRelocateVersionId)
        : this(
            orchardId,
            boundary,
            string.Empty,
            relocatedZoneCount,
            relocatedRowCount,
            relocatedPositionCount,
            capturedPreRelocateVersionId)
    {
        _boundaryRowVersionProvider = boundaryRowVersionProvider;
    }
}

public sealed record ZoneResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }

    public Guid OrchardId { get; init; }

    public string ZoneName { get; init; } = string.Empty;

    public GeoJsonPolygon ZonePolygon { get; init; } = null!;

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public ZoneResponse()
    {
    }

    public ZoneResponse(
        Guid id,
        Guid orchardId,
        string zoneName,
        GeoJsonPolygon zonePolygon,
        string rowVersion)
    {
        Id = id;
        OrchardId = orchardId;
        ZoneName = zoneName;
        ZonePolygon = zonePolygon;
        _rowVersion = rowVersion;
    }

    public ZoneResponse(
        Guid id,
        Guid orchardId,
        string zoneName,
        GeoJsonPolygon zonePolygon,
        Func<string> rowVersionProvider)
    {
        Id = id;
        OrchardId = orchardId;
        ZoneName = zoneName;
        ZonePolygon = zonePolygon;
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record ZoneMapListResponse(IReadOnlyList<ZoneResponse> Items);

public sealed record ZoneNameOptionResponse(
    Guid Id,
    Guid OrchardId,
    string ZoneName,
    GeoJsonPolygon ZonePolygon,
    string RowVersion);
