using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Validation;

public static class AdjustCarePlanValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Care action identifier is required.",
        Conditions = "Care action identifier is missing or empty GUID.",
        Distinctions = "Field-level validation error for target care action in care plan adjustment.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CareActionIdRequired = "CropSeason.CareActionId.Required";

    [ValidationCodeMetadata(
        Description = "Adjusted rule is required.",
        Conditions = "Adjusted rule is missing, null, empty, or whitespace.",
        Distinctions = "Field-level validation error enforcing mandatory adjusted rule text.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AdjustedRuleRequired = "CropSeason.AdjustedRule.Required";

    [ValidationCodeMetadata(
        Description = "Adjusted rule cannot exceed 500 characters.",
        Conditions = "Trimmed adjusted rule exceeds 500 characters.",
        Distinctions = "Field-level length constraint for adjusted rule text.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AdjustedRuleTooLong = "CropSeason.AdjustedRule.TooLong";

    [ValidationCodeMetadata(
        Description = "Adjustment reason is required.",
        Conditions = "Adjustment reason is missing, null, empty, or whitespace.",
        Distinctions = "Field-level validation error enforcing mandatory adjustment justification.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonRequired = "CropSeason.Reason.Required";

    [ValidationCodeMetadata(
        Description = "Adjustment reason cannot exceed 500 characters.",
        Conditions = "Trimmed adjustment reason exceeds 500 characters.",
        Distinctions = "Field-level length constraint for adjustment reason text.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonTooLong = "CropSeason.Reason.TooLong";

    [ValidationCodeMetadata(
        Description = "Effective date is required.",
        Conditions = "Effective date is missing, null, or default.",
        Distinctions = "Field-level validation error for care plan adjustment effective date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string EffectiveDateRequired = "CropSeason.EffectiveDate.Required";

    [ValidationCodeMetadata(
        Description = "New cycle interval days must be greater than zero.",
        Conditions = "New cycle interval days is provided with a value less than or equal to zero.",
        Distinctions = "Field-level validation error for recurring cycle interval positivity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewCycleIntervalDaysPositive = "CropSeason.NewCycleIntervalDays.Positive";

    [ValidationCodeMetadata(
        Description = "New one-time date must be a valid date.",
        Conditions = "New one-time date is provided as default DateOnly.",
        Distinctions = "Field-level validation error for malformed or default one-time date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewOneTimeDateInvalidValue = "CropSeason.NewOneTimeDate.InvalidValue";

    [ValidationCodeMetadata(
        Description = "New cycle interval days and new one-time date cannot both be specified.",
        Conditions = "Both newCycleIntervalDays and newOneTimeDate are non-null in the same adjustment request.",
        Distinctions = "Cross-field mutual exclusivity validation for typed adjustment payload.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AdjustmentPayloadMutuallyExclusive = "CropSeason.AdjustmentPayload.MutuallyExclusive";

    [ValidationCodeMetadata(
        Description = "History page limit must be between 1 and 50.",
        Conditions = "History page limit is less than 1 or greater than 50.",
        Distinctions = "Field-level range validation for bounded care plan adjustment history page size.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string LimitOutOfRange = "CropSeason.Limit.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Pagination cursor format is invalid.",
        Conditions = "Cursor is non-null and is empty, whitespace, invalid Base64, or does not decode to a valid keyset token.",
        Distinctions = "Field-level format validation for opaque keyset cursor in care plan adjustment history.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CursorInvalidFormat = "CropSeason.Cursor.InvalidFormat";
}
