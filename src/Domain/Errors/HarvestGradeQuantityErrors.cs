using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class HarvestGradeQuantityErrors
{
    public const string HarvestRecordIdRequiredCode = "HarvestGradeQuantity.HarvestRecordIdRequired";
    public const string HarvestGradeIdRequiredCode = "HarvestGradeQuantity.HarvestGradeIdRequired";

    [ErrorMetadata(
        Description = "Harvest record identifier is required for grade quantity line.",
        Conditions = "The harvest record ID is Guid.Empty.",
        Distinctions = "Enforces non-empty aggregate parent identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error HarvestRecordIdRequired =
        Error.Validation(HarvestRecordIdRequiredCode, "Harvest record identifier is required.");

    [ErrorMetadata(
        Description = "Harvest grade identifier is required for grade quantity line.",
        Conditions = "The harvest grade ID is Guid.Empty.",
        Distinctions = "Enforces non-empty harvest grade identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error HarvestGradeIdRequired =
        Error.Validation(HarvestGradeIdRequiredCode, "Harvest grade identifier is required.");
}
