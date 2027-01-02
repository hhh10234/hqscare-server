using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Dashboards.Validation;

public static class DashboardValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard ID must not be empty when provided.",
        Conditions = "orchardId is provided as an empty GUID.",
        Distinctions = "Applied to orchard operational dashboard and indicator queries; omission is supported only for unambiguous legacy selection.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdInvalid = "Dashboard.OrchardId.Invalid";

    [ValidationCodeMetadata(
        Description = "Dashboard indicator name is invalid or unsupported.",
        Conditions = "Indicator path parameter does not match any allowed indicator.",
        Distinctions = "Applied to dashboard indicator queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IndicatorInvalid = "Dashboard.Indicator.Invalid";

    [ValidationCodeMetadata(
        Description = "Record type is invalid or unsupported.",
        Conditions = "RecordType path parameter does not match any allowed whitelist type.",
        Distinctions = "Applied to record detail query.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RecordTypeInvalid = "Dashboard.RecordType.Invalid";

    [ValidationCodeMetadata(
        Description = "Record identifier cannot be empty.",
        Conditions = "RecordId route parameter is empty Guid.",
        Distinctions = "Applied to record detail query.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RecordIdRequired = "Dashboard.RecordId.Required";
}
