namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record RelocateOrchardResponseDto(
    Guid OrchardId,
    GeoJsonPolygonDto Boundary,
    string BoundaryRowVersion,
    int RelocatedZoneCount,
    int RelocatedRowCount,
    int RelocatedPositionCount,
    Guid? CapturedPreRelocateVersionId)
{
    private readonly Func<string>? _boundaryRowVersionProvider;
    private readonly string _boundaryRowVersion = BoundaryRowVersion;

    public string BoundaryRowVersion
    {
        get => _boundaryRowVersionProvider is not null ? _boundaryRowVersionProvider() : _boundaryRowVersion;
        init => _boundaryRowVersion = value;
    }

    public int RelocatedZoneCount { get; init; } = RelocatedZoneCount;

    public int RelocatedRowCount { get; init; } = RelocatedRowCount;

    public int RelocatedPositionCount { get; init; } = RelocatedPositionCount;

    public Guid? CapturedPreRelocateVersionId { get; init; } = CapturedPreRelocateVersionId;

    internal RelocateOrchardResponseDto(
        Guid orchardId,
        GeoJsonPolygonDto boundary,
        Func<string> boundaryRowVersionProvider,
        int relocatedZoneCount,
        int relocatedRowCount,
        int relocatedPositionCount,
        Guid? capturedPreRelocateVersionId)
        : this(
            orchardId,
            boundary,
            string.Empty,
            relocatedZoneCount,
            relocatedRowCount,
            relocatedPositionCount,
            capturedPreRelocateVersionId)
    {
        _boundaryRowVersionProvider = boundaryRowVersionProvider;
    }
}
