using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Validation;

public static class DeliveryLotValidationCodes
{
    [ValidationCodeMetadata(Description = "Delivery field is required.", Conditions = "Required code, information, identifier, date or quantity is missing.", Distinctions = "Actor comes from JWT, target identifiers from validated input.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FieldRequired = "DeliveryLot.Field.Required";
    [ValidationCodeMetadata(Description = "Delivery input exceeds its valid bounds.", Conditions = "Quantity precision/range, identifier or text length is invalid.", Distinctions = "Positive, at most two decimals for kg and quintal and three for tonne, information1000, code50; no rounding.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FieldInvalidValue = "DeliveryLot.Field.InvalidValue";
    [ValidationCodeMetadata(Description = "A reason is required to change a delivery lot.", Conditions = "Reason is missing, empty or whitespace when editing or cancelling a lot or correcting an inspection.",
        Distinctions = "Stored trimmed in the change history.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonRequired = "DeliveryLot.Reason.Required";
    [ValidationCodeMetadata(Description = "The delivery lot change reason must not exceed 500 characters.", Conditions = "Reason exceeds 500 characters.",
        Distinctions = "SQL storage boundary; 500 characters are allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonTooLong = "DeliveryLot.Reason.TooLong";
    [ValidationCodeMetadata(Description = "The delivery date must not be in the future.", Conditions = "Delivery date is after the current Vietnam business date when recording or editing a lot.", Distinctions = "A lot is recorded once it left the orchard; today is allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DeliveryDateInFuture = "DeliveryLot.DeliveryDate.InFuture";
}
