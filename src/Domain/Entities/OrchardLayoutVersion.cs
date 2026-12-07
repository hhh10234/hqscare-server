using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class OrchardLayoutVersion : BaseEntity
{
    public const int MaxVersionNameLength = 150;
    public const int MaxNotesLength = 1000;
    public const int MaxSourceTypeLength = 30;
    public const int MaxCropSeasonNameLength = 150;
    public const int MaxManualVersionsPerOrchard = 20;

    public const string SourceTypeManual = "Manual";
    public const string SourceTypeAutoBeforeRelocate = "AutoBeforeRelocate";
    public const string SourceTypeCropSeasonClosed = "CropSeasonClosed";

    private OrchardLayoutVersion()
    {
    }

    private OrchardLayoutVersion(
        Guid id,
        Guid memberOrchardId,
        int versionNumber,
        string versionName,
        string? notes,
        string sourceType,
        Guid? cropSeasonId,
        string? cropSeasonName,
        DateTimeOffset capturedAt,
        Guid? capturedByUserId,
        int zoneCount,
        int rowCount,
        int positionCount,
        int activePlantCount,
        double? boundaryAreaSquareMeters,
        byte[] compressedPayload)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        VersionNumber = versionNumber;
        VersionName = versionName;
        Notes = notes;
        SourceType = sourceType;
        CropSeasonId = cropSeasonId;
        CropSeasonName = cropSeasonName;
        CapturedAt = capturedAt;
        CapturedByUserId = capturedByUserId;
        ZoneCount = zoneCount;
        RowCount = rowCount;
        PositionCount = positionCount;
        ActivePlantCount = activePlantCount;
        BoundaryAreaSquareMeters = boundaryAreaSquareMeters;
        CompressedPayload = compressedPayload;
    }

    public Guid MemberOrchardId { get; private set; }

    public int VersionNumber { get; private set; }

    public string VersionName { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    public string SourceType { get; private set; } = string.Empty;

    public Guid? CropSeasonId { get; private set; }

    public string? CropSeasonName { get; private set; }

    public DateTimeOffset CapturedAt { get; private set; }

    public Guid? CapturedByUserId { get; private set; }

    public int ZoneCount { get; private set; }

    public int RowCount { get; private set; }

    public int PositionCount { get; private set; }

    public int ActivePlantCount { get; private set; }

    public double? BoundaryAreaSquareMeters { get; private set; }

    public byte[] CompressedPayload { get; private set; } = [];

    public byte[] RowVersion { get; private set; } = [];

    public MemberOrchard? MemberOrchard { get; private set; }

    public CropSeason? CropSeason { get; private set; }

    public User? CapturedByUser { get; private set; }

    public bool IsSystemVersion =>
        string.Equals(SourceType, SourceTypeAutoBeforeRelocate, StringComparison.Ordinal)
        || string.Equals(SourceType, SourceTypeCropSeasonClosed, StringComparison.Ordinal);

    public static OrchardLayoutVersion Create(
        Guid memberOrchardId,
        int versionNumber,
        string versionName,
        string? notes,
        string sourceType,
        Guid? cropSeasonId,
        string? cropSeasonName,
        DateTimeOffset capturedAt,
        Guid? capturedByUserId,
        int zoneCount,
        int rowCount,
        int positionCount,
        int activePlantCount,
        double? boundaryAreaSquareMeters,
        byte[] compressedPayload)
    {
        if (memberOrchardId == Guid.Empty)
        {
            throw new ArgumentException("Member orchard identifier cannot be empty Guid.", nameof(memberOrchardId));
        }

        if (versionNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(versionNumber), "Version number must be positive.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(versionName);
        var trimmedName = versionName.Trim();
        if (trimmedName.Length > MaxVersionNameLength)
        {
            throw new ArgumentException($"Version name cannot exceed {MaxVersionNameLength} characters.", nameof(versionName));
        }

        var normalizedNotes = NormalizeNotes(notes);

        if (sourceType is not (SourceTypeManual or SourceTypeAutoBeforeRelocate or SourceTypeCropSeasonClosed))
        {
            throw new ArgumentException($"Invalid source type '{sourceType}'.", nameof(sourceType));
        }

        if (cropSeasonId == Guid.Empty)
        {
            throw new ArgumentException("Crop season identifier cannot be empty Guid.", nameof(cropSeasonId));
        }

        var normalizedSeasonName = string.IsNullOrWhiteSpace(cropSeasonName) ? null : cropSeasonName.Trim();
        if (normalizedSeasonName is { Length: > MaxCropSeasonNameLength })
        {
            normalizedSeasonName = normalizedSeasonName[..MaxCropSeasonNameLength];
        }

        if (capturedByUserId == Guid.Empty)
        {
            throw new ArgumentException("Captured-by user identifier cannot be empty Guid.", nameof(capturedByUserId));
        }

        ArgumentNullException.ThrowIfNull(compressedPayload);
        if (compressedPayload.Length == 0)
        {
            throw new ArgumentException("Compressed snapshot payload cannot be empty.", nameof(compressedPayload));
        }

        return new OrchardLayoutVersion(
            Guid.NewGuid(),
            memberOrchardId,
            versionNumber,
            trimmedName,
            normalizedNotes,
            sourceType,
            cropSeasonId,
            normalizedSeasonName,
            capturedAt,
            capturedByUserId,
            zoneCount,
            rowCount,
            positionCount,
            activePlantCount,
            boundaryAreaSquareMeters,
            compressedPayload);
    }

    public Result CanDelete()
    {
        if (IsSystemVersion)
        {
            return Result.Failure(OrchardLayoutVersionErrors.CannotDeleteSystemVersion);
        }

        return Result.Success();
    }

    public void UpdateMetadata(string versionName, string? notes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(versionName);
        var trimmedName = versionName.Trim();
        if (trimmedName.Length > MaxVersionNameLength)
        {
            throw new ArgumentException($"Version name cannot exceed {MaxVersionNameLength} characters.", nameof(versionName));
        }

        VersionName = trimmedName;
        Notes = NormalizeNotes(notes);
    }

    private static string? NormalizeNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return null;
        }

        var trimmed = notes.Trim();
        if (trimmed.Length > MaxNotesLength)
        {
            throw new ArgumentException($"Notes cannot exceed {MaxNotesLength} characters.", nameof(notes));
        }

        return trimmed;
    }
}
