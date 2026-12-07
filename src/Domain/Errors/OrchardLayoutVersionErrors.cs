using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class OrchardLayoutVersionErrors
{
    public const string NotFoundCode = "OrchardLayoutVersion.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The orchard layout version was not found.",
        Conditions = "The requested orchard layout version ID does not exist or does not belong to the specified orchard.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Orchard layout version with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "System-captured orchard layout versions cannot be deleted.",
        Conditions = "Attempting to delete an orchard layout version whose source type is system-generated (such as a pre-relocate snapshot).",
        Distinctions = "Only user-created manual layout versions can be deleted.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotDeleteSystemVersion =
        Error.Conflict("OrchardLayoutVersion.CannotDeleteSystemVersion", "System-captured orchard layout versions cannot be deleted.");

    [ErrorMetadata(
        Description = "Maximum number of manual orchard layout versions exceeded.",
        Conditions = "Attempting to create a new manual orchard layout version when the orchard has already reached the maximum manual version limit.",
        Distinctions = "Applies only to manual layout version creation; system-captured snapshots follow separate retention rules.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error MaxManualVersionsExceeded =
        Error.Conflict("OrchardLayoutVersion.MaxManualVersionsExceeded", "The orchard has reached the maximum allowed number of manual layout versions.");

    public const string SourceZoneNotFoundInVersionCode = "OrchardLayoutVersion.SourceZoneNotFoundInVersion";

    [ErrorMetadata(SourceZoneNotFoundInVersionCode,
        Description = "The source zone was not found in the selected orchard layout version.",
        Conditions = "Attempting to copy a zone layout from an orchard layout version that does not contain a snapshot for the specified source zone ID.",
        Distinctions = "Distinct from Zone.NotFound (target zone does not exist in live orchard) and OrchardLayoutVersion.NotFound.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error SourceZoneNotFoundInVersion(Guid sourceZoneId) =>
        Error.NotFound(SourceZoneNotFoundInVersionCode, $"Source zone '{sourceZoneId}' was not found in the selected orchard layout version.");
}
