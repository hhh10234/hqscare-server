using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class SeasonProductionSummaryErrors
{
    public const string NotFoundCode = "SeasonProductionSummary.NotFound";
    public const string NoHarvestRecordsCode = "SeasonProductionSummary.NoHarvestRecords";
    public const string AlreadyPublishedCode = "SeasonProductionSummary.AlreadyPublished";
    public const string PublisherUnauthorizedCode = "SeasonProductionSummary.PublisherUnauthorized";
    public const string CropSeasonIdRequiredCode = "SeasonProductionSummary.CropSeasonIdRequired";
    public const string PublishedByUserIdRequiredCode = "SeasonProductionSummary.PublishedByUserIdRequired";
    public const string TotalYieldMustBePositiveCode = "SeasonProductionSummary.TotalYieldMustBePositive";
    public const string TotalYieldScaleExceededCode = "SeasonProductionSummary.TotalYieldScaleExceeded";
    public const string TotalYieldExceedsAllowedRangeCode = "SeasonProductionSummary.TotalYieldExceedsAllowedRange";

    [ErrorMetadata(NotFoundCode,
        Description = "Season production summary was not found.",
        Conditions = "The specified summary ID does not exist.",
        Distinctions = "Distinct from authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Season production summary with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Cannot publish summary for a season without harvest records.",
        Conditions = "Attempting to publish seasonal production summary when no harvest records exist for the season.",
        Distinctions = "Enforces non-empty harvest record requirement before summary publication.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NoHarvestRecords =
        Error.Validation(NoHarvestRecordsCode, "Cannot publish season summary when no harvest records have been recorded.");

    [ErrorMetadata(
        Description = "Season production summary has already been published.",
        Conditions = "Attempting to publish a summary for a crop season that already has a published summary.",
        Distinctions = "Enforces once-only publication lifecycle per season.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyPublished =
        Error.Conflict(AlreadyPublishedCode, "Production summary for this crop season has already been published.");

    [ErrorMetadata(
        Description = "User is not authorized to publish season production summary.",
        Conditions = "The current user does not have permission to publish production summaries for this orchard or season.",
        Distinctions = "Enforces authorization boundary on summary publication.",
        DefaultHttpStatus = 403,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PublisherUnauthorized =
        Error.Forbidden(PublisherUnauthorizedCode, "You are not authorized to publish production summary for this season.");

    [ErrorMetadata(
        Description = "Crop season identifier is required for season production summary.",
        Conditions = "The crop season ID is Guid.Empty.",
        Distinctions = "Enforces non-empty season identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CropSeasonIdRequired =
        Error.Validation(CropSeasonIdRequiredCode, "Crop season identifier is required.");

    [ErrorMetadata(
        Description = "Publisher user identifier is required for season production summary.",
        Conditions = "The publisher user ID is Guid.Empty.",
        Distinctions = "Enforces non-empty publisher identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PublishedByUserIdRequired =
        Error.Validation(PublishedByUserIdRequiredCode, "Publisher user identifier is required.");

    [ErrorMetadata(
        Description = "Total yield must be greater than zero for season production summary.",
        Conditions = "Total yield is less than or equal to zero.",
        Distinctions = "Enforces positive total yield for summary publication.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TotalYieldMustBePositive =
        Error.Validation(TotalYieldMustBePositiveCode, "Total yield must be greater than zero.");

    [ErrorMetadata(
        Description = "Total yield scale exceeded maximum allowed precision.",
        Conditions = "Total yield has more than 4 decimal places.",
        Distinctions = "Enforces decimal(18,4) scale limit per ADR-019.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TotalYieldScaleExceeded =
        Error.Validation(TotalYieldScaleExceededCode, "Total yield cannot exceed 4 decimal places.");

    [ErrorMetadata(
        Description = "Total yield exceeds maximum allowed range.",
        Conditions = "Total yield exceeds 99,999,999,999,999.9999.",
        Distinctions = "Enforces decimal(18,4) storage limit.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TotalYieldExceedsAllowedRange =
        Error.Validation(TotalYieldExceedsAllowedRangeCode, "Total yield exceeds the maximum allowed range.");
}
