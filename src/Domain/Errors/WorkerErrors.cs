using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class WorkerErrors
{
    public const string NotFoundCode = "Worker.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The worker was not found.",
        Conditions = "The requested worker ID does not exist in the database.",
        Distinctions = "Distinct from validation and conflict errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Worker with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "A worker with the same phone number already exists in this orchard.",
        Conditions = "Attempting to create or update a worker with a PhoneNumber that already exists within the same MemberOrchardId.",
        Distinctions = "Enforces Quyết định 7 and UQ_Worker_Orchard_Phone uniqueness rule.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DuplicatePhoneInOrchard =
        Error.Conflict("Worker.DuplicatePhoneInOrchard", "A worker with this phone number already exists in the orchard.");

    [ErrorMetadata(
        Description = "Worker phone number or name is invalid.",
        Conditions = "Attempting to create or update a worker with an empty or overly long Name (max 100) or PhoneNumber (max 20).",
        Distinctions = "Enforces Workers.Name and Workers.PhoneNumber column constraints per UC-059.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidPhone =
        Error.Validation("Worker.InvalidPhone", "Worker name and phone number are required and must not exceed maximum length.");
}
