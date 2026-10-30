using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class OutputContractErrors
{
    public const string NotFoundCode = "OutputContract.NotFound";
    public const string ExpiryDatePrecedesSigningCode = "OutputContract.ExpiryDatePrecedesSigning";
    public const string ContractAlreadyCompletedCode = "OutputContract.ContractAlreadyCompleted";
    public const string ContractCompletionConditionsNotMetCode = "OutputContract.ContractCompletionConditionsNotMet";

    [ErrorMetadata(NotFoundCode,
        Description = "The output contract was not found.",
        Conditions = "The specified output contract identifier does not exist.",
        Distinctions = "Distinct from contract item or delivery lot errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Output contract with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Contract expiry date cannot precede the signing date.",
        Conditions = "ExpiryDate is strictly earlier than SigningDate.",
        Distinctions = "Enforces chronological consistency on contract dates per SPEC FE-02:154.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ExpiryDatePrecedesSigning =
        Error.Validation(ExpiryDatePrecedesSigningCode, "Contract expiry date cannot be earlier than the signing date.");

    [ErrorMetadata(
        Description = "The output contract has already been completed.",
        Conditions = "Attempting to create delivery lots, modify items, or issue requests on a completed contract.",
        Distinctions = "Enforces contract terminal immutability per SPEC FE-02:164.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContractAlreadyCompleted =
        Error.Validation(ContractAlreadyCompletedCode, "The output contract has already been completed and is immutable.");

    [ErrorMetadata(
        Description = "Contract completion conditions have not been met.",
        Conditions = "Attempting to complete contract when accepted quantity is insufficient, lots remain pending QC, or final handover details are missing.",
        Distinctions = "Enforces completion prerequisite invariants per SPEC FE-02:167.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContractCompletionConditionsNotMet =
        Error.Validation(ContractCompletionConditionsNotMetCode, "Contract completion conditions not met: ensure sufficient QC accepted volume, zero pending lots, and final handover details.");
}
