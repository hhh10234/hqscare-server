using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class OperationErrors
{
    [ErrorMetadata(Description = "The decision cannot be applied.",
        Conditions = "The revision, evidence, assignment, status or quantity is inconsistent.",
        Distinctions = "Refresh the workspace and check the referenced record.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error Conflict = Error.Conflict("SeasonOperation.Conflict", "The decision cannot be applied.");

    [ErrorMetadata(Description = "The record is unavailable.",
        Conditions = "The season or record is outside the current assignment.",
        Distinctions = "No other orchard is disclosed.",
        DefaultHttpStatus = 404, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error Missing = Error.NotFound("SeasonOperation.Missing", "The record is unavailable.");
}
