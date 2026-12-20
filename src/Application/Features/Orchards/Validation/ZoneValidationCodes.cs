using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Validation;

public static class ZoneValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The orchard ID is Guid.Empty.",
        Distinctions = "Field-level validation error for orchard identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "Zone.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Zone identifier is required.",
        Conditions = "The zone ID is Guid.Empty.",
        Distinctions = "Field-level validation error for zone identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneIdRequired = "Zone.ZoneId.Required";

    [ValidationCodeMetadata(
        Description = "Zone code is required.",
        Conditions = "Zone code field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for zone code.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneCodeRequired = "Zone.ZoneCode.Required";

    [ValidationCodeMetadata(
        Description = "Zone code must not exceed 50 characters.",
        Conditions = "Zone code length exceeds 50 characters.",
        Distinctions = "Field-level validation error for maximum zone code length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneCodeTooLong = "Zone.ZoneCode.TooLong";

    [ValidationCodeMetadata(
        Description = "Zone name is required.",
        Conditions = "Zone name field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for zone name.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneNameRequired = "Zone.ZoneName.Required";

    [ValidationCodeMetadata(
        Description = "Zone name must not exceed 100 characters.",
        Conditions = "Zone name length exceeds 100 characters.",
        Distinctions = "Field-level validation error for maximum zone name length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneNameTooLong = "Zone.ZoneName.TooLong";

    [ValidationCodeMetadata(
        Description = "Zone name contains a disallowed Unicode character.",
        Conditions = "The bound zone name contains U+FFFE.",
        Distinctions = "Malformed JSON is handled by model binding instead.")]
    public const string ZoneNameInvalidUnicode = "Zone.ZoneName.InvalidUnicode";

    [ValidationCodeMetadata(
        Description = "Zone polygon is required.",
        Conditions = "Zone polygon payload is null or omitted.",
        Distinctions = "Field-level validation error for zone polygon.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZonePolygonRequired = "Zone.ZonePolygon.Required";

    [ValidationCodeMetadata(
        Description = "Zone polygon GeoJSON format is invalid.",
        Conditions = "Zone polygon does not match RFC 7946 GeoJSON Polygon format or coordinate ranges.",
        Distinctions = "Field-level validation error for zone polygon format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZonePolygonInvalidFormat = "Zone.ZonePolygon.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Row version token is required.",
        Conditions = "RowVersion field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for optimistic concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "Zone.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version token format is invalid.",
        Conditions = "RowVersion string is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level validation error for optimistic concurrency token format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "Zone.RowVersion.InvalidFormat";
}
