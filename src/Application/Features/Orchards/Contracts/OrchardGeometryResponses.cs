namespace HQSCare.Application.Features.Orchards.Contracts;

public sealed record BoundaryResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid OrchardId { get; init; }

    public GeoJsonPolygon? Boundary { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public BoundaryResponse()
    {
    }

    public BoundaryResponse(Guid orchardId, GeoJsonPolygon? boundary, string rowVersion)
    {
        OrchardId = orchardId;
        Boundary = boundary;
        _rowVersion = rowVersion;
    }

    public BoundaryResponse(Guid orchardId, GeoJsonPolygon? boundary, Func<string> rowVersionProvider)
    {
        OrchardId = orchardId;
        Boundary = boundary;
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record GeoJsonLineString
{
    public string Type { get; init; } = string.Empty;
    public double[][] Coordinates { get; init; } = [];

    public GeoJsonLineString()
    {
    }

    public GeoJsonLineString(string type, double[][] coordinates)
    {
        Type = type;
        Coordinates = coordinates;
    }
}

public sealed record GeoJsonPoint
{
    public string Type { get; init; } = string.Empty;
    public double[] Coordinates { get; init; } = [];

    public GeoJsonPoint()
    {
    }

    public GeoJsonPoint(string type, double[] coordinates)
    {
        Type = type;
        Coordinates = coordinates;
    }
}

public sealed record GeoJsonPolygon
{
    public string Type { get; init; } = string.Empty;

    public double[][][] Coordinates { get; init; } = [];

    public GeoJsonPolygon()
    {
    }

    public GeoJsonPolygon(string type, double[][][] coordinates)
    {
        Type = type;
        Coordinates = coordinates;
    }
}

public sealed record PositionCoordinates(double Longitude, double Latitude);
