using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class CommonErrors
{
    [ErrorMetadata(
        Description = "The record was modified by another user.",
        Conditions = "Optimistic concurrency check failed on entity with RowVersion or concurrent token rotation.",
        Distinctions = "Distinct from Common.UniqueConstraintViolation (duplicate unique key vs concurrent state conflict).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ConcurrencyConflict =
        Error.Conflict("Common.ConcurrencyConflict", "The record was modified by another user.");

    [ErrorMetadata(
        Description = "A record with the same unique key already exists.",
        Conditions = "Database unique constraint violation (SQL Server error 2601 or 2627) on insert or update.",
        Distinctions = "Distinct from Common.ConcurrencyConflict (duplicate key vs row version conflict) and User.EmailAlreadyExists (specific email collision).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UniqueConstraintViolation =
        Error.Conflict("Common.UniqueConstraintViolation", "A record with the same unique key already exists.");
}
