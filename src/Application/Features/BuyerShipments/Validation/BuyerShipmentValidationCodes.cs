using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.BuyerShipments.Validation;

public static class BuyerShipmentValidationCodes
{
    [ValidationCodeMetadata(Description = "The shipment input is invalid.", Conditions = "Missing identifier, code, date or lines, code above 50 or note above 500 characters, a line without lot or quantity, or upload tokens that do not match the uploads.",
        Distinctions = "Quantity limits and duplicate codes use the BuyerShipment business errors.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ShipmentInvalidValue = "BuyerShipment.Shipment.InvalidValue";
    [ValidationCodeMetadata(Description = "The buyer return input is invalid.", Conditions = "Missing identifier, date, reason group or lines, note above 500 characters, or a line without shipment line or quantity.",
        Distinctions = "Quantity limits and the 30-day period use the BuyerShipment business errors.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReturnInvalidValue = "BuyerShipment.Return.InvalidValue";
}
