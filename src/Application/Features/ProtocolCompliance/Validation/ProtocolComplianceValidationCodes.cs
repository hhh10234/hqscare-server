using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.ProtocolCompliance.Validation;

public static class ProtocolComplianceValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Adjustment identifier is required.",
        Conditions = "The route adjustment identifier is an empty GUID.",
        Distinctions = "Field-level validation for read-only protocol deviation detail.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AdjustmentIdRequired = "CarePlanAdjustment.AdjustmentId.Required";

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

    [ValidationCodeMetadata(
        Description = "Protocol version identifier must not be empty.",
        Conditions = "The optional protocol version identifier is an empty GUID.",
        Distinctions = "Selects a lifecycle version rather than a non-unique version number.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VarietyLifecycleIdInvalidValue = "ProtocolCompliance.VarietyLifecycleId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Variety identifier must not be empty.",
        Conditions = "The optional variety identifier is an empty GUID.",
        Distinctions = "Applies consistently to report and orchard detail filters.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VarietyIdInvalidValue = "ProtocolCompliance.VarietyId.InvalidValue";
}
