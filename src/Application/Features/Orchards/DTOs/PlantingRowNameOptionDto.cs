namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record PlantingRowNameOptionDto(Guid Id, Guid ZoneId, string RowName, GeoJsonLineStringDto RowLineGeometry)
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public string RowVersion
    {
        get => _rowVersionProvider?.Invoke() ?? _rowVersion;
        init => _rowVersion = value;
    }

    internal PlantingRowNameOptionDto(Guid id, Guid zoneId, string rowName, GeoJsonLineStringDto geometry, Func<string> rowVersionProvider)
        : this(id, zoneId, rowName, geometry)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
