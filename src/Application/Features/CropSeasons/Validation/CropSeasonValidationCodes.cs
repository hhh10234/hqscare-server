using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Validation;

public static class CropSeasonValidationCodes
{
    [ValidationCodeMetadata(
        Description = "A cancellation reason is required.",
        Conditions = "The trimmed reason is empty or exceeds 500 characters.",
        Distinctions = "Required only when cancelling a crop season.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CancelReasonInvalid = "CropSeason.Reason.Invalid";

    [ValidationCodeMetadata(
        Description = "Crop season identifier is required.",
        Conditions = "Crop season identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for crop season identifier reference.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "CropSeason.Id.Required";

    [ValidationCodeMetadata(
        Description = "Member orchard identifier is required.",
        Conditions = "Member orchard identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for target member orchard scope.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MemberOrchardIdRequired = "CropSeason.MemberOrchardId.Required";

    public static string ZoneIdRequired => CropSeasonComparisonValidationCodes.ZoneIdRequired;

    [ValidationCodeMetadata(
        Description = "Variety identifier is required.",
        Conditions = "Variety identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for crop variety reference.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VarietyIdRequired = "CropSeason.VarietyId.Required";

    [ValidationCodeMetadata(
        Description = "Current lifecycle stage identifier is required.",
        Conditions = "Current lifecycle stage identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for pinned lifecycle stage reference.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CurrentLifecycleStageIdRequired = "CropSeason.CurrentLifecycleStageId.Required";

    [ValidationCodeMetadata(
        Description = "Baseline lifecycle identifier is required.",
        Conditions = "Baseline lifecycle identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for pinned baseline lifecycle reference.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BaselineLifecycleIdRequired = "CropSeason.BaselineLifecycleId.Required";

    [ValidationCodeMetadata(
        Description = "Initial seasonal stage identifier is required.",
        Conditions = "Initial seasonal stage identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for initial seasonal stage activation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string InitialSeasonalStageIdRequired = "CropSeason.InitialSeasonalStageId.Required";

    [ValidationCodeMetadata(
        Description = "Season start date is required.",
        Conditions = "Season start date field is missing or default.",
        Distinctions = "Field-level validation error for season timeline start date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StartDateRequired = "CropSeason.StartDate.Required";

    [ValidationCodeMetadata(
        Description = "Season name is required.",
        Conditions = "Season name is missing, null, empty, or whitespace.",
        Distinctions = "Enforces mandatory season identification.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonNameRequired = "CropSeason.SeasonName.Required";

    [ValidationCodeMetadata(
        Description = "Season name cannot exceed 150 characters.",
        Conditions = "Season name exceeds maximum allowed length of 150 characters.",
        Distinctions = "Field length restriction per CropSeason entity schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonNameTooLong = "CropSeason.SeasonName.TooLong";

    [ValidationCodeMetadata(
        Description = "Row version concurrency token is required.",
        Conditions = "Row version is missing, null, empty, or whitespace when applying a seasonal care plan.",
        Distinctions = "Field-level validation error for optimistic concurrency check.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "CropSeason.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version must be a valid base64 string decoding to 8 bytes.",
        Conditions = "Row version is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Malformed client row version format error.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "CropSeason.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Status is invalid.",
        Conditions = "The optional status filter is outside Active and Closed.",
        Distinctions = "Null means no status filter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusInvalidValue = "CropSeason.Status.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Crop season stage identifier is required.",
        Conditions = "Crop season stage identifier is missing or empty GUID.",
        Distinctions = "Field-level validation error for target stage route parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StageIdRequired = "CropSeason.StageId.Required";

    [ValidationCodeMetadata(
        Description = "Review date is required.",
        Conditions = "Review date is missing or null.",
        Distinctions = "Field-level validation error for stage review date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReviewDateRequired = "CropSeason.ReviewDate.Required";

    [ValidationCodeMetadata(
        Description = "Field observations are required.",
        Conditions = "Field observations are missing, null, empty, or whitespace.",
        Distinctions = "Enforces mandatory observational notes for stage review.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ObservationsRequired = "CropSeason.Observations.Required";

    [ValidationCodeMetadata(
        Description = "Field observations cannot exceed 1000 characters.",
        Conditions = "Trimmed field observations exceed 1000 characters.",
        Distinctions = "Field length restriction per StageReview entity schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ObservationsTooLong = "CropSeason.Observations.TooLong";

    [ValidationCodeMetadata(
        Description = "Review decision is required.",
        Conditions = "Review decision is missing, null, or empty string.",
        Distinctions = "Distinct from DecisionInvalid when a non-empty unsupported value is supplied.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DecisionRequired = "CropSeason.Decision.Required";

    [ValidationCodeMetadata(
        Description = "Review decision is invalid.",
        Conditions = "Non-empty review decision does not equal 'Keep' or 'Transition'.",
        Distinctions = "Case-sensitive exact literal check excluding whitespace and numeric strings.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DecisionInvalid = "CropSeason.Decision.Invalid";

    [ValidationCodeMetadata(
        Description = "Reason is required for a Keep review.",
        Conditions = "Decision is 'Keep' and reason is missing, null, empty, or whitespace.",
        Distinctions = "Conditional field-level check; optional for Transition.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonRequired = "CropSeason.ReviewReason.Required";

    [ValidationCodeMetadata(
        Description = "Reason cannot exceed 500 characters.",
        Conditions = "Trimmed reason exceeds 500 characters for either Keep or Transition.",
        Distinctions = "Field length restriction per StageReview entity schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonTooLong = "CropSeason.ReviewReason.TooLong";

    [ValidationCodeMetadata(
        Description = "Next review date is required for a Keep review.",
        Conditions = "Decision is 'Keep' and nextReviewDate is missing or null.",
        Distinctions = "Conditional field-level check; ignored on Transition.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NextReviewDateRequired = "CropSeason.NextReviewDate.Required";

    [ValidationCodeMetadata(
        Description = "Next review date must be after the review date.",
        Conditions = "Decision is 'Keep' and nextReviewDate is less than or equal to reviewDate.",
        Distinctions = "Field-level date comparison before season EndDate resource bound check.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NextReviewDateInvalid = "CropSeason.NextReviewDate.Invalid";
}
