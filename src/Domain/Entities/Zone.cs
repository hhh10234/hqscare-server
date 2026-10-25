using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;

namespace HQSCare.Domain.Entities;

public sealed class Zone : BaseEntity
{
    private readonly List<PlantingRow> _plantingRows = [];

    private Zone()
    {
    }

    private Zone(
        Guid id,
        Guid memberOrchardId,
        string zoneCode,
        string zoneName,
        Polygon zonePolygon)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        ZoneCode = NormalizeCode(zoneCode);
        ZoneName = zoneName.Trim();
        ZonePolygon = zonePolygon;
    }

    public const int MaxZoneCodeLength = 50;
    public const int MaxZoneNameLength = 100;
    public const int SridWgs84 = 4326;

    public Guid MemberOrchardId { get; private set; }

    public string ZoneCode { get; private set; } = string.Empty;

    public string ZoneName { get; private set; } = string.Empty;

    public Polygon ZonePolygon { get; private set; } = null!;

    public byte[] RowVersion { get; private set; } = [];

    public MemberOrchard? MemberOrchard { get; private set; }

    public IReadOnlyCollection<PlantingRow> PlantingRows => _plantingRows.AsReadOnly();

    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();

    public static Zone Create(
        Guid memberOrchardId,
        string zoneCode,
        string zoneName,
        Polygon zonePolygon)
    {
        if (memberOrchardId == Guid.Empty)
        {
            throw new ArgumentException("Member orchard identifier cannot be empty Guid.", nameof(memberOrchardId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(zoneCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneName);
        ArgumentNullException.ThrowIfNull(zonePolygon);

        if (zoneCode.Trim().Length > MaxZoneCodeLength)
        {
            throw new ArgumentException($"Zone code cannot exceed {MaxZoneCodeLength} characters.", nameof(zoneCode));
        }

        if (zoneName.Trim().Length > MaxZoneNameLength)
        {
            throw new ArgumentException($"Zone name cannot exceed {MaxZoneNameLength} characters.", nameof(zoneName));
        }

        if (zonePolygon.SRID != SridWgs84)
        {
            throw new ArgumentException($"Zone polygon must use SRID {SridWgs84}.", nameof(zonePolygon));
        }

        if (!zonePolygon.IsValid || zonePolygon.IsEmpty)
        {
            throw new ArgumentException("Zone polygon geometry must be valid and non-empty.", nameof(zonePolygon));
        }

        return new Zone(
            Guid.NewGuid(),
            memberOrchardId,
            zoneCode,
            zoneName,
            zonePolygon);
    }

    public void UpdateDetails(string zoneName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneName);

        if (zoneName.Trim().Length > MaxZoneNameLength)
        {
            throw new ArgumentException($"Zone name cannot exceed {MaxZoneNameLength} characters.", nameof(zoneName));
        }

        ZoneName = zoneName.Trim();
    }

    public Result UpdatePolygon(Polygon newPolygon)
    {
        ArgumentNullException.ThrowIfNull(newPolygon);

        if (newPolygon.SRID != SridWgs84)
        {
            return Result.Failure(ZoneErrors.InvalidSrid);
        }

        if (!newPolygon.IsValid || newPolygon.IsEmpty)
        {
            return Result.Failure(ZoneErrors.InvalidGeometry);
        }

        foreach (var row in _plantingRows)
        {
            if (!newPolygon.Covers(row.RowLineGeometry))
            {
                return Result.Failure(ZoneErrors.DoesNotContainAllPlantingRows);
            }
        }

        ZonePolygon = newPolygon;
        return Result.Success();
    }

    public static Result ValidateWithinOrchard(Polygon zonePolygon, Polygon? orchardBoundary)
    {
        ArgumentNullException.ThrowIfNull(zonePolygon);

        if (orchardBoundary == null || !orchardBoundary.Covers(zonePolygon))
        {
            return Result.Failure(ZoneErrors.NotWithinOrchardBoundary);
        }

        return Result.Success();
    }

    public static Result ValidateNoOverlap(Polygon zonePolygon, IEnumerable<Polygon> existingZonePolygons)
    {
        ArgumentNullException.ThrowIfNull(zonePolygon);
        ArgumentNullException.ThrowIfNull(existingZonePolygons);

        foreach (var existing in existingZonePolygons)
        {
            if (existing.Overlaps(zonePolygon) ||
                existing.Covers(zonePolygon) ||
                zonePolygon.Covers(existing) ||
                (existing.Intersects(zonePolygon) && existing.Intersection(zonePolygon).Area > 0))
            {
                return Result.Failure(ZoneErrors.OverlapsWithExistingZone);
            }
        }

        return Result.Success();
    }

    public Result CanDelete()
    {
        if (_plantingRows.Count > 0)
        {
            return Result.Failure(ZoneErrors.CannotDeleteWithRows);
        }

        return Result.Success();
    }

    public void AddPlantingRow(PlantingRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _plantingRows.Add(row);
    }
}
