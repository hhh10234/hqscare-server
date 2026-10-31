using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class MemberOrchardValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The orchard ID is Guid.Empty.",
        Distinctions = "Field-level validation error for orchard identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "MemberOrchard.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Boundary geometry is required.",
        Conditions = "Boundary payload is null or omitted in configure boundary request.",
        Distinctions = "Field-level validation error for boundary.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BoundaryRequired = "MemberOrchard.Boundary.Required";

    [ValidationCodeMetadata(
        Description = "Boundary GeoJSON format is invalid.",
        Conditions = "Boundary does not match RFC 7946 GeoJSON Polygon format or coordinate ranges.",
        Distinctions = "Field-level validation error for boundary format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BoundaryInvalidFormat = "MemberOrchard.Boundary.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Row version token is required.",
        Conditions = "RowVersion field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for optimistic concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "MemberOrchard.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version token format is invalid.",
        Conditions = "RowVersion string is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level validation error for optimistic concurrency token format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "MemberOrchard.RowVersion.InvalidFormat";
}
