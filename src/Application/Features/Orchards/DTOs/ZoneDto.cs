namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record ZoneDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }

    public Guid OrchardId { get; init; }

    public string ZoneCode { get; init; } = string.Empty;

    public string ZoneName { get; init; } = string.Empty;

    public GeoJsonPolygonDto ZonePolygon { get; init; } = null!;

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public ZoneDto()
    {
    }

    public ZoneDto(
        Guid id,
        Guid orchardId,
        string zoneCode,
        string zoneName,
        GeoJsonPolygonDto zonePolygon,
        string rowVersion)
    {
        Id = id;
        OrchardId = orchardId;
        ZoneCode = zoneCode;
        ZoneName = zoneName;
        ZonePolygon = zonePolygon;
        _rowVersion = rowVersion;
    }

    public ZoneDto(
        Guid id,
        Guid orchardId,
        string zoneCode,
        string zoneName,
        GeoJsonPolygonDto zonePolygon,
        Func<string> rowVersionProvider)
    {
        Id = id;
        OrchardId = orchardId;
        ZoneCode = zoneCode;
        ZoneName = zoneName;
        ZonePolygon = zonePolygon;
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record ZoneMapListDto(IReadOnlyList<ZoneDto> Items);

public static class ZoneMapReadPolicy
{
    public const int MaxZonesPerOrchardMapRead = 250;
    public const int MaxTotalPolygonPointsPerOrchardMapRead = 20_000;
    public const int MaxUtf8ResponseBytes = 1_572_864;
}
