namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record ClearRowPositionsResponseDto(
    Guid RowId,
    int DeletedCount,
    string RowVersion)
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = RowVersion;

    public string RowVersion
    {
        get => _rowVersionProvider is not null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    internal ClearRowPositionsResponseDto(
        Guid rowId,
        int deletedCount,
        Func<string> rowVersionProvider)
        : this(rowId, deletedCount, string.Empty)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
