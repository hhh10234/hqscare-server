using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Allocations.Validation;

public static class AllocationValidationCodes
{
    [ValidationCodeMetadata(Description = "Allocation concurrency and confirmation inputs are invalid.", Conditions = "Snapshot/token or required confirmation values are missing, or reason exceeds 500 characters.",
        Distinctions = "Snapshot authentication and state comparison occur under the contract lock.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ApplyInvalidValue = "ContractAllocation.Apply.InvalidValue";
    [ValidationCodeMetadata(Description = "Allocation pairs are required.", Conditions = "Pairs are null or empty.", Distinctions = "Preview is an explicit patch.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PairsRequired = "ContractAllocation.Pairs.Required";
    [ValidationCodeMetadata(Description = "Allocation pair is invalid.", Conditions = "Duplicate pair, empty target or invalid decimal(18,4) quantity.", Distinctions = "Zero allocation is permitted.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PairsInvalidValue = "ContractAllocation.Pairs.InvalidValue";
}
