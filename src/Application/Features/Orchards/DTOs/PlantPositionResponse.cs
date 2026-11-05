namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record PlantPositionResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public int PositionCode { get; init; }
    public PositionCoordinatesDto Coordinates { get; init; } = null!;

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
        PositionCoordinatesDto coordinates,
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
        PositionCoordinatesDto coordinates,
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
