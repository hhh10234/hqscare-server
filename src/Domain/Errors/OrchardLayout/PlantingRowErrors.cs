using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class PlantingRowErrors
{
    public const string NotFoundCode = "PlantingRow.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The planting row was not found.",
        Conditions = "The requested planting row ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Planting row with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Invalid planting row line geometry.",
        Conditions = "The supplied LineString geometry is invalid or empty.",
        Distinctions = "Enforces topological validity per UC-035.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidGeometry =
        Error.Validation("PlantingRow.InvalidGeometry", "The planting row geometry is invalid or empty.");

    [ErrorMetadata(
        Description = "Invalid planting row spatial reference identifier (SRID).",
        Conditions = "The supplied LineString geometry does not use SRID 4326.",
        Distinctions = "Enforces coordinate system requirement per ADR-020.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidSrid =
        Error.Validation("PlantingRow.InvalidSrid", "The planting row geometry must use SRID 4326.");

    [ErrorMetadata(
        Description = "Planting row line requires at least 2 points.",
        Conditions = "The supplied LineString geometry has fewer than 2 points.",
        Distinctions = "Enforces minimum points requirement per UC-035 and GBR-35.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InsufficientPoints =
        Error.Validation("PlantingRow.InsufficientPoints", "The planting row line must have at least 2 points.");

    [ErrorMetadata(
        Description = "Planting row is not within zone polygon.",
        Conditions = "The planting row line extends outside or is not contained within the zone polygon.",
        Distinctions = "Enforces containment hierarchy per UC-035 step 4 and GBR-35.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotWithinZonePolygon =
        Error.Validation("PlantingRow.NotWithinZonePolygon", "The planting row must be completely within the zone polygon.");

    [ErrorMetadata(
        Description = "Cannot delete planting row that contains plant positions.",
        Conditions = "Attempting to delete a planting row that still has associated plant positions.",
        Distinctions = "Enforces business rule GBR-13 and UC-035 alt flow 1.2.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotDeleteWithPositions =
        Error.Conflict("PlantingRow.CannotDeleteWithPositions", "Cannot delete a planting row that contains plant positions.");

    [ErrorMetadata(
        Description = "Cannot delete planting row that has associated historical records.",
        Conditions = "Attempting to delete a planting row that has associated care tasks, inspection results, or findings.",
        Distinctions = "Enforces business rule GBR-13 and UC-035 alt flow 1.2.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotDeleteWithHistory =
        Error.Conflict("PlantingRow.CannotDeleteWithHistory", "Cannot delete a planting row that has associated historical records.");

    [ErrorMetadata(
        Description = "Planting row code already exists in zone.",
        Conditions = "A planting row with the same normalized code already exists in the same zone.",
        Distinctions = "Enforces row code uniqueness per zone under GBR-35 and UC-035.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RowCodeAlreadyExists =
        Error.Conflict("PlantingRow.RowCodeAlreadyExists", "A planting row with this row code already exists in the zone.");

    [ErrorMetadata(
        Description = "The planting row name already exists within the zone.",
        Conditions = "A create or rename conflicts with the normalized name of another planting row in the same zone under the enforced name key.",
        Distinctions = "The same name in a different zone is allowed; this conflict is separate from legacy row code uniqueness.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NameAlreadyExists =
        Error.Conflict("PlantingRow.NameAlreadyExists", "A planting row with this name already exists in this zone.");

    [ErrorMetadata(
        Description = "Geodetic distance calculation failed.",
        Conditions = "Resource budget exhaustion, timeout, or solver failure during geodetic distance evaluation.",
        Distinctions = "Internal server failure during branch-and-bound computation per SPEC Section 6.",
        DefaultHttpStatus = 500,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DistanceCalculationFailed =
        Error.Failure("PlantingRow.DistanceCalculationFailed", "Geodetic distance calculation failed due to resource or time limit exhaustion.");
}
