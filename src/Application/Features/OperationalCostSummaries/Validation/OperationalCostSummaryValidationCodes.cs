using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OperationalCostSummaries.Validation;

public static class OperationalCostSummaryValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route orchard identifier is missing, null, or an empty GUID.",
        Distinctions = "Field-level validation error for the route orchard identifier parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "OperationalCostSummary.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Cost summary scope is required.",
        Conditions = "The scope query parameter is missing.",
        Distinctions = "Field-level validation error for the cost summary scope query parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ScopeRequired = "OperationalCostSummary.Scope.Required";

    [ValidationCodeMetadata(
        Description = "Cost summary scope is not a supported value.",
        Conditions = "The scope is a number outside the CostSummaryScope enum.",
        Distinctions = "Field-level validation error for unsupported cost summary scope value.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ScopeInvalidValue = "OperationalCostSummary.Scope.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Target identifier is invalid.",
        Conditions = "The targetId query parameter is an empty GUID.",
        Distinctions = "Field-level validation error for the target identifier query parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetIdInvalidValue = "OperationalCostSummary.TargetId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Start date is required.",
        Conditions = "The fromDate query parameter is missing.",
        Distinctions = "Field-level validation error for the start date query parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FromDateRequired = "OperationalCostSummary.FromDate.Required";

    [ValidationCodeMetadata(
        Description = "End date is required.",
        Conditions = "The toDate query parameter is missing.",
        Distinctions = "Field-level validation error for the end date query parameter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ToDateRequired = "OperationalCostSummary.ToDate.Required";

    [ValidationCodeMetadata(
        Description = "Start date is out of range.",
        Conditions = "The start date is earlier than 2000-01-01 or later than 2100-12-31.",
        Distinctions = "Field-level validation error for start date outside supported calendar range.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FromDateOutOfRange = "OperationalCostSummary.FromDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "End date is out of range.",
        Conditions = "The end date is earlier than 2000-01-01 or later than 2100-12-31.",
        Distinctions = "Field-level validation error for end date outside supported calendar range.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ToDateOutOfRange = "OperationalCostSummary.ToDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "End date must not be before the start date.",
        Conditions = "Both dates are in range and the end date is earlier than the start date.",
        Distinctions = "Field-level validation error when end date is earlier than start date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ToDateBeforeFromDate = "OperationalCostSummary.ToDate.BeforeFromDate";
}
