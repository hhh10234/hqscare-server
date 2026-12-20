using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.HarvestRecords.Validation;

public static class HarvestRecordValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Crop season identifier is required.",
        Conditions = "The route crop season identifier is missing or an empty GUID.",
        Distinctions = "Field-level validation error for route crop season identifier in harvest record commands and queries; identifies the target crop season, not the actor.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CropSeasonIdRequired = "HarvestRecord.CropSeasonId.Required";

    [ValidationCodeMetadata(
        Description = "Harvest record identifier is required.",
        Conditions = "The route harvest record identifier is missing or an empty GUID.",
        Distinctions = "Field-level validation error for route harvest record identifier in harvest record commands and queries; identifies the target harvest record, not the actor.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "HarvestRecord.Id.Required";

    [ValidationCodeMetadata(
        Description = "Harvest date is required.",
        Conditions = "Harvest date is missing or null.",
        Distinctions = "Field-level validation error for missing harvest date in record harvest commands.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string HarvestDateRequired = "HarvestRecord.HarvestDate.Required";

    [ValidationCodeMetadata(
        Description = "Harvest date cannot be in the future.",
        Conditions = "Harvest date is later than today in Vietnam time (UTC+7).",
        Distinctions = "Field-level validation error for future harvest date; differs from domain rule HarvestRecord.HarvestDateBeforeSeasonStart which validates against season start date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string HarvestDateInFuture = "HarvestRecord.HarvestDate.InFuture";

    [ValidationCodeMetadata(
        Description = "Measurement unit identifier is required.",
        Conditions = "Measurement unit identifier is missing, null, or an empty GUID.",
        Distinctions = "Field-level validation error for missing measurement unit identifier in harvest record commands.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string MeasurementUnitIdRequired = "HarvestRecord.MeasurementUnitId.Required";

    [ValidationCodeMetadata(
        Description = "Entered harvest quantity is required.",
        Conditions = "Entered quantity is missing or null.",
        Distinctions = "Field-level validation error for missing entered quantity in harvest record commands.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string EnteredQuantityRequired = "HarvestRecord.EnteredQuantity.Required";

    [ValidationCodeMetadata(
        Description = "Too many grade quantity lines.",
        Conditions = "The request contains more than 50 grade quantity lines.",
        Distinctions = "Field-level validation error for exceeding the maximum allowed number of grade quantity lines in harvest record commands.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string GradeQuantitiesTooMany = "HarvestRecord.GradeQuantities.TooMany";

    [ValidationCodeMetadata(
        Description = "Harvest grade identifier of a grade line is required.",
        Conditions = "A grade line is null, or its harvest grade identifier is missing, null, or an empty GUID.",
        Distinctions = "Field-level validation error for missing harvest grade identifier within a grade quantity line in harvest record commands.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string GradeQuantitiesHarvestGradeIdRequired = "HarvestRecord.GradeQuantitiesHarvestGradeId.Required";

    [ValidationCodeMetadata(
        Description = "A harvest grade appears in more than one grade line.",
        Conditions = "Two or more grade lines in the same request use the same harvest grade identifier.",
        Distinctions = "Field-level validation error for duplicate harvest grade identifier across grade quantity lines in harvest record commands.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string GradeQuantitiesHarvestGradeIdDuplicate = "HarvestRecord.GradeQuantitiesHarvestGradeId.Duplicate";

    [ValidationCodeMetadata(
        Description = "Quantity in kilograms of a grade line is required.",
        Conditions = "A grade line has a missing or null quantity in kilograms.",
        Distinctions = "Field-level validation error for missing quantity in kilograms within a grade quantity line in harvest record commands.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string GradeQuantitiesQuantityKgRequired = "HarvestRecord.GradeQuantitiesQuantityKg.Required";

    [ValidationCodeMetadata(
        Description = "Correction reason is required.",
        Conditions = "Correction reason is missing, null, empty, or whitespace only.",
        Distinctions = "Field-level validation error for missing correction reason in correct harvest record commands; differs from domain rule HarvestRecord.CorrectionReasonRequired.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CorrectionReasonRequired = "HarvestRecord.CorrectionReason.Required";

    [ValidationCodeMetadata(
        Description = "Correction reason exceeds maximum length.",
        Conditions = "Trimmed correction reason is longer than 500 characters.",
        Distinctions = "Field-level validation error for correction reason exceeding 500 characters in correct harvest record commands; differs from domain rule HarvestRecord.CorrectionReasonExceedsLength.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CorrectionReasonTooLong = "HarvestRecord.CorrectionReason.TooLong";

    [ValidationCodeMetadata(
        Description = "Row version is required.",
        Conditions = "Row version is missing, null, or empty.",
        Distinctions = "Field-level validation error for missing row version in correct harvest record commands; differs from Common.ConcurrencyConflict.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "HarvestRecord.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version format is invalid.",
        Conditions = "Row version does not contain exactly eight bytes.",
        Distinctions = "Field-level validation error for malformed row version byte length in correct harvest record commands; differs from Common.ConcurrencyConflict.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "HarvestRecord.RowVersion.InvalidFormat";
}
