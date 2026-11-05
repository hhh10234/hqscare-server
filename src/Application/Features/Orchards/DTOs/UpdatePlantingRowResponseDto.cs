namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record UpdatePlantingRowResponseDto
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

    public bool HasFarPositions { get; init; }
    public IReadOnlyList<FarPlantPositionDto> FarPositions { get; init; } = [];

    public UpdatePlantingRowResponseDto()
    {
    }

    public UpdatePlantingRowResponseDto(
        Guid id,
        Guid zoneId,
        string rowCode,
        string rowName,
        GeoJsonLineStringDto rowLineGeometry,
        string rowVersion,
        bool hasFarPositions,
        IReadOnlyList<FarPlantPositionDto> farPositions)
    {
        Id = id;
        ZoneId = zoneId;
        RowCode = rowCode;
        RowName = rowName;
        RowLineGeometry = rowLineGeometry;
        _rowVersion = rowVersion;
        HasFarPositions = hasFarPositions;
        FarPositions = farPositions;
    }

    public UpdatePlantingRowResponseDto(
        Guid id,
        Guid zoneId,
        string rowCode,
        string rowName,
        GeoJsonLineStringDto rowLineGeometry,
        Func<string> rowVersionProvider,
        bool hasFarPositions,
        IReadOnlyList<FarPlantPositionDto> farPositions)
    {
        Id = id;
        ZoneId = zoneId;
        RowCode = rowCode;
        RowName = rowName;
        RowLineGeometry = rowLineGeometry;
        _rowVersionProvider = rowVersionProvider;
        HasFarPositions = hasFarPositions;
        FarPositions = farPositions;
    }
}
