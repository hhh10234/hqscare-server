using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Operations.Validation;

public static class OperationValidationCodes
{
    [ValidationCodeMetadata(Description = "Invalid season operation.",
        Conditions = "An identifier, action or supporting field is invalid.",
        Distinctions = "Domain conflicts are evaluated against current records.",
        DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string Invalid = "SeasonOperation.Input.Invalid";
}
