using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class StorageErrors
{
    [ErrorMetadata(
        Description = "The storage service is temporarily unavailable.",
        Conditions = "Physical blob storage encountered an I/O fault or infrastructure outage.",
        Distinctions = "Maps to HTTP 503 Service Unavailable via ResultExtensions; distinct from missing blob which maps to 404.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BlobUnavailable = Error.Failure(
        "Storage.BlobUnavailable",
        "The storage service is temporarily unavailable. Please retry later.");

    [ErrorMetadata(
        Description = "The image decoder service is busy.",
        Conditions = "DecoderWorkerPool has saturated 5 active slots and 10 queued waiters, or queue wait deadline expired.",
        Distinctions = "Maps to HTTP 503 Service Unavailable via ResultExtensions per SPEC §3.3 ERR-25 and NFR-01.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DecoderBusy = Error.Failure(
        "Storage.DecoderBusy",
        "The image decoder service is busy. Please retry later.");

    [ErrorMetadata(
        Description = "Too many concurrent photo upload requests are active on ingress.",
        Conditions = "IIngressUploadConcurrencyGate saturated active streaming upload permits or enqueue deadline expired.",
        Distinctions = "Maps to HTTP 503 Service Unavailable via ResultExtensions with Retry-After: 5 before heavy buffering.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error IngressBusy = Error.Failure(
        "Storage.IngressBusy",
        "Too many photo uploads are currently in progress. Please retry later.");

    [ErrorMetadata(
        Description = "Storage capacity is unknown or exceeded.",
        Conditions = "Physical telemetry is missing, stale (> 2h), or at/above threshold (HTTP 503 ERR-24), or logical ceiling is exceeded via StorageLogicalCapacityExceededError (HTTP 507 ERR-23).",
        Distinctions = "Canonical external error code shared between fail-closed telemetry gate (503) and logical volume ceiling rejection (507).",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CapacityUnknownOrExceeded = Error.Failure(
        "Storage.CapacityUnknownOrExceeded",
        "Storage capacity telemetry is unavailable or storage volume capacity has been exceeded.");

    [ErrorMetadata(
        Description = "The daily storage ingestion ceiling has been exceeded.",
        Conditions = "Admitting a 10 MiB worst-case photo upload reservation would exceed the 2 GiB UTC daily ingestion ceiling.",
        Distinctions = "Maps to HTTP 429 Too Many Requests per SPEC §3.3 ERR-22; resets at next UTC midnight and never refunds on cancel or cleanup.",
        DefaultHttpStatus = 429,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DailyIngestionCeilingExceeded = Error.Failure(
        "Storage.DailyIngestionCeilingExceeded",
        "The daily photo upload ingestion limit has been reached. Please retry after UTC midnight.");

    [ErrorMetadata(
        Description = "A distributed storage accounting lock timed out.",
        Conditions = "SQL Server sp_getapplock returned -1 within the 5000ms timeout window.",
        Distinctions = "Maps to HTTP 503 Service Unavailable per SPEC §3.3 ERR-27.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LockTimeout = Error.Failure(
        "Storage.LockTimeout",
        "The storage coordination service is busy. Please retry later.");

    [ErrorMetadata(
        Description = "A distributed storage accounting lock request was cancelled.",
        Conditions = "SQL Server sp_getapplock returned -2 because the lock wait was cancelled.",
        Distinctions = "Maps to HTTP 503 Service Unavailable per SPEC §3.3 ERR-27.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LockCancelled = Error.Failure(
        "Storage.LockCancelled",
        "The storage coordination request was cancelled. Please retry later.");

    [ErrorMetadata(
        Description = "Acquiring a distributed storage accounting lock failed unexpectedly.",
        Conditions = "SQL Server sp_getapplock returned an unexpected negative error code other than -1, -2, or -3.",
        Distinctions = "Maps to HTTP 500 Internal Server Error per SPEC §3.3 ERR-28.",
        DefaultHttpStatus = 500,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LockFailed = Error.Failure(
        "Storage.LockFailed",
        "An internal storage coordination error occurred.");

    [ErrorMetadata(
        Description = "The metadata database is temporarily unavailable while resolving upload lease status.",
        Conditions = "SQL Server could not be reached when resolving an ambiguous upload lease acquire attempt.",
        Distinctions = "Maps to HTTP 503 Service Unavailable per SPEC §3.3 ERR-29 without generating a new attempt identity or compensating quota.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DatabaseUnavailable = Error.Failure(
        "Storage.DatabaseUnavailable",
        "The storage metadata service is temporarily unavailable. Please retry later.");

    [ErrorMetadata(
        Description = "The database commit outcome for a finalized photo upload is ambiguous because the database became unreachable.",
        Conditions = "Finalizing a photo upload failed with unknown commit outcome and the metadata database is unavailable on resolution.",
        Distinctions = "Maps to HTTP 503 Service Unavailable per SPEC §3.3 ERR-30 without deleting physical blobs or refunding quota.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CommitAmbiguous = Error.Failure(
        "Storage.CommitAmbiguous",
        "The upload finalization outcome could not be confirmed because metadata storage is unavailable. Please retry safely.");
}
