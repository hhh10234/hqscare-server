namespace HQSCare.Domain.Common;

public enum ErrorType
{
    None,
    Validation,
    NotFound,
    Conflict,
    Forbidden,
    Failure,
    Unauthorized,
    // A required downstream channel (e.g. SMTP) was unavailable; maps to 503 (DELTA-UC007-009 §5).
    Unavailable
}
