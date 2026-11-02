using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class MemberOrchardValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard status is invalid.",
        Conditions = "The supplied status is not Active or Inactive.",
        Distinctions = "Applies to the optional orchard list status filter.")]
    public const string StatusInvalidValue = "MemberOrchard.Status.InvalidValue";

    [ValidationCodeMetadata(
        Description = "A reason is required when deactivating an orchard.",
        Conditions = "IsActive is false and reason is missing, null, empty, or whitespace.",
        Distinctions = "Activation does not require a reason.")]
    public const string ReasonRequired = "MemberOrchard.Reason.Required";
        Description = "Orchard identifier is required.",
        Conditions = "The orchard ID is Guid.Empty.",
        Distinctions = "Field-level validation error for orchard identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "MemberOrchard.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Reason exceeds the maximum length.",
        Conditions = "Trimmed reason exceeds 500 characters.",
        Distinctions = "Applies to a supplied reason for either status transition.")]
    public const string ReasonTooLong = "MemberOrchard.Reason.TooLong";
        Description = "Boundary geometry is required.",
        Conditions = "Boundary payload is null or omitted in configure boundary request.",
        Distinctions = "Field-level validation error for boundary.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BoundaryRequired = "MemberOrchard.Boundary.Required";

    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route identifier is an empty GUID.",
        Distinctions = "Validates the target orchard identifier, not the actor identity.")]
    public const string IdRequired = "MemberOrchard.Id.Required";
        Description = "Boundary GeoJSON format is invalid.",
        Conditions = "Boundary does not match RFC 7946 GeoJSON Polygon format or coordinate ranges.",
        Distinctions = "Field-level validation error for boundary format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BoundaryInvalidFormat = "MemberOrchard.Boundary.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Row version is required.",
        Conditions = "The original row version is missing, null, or empty.",
        Distinctions = "Required concurrency token; stale versions return a conflict instead.")]
        Description = "Row version token is required.",
        Conditions = "RowVersion field is missing, null, or empty string.",
        Distinctions = "Field-level validation error for optimistic concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "MemberOrchard.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version has an invalid length.",
        Conditions = "The non-empty row version contains a number of bytes other than eight.",
        Distinctions = "Validates decoded SQL Server rowversion length; malformed base64 is a model binding error.")]
        Description = "Row version token format is invalid.",
        Conditions = "RowVersion string is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level validation error for optimistic concurrency token format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "MemberOrchard.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Active status is required.",
        Conditions = "The isActive field is missing or null.",
        Distinctions = "False requests deactivation and requires a reason.")]
    public const string IsActiveRequired = "MemberOrchard.IsActive.Required";

    [ValidationCodeMetadata(
        Description = "Orchard code is required.",
        Conditions = "Orchard code is missing, empty, or whitespace.",
        Distinctions = "Validates presence; duplicate codes are business conflicts.")]
    public const string OrchardCodeRequired = "MemberOrchard.OrchardCode.Required";

    [ValidationCodeMetadata(
        Description = "Orchard code exceeds the maximum length.",
        Conditions = "Trimmed orchard code exceeds 50 characters.",
        Distinctions = "Validates length rather than uniqueness.")]
    public const string OrchardCodeTooLong = "MemberOrchard.OrchardCode.TooLong";

    [ValidationCodeMetadata(
        Description = "Orchard name is required.",
        Conditions = "Orchard name is missing, empty, or whitespace.",
        Distinctions = "Validates presence of the orchard name.")]
    public const string OrchardNameRequired = "MemberOrchard.OrchardName.Required";

    [ValidationCodeMetadata(
        Description = "Orchard name exceeds the maximum length.",
        Conditions = "Trimmed orchard name exceeds 150 characters.",
        Distinctions = "Validates the existing orchard name storage limit.")]
    public const string OrchardNameTooLong = "MemberOrchard.OrchardName.TooLong";

    [ValidationCodeMetadata(
        Description = "Address is required.",
        Conditions = "Address is missing, empty, or whitespace.",
        Distinctions = "Validates presence of the administrative address.")]
    public const string AddressRequired = "MemberOrchard.Address.Required";

    [ValidationCodeMetadata(
        Description = "Address exceeds the maximum length.",
        Conditions = "Trimmed address exceeds 250 characters.",
        Distinctions = "Validates the existing address storage limit.")]
    public const string AddressTooLong = "MemberOrchard.Address.TooLong";

    [ValidationCodeMetadata(
        Description = "Approximate area is outside the supported range.",
        Conditions = "Area is negative, exceeds decimal(18,4), or has more than four significant decimal places.",
        Distinctions = "Null and zero are allowed; area is measured in square meters.")]
    public const string ApproximateAreaOutOfRange = "MemberOrchard.ApproximateArea.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Contact information exceeds the maximum length.",
        Conditions = "Trimmed contact information exceeds 250 characters.",
        Distinctions = "Contact information is optional.")]
    public const string ContactInformationTooLong = "MemberOrchard.ContactInformation.TooLong";
}
