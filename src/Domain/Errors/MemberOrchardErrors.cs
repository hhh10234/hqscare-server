using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class MemberOrchardErrors
{
    public const string CodeAlreadyExistsCode = "MemberOrchard.CodeAlreadyExists";
    public const string NameAlreadyExistsCode = "MemberOrchard.NameAlreadyExists";

    [ErrorMetadata(CodeAlreadyExistsCode,
        Description = "The orchard code already exists.",
        Conditions = "Registering a member orchard with a normalized code that is already in use.",
        Distinctions = "Distinct from invalid input and owner assignment conflicts.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error CodeAlreadyExists(string code, string existingName) =>
        Error.Conflict(CodeAlreadyExistsCode,
            $"Orchard code '{code}' is already used by orchard '{existingName}'. Please enter a different code.");

    [ErrorMetadata(NameAlreadyExistsCode,
        Description = "The orchard name already exists.",
        Conditions = "Registering or renaming an orchard to a name already used by another orchard, including inactive orchards.",
        Distinctions = "Name comparison follows the current database collation; excludes the orchard being updated.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NameAlreadyExists(string name, string existingCode) =>
        Error.Conflict(NameAlreadyExistsCode,
            $"Orchard name '{name}' is already used by orchard with code '{existingCode}'. Please enter a different name.");

    public const string NotFoundCode = "MemberOrchard.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The member orchard was not found.",
        Conditions = "The requested orchard ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Member orchard with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "The orchard already has an assigned owner.",
        Conditions = "Attempting to assign an owner to an orchard that already has an owner assigned.",
        Distinctions = "Enforces business rule GBR-12 that orchards cannot change owners once assigned.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyHasOwner =
        Error.Conflict("MemberOrchard.AlreadyHasOwner", "The orchard already has an assigned owner.");

    [ErrorMetadata(
        Description = "Invalid boundary geometry.",
        Conditions = "The supplied polygon geometry is invalid or empty.",
        Distinctions = "Enforces topological validity per UC-033.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidBoundaryGeometry =
        Error.Validation("MemberOrchard.InvalidBoundaryGeometry", "The boundary geometry is invalid or empty.");

    [ErrorMetadata(
        Description = "Invalid boundary spatial reference identifier (SRID).",
        Conditions = "The supplied polygon geometry does not use SRID 4326.",
        Distinctions = "Distinct from invalid geometry shape; enforces coordinate system requirement.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidBoundarySrid =
        Error.Validation("MemberOrchard.InvalidBoundarySrid", "The boundary geometry must use SRID 4326.");

    [ErrorMetadata(
        Description = "The orchard is already inactive.",
        Conditions = "Attempting to deactivate an orchard that is already in Inactive status.",
        Distinctions = "State transition conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyInactive =
        Error.Conflict("MemberOrchard.AlreadyInactive", "The orchard is already inactive.");

    [ErrorMetadata(
        Description = "The orchard is already active.",
        Conditions = "Attempting to activate an orchard that is already in Active status.",
        Distinctions = "State transition conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyActive =
        Error.Conflict("MemberOrchard.AlreadyActive", "The orchard is already active.");

    [ErrorMetadata(
        Description = "Reason is required for status change.",
        Conditions = "Deactivating or activating an orchard requires a non-empty explanation.",
        Distinctions = "Enforces audit and operational explanation requirements per UC-012.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReasonRequired =
        Error.Validation("MemberOrchard.ReasonRequired", "A reason is required when changing orchard status.");

    [ErrorMetadata(
        Description = "Invalid owner identifier.",
        Conditions = "The supplied owner ID is Guid.Empty.",
        Distinctions = "Identifier validation failure.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidOwnerId =
        Error.Validation("MemberOrchard.InvalidOwnerId", "Owner identifier cannot be empty.");
}
