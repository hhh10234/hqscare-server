using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class FindingErrors
{
    [ErrorMetadata(
        Description = "The finding was cancelled.",
        Conditions = "Attempting to change a finding that has been cancelled.",
        Distinctions = "Resolved findings use Finding.AlreadyResolved.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyCancelled =
        Error.Conflict("Finding.AlreadyCancelled", "The finding is cancelled and cannot be modified.");

    [ErrorMetadata(
        Description = "The finding has linked corrective work.",
        Conditions = "Attempting to cancel a finding with one or more corrective care tasks.",
        Distinctions = "Correction of descriptive information remains available on active findings.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CancelHasTasks =
        Error.Conflict("Finding.CancelHasTasks", "A finding with corrective care tasks cannot be cancelled.");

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

    public const string PhotoNotFoundCode = "Finding.PhotoNotFound";

    [ErrorMetadata(PhotoNotFoundCode,
        Description = "The abnormal finding photo was not found.",
        Conditions = "The requested photo attachment does not exist under the finding, belongs to another orchard, has an incompatible DocumentKind or ActorType, or is missing from storage.",
        Distinctions = "Distinct from Finding.NotFound when the parent finding exists and is accessible but the requested photo does not.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error PhotoNotFound(Guid id) =>
        Error.NotFound(PhotoNotFoundCode, $"Finding photo with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "The finding already has the maximum allowed number of photos.",
        Conditions = "Attempting to upload another photo when the finding already has 10 committed finding photos.",
        Distinctions = "Enforces the UC-064 limit of 10 FindingPhoto attachments per abnormal finding.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TooManyPhotos =
        Error.Validation("Finding.TooManyPhotos", "An abnormal finding cannot have more than 10 photos.");
}
