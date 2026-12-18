using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Validation;

public static class PlantPositionValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The orchard ID is Guid.Empty.",
        Distinctions = "Field-level validation error for orchard identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "PlantPosition.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Zone identifier is required.",
        Conditions = "The zone ID is Guid.Empty.",
        Distinctions = "Field-level validation error for zone identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneIdRequired = "PlantPosition.ZoneId.Required";

    [ValidationCodeMetadata(
        Description = "Planting row identifier is required.",
        Conditions = "The planting row ID is Guid.Empty.",
        Distinctions = "Field-level validation error for planting row identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowIdRequired = "PlantPosition.RowId.Required";

    [ValidationCodeMetadata(
        Description = "Plant position identifier is required.",
        Conditions = "The plant position ID is Guid.Empty.",
        Distinctions = "Field-level validation error for plant position identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionIdRequired = "PlantPosition.PositionId.Required";

    [ValidationCodeMetadata(
        Description = "Configuration mode is invalid.",
        Conditions = "Mode is not 'Generate' or 'Append'.",
        Distinctions = "Field-level validation error for position configuration mode.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ModeInvalid = "PlantPosition.Mode.Invalid";

    [ValidationCodeMetadata(
        Description = "Count must be a positive integer.",
        Conditions = "Count is less than or equal to 0.",
        Distinctions = "Field-level validation error for position count.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CountPositiveRequired = "PlantPosition.Count.PositiveRequired";

    [ValidationCodeMetadata(
        Description = "Count is out of range.",
        Conditions = "Count exceeds maximum allowed positions per request (500).",
        Distinctions = "Field-level validation error for maximum position count budget.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CountOutOfRange = "PlantPosition.Count.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Position code integer overflow.",
        Conditions = "Requested count with existing position codes exceeds int.MaxValue.",
        Distinctions = "Field-level validation error for position code integer overflow.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionCodeOverflow = "PlantPosition.PositionCode.Overflow";

    [ValidationCodeMetadata(
        Description = "Layout snapshot token is required.",
        Conditions = "LayoutSnapshotToken is null, empty, or whitespace.",
        Distinctions = "Field-level validation error for layout snapshot token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string LayoutSnapshotTokenRequired = "PlantPosition.LayoutSnapshotToken.Required";

    [ValidationCodeMetadata(
        Description = "Layout snapshot token format is invalid.",
        Conditions = "LayoutSnapshotToken is not a 43-character Base64Url SHA-256 string.",
        Distinctions = "Field-level validation error for layout snapshot token format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string LayoutSnapshotTokenInvalidFormat = "PlantPosition.LayoutSnapshotToken.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Plant position coordinates are required.",
        Conditions = "Coordinates object is null.",
        Distinctions = "Field-level validation error for plant position coordinates.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CoordinatesRequired = "PlantPosition.Coordinates.Required";

    [ValidationCodeMetadata(
        Description = "Plant position coordinates format is invalid.",
        Conditions = "Coordinates contain NaN or infinity values.",
        Distinctions = "Field-level validation error for coordinate format validity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CoordinatesInvalidFormat = "PlantPosition.Coordinates.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Coordinates longitude is out of range.",
        Conditions = "Longitude is outside [-180, 180].",
        Distinctions = "Field-level validation error for longitude range.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CoordinatesLongitudeOutOfRange = "PlantPosition.Coordinates.LongitudeOutOfRange";

    [ValidationCodeMetadata(
        Description = "Coordinates latitude is out of range.",
        Conditions = "Latitude is outside [-90, 90].",
        Distinctions = "Field-level validation error for latitude range.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CoordinatesLatitudeOutOfRange = "PlantPosition.Coordinates.LatitudeOutOfRange";

    [ValidationCodeMetadata(
        Description = "Row version token is required.",
        Conditions = "RowVersion field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for optimistic concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "PlantPosition.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version token format is invalid.",
        Conditions = "RowVersion string is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level validation error for optimistic concurrency token format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "PlantPosition.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Append mode requires existing positions.",
        Conditions = "Append mode requested on a planting row that has zero existing positions.",
        Distinctions = "Field-level validation error for Append mode prerequisite.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AppendRequiresExistingPositions = "PlantPosition.Mode.AppendRequiresExistingPositions";
}
