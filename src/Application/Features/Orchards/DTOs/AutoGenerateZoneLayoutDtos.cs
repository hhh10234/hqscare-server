namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record AutoGenerateRowPreviewItemDto(
    string RowName,
    GeoJsonLineStringDto RowLineGeometry,
    double LengthMeters,
    IReadOnlyList<PositionCoordinatesDto> Positions);

public sealed record AutoGenerateZoneLayoutPreviewResponse(
    IReadOnlyList<AutoGenerateRowPreviewItemDto> Rows,
    int TotalRowCount,
    int TotalPositionCount,
    double EffectiveBearingDegrees,
    string ZoneRowVersion);

public sealed record AutoGenerateCreatedRowDto(
    Guid Id,
    Guid ZoneId,
    string RowName,
    GeoJsonLineStringDto RowLineGeometry,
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

    internal AutoGenerateCreatedRowDto(
        Guid id,
        Guid zoneId,
        string rowName,
        GeoJsonLineStringDto rowLineGeometry,
        Func<string> rowVersionProvider,
        int positionCount)
        : this(id, zoneId, rowName, rowLineGeometry, string.Empty, positionCount)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record AutoGenerateZoneLayoutResponse(
    Guid ZoneId,
    string ZoneRowVersion,
    int TotalRowCount,
    int TotalPositionCount,
    IReadOnlyList<AutoGenerateCreatedRowDto> Rows)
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

    public IReadOnlyList<AutoGenerateCreatedRowDto> Rows { get; init; } = Rows;

    internal AutoGenerateZoneLayoutResponse(
        Guid zoneId,
        Func<string> zoneRowVersionProvider,
        int totalRowCount,
        int totalPositionCount,
        IReadOnlyList<AutoGenerateCreatedRowDto> rows)
        : this(zoneId, string.Empty, totalRowCount, totalPositionCount, rows)
    {
        _zoneRowVersionProvider = zoneRowVersionProvider;
    }
}
