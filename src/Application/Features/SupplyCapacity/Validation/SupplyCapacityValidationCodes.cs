using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyCapacity.Validation;

public static class SupplyCapacityValidationCodes
{
    [ValidationCodeMetadata(Description = "The supply capacity filter is invalid.", Conditions = "The fruit type or period is missing, an identifier is empty, the period ends before it starts or covers more than 24 months.",
        Distinctions = "An unknown fruit type simply returns zero capacity.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FilterInvalidValue = "SupplyCapacity.Filter.InvalidValue";
}
