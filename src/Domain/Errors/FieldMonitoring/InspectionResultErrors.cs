using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class InspectionResultErrors
{
    [ErrorMetadata(
        Description = "Inspection fields are locked by a linked finding.",
        Conditions = "Trying to change inspection data other than notes after a finding was created.",
        Distinctions = "A notes correction preserves the existing inspection and finding links.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LinkedFieldsLocked =
        Error.Conflict("Inspection.LinkedFieldsLocked", "Only notes may change once a finding refers to the inspection.");

    public const string NotFoundCode = "Inspection.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The inspection result was not found.",
        Conditions = "The requested inspection result ID does not exist in the database.",
        Distinctions = "Distinct from validation errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Inspection result with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Inspection scope is invalid or inconsistent with target identifiers.",
        Conditions = "Scope does not match the provided TargetZoneId, TargetRowId, or TargetPlantId, or more than one target is set.",
        Distinctions = "Enforces CHK_InspectionResult_SingleTarget and GBR-67 target scope rules.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidScope =
        Error.Validation("Inspection.InvalidScope", "Inspection scope must match exactly one corresponding target identifier (Zone, Row, or Plant).");

    [ErrorMetadata(
        Description = "Inspection date cannot be in the future.",
        Conditions = "Attempting to record an InspectionResult with an InspectionDate later than today in Vietnam timezone.",
        Distinctions = "Enforces R3 and F09:14-15 inspection date rule via TimeProvider.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error FutureDateNotAllowed =
        Error.Validation("Inspection.FutureDateNotAllowed", "Inspection date cannot be in the future according to Vietnam business date.");

    [ErrorMetadata(
        Description = "Inspection target belongs to a different orchard.",
        Conditions = "Target Zone, Row, or Plant does not belong to the inspection result's MemberOrchardId.",
        Distinctions = "Enforces GBR-04 cross-orchard target isolation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CrossOrchardTarget =
        Error.Validation("Inspection.CrossOrchardTarget", "Inspection target must belong to the same member orchard.");
}
