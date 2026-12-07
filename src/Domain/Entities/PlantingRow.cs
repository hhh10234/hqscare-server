using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;

namespace HQSCare.Domain.Entities;

public sealed class PlantingRow : BaseEntity
{
    private readonly List<PlantPosition> _positions = [];

    private PlantingRow()
    {
    }

    private PlantingRow(
        Guid id,
        Guid zoneId,
        string rowName,
        LineString rowLineGeometry)
        : base(id)
    {
        ZoneId = zoneId;
        RowName = rowName.Trim();
        RowLineGeometry = rowLineGeometry;
    }

    public const int MaxRowNameLength = 100;
    public const int SridWgs84 = 4326;

    public Guid ZoneId { get; private set; }

    public string RowName { get; private set; } = string.Empty;

    public LineString RowLineGeometry { get; private set; } = null!;

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public Zone? Zone { get; private set; }

    public IReadOnlyCollection<PlantPosition> Positions => _positions.AsReadOnly();

    public static PlantingRow Create(
        Guid zoneId,
        string rowName,
        LineString rowLineGeometry)
    {
        if (zoneId == Guid.Empty)
        {
            throw new ArgumentException("Zone identifier cannot be empty Guid.", nameof(zoneId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(rowName);
        ArgumentNullException.ThrowIfNull(rowLineGeometry);

        if (rowName.Trim().Length > MaxRowNameLength)
        {
            throw new ArgumentException($"Row name cannot exceed {MaxRowNameLength} characters.", nameof(rowName));
        }

        if (rowLineGeometry.SRID != SridWgs84)
        {
            throw new ArgumentException($"Planting row line geometry must use SRID {SridWgs84}.", nameof(rowLineGeometry));
        }

        if (!rowLineGeometry.IsValid || rowLineGeometry.IsEmpty)
        {
            throw new ArgumentException("Planting row line geometry must be valid and non-empty.", nameof(rowLineGeometry));
        }

        if (rowLineGeometry.NumPoints < 2)
        {
            throw new ArgumentException("Planting row line must have at least 2 points.", nameof(rowLineGeometry));
        }

        return new PlantingRow(
            Guid.NewGuid(),
            zoneId,
            rowName,
            rowLineGeometry);
    }

    public void UpdateDetails(string rowName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rowName);

        if (rowName.Trim().Length > MaxRowNameLength)
        {
            throw new ArgumentException($"Row name cannot exceed {MaxRowNameLength} characters.", nameof(rowName));
        }

        RowName = rowName.Trim();
    }

    public Result UpdateGeometry(LineString newGeometry)
    {
        ArgumentNullException.ThrowIfNull(newGeometry);

        if (newGeometry.SRID != SridWgs84)
        {
            return Result.Failure(PlantingRowErrors.InvalidSrid);
        }

        if (!newGeometry.IsValid || newGeometry.IsEmpty)
        {
            return Result.Failure(PlantingRowErrors.InvalidGeometry);
        }

        if (newGeometry.NumPoints < 2)
        {
            return Result.Failure(PlantingRowErrors.InsufficientPoints);
        }

        RowLineGeometry = newGeometry;
        return Result.Success();
    }

    public static Result ValidateWithinZone(LineString rowLine, Polygon zonePolygon)
    {
        ArgumentNullException.ThrowIfNull(rowLine);
        ArgumentNullException.ThrowIfNull(zonePolygon);

        if (!zonePolygon.Covers(rowLine))
        {
            return Result.Failure(PlantingRowErrors.NotWithinZonePolygon);
        }

        return Result.Success();
    }

    public Result CanDelete()
    {
        if (_positions.Count > 0)
        {
            return Result.Failure(PlantingRowErrors.CannotDeleteWithPositions);
        }

        return Result.Success();
    }

    public void AddPosition(PlantPosition position)
    {
        ArgumentNullException.ThrowIfNull(position);
        _positions.Add(position);
    }

    public static string BuildArchivedRowName(string currentRowName, Guid rowId)
    {
        var suffix = $"~del~{rowId:N}";
        var maxPrefixLength = MaxRowNameLength - suffix.Length;
        var trimmed = (currentRowName ?? string.Empty).Trim();
        var prefix = trimmed.Length <= maxPrefixLength ? trimmed : trimmed[..maxPrefixLength].TrimEnd();
        if (prefix.Length > 0 && char.IsHighSurrogate(prefix[^1]))
        {
            prefix = prefix[..^1];
        }

        return string.Concat(prefix, suffix);
    }

    public void SoftDelete(DateTimeOffset deletedAt)
    {
        if (IsDeleted)
        {
            return;
        }

        RowName = BuildArchivedRowName(RowName, Id);
        IsDeleted = true;
        DeletedAt = deletedAt;
    }
}
