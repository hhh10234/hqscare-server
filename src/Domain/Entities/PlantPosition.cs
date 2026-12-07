using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;

namespace HQSCare.Domain.Entities;

public sealed class PlantPosition : BaseEntity
{
    private readonly List<Plant> _plants = [];

    private PlantPosition()
    {
    }

    private PlantPosition(
        Guid id,
        Guid plantingRowId,
        int positionCode,
        Point coordinates)
        : base(id)
    {
        PlantingRowId = plantingRowId;
        PositionCode = positionCode;
        Coordinates = coordinates;
    }

    public const int SridWgs84 = 4326;

    public Guid PlantingRowId { get; private set; }

    public int PositionCode { get; private set; }

    public Point Coordinates { get; private set; } = null!;

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public PlantingRow? PlantingRow { get; private set; }

    public IReadOnlyCollection<Plant> Plants => _plants.AsReadOnly();

    public bool HasPlants => _plants.Count > 0;

    public static PlantPosition Create(
        Guid plantingRowId,
        int positionCode,
        Point coordinates)
    {
        if (plantingRowId == Guid.Empty)
        {
            throw new ArgumentException("Planting row identifier cannot be empty Guid.", nameof(plantingRowId));
        }

        if (positionCode <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(positionCode), "Position code must be a positive integer.");
        }

        ArgumentNullException.ThrowIfNull(coordinates);

        if (coordinates.SRID != SridWgs84)
        {
            throw new ArgumentException($"Plant position coordinates must use SRID {SridWgs84}.", nameof(coordinates));
        }

        if (!coordinates.IsValid || coordinates.IsEmpty)
        {
            throw new ArgumentException("Plant position coordinates must be valid and non-empty.", nameof(coordinates));
        }

        return new PlantPosition(
            Guid.NewGuid(),
            plantingRowId,
            positionCode,
            coordinates);
    }

    public Result UpdateCoordinates(Point newCoordinates)
    {
        ArgumentNullException.ThrowIfNull(newCoordinates);

        if (newCoordinates.SRID != SridWgs84)
        {
            return Result.Failure(PlantPositionErrors.InvalidSrid);
        }

        if (!newCoordinates.IsValid || newCoordinates.IsEmpty)
        {
            return Result.Failure(PlantPositionErrors.InvalidCoordinates);
        }

        Coordinates = newCoordinates;
        return Result.Success();
    }

    public static Result ValidateWithinZone(Point coordinates, Polygon zonePolygon)
    {
        ArgumentNullException.ThrowIfNull(coordinates);
        ArgumentNullException.ThrowIfNull(zonePolygon);

        if (!zonePolygon.Covers(coordinates))
        {
            return Result.Failure(PlantPositionErrors.NotWithinZonePolygon);
        }

        return Result.Success();
    }

    public void SoftDelete(DateTimeOffset deletedAt)
    {
        if (IsDeleted)
        {
            return;
        }

        IsDeleted = true;
        DeletedAt = deletedAt;
    }
}
