using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyCapacity.Validation;

public static class SupplyCapacityValidationCodes
{
    [ValidationCodeMetadata(Description = "The supply capacity filter is invalid.", Conditions = "The fruit type is missing, an identifier is empty, or the delivery day is in the past.",
        Distinctions = "An unknown fruit type simply returns no capacity.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FilterInvalidValue = "SupplyCapacity.Filter.InvalidValue";
}
