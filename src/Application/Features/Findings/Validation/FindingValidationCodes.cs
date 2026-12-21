using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Findings.Validation;

public static class FindingValidationCodes
{
    [ValidationCodeMetadata(
        Description = "A reason is required to change a finding.",
        Conditions = "The trimmed reason is empty or exceeds 500 characters.",
        Distinctions = "Applies to a corrective edit or cancellation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ChangeReasonInvalid = "Finding.Reason.Invalid";

    [ValidationCodeMetadata(
        Description = "Recorded date is required.",
        Conditions = "recordedDate is null or omitted.",
        Distinctions = "Field-level presence guard for finding recorded date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RecordedDateRequired = "Finding.RecordedDate.Required";

    [ValidationCodeMetadata(
        Description = "Recorded date cannot be in the future.",
        Conditions = "recordedDate is later than today's business date in Vietnam timezone.",
        Distinctions = "Field-level chronological guard evaluated via TimeProvider.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RecordedDateFutureDateNotAllowed = "Finding.RecordedDate.FutureDateNotAllowed";

    [ValidationCodeMetadata(
        Description = "Affected scope is required.",
        Conditions = "affectedScope is null, omitted, or whitespace-only.",
        Distinctions = "Field-level presence guard for finding affected scope.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ScopeRequired = "Finding.Scope.Required";

    [ValidationCodeMetadata(
        Description = "Affected scope is invalid.",
        Conditions = "affectedScope is not an exact case-sensitive InspectionScope enum name (Zone, Row, or Plant).",
        Distinctions = "Field-level enum wire guard for affectedScope in finding commands and queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ScopeInvalid = "Finding.Scope.Invalid";

    [ValidationCodeMetadata(
        Description = "Affected target does not match the selected scope.",
        Conditions = "Target identifier count is not 1 or does not match the selected affectedScope.",
        Distinctions = "Enforces single-target exclusivity between Zone, Row, and Plant targets.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AffectedScopeInvalidTarget = "Finding.AffectedScope.InvalidTarget";

    [ValidationCodeMetadata(
        Description = "Affected zone identifier cannot be empty.",
        Conditions = "affectedZoneId is Guid.Empty.",
        Distinctions = "Field-level empty GUID guard for affectedZoneId.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AffectedZoneIdInvalid = "Finding.AffectedZoneId.Invalid";

    [ValidationCodeMetadata(
        Description = "Affected row identifier cannot be empty.",
        Conditions = "affectedRowId is Guid.Empty.",
        Distinctions = "Field-level empty GUID guard for affectedRowId.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AffectedRowIdInvalid = "Finding.AffectedRowId.Invalid";

    [ValidationCodeMetadata(
        Description = "Affected plant identifier cannot be empty.",
        Conditions = "affectedPlantId is Guid.Empty.",
        Distinctions = "Field-level empty GUID guard for affectedPlantId.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AffectedPlantIdInvalid = "Finding.AffectedPlantId.Invalid";

    [ValidationCodeMetadata(
        Description = "Inspection result identifier cannot be empty.",
        Conditions = "inspectionResultId is Guid.Empty.",
        Distinctions = "Field-level empty GUID guard for optional inspectionResultId.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string InspectionResultIdInvalid = "Finding.InspectionResultId.Invalid";

    [ValidationCodeMetadata(
        Description = "Finding description is required.",
        Conditions = "description is null, empty, or consists only of whitespace.",
        Distinctions = "Field-level requirement guard for finding description.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DescriptionRequired = "Finding.Description.Required";

    [ValidationCodeMetadata(
        Description = "Finding description cannot exceed 1000 characters.",
        Conditions = "description exceeds 1000 characters after trimming.",
        Distinctions = "Field-level maximum length guard preventing silent truncation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DescriptionTooLong = "Finding.Description.TooLong";

    [ValidationCodeMetadata(
        Description = "Finding notes cannot exceed 1000 characters.",
        Conditions = "notes exceeds 1000 characters after trimming.",
        Distinctions = "Field-level maximum length guard for optional finding notes.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NotesTooLong = "Finding.Notes.TooLong";

    [ValidationCodeMetadata(
        Description = "Observation date is required.",
        Conditions = "observationDate is null or omitted.",
        Distinctions = "Field-level presence guard for finding observation date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ObservationDateRequired = "Finding.ObservationDate.Required";

    [ValidationCodeMetadata(
        Description = "Observation date cannot be in the future.",
        Conditions = "observationDate is later than today's business date in Vietnam timezone.",
        Distinctions = "Field-level chronological guard evaluated via TimeProvider.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ObservationDateFutureDateNotAllowed = "Finding.ObservationDate.FutureDateNotAllowed";

    [ValidationCodeMetadata(
        Description = "Observation text is required.",
        Conditions = "observation is null, empty, or consists only of whitespace.",
        Distinctions = "Field-level requirement guard for observation text.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ObservationRequired = "Finding.Observation.Required";

    [ValidationCodeMetadata(
        Description = "Observation text cannot exceed 1000 characters.",
        Conditions = "observation or concludingObservation exceeds 1000 characters after trimming.",
        Distinctions = "Shared length guard for observation and concludingObservation fields.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ObservationTooLong = "Finding.Observation.TooLong";

    [ValidationCodeMetadata(
        Description = "Resolved date is required.",
        Conditions = "resolvedDate is null or omitted.",
        Distinctions = "Field-level presence guard for finding resolution date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ResolvedDateRequired = "Finding.ResolvedDate.Required";

    [ValidationCodeMetadata(
        Description = "Resolved date cannot be in the future.",
        Conditions = "resolvedDate is later than today's business date in Vietnam timezone.",
        Distinctions = "Field-level chronological guard evaluated via TimeProvider.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ResolvedDateFutureDateNotAllowed = "Finding.ResolvedDate.FutureDateNotAllowed";

    [ValidationCodeMetadata(
        Description = "Finding row version concurrency token is required.",
        Conditions = "rowVersion is missing, null, empty, or whitespace.",
        Distinctions = "Field-level presence guard for optimistic concurrency token on finding mutations.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "Finding.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Finding row version concurrency token has an invalid format.",
        Conditions = "rowVersion is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Field-level format guard for finding concurrency token.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalidFormat = "Finding.RowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Finding status filter is invalid.",
        Conditions = "status query list contains an unrecognized or blank FindingStatus enum token.",
        Distinctions = "Field-level enum wire guard for finding list status filter.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusInvalid = "Finding.Status.Invalid";

    [ValidationCodeMetadata(
        Description = "From date cannot be later than to date.",
        Conditions = "fromDate is greater than toDate in finding list filter criteria.",
        Distinctions = "Field-level date range guard on finding queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DateRangeInvalid = "Finding.DateRange.Invalid";

    [ValidationCodeMetadata(
        Description = "Status filter conflicts with isUnresolved=true.",
        Conditions = "isUnresolved is true while status filter explicitly includes Resolved.",
        Distinctions = "Query filter coherence guard preventing contradictory status filters.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusFilterConflicting = "Finding.StatusFilter.Conflicting";

    [ValidationCodeMetadata(
        Description = "Orchard identifier is required for finding photo operations.",
        Conditions = "OrchardId is empty Guid.",
        Distinctions = "Identifies empty orchard route parameter in Finding photo commands and queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "Finding.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Finding identifier is required for finding photo operations.",
        Conditions = "FindingId is empty Guid.",
        Distinctions = "Identifies empty finding route parameter in Finding photo commands and queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FindingIdRequired = "Finding.FindingId.Required";

    [ValidationCodeMetadata(
        Description = "Photo identifier is required.",
        Conditions = "PhotoId is empty Guid.",
        Distinctions = "Identifies empty photo route parameter when retrieving a finding photo.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhotoIdRequired = "Finding.PhotoId.Required";

    [ValidationCodeMetadata(
        Description = "A finding photo file is required.",
        Conditions = "Multipart photo stream source is missing or null.",
        Distinctions = "Identifies missing file field when uploading a finding photo.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhotoFileRequired = "Finding.PhotoFile.Required";
}
