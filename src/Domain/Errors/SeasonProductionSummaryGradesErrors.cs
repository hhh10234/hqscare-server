using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class SeasonProductionSummaryGradesErrors
{
    public const string SummaryIdRequiredCode = "SeasonProductionSummaryGrades.SummaryIdRequired";
    public const string GradeIdRequiredCode = "SeasonProductionSummaryGrades.GradeIdRequired";
    public const string GradeNameRequiredCode = "SeasonProductionSummaryGrades.GradeNameRequired";
    public const string GradeNameExceedsLengthCode = "SeasonProductionSummaryGrades.GradeNameExceedsLength";
    public const string QuantityMustBePositiveCode = "SeasonProductionSummaryGrades.QuantityMustBePositive";
    public const string QuantityScaleExceededCode = "SeasonProductionSummaryGrades.QuantityScaleExceeded";
    public const string QuantityExceedsAllowedRangeCode = "SeasonProductionSummaryGrades.QuantityExceedsAllowedRange";

    [ErrorMetadata(
        Description = "Season production summary identifier is required.",
        Conditions = "The parent summary ID is Guid.Empty.",
        Distinctions = "Enforces non-empty aggregate parent identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SummaryIdRequired =
        Error.Validation(SummaryIdRequiredCode, "Season production summary identifier is required.");

    [ErrorMetadata(
        Description = "Harvest grade identifier is required.",
        Conditions = "The harvest grade ID is Guid.Empty.",
        Distinctions = "Enforces non-empty harvest grade identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeIdRequired =
        Error.Validation(GradeIdRequiredCode, "Harvest grade identifier is required.");

    [ErrorMetadata(
        Description = "Grade name is required for summary snapshot line.",
        Conditions = "Grade name is null, empty, or whitespace.",
        Distinctions = "Enforces frozen grade name preservation on summary publication.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeNameRequired =
        Error.Validation(GradeNameRequiredCode, "Grade name cannot be empty.");

    [ErrorMetadata(
        Description = "Grade name exceeds maximum allowed length.",
        Conditions = "Grade name exceeds 50 characters.",
        Distinctions = "Enforces string column length limit on frozen grade names.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeNameExceedsLength =
        Error.Validation(GradeNameExceedsLengthCode, "Grade name cannot exceed 50 characters.");

    [ErrorMetadata(
        Description = "Summary grade quantity must be positive.",
        Conditions = "Grade breakdown quantity is less than or equal to zero.",
        Distinctions = "Enforces positive yield value for each published grade.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityMustBePositive =
        Error.Validation(QuantityMustBePositiveCode, "Quantity must be greater than zero.");

    [ErrorMetadata(
        Description = "Summary grade quantity scale exceeded.",
        Conditions = "Grade breakdown quantity has more than 4 decimal places.",
        Distinctions = "Enforces decimal(18,4) scale limit per ADR-019.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityScaleExceeded =
        Error.Validation(QuantityScaleExceededCode, "Quantity cannot exceed 4 decimal places.");

    [ErrorMetadata(
        Description = "Summary grade quantity exceeds allowed range.",
        Conditions = "Grade breakdown quantity exceeds 99,999,999,999,999.9999.",
        Distinctions = "Enforces decimal(18,4) storage limit.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityExceedsAllowedRange =
        Error.Validation(QuantityExceedsAllowedRangeCode, "Quantity exceeds the maximum allowed range.");
}
