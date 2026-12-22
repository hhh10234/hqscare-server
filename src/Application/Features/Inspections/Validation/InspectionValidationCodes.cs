using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Inspections.Validation;

public static class InspectionValidationCodes
{
    [ValidationCodeMetadata(
        Description = "A correction reason is required.",
        Conditions = "The trimmed reason is empty or exceeds 500 characters.",
        Distinctions = "Field-level validation for an inspection correction.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CorrectionReasonInvalid = "Inspection.Reason.Invalid";

    [ValidationCodeMetadata(
        Description = "The inspection version is invalid.",
        Conditions = "The token is missing or is not an eight-byte base64 value.",
        Distinctions = "Field-level validation for an inspection correction.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CorrectionRowVersionInvalid = "Inspection.RowVersion.Invalid";

    [ValidationCodeMetadata(
        Description = "Inspection date is required.",
        Conditions = "inspectionDate is null or omitted.",
        Distinctions = "Distinct from Inspection.FutureDateNotAllowed which is evaluated pre-DB as a business root error.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DateRequired = "Inspection.Date.Required";

    [ValidationCodeMetadata(
        Description = "Inspection scope is required.",
        Conditions = "scope is null, omitted, or whitespace-only.",
        Distinctions = "Field-level presence guard for inspection target scope.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ScopeRequired = "Inspection.Scope.Required";

    [ValidationCodeMetadata(
        Description = "Inspection scope is invalid.",
        Conditions = "scope is not an exact case-sensitive InspectionScope enum name (Zone, Row, or Plant).",
        Distinctions = "Field-level enum wire guard rejecting mismatched casing, whitespace, or numeric tokens.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ScopeInvalid = "Inspection.Scope.Invalid";

    [ValidationCodeMetadata(
        Description = "Inspection result is required.",
        Conditions = "result is null, omitted, or whitespace-only.",
        Distinctions = "Field-level presence guard for inspection outcome.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ResultRequired = "Inspection.Result.Required";

    [ValidationCodeMetadata(
        Description = "Inspection result is invalid.",
        Conditions = "result is not an exact case-sensitive InspectionOutcome enum name (NoAbnormality or AbnormalityFound).",
        Distinctions = "Field-level enum wire guard for inspection result.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ResultInvalid = "Inspection.Result.Invalid";

    [ValidationCodeMetadata(
        Description = "Inspection target does not match the selected scope.",
        Conditions = "Target identifier count is not 1 or does not match the selected scope.",
        Distinctions = "Enforces single-target exclusivity between Zone, Row, and Plant targets.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetScopeInvalidTarget = "Inspection.TargetScope.InvalidTarget";

    [ValidationCodeMetadata(
        Description = "Target zone identifier cannot be empty.",
        Conditions = "targetZoneId is Guid.Empty.",
        Distinctions = "Field-level empty GUID guard for targetZoneId.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetZoneIdInvalid = "Inspection.TargetZoneId.Invalid";

    [ValidationCodeMetadata(
        Description = "Target row identifier cannot be empty.",
        Conditions = "targetRowId is Guid.Empty.",
        Distinctions = "Field-level empty GUID guard for targetRowId.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetRowIdInvalid = "Inspection.TargetRowId.Invalid";

    [ValidationCodeMetadata(
        Description = "Target plant identifier cannot be empty.",
        Conditions = "targetPlantId is Guid.Empty.",
        Distinctions = "Field-level empty GUID guard for targetPlantId.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TargetPlantIdInvalid = "Inspection.TargetPlantId.Invalid";

    [ValidationCodeMetadata(
        Description = "Planned care action identifier cannot be empty.",
        Conditions = "plannedCareActionId is Guid.Empty.",
        Distinctions = "Field-level empty GUID guard for optional plannedCareActionId.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PlannedCareActionIdInvalid = "Inspection.PlannedCareActionId.Invalid";

    [ValidationCodeMetadata(
        Description = "Inspection notes cannot exceed 1000 characters.",
        Conditions = "notes exceeds 1000 characters after trimming.",
        Distinctions = "Field-level maximum length guard preventing silent truncation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NotesTooLong = "Inspection.Notes.TooLong";

    [ValidationCodeMetadata(
        Description = "From date cannot be later than to date.",
        Conditions = "fromDate is greater than toDate in inspection list filter criteria.",
        Distinctions = "Field-level date range guard on inspection queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DateRangeInvalid = "Inspection.DateRange.Invalid";
}
