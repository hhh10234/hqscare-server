using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class CropSeasonValidationCodes
{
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
}
