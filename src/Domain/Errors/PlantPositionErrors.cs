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

    [ErrorMetadata(
        Description = "The requested operation exceeds the resource budget limit.",
        Conditions = "The existing or requested position count or geometry vertex complexity exceeds configured threshold.",
        Distinctions = "Defensive budget guard per defensive operation policy.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResourceBudgetExceeded =
        Error.Conflict("PlantPosition.ResourceBudgetExceeded", "The requested operation exceeds the resource budget limit.");

    [ErrorMetadata(
        Description = "The layout snapshot is stale due to concurrent modifications.",
        Conditions = "The layout snapshot token does not match the recalculated token at commit time.",
        Distinctions = "Enforces optimistic concurrency and layout freshness per UC-036.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LayoutStale =
        Error.Conflict("PlantPosition.LayoutStale", "The layout snapshot is stale due to concurrent modifications.");

    [ErrorMetadata(
        Description = "The planting row length is exhausted and cannot accommodate additional positions.",
        Conditions = "The anchor position is at or beyond row end or geometry cannot advance further.",
        Distinctions = "Enforces spatial advance requirements for Append mode per UC-036.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RowLengthExhausted =
        Error.Conflict("PlantPosition.RowLengthExhausted", "The planting row length is exhausted and cannot accommodate additional positions.");

    [ErrorMetadata(
        Description = "The plant position has been modified by another operation.",
        Conditions = "The supplied rowVersion does not match current database rowVersion.",
        Distinctions = "Enforces optimistic concurrency on position coordinate correction per UC-036.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ConcurrencyConflict =
        Error.Conflict("PlantPosition.ConcurrencyConflict", "The plant position has been modified by another operation.");

    [ErrorMetadata(
        Description = "Append mode requires existing positions on the planting row.",
        Conditions = "Attempting to append positions to a row that has zero positions.",
        Distinctions = "Validation error per UC-036 alt flow.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AppendRequiresExistingPositions =
        Error.Validation("PlantPosition.AppendRequiresExistingPositions", "Append mode requires existing positions on the planting row.");

    [ErrorMetadata(
        Description = "Reducing the number of plant positions on a row is not supported.",
        Conditions = "Attempting to generate fewer positions than currently exist on the planting row.",
        Distinctions = "Enforces position stability and immutability per GBR-36 and ADR-021.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReductionNotSupported =
        Error.Conflict("PlantPosition.ReductionNotSupported", "Reducing the number of plant positions on a row is not supported.");
}
