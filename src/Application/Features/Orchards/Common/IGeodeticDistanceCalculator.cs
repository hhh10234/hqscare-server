using HQSCare.Domain.Common;
using NetTopologySuite.Geometries;

namespace HQSCare.Application.Features.Orchards.Common;

public sealed record PlantPositionDistanceResult(
    Guid PositionId,
    int PositionCode,
    Point Coordinates,
    double DistanceMeters,
    bool IsFar
);

public interface IGeodeticDistanceCalculator
{
    /// <summary>
    /// Calculates minimum geodetic distance from each plant position to the planting row LineString.
    /// Returns whole-request Failure with PlantingRow.DistanceCalculationFailed if candidate budget is exhausted
    /// or cooperative 10-second timebox expires.
    /// Rethrows OperationCanceledException if the external cancellation token is triggered.
    /// </summary>
    Task<Result<IReadOnlyList<PlantPositionDistanceResult>>> CalculateDistancesAsync(
        LineString rowLineGeometry,
        IReadOnlyList<(Guid PositionId, int PositionCode, Point Coordinates)> positions,
        CancellationToken ct = default);
}
