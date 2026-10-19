using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class ValidationErrorCodes
{
    [ValidationCodeMetadata(
        Description = "One or more validation errors occurred.",
        Conditions = "Request validation failed either through FluentValidation pipeline or model binding errors.",
        Distinctions = "Root problem details error code indicating field-level validation errors are present in validationErrors list.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public const string ValidationFailed = "Common.ValidationFailed";

    [ValidationCodeMetadata(
        Description = "Validation failed on a rule with unspecified error code.",
        Conditions = "FluentValidation failure where error code was omitted or did not conform to the 3-segment convention.",
        Distinctions = "Fallback child validation code used by ValidationBehaviour.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string UnknownRule = "Common.Validation";
}
