using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class ContractAllocationErrors
{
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
