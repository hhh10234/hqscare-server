using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareSchedule.Validation;

public static class CareScheduleValidationCodes
{
    [ValidationCodeMetadata(
        Description = "From date cannot be later than to date.",
        Conditions = "Query parameter fromDate is strictly greater than toDate in care schedule timeline query.",
        Distinctions = "Field-level date range coherence validation error emitted on field dateRange prior to database access.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DateRangeInvalid = "CareSchedule.DateRange.Invalid";

    [ValidationCodeMetadata(
        Description = "Care type filter is invalid.",
        Conditions = "Query parameter careType is present and is not Recurring or OneTime (case-insensitive, trimmed).",
        Distinctions = "Rejects blank, numeric, or unrecognized careType recurrence filter values.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CareTypeInvalid = "CareSchedule.CareType.Invalid";

    [ValidationCodeMetadata(
        Description = "Status filter is invalid.",
        Conditions = "Query parameter status is present and contains empty tokens or values outside Scheduled, InProgress, Completed, Verified, Cancelled, Planned.",
        Distinctions = "Comma-separated status list validation error preventing silent filter bypass.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusInvalid = "CareSchedule.Status.Invalid";

    [ValidationCodeMetadata(
        Description = "Operational state filter is invalid.",
        Conditions = "Query parameter operationalState is present and contains empty tokens or values outside WaitingVerification, Overdue, Due, Normal.",
        Distinctions = "Comma-separated operationalState list validation error preventing silent filter bypass.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OperationalStateInvalid = "CareSchedule.OperationalState.Invalid";
}
