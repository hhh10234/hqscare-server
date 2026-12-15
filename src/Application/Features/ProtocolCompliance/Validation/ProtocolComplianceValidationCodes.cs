using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.ProtocolCompliance.Validation;

public static class ProtocolComplianceValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route orchard identifier is empty GUID.",
        Distinctions = "Field-level validation error for orchard compliance detail lookup.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "ProtocolCompliance.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Season status filter is invalid.",
        Conditions = "Supplied season status filter is outside Active and Closed.",
        Distinctions = "Query parameter enum validation for protocol compliance reports.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonStatusInvalidValue = "ProtocolCompliance.SeasonStatus.InvalidValue";

    [ValidationCodeMetadata(
        Description = "The report period ends before it starts.",
        Conditions = "The supplied end date precedes the supplied start date.",
        Distinctions = "Field-level date range validation for protocol compliance reports.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PeriodEndBeforeStart = "ProtocolCompliance.PeriodEnd.BeforeStart";
}
