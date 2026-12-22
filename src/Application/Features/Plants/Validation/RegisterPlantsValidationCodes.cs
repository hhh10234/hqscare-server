using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Plants.Validation;

public static class RegisterPlantsValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "Orchard ID route value is missing or empty GUID.",
        Distinctions = "Field-level validation error for orchard identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "Plant.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Registration mode is required.",
        Conditions = "Mode is missing, undefined, or not SelectedPositions/AllEmptyInRow.",
        Distinctions = "Field-level validation error for registration mode.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ModeRequired = "Plant.Mode.Required";

    [ValidationCodeMetadata(
        Description = "Position IDs are required for SelectedPositions mode.",
        Conditions = "PositionIds field is null in SelectedPositions mode.",
        Distinctions = "Field-level validation error for position IDs.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionIdsRequired = "Plant.PositionIds.Required";

    [ValidationCodeMetadata(
        Description = "Position IDs list cannot be empty.",
        Conditions = "PositionIds contains 0 elements.",
        Distinctions = "Field-level validation error for empty position list.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionIdsEmpty = "Plant.PositionIds.Empty";

    [ValidationCodeMetadata(
        Description = "Position IDs count must not exceed 500.",
        Conditions = "PositionIds contains more than 500 elements.",
        Distinctions = "Field-level validation error for position batch size limit.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionIdsOutOfRange = "Plant.PositionIds.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Position IDs list contains duplicate values.",
        Conditions = "PositionIds contains two or more identical GUIDs.",
        Distinctions = "Field-level validation error for duplicate position IDs.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionIdsDuplicate = "Plant.PositionIds.Duplicate";

    [ValidationCodeMetadata(
        Description = "Position ID element cannot be empty GUID.",
        Conditions = "One or more elements in PositionIds is Guid.Empty.",
        Distinctions = "Field-level validation error for invalid position GUID element.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionIdsInvalidElement = "Plant.PositionIds.InvalidElement";

    [ValidationCodeMetadata(
        Description = "Position IDs are not allowed in AllEmptyInRow mode.",
        Conditions = "PositionIds is non-null when mode is AllEmptyInRow.",
        Distinctions = "Mode conflict validation error.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PositionIdsNotAllowed = "Plant.PositionIds.NotAllowed";

    [ValidationCodeMetadata(
        Description = "Zone identifier is required in AllEmptyInRow mode.",
        Conditions = "ZoneId is missing or empty GUID in AllEmptyInRow mode.",
        Distinctions = "Field-level validation error for zone identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneIdRequired = "Plant.ZoneId.Required";

    [ValidationCodeMetadata(
        Description = "Zone identifier is not allowed in SelectedPositions mode.",
        Conditions = "ZoneId is non-null when mode is SelectedPositions.",
        Distinctions = "Mode conflict validation error.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ZoneIdNotAllowed = "Plant.ZoneId.NotAllowed";

    [ValidationCodeMetadata(
        Description = "Row identifier is required in AllEmptyInRow mode.",
        Conditions = "RowId is missing or empty GUID in AllEmptyInRow mode.",
        Distinctions = "Field-level validation error for row identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowIdRequired = "Plant.RowId.Required";

    [ValidationCodeMetadata(
        Description = "Row identifier is not allowed in SelectedPositions mode.",
        Conditions = "RowId is non-null when mode is SelectedPositions.",
        Distinctions = "Mode conflict validation error.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowIdNotAllowed = "Plant.RowId.NotAllowed";

    [ValidationCodeMetadata(
        Description = "Planting date cannot be in the future.",
        Conditions = "PlantingDate is after today in Vietnam time.",
        Distinctions = "Field-level validation error for planting date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlantingDateInFuture = "Plant.PlantingDate.InFuture";

    [ValidationCodeMetadata(
        Description = "Initial lifecycle status is invalid.",
        Conditions = "InitialStatus is not a valid PlantLifecycleStatus enum value.",
        Distinctions = "Field-level validation error for initial status.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string InitialStatusInvalidValue = "Plant.InitialStatus.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Status effective date is required for non-active plants.",
        Conditions = "StatusEffectiveDate is null when InitialStatus is non-active.",
        Distinctions = "Field-level validation error for status effective date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusEffectiveDateRequired = "Plant.StatusEffectiveDate.Required";

    [ValidationCodeMetadata(
        Description = "Status effective date must match planting date for active plants.",
        Conditions = "StatusEffectiveDate does not equal plantingDate for active plant.",
        Distinctions = "Field-level validation error for active plant effective date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusEffectiveDateMismatchWithPlantingDate = "Plant.StatusEffectiveDate.MismatchWithPlantingDate";

    [ValidationCodeMetadata(
        Description = "Status effective date cannot be earlier than planting date.",
        Conditions = "StatusEffectiveDate precedes plantingDate for non-active plant.",
        Distinctions = "Field-level validation error for non-active plant biological timeline.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusEffectiveDateBeforePlantingDate = "Plant.StatusEffectiveDate.BeforePlantingDate";

    [ValidationCodeMetadata(
        Description = "Status effective date cannot be in the future.",
        Conditions = "StatusEffectiveDate is after today in Vietnam time.",
        Distinctions = "Field-level validation error for status effective date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusEffectiveDateInFuture = "Plant.StatusEffectiveDate.InFuture";

    [ValidationCodeMetadata(
        Description = "Status reason is required for non-active plants.",
        Conditions = "StatusReason is missing or whitespace when initial status is non-active.",
        Distinctions = "Field-level validation error for status reason.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusReasonRequired = "Plant.StatusReason.Required";

    [ValidationCodeMetadata(
        Description = "Status reason is not allowed for active plants.",
        Conditions = "StatusReason is provided and non-blank when initial status is active.",
        Distinctions = "Field-level validation error for active status reason.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusReasonNotAllowed = "Plant.StatusReason.NotAllowed";

    [ValidationCodeMetadata(
        Description = "Notes must not exceed 500 characters.",
        Conditions = "Notes string length exceeds 500 characters.",
        Distinctions = "Field-level validation error for notes length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NotesTooLong = "Plant.Notes.TooLong";

    [ValidationCodeMetadata(
        Description = "Confirmation snapshot token is required when confirming remaining positions.",
        Conditions = "ConfirmationSnapshotToken is null or whitespace when ConfirmRemaining is true.",
        Distinctions = "Field-level validation error for missing confirmation token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ConfirmationSnapshotTokenRequired = "Plant.ConfirmationSnapshotToken.Required";

    [ValidationCodeMetadata(
        Description = "Confirmation snapshot token format is invalid.",
        Conditions = "Token is not a 43-character unpadded Base64Url SHA-256 digest.",
        Distinctions = "Field-level validation error for token format.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ConfirmationSnapshotTokenInvalid = "Plant.ConfirmationSnapshotToken.Invalid";

    [ValidationCodeMetadata(
        Description = "Confirmation snapshot token is not allowed when not confirming.",
        Conditions = "ConfirmationSnapshotToken is provided when ConfirmRemaining is false.",
        Distinctions = "Field-level validation error for unexpected confirmation token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ConfirmationSnapshotTokenNotAllowed = "Plant.ConfirmationSnapshotToken.NotAllowed";

    [ValidationCodeMetadata(
        Description = "Confirmation is not applicable for AllEmptyInRow mode.",
        Conditions = "ConfirmRemaining is true when mode is AllEmptyInRow.",
        Distinctions = "Mode conflict validation error.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ConfirmationNotAllowedForEmptyMode = "Plant.Confirmation.NotAllowedForEmptyMode";
}
