namespace HQSCare.Application.Common.Validation;

public static class CareTaskValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route orchard identifier is an empty GUID.",
        Distinctions = "The route orchard identifier is an empty GUID.")]
    public const string OrchardIdRequired = "CareTask.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Care task identifier is required.",
        Conditions = "The route care task identifier is an empty GUID.",
        Distinctions = "Target record identifier, not the actor.")]
    public const string IdRequired = "CareTask.Id.Required";

    [ValidationCodeMetadata(
        Description = "Total labor cost is required.",
        Conditions = "totalLaborCost is missing or null.",
        Distinctions = "Total labor cost is mandatory; zero is permitted.")]
    public const string TotalLaborCostRequired = "CareTask.TotalLaborCost.Required";

    [ValidationCodeMetadata(
        Description = "Total labor cost is out of range.",
        Conditions = "totalLaborCost is negative, above 9999999999999999.99, or has more than two decimal places.",
        Distinctions = "Zero is valid; the value is never rounded.")]
    public const string TotalLaborCostOutOfRange = "CareTask.TotalLaborCost.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Labor cost note exceeds maximum length.",
        Conditions = "laborCostNote exceeds 500 characters after trimming.",
        Distinctions = "Labor cost note is optional; whitespace is permitted.")]
    public const string LaborCostNoteTooLong = "CareTask.LaborCostNote.TooLong";

    [ValidationCodeMetadata(
        Description = "Correction reason exceeds maximum length.",
        Conditions = "correctionReason exceeds 500 characters after trimming.",
        Distinctions = "A missing reason on a correction is the business error CareTask.LaborCostCorrectionReasonRequired, not this code.")]
    public const string CorrectionReasonTooLong = "CareTask.CorrectionReason.TooLong";

    [ValidationCodeMetadata(
        Description = "Row version is required.",
        Conditions = "rowVersion is missing or empty.",
        Distinctions = "Stale versions return a concurrency conflict instead.")]
    public const string RowVersionRequired = "CareTask.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version has an invalid format.",
        Conditions = "rowVersion is not exactly eight bytes.",
        Distinctions = "The row version must contain exactly eight bytes.")]
    public const string RowVersionInvalidFormat = "CareTask.RowVersion.InvalidFormat";
}
