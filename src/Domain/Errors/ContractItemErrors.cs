using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class ContractItemErrors
{
    public const string NotFoundCode = "ContractItem.NotFound";
    public const string QualityCriteriaRequiredCode = "ContractItem.QualityCriteriaRequired";

    [ErrorMetadata(NotFoundCode,
        Description = "The contract item was not found.",
        Conditions = "The specified contract item identifier does not exist.",
        Distinctions = "Distinct from output contract header errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Contract item with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Quality criteria is mandatory and cannot be empty.",
        Conditions = "Contract item quality criteria is null, empty, or whitespace.",
        Distinctions = "Enforces non-empty quality specifications per SPEC FE-02:156.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QualityCriteriaRequired =
        Error.Validation(QualityCriteriaRequiredCode, "Quality criteria is mandatory for contract items.");
}
