namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record PlantingRowDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid ZoneId { get; init; }
    public string RowCode { get; init; } = string.Empty;
    public string RowName { get; init; } = string.Empty;
    public GeoJsonLineStringDto RowLineGeometry { get; init; } = null!;

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public PlantingRowDto()
    {
    }

    public PlantingRowDto(
        Guid id,
        Guid zoneId,
        string rowCode,
        string rowName,
        GeoJsonLineStringDto rowLineGeometry,
        string rowVersion)
    {
        Id = id;
        ZoneId = zoneId;
        RowCode = rowCode;
        RowName = rowName;
        RowLineGeometry = rowLineGeometry;
        _rowVersion = rowVersion;
    }

    public PlantingRowDto(
        Guid id,
        Guid zoneId,
        string rowCode,
        string rowName,
        GeoJsonLineStringDto rowLineGeometry,
        Func<string> rowVersionProvider)
    {
        Id = id;
        ZoneId = zoneId;
        RowCode = rowCode;
        RowName = rowName;
        RowLineGeometry = rowLineGeometry;
        _rowVersionProvider = rowVersionProvider;
    }
}
