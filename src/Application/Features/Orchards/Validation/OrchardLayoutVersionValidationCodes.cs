using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Validation;

public static class OrchardLayoutVersionValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route orchard identifier is Guid.Empty.",
        Distinctions = "Field-level validation error for orchard layout version orchard scope.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "OrchardLayoutVersion.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Layout version identifier is required.",
        Conditions = "The layout version identifier is Guid.Empty.",
        Distinctions = "Field-level validation error for orchard layout version identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VersionIdRequired = "OrchardLayoutVersion.VersionId.Required";

    [ValidationCodeMetadata(
        Description = "Source zone identifier is required.",
        Conditions = "The source zone identifier is Guid.Empty.",
        Distinctions = "Field-level validation error for source zone selection when copying layout from version.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SourceZoneIdRequired = "OrchardLayoutVersion.SourceZoneId.Required";

    [ValidationCodeMetadata(
        Description = "Version name is required.",
        Conditions = "VersionName field is missing, null, or whitespace.",
        Distinctions = "Field-level validation error for orchard layout version name.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VersionNameRequired = "OrchardLayoutVersion.VersionName.Required";

    [ValidationCodeMetadata(
        Description = "Version name must not exceed 150 characters.",
        Conditions = "Trimmed VersionName length exceeds 150 characters.",
        Distinctions = "Field-level validation error for maximum layout version name length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VersionNameTooLong = "OrchardLayoutVersion.VersionName.TooLong";

    [ValidationCodeMetadata(
        Description = "Version name contains a disallowed Unicode character.",
        Conditions = "The bound VersionName contains U+FFFE.",
        Distinctions = "Malformed JSON is handled by model binding instead.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VersionNameInvalidUnicode = "OrchardLayoutVersion.VersionName.InvalidUnicode";

    [ValidationCodeMetadata(
        Description = "Version notes must not exceed 1000 characters.",
        Conditions = "Trimmed Notes length exceeds 1000 characters.",
        Distinctions = "Field-level validation error for maximum layout version notes length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NotesTooLong = "OrchardLayoutVersion.Notes.TooLong";

    [ValidationCodeMetadata(
        Description = "Crop season identifier is invalid.",
        Conditions = "Optional CropSeasonId is Guid.Empty.",
        Distinctions = "Distinct from Common.InvalidInputType (non-GUID syntax).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CropSeasonIdInvalidValue = "OrchardLayoutVersion.CropSeasonId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Source type filter is invalid.",
        Conditions = "Optional SourceType filter is empty, whitespace, exceeds 50 characters, or contains U+FFFE.",
        Distinctions = "Field-level validation error for layout version source type query filter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SourceTypeInvalidValue = "OrchardLayoutVersion.SourceType.InvalidValue";
}
