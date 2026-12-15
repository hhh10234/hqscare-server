using NetTopologySuite.Geometries;

namespace HQSCare.Application.Features.Orchards.Common;

public sealed record PlantPositionDistanceResult(
    Guid PositionId,
    int PositionCode,
    Point Coordinates,
    double DistanceMeters,
    bool IsFar
);
