using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class MemberOrchardErrors
{
    [ErrorMetadata(
        Description = "The selected orchard owner account is inactive.",
        Conditions = "Registering an orchard for an inactive owner account.",
        Distinctions = "The target must be activated before a new orchard can be assigned.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OwnerInactive =
        Error.Conflict("MemberOrchard.OwnerInactive", "The selected orchard owner account is inactive.");

    [ErrorMetadata(
        Description = "The selected owner already has an orchard.",
        Conditions = "Registering an orchard for an owner already linked to an active or inactive orchard.",
        Distinctions = "Rejects assigning a second orchard to an existing owner.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OwnerAlreadyAssigned =
        Error.Conflict("MemberOrchard.OwnerAlreadyAssigned", "The selected owner already has an orchard.");

    [ErrorMetadata(
        Description = "Select an orchard before continuing.",
        Conditions = "An implicit orchard request is made by an owner with multiple orchards.",
        Distinctions = "The orchard ID selects a resource; the authenticated caller remains the actor.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SelectionRequired =
        Error.Validation("MemberOrchard.SelectionRequired", "Select an orchard before continuing.");

    public const string CodeAlreadyExistsCode = "MemberOrchard.CodeAlreadyExists";

    [ErrorMetadata(CodeAlreadyExistsCode,
        Description = "The orchard code already exists.",
        Conditions = "Registering a member orchard with a normalized code that is already in use.",
        Distinctions = "Distinct from invalid input and owner assignment conflicts.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error CodeAlreadyExists(string code, string existingName) =>
        Error.Conflict(CodeAlreadyExistsCode,
            $"Orchard code '{code}' is already used by orchard '{existingName}'. Please enter a different code.");

    [ErrorMetadata(
        Description = "The member orchard name already exists.",
        Conditions = "A create or rename conflicts with the normalized name of another member orchard under the enforced name key.",
        Distinctions = "Name uniqueness is cooperative-wide, regardless of owner or status, and is separate from legacy code uniqueness.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NameAlreadyExists =
        Error.Conflict("MemberOrchard.NameAlreadyExists", "A member orchard with this name already exists.");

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
        Description = "The orchard boundary shares interior area with another orchard.",
        Conditions = "Saving or relocating a boundary that intersects another orchard boundary beyond touching, including inactive orchards.",
        Distinctions = "Containment and equality are conflicts; shared edges and vertices are allowed. No conflicting orchard details are disclosed.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BoundaryOverlapsAnotherOrchard =
        Error.Conflict("MemberOrchard.BoundaryOverlapsAnotherOrchard", "The orchard boundary overlaps another orchard. Adjust the boundary and try again.");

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
        Description = "Reason is required for orchard deactivation.",
        Conditions = "Deactivating an orchard requires a non-empty explanation; activation does not.",
        Distinctions = "Enforces audit and operational explanation requirements per UC-012.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReasonRequired =
        Error.Validation("MemberOrchard.ReasonRequired", "A reason is required when deactivating an orchard.");

    [ErrorMetadata(
        Description = "Invalid owner identifier.",
        Conditions = "The supplied owner ID is Guid.Empty.",
        Distinctions = "Identifier validation failure.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidOwnerId =
        Error.Validation("MemberOrchard.InvalidOwnerId", "Owner identifier cannot be empty.");

    [ErrorMetadata(
        Description = "The corrected orchard boundary does not cover all existing zones.",
        Conditions = "Attempting to update an orchard boundary such that one or more existing zones are not completely covered by the new boundary.",
        Distinctions = "Enforces spatial containment hierarchy per UC-033.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ZonesOutsideCorrectedBoundary =
        Error.Validation("MemberOrchard.ZonesOutsideCorrectedBoundary", "The corrected orchard boundary must cover all existing zones.");

    [ErrorMetadata(
        Description = "Orchard must be active to configure boundary.",
        Conditions = "Attempting to configure boundary on an inactive orchard.",
        Distinctions = "Enforces active orchard requirement per UC-033.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BoundaryRequiresActiveOrchard =
        Error.Conflict("MemberOrchard.BoundaryRequiresActiveOrchard", "Orchard must be active to configure boundary.");

    [ErrorMetadata(
        Description = "The member orchard is inactive.",
        Conditions = "The orchard owning the target record has Status = Inactive.",
        Distinctions = "Inactive orchards are read-only for operational changes (decided 2026-10-29).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OrchardInactive =
        Error.Conflict("MemberOrchard.OrchardInactive", "The member orchard is inactive; its operational data cannot be changed.");

    [ErrorMetadata(
        Description = "No member orchard is assigned to the current owner.",
        Conditions = "The authenticated Orchard Owner is not the owner of any member orchard.",
        Distinctions = "Distinct from MemberOrchard.NotFound (a requested orchard ID does not exist); used where the orchard is derived from the caller.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotFoundForOwner =
        Error.NotFound("MemberOrchard.NotFoundForOwner", "No member orchard is assigned to the current owner.");

    [ErrorMetadata(
        Description = "An orchard boundary must be configured before relocating the orchard.",
        Conditions = "Attempting to relocate a member orchard that does not yet have a configured boundary polygon.",
        Distinctions = "Enforces boundary existence prerequisite for orchard relocation; distinct from Zone.OrchardBoundaryRequired which applies to zone configuration.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BoundaryRequiredForRelocation =
        Error.Conflict("MemberOrchard.BoundaryRequiredForRelocation", "The member orchard must have a configured boundary before it can be relocated.");
}
