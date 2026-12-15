using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplementaryRequests.Validation;

public static class SupplementaryRequestValidationCodes
{
    [ValidationCodeMetadata(Description = "Supplementary request field is required.", Conditions = "A target, recipients, date or response information is missing.", Distinctions = "Response information is separate from optional notes.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FieldRequired = "SupplementaryRequest.Field.Required";
    [ValidationCodeMetadata(Description = "Supplementary request input is invalid.", Conditions = "Duplicate recipient, quantity scale/range, past deadline or text length exceeds bounds.", Distinctions = "Positive decimal(18,4); response information500 and notes500.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FieldInvalidValue = "SupplementaryRequest.Field.InvalidValue";
}
