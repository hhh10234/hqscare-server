using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.Commands.RegisterPlants;

public sealed class RegisterPlantsCommandValidator : AbstractValidator<RegisterPlantsCommand>
{
    public RegisterPlantsCommandValidator()
        : this(TimeProvider.System)
    {
    }

    public RegisterPlantsCommandValidator(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        var effectiveTimeProvider = timeProvider;

        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(RegisterPlantsValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard ID is required.");

        RuleFor(x => x.Mode)
            .Must(m => m is RegisterPlantsRegistrationMode.SelectedPositions or RegisterPlantsRegistrationMode.AllEmptyInRow)
                .WithErrorCode(RegisterPlantsValidationCodes.ModeRequired)
                .WithMessage("Registration mode is required and must be either SelectedPositions or AllEmptyInRow.");

        When(x => x.Mode == RegisterPlantsRegistrationMode.SelectedPositions, () =>
        {
            RuleFor(x => x.PositionIds)
                .NotNull()
                    .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsRequired)
                    .WithMessage("Position IDs list is required in SelectedPositions mode.")
                .Must(p => p is not null && p.Count > 0)
                    .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsEmpty)
                    .WithMessage("Position IDs list cannot be empty in SelectedPositions mode.")
                .Must(p => p is null || p.Count <= 500)
                    .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsOutOfRange)
                    .WithMessage("Position IDs count cannot exceed 500.")
                .Must(p => p is null || p.Distinct().Count() == p.Count)
                    .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsDuplicate)
                    .WithMessage("Position IDs list cannot contain duplicate GUIDs.")
                .Must(p => p is null || p.All(id => id != Guid.Empty))
                    .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsInvalidElement)
                    .WithMessage("Position IDs list cannot contain empty GUIDs.");

            RuleFor(x => x.ZoneId)
                .Null()
                    .WithErrorCode(RegisterPlantsValidationCodes.ZoneIdNotAllowed)
                    .WithMessage("Zone ID is not allowed in SelectedPositions mode.");

            RuleFor(x => x.RowId)
                .Null()
                    .WithErrorCode(RegisterPlantsValidationCodes.RowIdNotAllowed)
                    .WithMessage("Row ID is not allowed in SelectedPositions mode.");
        });

        When(x => x.Mode == RegisterPlantsRegistrationMode.SelectedPositions && x.ConfirmRemaining, () =>
        {
            RuleFor(x => x.ConfirmationSnapshotToken)
                .NotEmpty()
                    .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenRequired)
                    .WithMessage("Confirmation snapshot token is required when confirming remaining positions.")
                .Must(token => token is null || PlantRegistrationSnapshotHelper.IsValidTokenFormat(token))
                    .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenInvalid)
                    .WithMessage("Confirmation snapshot token format is invalid (must be 43-character unpadded Base64Url SHA-256).");
        });

        When(x => x.Mode == RegisterPlantsRegistrationMode.SelectedPositions && !x.ConfirmRemaining, () =>
        {
            RuleFor(x => x.ConfirmationSnapshotToken)
                .Null()
                    .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenNotAllowed)
                    .WithMessage("Confirmation snapshot token is not allowed when confirmRemaining is false.");
        });

        When(x => x.Mode == RegisterPlantsRegistrationMode.AllEmptyInRow, () =>
        {
            RuleFor(x => x.ZoneId)
                .NotNull()
                    .WithErrorCode(RegisterPlantsValidationCodes.ZoneIdRequired)
                    .WithMessage("Zone ID is required in AllEmptyInRow mode.")
                .Must(id => !id.HasValue || id.Value != Guid.Empty)
                    .WithErrorCode(RegisterPlantsValidationCodes.ZoneIdRequired)
                    .WithMessage("Zone ID cannot be empty in AllEmptyInRow mode.");

            RuleFor(x => x.RowId)
                .NotNull()
                    .WithErrorCode(RegisterPlantsValidationCodes.RowIdRequired)
                    .WithMessage("Row ID is required in AllEmptyInRow mode.")
                .Must(id => !id.HasValue || id.Value != Guid.Empty)
                    .WithErrorCode(RegisterPlantsValidationCodes.RowIdRequired)
                    .WithMessage("Row ID cannot be empty in AllEmptyInRow mode.");

            RuleFor(x => x.PositionIds)
                .Null()
                    .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsNotAllowed)
                    .WithMessage("Position IDs are not allowed in AllEmptyInRow mode.");

            RuleFor(x => x.ConfirmRemaining)
                .Must(c => !c)
                    .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationNotAllowedForEmptyMode)
                    .WithMessage("Confirmation is not applicable for AllEmptyInRow mode.");

            RuleFor(x => x.ConfirmationSnapshotToken)
                .Null()
                    .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenNotAllowed)
                    .WithMessage("Confirmation snapshot token is not allowed in AllEmptyInRow mode.");
        });

        RuleFor(x => x.VarietyId)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.VarietyIdRequired)
                .WithMessage("Variety ID is required.");

        RuleFor(x => x.PlantingDate)
            .NotNull()
                .WithErrorCode(PlantValidationCodes.PlantingDateRequired)
                .WithMessage("Planting date is required.")
            .Must(d => d is null || d.Value <= effectiveTimeProvider.GetVietnamToday())
                .WithErrorCode(RegisterPlantsValidationCodes.PlantingDateInFuture)
                .WithMessage("Planting date cannot be in the future.");

        RuleFor(x => x.InitialStatus)
            .Must(s => !s.HasValue || Enum.IsDefined(s.Value))
                .WithErrorCode(RegisterPlantsValidationCodes.InitialStatusInvalidValue)
                .WithMessage("Initial status value is invalid.");

        When(x => !x.InitialStatus.HasValue || x.InitialStatus == PlantLifecycleStatus.Active, () =>
        {
            RuleFor(x => x.StatusEffectiveDate)
                .Must((cmd, date) => !date.HasValue || date.Value == cmd.PlantingDate)
                    .WithErrorCode(RegisterPlantsValidationCodes.StatusEffectiveDateMismatchWithPlantingDate)
                    .WithMessage("For active plants, status effective date must either be omitted, null, or match the planting date.");

            RuleFor(x => x.StatusReason)
                .Must(r => string.IsNullOrWhiteSpace(r))
                    .WithErrorCode(RegisterPlantsValidationCodes.StatusReasonNotAllowed)
                    .WithMessage("Status reason is not permitted when registering an active plant.");
        });

        When(x => x.InitialStatus.HasValue && x.InitialStatus != PlantLifecycleStatus.Active, () =>
        {
            RuleFor(x => x.StatusEffectiveDate)
                .NotNull()
                    .WithErrorCode(RegisterPlantsValidationCodes.StatusEffectiveDateRequired)
                    .WithMessage("Status effective date is required for non-active plants.")
                .Must((cmd, date) => !date.HasValue || !cmd.PlantingDate.HasValue || date.Value >= cmd.PlantingDate.Value)
                    .WithErrorCode(RegisterPlantsValidationCodes.StatusEffectiveDateBeforePlantingDate)
                    .WithMessage("Status effective date cannot be earlier than planting date.")
                .Must(date => !date.HasValue || date.Value <= effectiveTimeProvider.GetVietnamToday())
                    .WithErrorCode(RegisterPlantsValidationCodes.StatusEffectiveDateInFuture)
                    .WithMessage("Status effective date cannot be in the future.");

            RuleFor(x => x.StatusReason)
                .Must(r => !string.IsNullOrWhiteSpace(r))
                    .WithErrorCode(RegisterPlantsValidationCodes.StatusReasonRequired)
                    .WithMessage("Status reason is required for non-active plants.")
                .Must(r => r is null || r.Trim().Length <= Plant.MaxStatusReasonLength)
                    .WithErrorCode(PlantValidationCodes.ReasonTooLong)
                    .WithMessage("Status reason must not exceed 500 characters.");
        });

        RuleFor(x => x.Notes)
            .Must(n => string.IsNullOrWhiteSpace(n) || n.Trim().Length <= Plant.MaxNotesLength)
                .WithErrorCode(RegisterPlantsValidationCodes.NotesTooLong)
                .WithMessage("Notes must not exceed 500 characters.");
    }
}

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
