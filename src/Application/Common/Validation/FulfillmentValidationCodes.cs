using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class FulfillmentValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Output contract identifier is required.",
        Conditions = "The route contract identifier is empty.",
        Distinctions = "Validates the contract target, not the authenticated actor.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ContractIdRequired = "OutputContract.Id.Required";

    [ValidationCodeMetadata(
        Description = "Contract item identifier cannot be empty.",
        Conditions = "An optional item filter is supplied as an empty identifier.",
        Distinctions = "Omitting the item filter returns all contract items.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ItemIdRequired = "ContractItem.Id.Required";
}
