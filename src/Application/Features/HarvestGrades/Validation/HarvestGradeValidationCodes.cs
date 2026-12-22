using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.HarvestGrades.Validation;

public static class HarvestGradeValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route orchard identifier is missing, null, or an empty GUID.",
        Distinctions = "Field-level validation error for route orchard identifier in harvest grade commands and queries; identifies the target orchard, not the actor.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "HarvestGrade.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Variety identifier is required.",
        Conditions = "The route variety identifier is missing, null, or an empty GUID.",
        Distinctions = "Field-level validation error for route variety identifier in harvest grade commands and queries; identifies the target variety.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VarietyIdRequired = "HarvestGrade.VarietyId.Required";

    [ValidationCodeMetadata(
        Description = "Harvest grade identifier is required.",
        Conditions = "The route harvest grade identifier is missing, null, or an empty GUID.",
        Distinctions = "Field-level validation error for route harvest grade identifier in harvest grade commands and queries; identifies the target harvest grade, not the actor.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "HarvestGrade.Id.Required";

    [ValidationCodeMetadata(
        Description = "Grade name is required.",
        Conditions = "Grade name is missing, null, empty, or consists only of whitespace.",
        Distinctions = "Field-level validation error for missing or whitespace harvest grade name.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string GradeNameRequired = "HarvestGrade.GradeName.Required";

    [ValidationCodeMetadata(
        Description = "Grade name exceeds maximum length.",
        Conditions = "Grade name exceeds 50 characters after trimming.",
        Distinctions = "Field-level validation error for harvest grade name exceeding 50 characters.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string GradeNameTooLong = "HarvestGrade.GradeName.TooLong";

    [ValidationCodeMetadata(
        Description = "Grade order is required.",
        Conditions = "Grade order is missing or null.",
        Distinctions = "Field-level validation error for missing harvest grade order.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string GradeOrderRequired = "HarvestGrade.GradeOrder.Required";

    [ValidationCodeMetadata(
        Description = "Grade order is out of range.",
        Conditions = "Grade order is less than 1 or greater than 1000.",
        Distinctions = "Field-level validation error for harvest grade order outside the inclusive 1 to 1000 range.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string GradeOrderOutOfRange = "HarvestGrade.GradeOrder.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Grade description exceeds maximum length.",
        Conditions = "Grade description exceeds 500 characters after trimming.",
        Distinctions = "Grade description is optional; whitespace is permitted but must not exceed 500 characters after trimming.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DescriptionTooLong = "HarvestGrade.Description.TooLong";

    [ValidationCodeMetadata(
        Description = "Row version is required.",
        Conditions = "Row version is missing, null, or empty.",
        Distinctions = "Field-level validation error for missing row version in harvest grade concurrency checks; concurrency conflicts return Common.ConcurrencyConflict.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "HarvestGrade.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version format is invalid.",
        Conditions = "Row version is not an 8-byte array or not a valid base64-encoded 8-byte sequence.",
        Distinctions = "Field-level validation error for malformed row version in harvest grade update, retire, or delete requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "HarvestGrade.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Status filter value is invalid.",
        Conditions = "Status filter value is not a valid HarvestGradeStatus enum value (Active or Retired).",
        Distinctions = "Field-level validation error for unsupported status filter in harvest grade list queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusInvalidValue = "HarvestGrade.Status.InvalidValue";
}
