using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class ZoneErrors
{
    public const string NotFoundCode = "Zone.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The zone was not found.",
        Conditions = "The requested zone ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Zone with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Invalid zone polygon geometry.",
        Conditions = "The supplied polygon geometry is invalid or empty.",
        Distinctions = "Enforces topological validity per UC-034.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidGeometry =
        Error.Validation("Zone.InvalidGeometry", "The zone polygon geometry is invalid or empty.");

    [ErrorMetadata(
        Description = "Invalid zone polygon spatial reference identifier (SRID).",
        Conditions = "The supplied polygon geometry does not use SRID 4326.",
        Distinctions = "Enforces coordinate system requirement per ADR-020.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidSrid =
        Error.Validation("Zone.InvalidSrid", "The zone polygon geometry must use SRID 4326.");

    [ErrorMetadata(
        Description = "Zone polygon is not within member orchard boundary.",
        Conditions = "The zone polygon extends outside or is not contained within the member orchard boundary.",
        Distinctions = "Enforces containment hierarchy per UC-034 step 4.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotWithinOrchardBoundary =
        Error.Validation("Zone.NotWithinOrchardBoundary", "The zone polygon must be completely within the member orchard boundary.");

    [ErrorMetadata(
        Description = "Zone polygon overlaps with an existing zone.",
        Conditions = "The zone polygon overlaps with another zone in the same member orchard.",
        Distinctions = "Enforces non-overlapping zones per UC-034 step 4.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OverlapsWithExistingZone =
        Error.Conflict("Zone.OverlapsWithExistingZone", "The zone polygon overlaps with an existing zone in the member orchard.");

    [ErrorMetadata(
        Description = "Zone polygon does not contain all existing planting rows.",
        Conditions = "An updated zone polygon fails to contain all planting rows currently belonging to the zone.",
        Distinctions = "Enforces geometric preservation per UC-034 alt flow 1.1 and GBR-35.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DoesNotContainAllPlantingRows =
        Error.Validation("Zone.DoesNotContainAllPlantingRows", "The updated zone polygon must continue to contain all existing planting rows.");

    [ErrorMetadata(
        Description = "Cannot delete zone that contains planting rows.",
        Conditions = "Attempting to delete a zone that still has associated planting rows.",
        Distinctions = "Enforces business rule GBR-13 and UC-034 alt flow 1.2.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotDeleteWithRows =
        Error.Conflict("Zone.CannotDeleteWithRows", "Cannot delete a zone that contains planting rows.");

    [ErrorMetadata(
        Description = "Orchard boundary is required before configuring zones.",
        Conditions = "Attempting to create or update a zone when the member orchard has no boundary configured.",
        Distinctions = "Enforces boundary existence prerequisite per UC-034.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OrchardBoundaryRequired =
        Error.Conflict("Zone.OrchardBoundaryRequired", "The member orchard must have a configured boundary before zones can be created or updated.");

    [ErrorMetadata(
        Description = "Zone code already exists in the orchard.",
        Conditions = "Attempting to create a zone with a code that already exists in the same member orchard.",
        Distinctions = "Enforces uniqueness of zone code within orchard per UC-034.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ZoneCodeAlreadyExists =
        Error.Conflict("Zone.ZoneCodeAlreadyExists", "A zone with the specified code already exists in this orchard.");

    [ErrorMetadata(
        Description = "The zone name already exists within the orchard.",
        Conditions = "A create or rename conflicts with the normalized name of another zone in the same orchard under the enforced name key.",
        Distinctions = "The same name in a different orchard is allowed; this conflict is separate from code uniqueness and geometry checks.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NameAlreadyExists =
        Error.Conflict("Zone.NameAlreadyExists", "A zone with this name already exists in this orchard.");

    [ErrorMetadata(
        Description = "Cannot delete zone that has associated history records.",
        Conditions = "Attempting to delete a zone that has associated records in crop seasons, care tasks, findings, delivery lots, inspection results, revenue transactions, harvest records, operational expenses, or change history.",
        Distinctions = "Enforces business rule GBR-13 and UC-034 alt flow 1.2 history preservation.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotDeleteWithHistory =
        Error.Conflict("Zone.CannotDeleteWithHistory", "Cannot delete a zone that has associated historical records.");

    [ErrorMetadata(
        Description = "Unable to allocate a unique server-generated zone code within the bounded attempt limit.",
        Conditions = "All bounded automatic zone code generation attempts collided with existing zone codes in the same member orchard.",
        Distinctions = "Distinct from Zone.ZoneCodeAlreadyExists which applies when a client-supplied manual zone code collides or a concurrent unique constraint violation occurs.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ZoneCodeAllocationFailed =
        Error.Conflict("Zone.ZoneCodeAllocationFailed", "Unable to allocate a unique zone code after the maximum number of attempts.");

    [ErrorMetadata(
        Description = "Zone map read exceeds the configured resource budget for complete orchard zone loading.",
        Conditions = "The total number of zones, polygon vertices, or serialized payload size in the member orchard exceeds the defensive map read budget.",
        Distinctions = "Enforces bounded resource consumption for complete zone map reads per Issue #27.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error MapReadLimitExceeded =
        Error.Conflict("Zone.MapReadLimitExceeded", "The orchard zone dataset exceeds the maximum limit allowed for a complete map read.");

    [ErrorMetadata(
        Description = "Cannot auto-generate or copy layout because the zone already has planting rows.",
        Conditions = "Attempting to auto-generate planting rows or copy a layout from a version into a zone that already contains active planting rows.",
        Distinctions = "Distinct from Zone.CannotDeleteWithRows which applies when deleting a zone.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyHasPlantingRows =
        Error.Conflict("Zone.AlreadyHasPlantingRows", "Cannot generate or copy planting rows into a zone that already has planting rows.");

    [ErrorMetadata(
        Description = "The zone polygon area is insufficient for the requested auto-layout parameters.",
        Conditions = "After applying the boundary margin, row spacing, or plant spacing parameters, the usable zone interior cannot accommodate valid planting rows.",
        Distinctions = "Geometric feasibility validation error for auto-layout; distinct from Zone.InvalidGeometry which checks polygon topology.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InsufficientAreaForAutoLayout =
        Error.Validation("Zone.InsufficientAreaForAutoLayout", "The zone polygon area is insufficient for the requested auto-layout parameters.");

    [ErrorMetadata(
        Description = "The source version layout is incompatible with the current zone polygon.",
        Conditions = "Attempting to copy planting rows and positions from a layout version whose geometries extend outside or are incompatible with the target zone's current polygon.",
        Distinctions = "Distinct from Zone.NotWithinOrchardBoundary and Zone.DoesNotContainAllPlantingRows; applies specifically when copying layout from a saved orchard layout version.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error VersionLayoutIncompatibleWithCurrentPolygon =
        Error.Conflict("Zone.VersionLayoutIncompatibleWithCurrentPolygon", "The layout from the selected version is incompatible with the current zone polygon.");
}
