using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class DeliveryLotValidationCodes
{
    [ValidationCodeMetadata(Description = "Delivery field is required.", Conditions = "Required code, information, identifier, date or quantity is missing.", Distinctions = "Actor comes from JWT, target identifiers from validated input.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FieldRequired = "DeliveryLot.Field.Required";
    [ValidationCodeMetadata(Description = "Delivery input exceeds its valid bounds.", Conditions = "Quantity precision/range, identifier or text length is invalid.", Distinctions = "Positive decimal(18,4), information1000, code50; no rounding.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FieldInvalidValue = "DeliveryLot.Field.InvalidValue";
}
