using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class PlantingRowValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The orchard ID is Guid.Empty.",
        Distinctions = "Field-level validation error for orchard identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "PlantingRow.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Zone identifier is required.",
        Conditions = "The zone ID is Guid.Empty.",
        Distinctions = "Field-level validation error for zone identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneIdRequired = "PlantingRow.ZoneId.Required";

    [ValidationCodeMetadata(
        Description = "Planting row identifier is required.",
        Conditions = "The planting row ID is Guid.Empty.",
        Distinctions = "Field-level validation error for planting row identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowIdRequired = "PlantingRow.RowId.Required";

    [ValidationCodeMetadata(
        Description = "Row code is required.",
        Conditions = "Row code field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for planting row code.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowCodeRequired = "PlantingRow.RowCode.Required";

    [ValidationCodeMetadata(
        Description = "Row code must not exceed 50 characters.",
        Conditions = "Row code length exceeds 50 characters.",
        Distinctions = "Field-level validation error for maximum planting row code length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowCodeTooLong = "PlantingRow.RowCode.TooLong";

    [ValidationCodeMetadata(
        Description = "Row name is required.",
        Conditions = "Row name field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for planting row name.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowNameRequired = "PlantingRow.RowName.Required";

    [ValidationCodeMetadata(
        Description = "Row name must not exceed 100 characters.",
        Conditions = "Row name length exceeds 100 characters.",
        Distinctions = "Field-level validation error for maximum planting row name length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowNameTooLong = "PlantingRow.RowName.TooLong";

    [ValidationCodeMetadata(
        Description = "Row name contains a disallowed Unicode character.",
        Conditions = "The bound row name contains U+FFFE.",
        Distinctions = "Malformed JSON is handled by model binding instead.")]
    public const string RowNameInvalidUnicode = "PlantingRow.RowName.InvalidUnicode";

    [ValidationCodeMetadata(
        Description = "Planting row line geometry is required.",
        Conditions = "Planting row line geometry payload is null or omitted.",
        Distinctions = "Field-level validation error for planting row line geometry.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowLineGeometryRequired = "PlantingRow.RowLineGeometry.Required";

    [ValidationCodeMetadata(
        Description = "Planting row line geometry format is invalid.",
        Conditions = "Planting row line geometry does not match RFC 7946 GeoJSON LineString format or coordinate ranges.",
        Distinctions = "Field-level validation error for planting row line geometry format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowLineGeometryInvalidFormat = "PlantingRow.RowLineGeometry.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Row version token is required.",
        Conditions = "RowVersion field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for optimistic concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "PlantingRow.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version token format is invalid.",
        Conditions = "RowVersion string is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level validation error for optimistic concurrency token format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "PlantingRow.RowVersion.InvalidFormat";
}
