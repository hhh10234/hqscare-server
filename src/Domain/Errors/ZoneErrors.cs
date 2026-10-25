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
}
