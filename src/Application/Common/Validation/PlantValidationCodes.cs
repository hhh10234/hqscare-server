using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class PlantValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Plant ID is required.",
        Conditions = "Plant ID route parameter is empty (Guid.Empty).",
        Distinctions = "Field-level validation error for the target plant identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlantIdRequired = "Plant.PlantId.Required";

    [ValidationCodeMetadata(
        Description = "New plant status is required.",
        Conditions = "Status field is missing or null.",
        Distinctions = "Field-level validation error for the requested lifecycle status.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusRequired = "Plant.Status.Required";

    [ValidationCodeMetadata(
        Description = "New plant status must be Dead, Removed or Ended.",
        Conditions = "Status is Active or a value outside the plant lifecycle statuses.",
        Distinctions = "Field-level validation error; UC-039 only records that an active plant has ended (GBR-40).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusInvalidValue = "Plant.Status.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Status effective date is required.",
        Conditions = "Effective date field is missing or null.",
        Distinctions = "Field-level validation error for the status effective date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string EffectiveDateRequired = "Plant.EffectiveDate.Required";

    [ValidationCodeMetadata(
        Description = "Status effective date cannot be in the future.",
        Conditions = "Effective date is after the current date in Vietnam time.",
        Distinctions = "Field-level validation error per UC-039 alt flow 4.2; a date before the planting date is Plant.StatusDateBeforePlanting (409).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string EffectiveDateOutOfRange = "Plant.EffectiveDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Reason for the status change is required.",
        Conditions = "Reason field is missing, null, empty or whitespace.",
        Distinctions = "Field-level validation error per UC-039 alt flow 4.1 and GBR-13.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonRequired = "Plant.Reason.Required";

    [ValidationCodeMetadata(
        Description = "Reason for the status change must not exceed 500 characters.",
        Conditions = "Reason string length is greater than 500 characters.",
        Distinctions = "Field-level validation error for maximum reason length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonTooLong = "Plant.Reason.TooLong";
}
