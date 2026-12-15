using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class CareScheduleErrors
{
    [ErrorMetadata(
        Description = "Consistent read snapshot isolation is unavailable.",
        Conditions = "Database snapshot isolation is disabled or cannot be initiated for the Care Schedule read transaction.",
        Distinctions = "Fail-closed HTTP 503 Business Error; does not fall back to weaker isolation levels.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ConsistentReadUnavailable =
        Error.Failure("CareSchedule.ConsistentReadUnavailable", "Consistent read snapshot isolation is unavailable.");
}
