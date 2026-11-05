namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record ConfigurePlantPositionsResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid RowId { get; init; }
    public string Mode { get; init; } = string.Empty;
    public int TotalPositions { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public IReadOnlyList<PlantPositionTotalStateDto> Positions { get; init; } = [];

    public ConfigurePlantPositionsResponse()
    {
    }

    public ConfigurePlantPositionsResponse(
        Guid rowId,
        string mode,
        int totalPositions,
        string rowVersion,
        IReadOnlyList<PlantPositionTotalStateDto> positions)
    {
        RowId = rowId;
        Mode = mode;
        TotalPositions = totalPositions;
        _rowVersion = rowVersion;
        Positions = positions;
    }

    public ConfigurePlantPositionsResponse(
        Guid rowId,
        string mode,
        int totalPositions,
        Func<string> rowVersionProvider,
        IReadOnlyList<PlantPositionTotalStateDto> positions)
    {
        RowId = rowId;
        Mode = mode;
        TotalPositions = totalPositions;
        _rowVersionProvider = rowVersionProvider;
        Positions = positions;
    }
}
