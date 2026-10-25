using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class PlantPositionErrors
{
    public const string NotFoundCode = "PlantPosition.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The plant position was not found.",
        Conditions = "The requested plant position ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Plant position with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Invalid plant position coordinates.",
        Conditions = "The supplied Point geometry is invalid or empty.",
        Distinctions = "Enforces coordinate validity per UC-036.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidCoordinates =
        Error.Validation("PlantPosition.InvalidCoordinates", "The plant position coordinates are invalid or empty.");

    [ErrorMetadata(
        Description = "Invalid plant position spatial reference identifier (SRID).",
        Conditions = "The supplied Point geometry does not use SRID 4326.",
        Distinctions = "Enforces coordinate system requirement per ADR-020.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidSrid =
        Error.Validation("PlantPosition.InvalidSrid", "The plant position coordinates must use SRID 4326.");

    [ErrorMetadata(
        Description = "Invalid plant position code.",
        Conditions = "The supplied position code is less than or equal to 0.",
        Distinctions = "Enforces sequential positive integer requirement per GBR-39.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidPositionCode =
        Error.Validation("PlantPosition.InvalidPositionCode", "Position code must be a positive integer.");

    [ErrorMetadata(
        Description = "Plant position coordinates are not within zone polygon.",
        Conditions = "The plant position coordinates fall outside the zone polygon.",
        Distinctions = "Enforces spatial containment hierarchy per UC-036:464.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotWithinZonePolygon =
        Error.Validation("PlantPosition.NotWithinZonePolygon", "The plant position coordinates must be within the zone polygon.");

    [ErrorMetadata(
        Description = "Cannot regenerate positions for row that already has plants.",
        Conditions = "Attempting to regenerate or recreate positions for a planting row that already has associated plants.",
        Distinctions = "Enforces physical position stability per GBR-36 and UC-036 alt flow 4.2.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotRegenerateWithPlants =
        Error.Conflict("PlantPosition.CannotRegenerateWithPlants", "Cannot regenerate positions for a planting row that already has plants.");
}
