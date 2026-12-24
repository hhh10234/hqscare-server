using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class HarvestRecordErrors
{
    public const string NotFoundCode = "HarvestRecord.NotFound";
    public const string OrchardOwnershipMismatchCode = "HarvestRecord.OrchardOwnershipMismatch";
    public const string InvalidMassUnitCode = "HarvestRecord.InvalidMassUnit";
    public const string EnteredQuantityMustBePositiveCode = "HarvestRecord.EnteredQuantityMustBePositive";
    public const string EnteredQuantityScaleExceededCode = "HarvestRecord.EnteredQuantityScaleExceeded";
    public const string EnteredQuantityExceedsAllowedRangeCode = "HarvestRecord.EnteredQuantityExceedsAllowedRange";
    public const string NormalizedQuantityOverflowCode = "HarvestRecord.NormalizedQuantityOverflow";
    public const string GradeQuantityMustBePositiveCode = "HarvestRecord.GradeQuantityMustBePositive";
    public const string GradeQuantityScaleExceededCode = "HarvestRecord.GradeQuantityScaleExceeded";
    public const string GradeQuantityExceedsAllowedRangeCode = "HarvestRecord.GradeQuantityExceedsAllowedRange";
    public const string DiscardedQuantityMustBeNonNegativeCode = "HarvestRecord.DiscardedQuantityMustBeNonNegative";
    public const string DiscardedQuantityScaleExceededCode = "HarvestRecord.DiscardedQuantityScaleExceeded";
    public const string DiscardedQuantityExceedsAllowedRangeCode = "HarvestRecord.DiscardedQuantityExceedsAllowedRange";
    public const string AccumulationOverflowCode = "HarvestRecord.AccumulationOverflow";
    public const string ExceedsTotalHarvestedCode = "HarvestRecord.ExceedsTotalHarvested";
    public const string GradeCrossOrchardNotAllowedCode = "HarvestRecord.GradeCrossOrchardNotAllowed";
    public const string GradeVarietyMismatchCode = "HarvestRecord.GradeVarietyMismatch";
    public const string RetiredGradeNotAllowedForNewSelectionCode = "HarvestRecord.RetiredGradeNotAllowedForNewSelection";
    public const string ZoneMismatchCropSeasonCode = "HarvestRecord.ZoneMismatchCropSeason";
    public const string CorrectionReasonRequiredCode = "HarvestRecord.CorrectionReasonRequired";
    public const string SeasonClosedCode = "HarvestRecord.SeasonClosed";
    public const string CropSeasonIdRequiredCode = "HarvestRecord.CropSeasonIdRequired";
    public const string CropSeasonRequiredCode = "HarvestRecord.CropSeasonRequired";
    public const string CropSeasonIdMismatchCode = "HarvestRecord.CropSeasonIdMismatch";
    public const string ZoneIdRequiredCode = "HarvestRecord.ZoneIdRequired";
    public const string ZoneContextRequiredCode = "HarvestRecord.ZoneContextRequired";
    public const string MeasurementUnitIdRequiredCode = "HarvestRecord.MeasurementUnitIdRequired";
    public const string CorrectionReasonExceedsLengthCode = "HarvestRecord.CorrectionReasonExceedsLength";
    public const string HarvestDateBeforeSeasonStartCode = "HarvestRecord.HarvestDateBeforeSeasonStart";
    public const string MeasurementUnitInactiveCode = "HarvestRecord.MeasurementUnitInactive";
    public const string BelowDeliveredQuantityCode = "HarvestRecord.BelowDeliveredQuantity";

    [ErrorMetadata(NotFoundCode,
        Description = "The harvest record was not found.",
        Conditions = "The specified harvest record ID does not exist.",
        Distinctions = "Distinct from authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Harvest record with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Orchard ownership mismatch for harvest record.",
        Conditions = "The harvest record does not belong to the orchard owned by the current user.",
        Distinctions = "Enforces fail-closed resource privacy boundary returning 404 Not Found.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OrchardOwnershipMismatch =
        Error.NotFound(OrchardOwnershipMismatchCode, "The requested harvest resource was not found.");

    [ErrorMetadata(
        Description = "Invalid mass measurement unit for harvest record.",
        Conditions = "The specified measurement unit does not belong to the allowed mass unit codes (KG, TA, TAN).",
        Distinctions = "Enforces mass unit category validation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidMassUnit =
        Error.Validation(InvalidMassUnitCode, "Measurement unit must be an allowed mass unit (KG, TA, TAN).");

    [ErrorMetadata(
        Description = "Entered quantity must be greater than zero.",
        Conditions = "Entered harvest quantity is less than or equal to zero.",
        Distinctions = "Enforces positive entered quantity on harvest records.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error EnteredQuantityMustBePositive =
        Error.Validation(EnteredQuantityMustBePositiveCode, "Entered harvest quantity must be greater than zero.");

    [ErrorMetadata(
        Description = "Entered quantity scale exceeded maximum precision.",
        Conditions = "Entered harvest quantity has more than 4 significant decimal places.",
        Distinctions = "Enforces maximum scale of 4 decimal digits per ADR-019.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error EnteredQuantityScaleExceeded =
        Error.Validation(EnteredQuantityScaleExceededCode, "Entered harvest quantity cannot exceed 4 decimal places.");

    [ErrorMetadata(
        Description = "Entered quantity exceeds maximum allowed range.",
        Conditions = "Entered harvest quantity exceeds 99,999,999,999,999.9999.",
        Distinctions = "Enforces decimal(18,4) upper bound limit.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error EnteredQuantityExceedsAllowedRange =
        Error.Validation(EnteredQuantityExceedsAllowedRangeCode, "Entered harvest quantity exceeds the allowed range.");

    [ErrorMetadata(
        Description = "Normalized quantity overflow after unit conversion.",
        Conditions = "Entered quantity multiplied by unit conversion factor exceeds 99,999,999,999,999.9999 kg.",
        Distinctions = "Enforces overflow guard before mutation and audit.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NormalizedQuantityOverflow =
        Error.Validation(NormalizedQuantityOverflowCode, "Normalized harvest quantity after conversion exceeds the storage capacity.");

    [ErrorMetadata(
        Description = "Grade breakdown quantity must be positive.",
        Conditions = "A harvest grade breakdown quantity is less than or equal to zero.",
        Distinctions = "Enforces positive quantity for each graded item.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeQuantityMustBePositive =
        Error.Validation(GradeQuantityMustBePositiveCode, "Grade breakdown quantity must be greater than zero.");

    [ErrorMetadata(
        Description = "Grade breakdown quantity scale exceeded.",
        Conditions = "A harvest grade breakdown quantity has more than 4 significant decimal places.",
        Distinctions = "Enforces scale limit on grade breakdown lines.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeQuantityScaleExceeded =
        Error.Validation(GradeQuantityScaleExceededCode, "Grade breakdown quantity cannot exceed 4 decimal places.");

    [ErrorMetadata(
        Description = "Grade breakdown quantity exceeds allowed range.",
        Conditions = "A harvest grade breakdown quantity exceeds 99,999,999,999,999.9999.",
        Distinctions = "Enforces storage bound on grade breakdown lines.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeQuantityExceedsAllowedRange =
        Error.Validation(GradeQuantityExceedsAllowedRangeCode, "Grade breakdown quantity exceeds the allowed range.");

    [ErrorMetadata(
        Description = "Estimated discarded quantity must be non-negative.",
        Conditions = "Estimated discarded harvest quantity is strictly less than zero.",
        Distinctions = "Prevents negative values from artificially reducing total balance calculation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DiscardedQuantityMustBeNonNegative =
        Error.Validation(DiscardedQuantityMustBeNonNegativeCode, "Estimated discarded quantity must be non-negative.");

    [ErrorMetadata(
        Description = "Estimated discarded quantity scale exceeded.",
        Conditions = "Estimated discarded harvest quantity has more than 4 significant decimal places.",
        Distinctions = "Enforces scale limit on discarded quantity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DiscardedQuantityScaleExceeded =
        Error.Validation(DiscardedQuantityScaleExceededCode, "Estimated discarded quantity cannot exceed 4 decimal places.");

    [ErrorMetadata(
        Description = "Estimated discarded quantity exceeds allowed range.",
        Conditions = "Estimated discarded harvest quantity exceeds 99,999,999,999,999.9999.",
        Distinctions = "Enforces storage bound on discarded quantity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DiscardedQuantityExceedsAllowedRange =
        Error.Validation(DiscardedQuantityExceedsAllowedRangeCode, "Estimated discarded quantity exceeds the allowed range.");

    [ErrorMetadata(
        Description = "Accumulation arithmetic overflow during quantity summation.",
        Conditions = "Summation of grade breakdown quantities and discarded quantity exceeds decimal capacity.",
        Distinctions = "Enforces safe arithmetic accumulation guard prior to mutation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AccumulationOverflow =
        Error.Validation(AccumulationOverflowCode, "Total sum of graded and discarded quantities resulted in an arithmetic overflow.");

    [ErrorMetadata(
        Description = "Sum of graded and discarded quantities exceeds total harvested.",
        Conditions = "Sum of all grade breakdown quantities plus discarded quantity is strictly greater than normalized total harvested quantity.",
        Distinctions = "Enforces yield balance invariant.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ExceedsTotalHarvested =
        Error.Validation(ExceedsTotalHarvestedCode, "Total graded and discarded quantity cannot exceed total harvested quantity.");

    [ErrorMetadata(
        Description = "Cross-orchard grade assignment is forbidden.",
        Conditions = "Assigned harvest grade belongs to a different member orchard.",
        Distinctions = "Enforces strict orchard boundary for harvest grading.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeCrossOrchardNotAllowed =
        Error.Validation(GradeCrossOrchardNotAllowedCode, "Selected harvest grade does not belong to the orchard of the crop season.");

    [ErrorMetadata(
        Description = "Grade variety does not match season variety.",
        Conditions = "Selected harvest grade is configured for a different crop variety than the season variety.",
        Distinctions = "Enforces biological consistency between harvest grade and crop season variety.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeVarietyMismatch =
        Error.Validation(GradeVarietyMismatchCode, "Selected harvest grade does not match the variety of the crop season.");

    [ErrorMetadata(
        Description = "Retired grade not allowed for new selection.",
        Conditions = "Attempting to select a retired harvest grade when creating a record or adding a new grade line during correction.",
        Distinctions = "Enforces F2 historical grade preservation while prohibiting new retired selections.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RetiredGradeNotAllowedForNewSelection =
        Error.Validation(RetiredGradeNotAllowedForNewSelectionCode, "Cannot select a retired harvest grade for a new harvest record or line.");

    [ErrorMetadata(
        Description = "Zone does not match crop season zone.",
        Conditions = "Specified ZoneId does not match the ZoneId configured on the referenced crop season.",
        Distinctions = "Enforces referential alignment between harvest record and season zone.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ZoneMismatchCropSeason =
        Error.Validation(ZoneMismatchCropSeasonCode, "Specified zone does not match the zone of the crop season.");

    [ErrorMetadata(
        Description = "Correction reason is mandatory for closed season correction.",
        Conditions = "Attempting to correct a harvest record in a closed crop season without providing a non-empty correction reason.",
        Distinctions = "Enforces audit trail requirement for post-close adjustments.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CorrectionReasonRequired =
        Error.Validation(CorrectionReasonRequiredCode, "Correction reason is required when modifying harvest records in a closed season.");

    [ErrorMetadata(
        Description = "Cannot create harvest record in a closed crop season.",
        Conditions = "Attempting to create a new harvest record for a season that is already closed.",
        Distinctions = "Enforces season lifecycle closure per UC-079 AF4.4; corrections of existing records stay allowed.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SeasonClosed =
        Error.Conflict(SeasonClosedCode, "Cannot create new harvest records in a closed crop season.");

    [ErrorMetadata(
        Description = "Crop season identifier is required for harvest record.",
        Conditions = "The crop season ID is Guid.Empty.",
        Distinctions = "Enforces non-empty season identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CropSeasonIdRequired =
        Error.Validation(CropSeasonIdRequiredCode, "Crop season identifier is required.");

    [ErrorMetadata(
        Description = "Crop season context is required for harvest record invariant validation.",
        Conditions = "Crop season context is null.",
        Distinctions = "Enforces fail-closed relational invariant validation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CropSeasonRequired =
        Error.Validation(CropSeasonRequiredCode, "Crop season context is required.");

    [ErrorMetadata(
        Description = "Crop season ID does not match crop season context.",
        Conditions = "cropSeasonId parameter does not match cropSeason.Id.",
        Distinctions = "Enforces identity match between identifier and navigation entity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CropSeasonIdMismatch =
        Error.Validation(CropSeasonIdMismatchCode, "Crop season identifier does not match crop season context.");

    [ErrorMetadata(
        Description = "Zone identifier is required for harvest record.",
        Conditions = "The zone ID is Guid.Empty.",
        Distinctions = "Enforces non-empty zone identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ZoneIdRequired =
        Error.Validation(ZoneIdRequiredCode, "Zone identifier is required.");

    [ErrorMetadata(
        Description = "Zone context is required to verify orchard invariants for harvest record.",
        Conditions = "Crop season zone navigation is null when verifying orchard boundaries.",
        Distinctions = "Enforces fail-closed orchard ownership check.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ZoneContextRequired =
        Error.Validation(ZoneContextRequiredCode, "Crop season zone context is required to verify orchard invariants.");

    [ErrorMetadata(
        Description = "Measurement unit identifier is required for harvest record.",
        Conditions = "The measurement unit ID is Guid.Empty.",
        Distinctions = "Enforces non-empty measurement unit identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error MeasurementUnitIdRequired =
        Error.Validation(MeasurementUnitIdRequiredCode, "Measurement unit identifier is required.");

    [ErrorMetadata(
        Description = "Correction reason exceeds maximum allowed length.",
        Conditions = "Correction reason exceeds 500 characters.",
        Distinctions = "Enforces string column length limit on correction reason.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CorrectionReasonExceedsLength =
        Error.Validation(CorrectionReasonExceedsLengthCode, "Correction reason cannot exceed 500 characters.");

    [ErrorMetadata(
        Description = "Harvest date is earlier than the crop season start date.",
        Conditions = "The harvest date of a new harvest record is before CropSeason.StartDate.",
        Distinctions = "Distinct from the validation code HarvestRecord.HarvestDate.InFuture (date after today in Vietnam time).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error HarvestDateBeforeSeasonStart =
        Error.Validation(HarvestDateBeforeSeasonStartCode, "Harvest date cannot be earlier than the crop season start date.");

    [ErrorMetadata(
        Description = "Measurement unit is inactive.",
        Conditions = "Recording a harvest with an inactive measurement unit, or correcting a harvest record to a different inactive unit.",
        Distinctions = "Distinct from HarvestRecord.InvalidMassUnit (unit code is not KG, TA or TAN); keeping the unit already on the record is allowed.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error MeasurementUnitInactive =
        Error.Conflict(MeasurementUnitInactiveCode, "The selected measurement unit is inactive and cannot be used for new harvest data.");

    [ErrorMetadata(
        Description = "The corrected harvest is smaller than what its delivery lots already use.",
        Conditions = "Correcting a harvest record to a total in kg below the kilograms of its non-cancelled delivery lots (GBR-134, MSG-102).",
        Distinctions = "Checked after the new total is computed; cancel or lower the lots first.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BelowDeliveredQuantity =
        Error.Conflict(BelowDeliveredQuantityCode, "The corrected harvest is less than the quantity already used by delivery lots.");
}
