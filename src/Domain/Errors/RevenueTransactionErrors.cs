using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class RevenueTransactionErrors
{
    public const string NotFoundCode = "RevenueTransaction.NotFound";
    public const string AmountMustBeGreaterThanZeroCode = "RevenueTransaction.AmountMustBeGreaterThanZero";
    public const string AmountScaleExceededCode = "RevenueTransaction.AmountScaleExceeded";
    public const string AmountExceedsAllowedRangeCode = "RevenueTransaction.AmountExceedsAllowedRange";
    public const string TransactionDateRequiredCode = "RevenueTransaction.TransactionDateRequired";
    public const string ZoneMismatchCropSeasonCode = "RevenueTransaction.ZoneMismatchCropSeason";
    public const string GradeRetiredOrNotFoundCode = "RevenueTransaction.GradeRetiredOrNotFound";
    public const string OrchardOwnershipMismatchCode = "RevenueTransaction.OrchardOwnershipMismatch";
    public const string CropSeasonIdRequiredCode = "RevenueTransaction.CropSeasonIdRequired";
    public const string CropSeasonRequiredCode = "RevenueTransaction.CropSeasonRequired";
    public const string CropSeasonIdMismatchCode = "RevenueTransaction.CropSeasonIdMismatch";
    public const string ZoneIdRequiredCode = "RevenueTransaction.ZoneIdRequired";
    public const string ZoneContextRequiredCode = "RevenueTransaction.ZoneContextRequired";
    public const string HarvestGradeRequiredCode = "RevenueTransaction.HarvestGradeRequired";
    public const string HarvestGradeIdMismatchCode = "RevenueTransaction.HarvestGradeIdMismatch";
    public const string InvalidRevenueSourceCode = "RevenueTransaction.InvalidRevenueSource";
    public const string QuantityMustBePositiveCode = "RevenueTransaction.QuantityMustBePositive";
    public const string QuantityScaleExceededCode = "RevenueTransaction.QuantityScaleExceeded";
    public const string QuantityExceedsAllowedRangeCode = "RevenueTransaction.QuantityExceedsAllowedRange";
    public const string UnitPriceMustBePositiveCode = "RevenueTransaction.UnitPriceMustBePositive";
    public const string UnitPriceScaleExceededCode = "RevenueTransaction.UnitPriceScaleExceeded";
    public const string UnitPriceExceedsAllowedRangeCode = "RevenueTransaction.UnitPriceExceedsAllowedRange";
    public const string ReferenceExceedsLengthCode = "RevenueTransaction.ReferenceExceedsLength";
    public const string NoteExceedsLengthCode = "RevenueTransaction.NoteExceedsLength";

    [ErrorMetadata(NotFoundCode,
        Description = "The revenue transaction was not found.",
        Conditions = "The specified revenue transaction ID does not exist.",
        Distinctions = "Distinct from authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Revenue transaction with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Revenue transaction amount must be greater than zero.",
        Conditions = "Transaction amount is less than or equal to zero.",
        Distinctions = "Enforces positive monetary revenue value.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AmountMustBeGreaterThanZero =
        Error.Validation(AmountMustBeGreaterThanZeroCode, "Revenue amount must be greater than zero.");

    [ErrorMetadata(
        Description = "Revenue amount scale exceeded maximum precision.",
        Conditions = "Transaction amount has more than 2 decimal digits for VND currency.",
        Distinctions = "Enforces decimal(18,2) scale for VND monetary values per ADR-019.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AmountScaleExceeded =
        Error.Validation(AmountScaleExceededCode, "Revenue amount cannot exceed 2 decimal places.");

    [ErrorMetadata(
        Description = "Revenue amount exceeds allowed upper range.",
        Conditions = "Transaction amount exceeds 9,999,999,999,999,999.99.",
        Distinctions = "Enforces decimal(18,2) storage limit per ADR-019.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AmountExceedsAllowedRange =
        Error.Validation(AmountExceedsAllowedRangeCode, "Revenue amount exceeds the allowed range.");

    [ErrorMetadata(
        Description = "Transaction date is mandatory.",
        Conditions = "Transaction date is default or missing.",
        Distinctions = "Enforces required execution date for accounting transactions.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TransactionDateRequired =
        Error.Validation(TransactionDateRequiredCode, "Transaction date is required.");

    [ErrorMetadata(
        Description = "Zone does not match crop season zone.",
        Conditions = "Specified ZoneId on the revenue transaction does not match season.ZoneId.",
        Distinctions = "Enforces zone consistency across season transactions.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ZoneMismatchCropSeason =
        Error.Validation(ZoneMismatchCropSeasonCode, "Specified zone does not match the zone of the crop season.");

    [ErrorMetadata(
        Description = "Assigned harvest grade is retired or not found.",
        Conditions = "Specified optional harvest grade is not found or is in retired status.",
        Distinctions = "Enforces active status for newly assigned revenue grades.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeRetiredOrNotFound =
        Error.Validation(GradeRetiredOrNotFoundCode, "The specified harvest grade was not found or is retired.");

    [ErrorMetadata(
        Description = "Orchard ownership mismatch for revenue transaction.",
        Conditions = "The revenue transaction does not belong to the orchard owned by the current user.",
        Distinctions = "Enforces fail-closed resource privacy boundary returning 404 Not Found.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OrchardOwnershipMismatch =
        Error.NotFound(OrchardOwnershipMismatchCode, "The requested revenue resource was not found.");

    [ErrorMetadata(
        Description = "Crop season identifier is required for revenue transaction.",
        Conditions = "The crop season ID is Guid.Empty.",
        Distinctions = "Enforces non-empty season identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CropSeasonIdRequired =
        Error.Validation(CropSeasonIdRequiredCode, "Crop season identifier is required.");

    [ErrorMetadata(
        Description = "Crop season context is required for revenue transaction.",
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
        Description = "Zone identifier is required for revenue transaction.",
        Conditions = "The zone ID is Guid.Empty.",
        Distinctions = "Enforces non-empty zone identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ZoneIdRequired =
        Error.Validation(ZoneIdRequiredCode, "Zone identifier is required.");

    [ErrorMetadata(
        Description = "Zone context is required to verify orchard invariants for revenue transaction.",
        Conditions = "Crop season zone navigation is null when verifying orchard boundaries.",
        Distinctions = "Enforces fail-closed orchard ownership check.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ZoneContextRequired =
        Error.Validation(ZoneContextRequiredCode, "Crop season zone context is required to verify orchard invariants.");

    [ErrorMetadata(
        Description = "Harvest grade context is required when harvest grade ID is specified.",
        Conditions = "harvestGradeId has value but harvestGrade navigation is null.",
        Distinctions = "Enforces fail-closed grade invariant validation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error HarvestGradeRequired =
        Error.Validation(HarvestGradeRequiredCode, "Harvest grade context is required when harvest grade ID is specified.");

    [ErrorMetadata(
        Description = "Harvest grade ID does not match harvest grade context.",
        Conditions = "harvestGradeId parameter does not match harvestGrade.Id.",
        Distinctions = "Enforces identity match between grade identifier and navigation entity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error HarvestGradeIdMismatch =
        Error.Validation(HarvestGradeIdMismatchCode, "Harvest grade identifier does not match harvest grade context.");

    [ErrorMetadata(
        Description = "Invalid revenue transaction source.",
        Conditions = "The specified RevenueSource enum value is not defined in RevenueSource.",
        Distinctions = "Enforces valid revenue source classification.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidRevenueSource =
        Error.Validation(InvalidRevenueSourceCode, "Revenue source must be a valid defined RevenueSource value.");

    [ErrorMetadata(
        Description = "Revenue transaction quantity must be greater than zero.",
        Conditions = "Specified quantity is less than or equal to zero.",
        Distinctions = "Enforces positive quantity when provided.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityMustBePositive =
        Error.Validation(QuantityMustBePositiveCode, "Quantity must be greater than zero.");

    [ErrorMetadata(
        Description = "Revenue transaction quantity scale exceeded.",
        Conditions = "Specified quantity has more than 4 decimal places.",
        Distinctions = "Enforces decimal(18,4) scale limit per ADR-019.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityScaleExceeded =
        Error.Validation(QuantityScaleExceededCode, "Quantity cannot exceed 4 decimal places.");

    [ErrorMetadata(
        Description = "Revenue transaction quantity exceeds maximum allowed range.",
        Conditions = "Specified quantity exceeds 99,999,999,999,999.9999.",
        Distinctions = "Enforces decimal(18,4) storage limit.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityExceedsAllowedRange =
        Error.Validation(QuantityExceedsAllowedRangeCode, "Quantity exceeds the maximum allowed range.");

    [ErrorMetadata(
        Description = "Unit price must be greater than zero.",
        Conditions = "Specified unit price is less than or equal to zero.",
        Distinctions = "Enforces positive unit price when provided.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UnitPriceMustBePositive =
        Error.Validation(UnitPriceMustBePositiveCode, "Unit price must be greater than zero.");

    [ErrorMetadata(
        Description = "Unit price scale exceeded.",
        Conditions = "Specified unit price has more than 2 decimal places.",
        Distinctions = "Enforces decimal(18,2) scale limit for monetary unit prices.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UnitPriceScaleExceeded =
        Error.Validation(UnitPriceScaleExceededCode, "Unit price cannot exceed 2 decimal places.");

    [ErrorMetadata(
        Description = "Unit price exceeds maximum allowed range.",
        Conditions = "Specified unit price exceeds 9,999,999,999,999,999.99.",
        Distinctions = "Enforces decimal(18,2) storage limit per ADR-019.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UnitPriceExceedsAllowedRange =
        Error.Validation(UnitPriceExceedsAllowedRangeCode, "Unit price exceeds the maximum allowed range.");

    [ErrorMetadata(
        Description = "Reference exceeds maximum allowed length.",
        Conditions = "Reference string exceeds 100 characters.",
        Distinctions = "Enforces string column length limit on transaction reference.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReferenceExceedsLength =
        Error.Validation(ReferenceExceedsLengthCode, "Reference cannot exceed 100 characters.");

    [ErrorMetadata(
        Description = "Note exceeds maximum allowed length.",
        Conditions = "Note string exceeds 500 characters.",
        Distinctions = "Enforces string column length limit on transaction note.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NoteExceedsLength =
        Error.Validation(NoteExceedsLengthCode, "Note cannot exceed 500 characters.");
}
