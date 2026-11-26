using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class ContractAllocationErrors
{
    public const string SnapshotStaleCode = "ContractAllocation.SnapshotStale";
    [ErrorMetadata(Description = "The allocation preview snapshot is stale or invalid.", Conditions = "Protected snapshot differs from current relevant state or cannot be authenticated.",
        Distinctions = "Re-preview and confirm the current allocation state.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SnapshotStale = Error.Conflict(SnapshotStaleCode, "The allocation preview snapshot is stale or invalid.");
    public const string ConfirmationRequiredCode = "ContractAllocation.ConfirmationRequired";
    [ErrorMetadata(Description = "Allocation warnings require explicit confirmation.", Conditions = "Below-target or above-commitment warning is not confirmed.",
        Distinctions = "No allocation, audit or notification is saved without the required confirmation.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ConfirmationRequired = Error.Conflict(ConfirmationRequiredCode, "Allocation warnings require explicit confirmation.");
    public const string NotFoundCode = "ContractAllocation.NotFound";
    public const string NegativeAllocatedQuantityCode = "ContractAllocation.NegativeAllocatedQuantity";

    [ErrorMetadata(NotFoundCode,
        Description = "The contract allocation was not found.",
        Conditions = "The specified contract allocation identifier does not exist or does not belong to the orchard.",
        Distinctions = "Enforces fail-closed resource privacy boundary returning 404.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Contract allocation with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Allocated quantity cannot be negative.",
        Conditions = "Allocated quantity is strictly less than zero.",
        Distinctions = "Enforces non-negative allocation volume (allows zero for unallocated orchards).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NegativeAllocatedQuantity =
        Error.Validation(NegativeAllocatedQuantityCode, "Allocated quantity must be non-negative.");
}
