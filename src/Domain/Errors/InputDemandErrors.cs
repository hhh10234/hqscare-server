using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class InputDemandErrors
{
    public const string NotFoundCode = "InputDemand.NotFound";
    public const string QuantityMustBePositiveCode = "InputDemand.QuantityMustBePositive";
    public const string NegativeAllocatedQuantityCode = "InputDemand.NegativeAllocatedQuantity";
    public const string DemandAlreadySubmittedCode = "InputDemand.DemandAlreadySubmitted";

    [ErrorMetadata(NotFoundCode,
        Description = "The input demand record was not found.",
        Conditions = "The specified input demand identifier does not exist or does not belong to the orchard.",
        Distinctions = "Enforces fail-closed resource privacy boundary returning 404.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Input demand with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Requested demand quantity must be greater than zero.",
        Conditions = "Submitted requested quantity is less than or equal to zero.",
        Distinctions = "Enforces strictly positive requested quantity per SPEC FE-01:127.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QuantityMustBePositive =
        Error.Validation(QuantityMustBePositiveCode, "Requested demand quantity must be greater than zero.");

    [ErrorMetadata(
        Description = "Allocated quantity cannot be negative.",
        Conditions = "Allocated quantity is strictly less than zero.",
        Distinctions = "Enforces non-negative allocated quantity per SPEC FE-01:130 (allows zero for non-allocated orchards).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NegativeAllocatedQuantity =
        Error.Validation(NegativeAllocatedQuantityCode, "Allocated quantity must be non-negative.");

    [ErrorMetadata(
        Description = "A demand for this campaign item has already been submitted by the orchard.",
        Conditions = "Orchard attempts to register multiple demands for the same campaign item.",
        Distinctions = "Enforces unique demand per orchard per campaign item constraint.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DemandAlreadySubmitted =
        Error.Validation(DemandAlreadySubmittedCode, "A demand for this campaign item has already been submitted by the orchard.");
}
