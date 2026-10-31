namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record BoundaryDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid OrchardId { get; init; }

    public GeoJsonPolygonDto? Boundary { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public BoundaryDto()
    {
    }

    public BoundaryDto(Guid orchardId, GeoJsonPolygonDto? boundary, string rowVersion)
    {
        OrchardId = orchardId;
        Boundary = boundary;
        _rowVersion = rowVersion;
    }

    public BoundaryDto(Guid orchardId, GeoJsonPolygonDto? boundary, Func<string> rowVersionProvider)
    {
        OrchardId = orchardId;
        Boundary = boundary;
        _rowVersionProvider = rowVersionProvider;
    }
}
