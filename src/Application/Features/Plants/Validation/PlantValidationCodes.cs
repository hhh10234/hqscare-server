using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Plants.Validation;

public static class PlantValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Plant identifier is required.",
        Conditions = "Plant ID field is missing or empty GUID.",
        Distinctions = "Field-level validation error for plant identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "Plant.Id.Required";

    [ValidationCodeMetadata(
        Description = "Plant row version is required.",
        Conditions = "Row version is missing, null, empty, or whitespace when the operation requires a plant version.",
        Distinctions = "Field-level validation error for the client plant version; independent of open-task confirmation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "Plant.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Plant row version must be a base64-encoded eight-byte value.",
        Conditions = "Row version is not valid base64 or does not decode to eight bytes.",
        Distinctions = "Malformed client plant version, rather than a well-formed stale version conflict.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "Plant.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Plant row version is not allowed without a current plant identifier.",
        Conditions = "Replacement currentPlantId is null or omitted and rowVersion is any non-null value, including blank.",
        Distinctions = "Terminal replacement does not accept an active plant version.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionNotAllowed = "Plant.RowVersion.NotAllowed";

    [ValidationCodeMetadata(
        Description = "New status is required.",
        Conditions = "New status field is missing or null.",
        Distinctions = "Field-level validation error for target plant lifecycle status.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewStatusRequired = "Plant.NewStatus.Required";

    [ValidationCodeMetadata(
        Description = "New status value is invalid.",
        Conditions = "New status is not Dead or Removed.",
        Distinctions = "Field-level validation error for allowed target lifecycle statuses per UC-039.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NewStatusInvalidValue = "Plant.NewStatus.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Effective date is required.",
        Conditions = "Effective date field is missing or null.",
        Distinctions = "Field-level validation error for status effective date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string EffectiveDateRequired = "Plant.EffectiveDate.Required";

    [ValidationCodeMetadata(
        Description = "Status change reason is required.",
        Conditions = "Reason field is missing, null, empty, or consists only of whitespace.",
        Distinctions = "Field-level validation error for status change explanation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonRequired = "Plant.Reason.Required";

    [ValidationCodeMetadata(
        Description = "Status change reason must not exceed 500 characters.",
        Conditions = "Reason string length exceeds 500 characters.",
        Distinctions = "Field-level validation error for maximum status change reason length.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonTooLong = "Plant.Reason.TooLong";

    [ValidationCodeMetadata(
        Description = "Plant position identifier is required.",
        Conditions = "Plant position ID route value is missing or empty GUID.",
        Distinctions = "Field-level validation error for the position whose plant is replaced (UC-040).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlantPositionIdRequired = "Plant.PlantPositionId.Required";

    [ValidationCodeMetadata(
        Description = "Variety identifier is required.",
        Conditions = "Variety ID field is missing or empty GUID.",
        Distinctions = "Field-level validation error for the new plant variety (UC-040).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VarietyIdRequired = "Plant.VarietyId.Required";

    [ValidationCodeMetadata(
        Description = "Planting date is required.",
        Conditions = "Planting date field is missing or null.",
        Distinctions = "Field-level validation error for the new plant planting date (UC-040).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlantingDateRequired = "Plant.PlantingDate.Required";

    [ValidationCodeMetadata(
        Description = "Confirmed open tasks version must not exceed 64 characters.",
        Conditions = "The confirmedOpenTasksVersion string is longer than 64 characters.",
        Distinctions = "Field-level validation error for the open-task version the user confirmed (UC-039, UC-040).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ConfirmedOpenTasksVersionTooLong = "Plant.ConfirmedOpenTasksVersion.TooLong";
}
