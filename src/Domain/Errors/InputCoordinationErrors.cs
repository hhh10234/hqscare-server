using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class InputCoordinationErrors
{
    [ErrorMetadata(Description = "The request contains invalid, duplicate, missing or incompatible campaign records.", Conditions = "The FE-01 operation violates its documented invariant.",
        Distinctions = "Distinct from authentication, resource ownership and concurrency conflicts.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidRequest = Error.Validation("InputCampaign.InvalidRequest", "The request contains invalid, duplicate, missing or incompatible campaign records.");

    [ErrorMetadata(Description = "The referenced product, unit or orchard is inactive.", Conditions = "The FE-01 operation violates its documented invariant.",
        Distinctions = "Distinct from authentication, resource ownership and concurrency conflicts.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InactiveReference = Error.Validation("InputCampaign.InactiveReference", "The referenced product, unit or orchard is inactive.");

    [ErrorMetadata(Description = "Requested demand exceeds the offered quantity.", Conditions = "The FE-01 operation violates its documented invariant.",
        Distinctions = "Distinct from authentication, resource ownership and concurrency conflicts.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RequestExceedsOfferedQuantity = Error.Validation("InputDemand.RequestExceedsOfferedQuantity", "Requested demand exceeds the offered quantity.");

    [ErrorMetadata(Description = "Allocation cannot be lower than the quantity already handed over.", Conditions = "The FE-01 operation violates its documented invariant.",
        Distinctions = "Distinct from authentication, resource ownership and concurrency conflicts.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AllocationBelowHandedOverQuantity = Error.Validation("InputDemand.AllocationBelowHandedOverQuantity", "Allocation cannot be lower than the quantity already handed over.");

    [ErrorMetadata(Description = "The handover has already been confirmed.", Conditions = "The FE-01 operation violates its documented invariant.",
        Distinctions = "Distinct from authentication, resource ownership and concurrency conflicts.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyConfirmed = Error.Conflict("InputHandover.AlreadyConfirmed", "The handover has already been confirmed.");

    [ErrorMetadata(Description = "The inventory item must be an active consumable material with the same stock unit.", Conditions = "The FE-01 operation violates its documented invariant.",
        Distinctions = "Distinct from authentication, resource ownership and concurrency conflicts.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error IncompatibleInventoryItem = Error.Validation("InputHandover.IncompatibleInventoryItem", "The inventory item must be an active consumable material with the same stock unit.");

    [ErrorMetadata(Description = "The receipt exceeds the supported stock, cost or amount range.", Conditions = "The FE-01 operation violates its documented invariant.",
        Distinctions = "Distinct from authentication, resource ownership and concurrency conflicts.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReceiptOutOfRange = Error.Validation("InputHandover.ReceiptOutOfRange", "The receipt exceeds the supported stock, cost or amount range.");

}
