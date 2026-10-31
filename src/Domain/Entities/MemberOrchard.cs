using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;

namespace HQSCare.Domain.Entities;

public sealed class MemberOrchard : BaseEntity
{
    private MemberOrchard()
    {
    }

    private MemberOrchard(
        Guid id,
        string orchardCode,
        string orchardName,
        string address,
        decimal? approximateArea,
        string? contactInformation,
        Guid? ownerId)
        : base(id)
    {
        OrchardCode = NormalizeCode(orchardCode);
        OrchardName = orchardName.Trim();
        Address = address.Trim();
        ApproximateArea = approximateArea;
        ContactInformation = string.IsNullOrWhiteSpace(contactInformation) ? null : contactInformation.Trim();
        OwnerId = ownerId;
        Status = OrchardStatus.Active;
        Boundary = null;
    }

    public const int MaxOrchardCodeLength = 50;
    public const int MaxOrchardNameLength = 150;
    public const int MaxAddressLength = 250;
    public const int MaxContactInformationLength = 250;
    public const int SridWgs84 = 4326;

    public string OrchardCode { get; private set; } = string.Empty;

    public string OrchardName { get; private set; } = string.Empty;

    public string Address { get; private set; } = string.Empty;

    public decimal? ApproximateArea { get; private set; }

    public string? ContactInformation { get; private set; }

    public Polygon? Boundary { get; private set; }

    public OrchardStatus Status { get; private set; } = OrchardStatus.Active;

    public Guid? OwnerId { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public User? Owner { get; private set; }

    private readonly List<Zone> _zones = [];
    public IReadOnlyCollection<Zone> Zones => _zones.AsReadOnly();

    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();

    public static MemberOrchard Create(
        string orchardCode,
        string orchardName,
        string address,
        decimal? approximateArea = null,
        string? contactInformation = null,
        Guid? ownerId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orchardCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(orchardName);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);

        if (orchardCode.Trim().Length > MaxOrchardCodeLength)
        {
            throw new ArgumentException($"Orchard code cannot exceed {MaxOrchardCodeLength} characters.", nameof(orchardCode));
        }

        if (orchardName.Trim().Length > MaxOrchardNameLength)
        {
            throw new ArgumentException($"Orchard name cannot exceed {MaxOrchardNameLength} characters.", nameof(orchardName));
        }

        if (address.Trim().Length > MaxAddressLength)
        {
            throw new ArgumentException($"Address cannot exceed {MaxAddressLength} characters.", nameof(address));
        }

        if (approximateArea < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(approximateArea), "Approximate area cannot be negative.");
        }

        if (contactInformation != null && contactInformation.Trim().Length > MaxContactInformationLength)
        {
            throw new ArgumentException($"Contact information cannot exceed {MaxContactInformationLength} characters.", nameof(contactInformation));
        }

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner identifier cannot be empty Guid.", nameof(ownerId));
        }

        return new MemberOrchard(
            Guid.NewGuid(),
            orchardCode,
            orchardName,
            address,
            approximateArea,
            contactInformation,
            ownerId);
    }

    public void UpdateDetails(
        string orchardName,
        string address,
        decimal? approximateArea,
        string? contactInformation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orchardName);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);

        if (orchardName.Trim().Length > MaxOrchardNameLength)
        {
            throw new ArgumentException($"Orchard name cannot exceed {MaxOrchardNameLength} characters.", nameof(orchardName));
        }

        if (address.Trim().Length > MaxAddressLength)
        {
            throw new ArgumentException($"Address cannot exceed {MaxAddressLength} characters.", nameof(address));
        }

        if (approximateArea < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(approximateArea), "Approximate area cannot be negative.");
        }

        if (contactInformation != null && contactInformation.Trim().Length > MaxContactInformationLength)
        {
            throw new ArgumentException($"Contact information cannot exceed {MaxContactInformationLength} characters.", nameof(contactInformation));
        }

        OrchardName = orchardName.Trim();
        Address = address.Trim();
        ApproximateArea = approximateArea;
        ContactInformation = string.IsNullOrWhiteSpace(contactInformation) ? null : contactInformation.Trim();
    }

    public Result UpdateBoundary(Polygon? boundary)
    {
        if (Status != OrchardStatus.Active)
        {
            return Result.Failure(MemberOrchardErrors.BoundaryRequiresActiveOrchard);
        }

        if (boundary == null)
        {
            Boundary = null;
            return Result.Success();
        }

        if (boundary.SRID != SridWgs84)
        {
            return Result.Failure(MemberOrchardErrors.InvalidBoundarySrid);
        }

        if (!boundary.IsValid || boundary.IsEmpty)
        {
            return Result.Failure(MemberOrchardErrors.InvalidBoundaryGeometry);
        }

        Boundary = boundary;
        return Result.Success();
    }

    public static Result ValidateCoversAllZones(Polygon newBoundary, IEnumerable<Polygon> existingZonePolygons)
    {
        ArgumentNullException.ThrowIfNull(newBoundary);
        ArgumentNullException.ThrowIfNull(existingZonePolygons);

        foreach (var zonePolygon in existingZonePolygons)
        {
            if (!newBoundary.Covers(zonePolygon))
            {
                return Result.Failure(MemberOrchardErrors.ZonesOutsideCorrectedBoundary);
            }
        }

        return Result.Success();
    }

    public Result AssignOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            return Result.Failure(MemberOrchardErrors.InvalidOwnerId);
        }

        if (OwnerId.HasValue)
        {
            if (OwnerId.Value == ownerId)
            {
                return Result.Success();
            }

            return Result.Failure(MemberOrchardErrors.AlreadyHasOwner);
        }

        OwnerId = ownerId;
        return Result.Success();
    }

    public Result Deactivate(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(MemberOrchardErrors.ReasonRequired);
        }

        if (Status == OrchardStatus.Inactive)
        {
            return Result.Failure(MemberOrchardErrors.AlreadyInactive);
        }

        Status = OrchardStatus.Inactive;
        return Result.Success();
    }

    public Result Activate(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(MemberOrchardErrors.ReasonRequired);
        }

        if (Status == OrchardStatus.Active)
        {
            return Result.Failure(MemberOrchardErrors.AlreadyActive);
        }

        Status = OrchardStatus.Active;
        return Result.Success();
    }
}
