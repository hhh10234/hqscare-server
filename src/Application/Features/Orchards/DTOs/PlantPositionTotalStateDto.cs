namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record PlantPositionTotalStateDto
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
    public string ActionTaken { get; init; } = string.Empty;

    public PlantPositionTotalStateDto()
    {
    }

    public PlantPositionTotalStateDto(
        Guid id,
        int positionCode,
        PositionCoordinatesDto coordinates,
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

    public PlantPositionTotalStateDto(
        Guid id,
        int positionCode,
        PositionCoordinatesDto coordinates,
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
