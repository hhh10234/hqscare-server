using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class FindingErrors
{
    public const string NotFoundCode = "Finding.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The abnormal finding was not found.",
        Conditions = "The requested finding ID does not exist in the database.",
        Distinctions = "Distinct from validation and state conflict errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Abnormal finding with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Finding affected scope is invalid or inconsistent with target identifiers.",
        Conditions = "AffectedScope does not match the provided AffectedZoneId, AffectedRowId, or AffectedPlantId, or more than one target is set.",
        Distinctions = "Enforces CHK_Finding_SingleTarget and GBR-67 target exclusivity.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidScope =
        Error.Validation("Finding.InvalidScope", "Finding affected scope must match exactly one corresponding target identifier (Zone, Row, or Plant).");

    [ErrorMetadata(
        Description = "The finding is already resolved.",
        Conditions = "Attempting to modify, transition, or resolve a Finding whose Status is already Resolved.",
        Distinctions = "Enforces GBR-72 terminal Resolved state.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyResolved =
        Error.Conflict("Finding.AlreadyResolved", "The abnormal finding is already resolved and cannot be modified.");

    [ErrorMetadata(
        Description = "Finding description or observation content is required.",
        Conditions = "Attempting to create a Finding with an empty Description, or adding a FindingObservation with an empty Observation.",
        Distinctions = "Enforces UC-064 and UC-065 mandatory description and observation content.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ObservationRequired =
        Error.Validation("Finding.ObservationRequired", "Finding description and observation text are required.");

    [ErrorMetadata(
        Description = "Affected target or inspection result belongs to a different orchard.",
        Conditions = "Affected Zone, Row, Plant, or linked InspectionResult does not belong to the finding's MemberOrchardId.",
        Distinctions = "Enforces GBR-04 cross-orchard isolation for abnormal findings.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CrossOrchardTarget =
        Error.Validation("Finding.CrossOrchardTarget", "Affected target and linked inspection result must belong to the same member orchard.");
}
