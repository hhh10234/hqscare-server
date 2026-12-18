using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Validation;

public static class WorkerPortalValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Care task identifier is required.",
        Conditions = "Worker portal route parameter id is missing or empty GUID.",
        Distinctions = "Field-level validation error for worker portal task identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TaskIdRequired = "WorkerPortal.TaskId.Required";

    [ValidationCodeMetadata(
        Description = "Rejoin request identifier is required.",
        Conditions = "Route parameter requestId is missing or empty GUID.",
        Distinctions = "Field-level validation error for rejoin request identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RequestIdRequired = "WorkerPortal.RequestId.Required";

    [ValidationCodeMetadata(
        Description = "Photo attachment identifier is required.",
        Conditions = "Route parameter photoId is missing or empty GUID.",
        Distinctions = "Field-level validation error for worker portal photo identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhotoIdRequired = "WorkerPortal.PhotoId.Required";

    [ValidationCodeMetadata(
        Description = "History ordinal is invalid.",
        Conditions = "History ordinal is negative or exceeds 9,007,199,254,740,991.",
        Distinctions = "Field-level validation error for Int64 completion history ordinal.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string HistoryOrdinalInvalid = "WorkerPortal.HistoryOrdinal.Invalid";

    [ValidationCodeMetadata(
        Description = "Page number is out of range.",
        Conditions = "Page number is less than 1 or exceeds 9,007,199,254,740,991.",
        Distinctions = "Field-level validation error for worker portal Int64 pagination page number.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageNumberOutOfRange = "WorkerPortal.PageNumber.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Page size is out of range.",
        Conditions = "Page size is less than 1 or greater than 100.",
        Distinctions = "Field-level validation error for worker portal pagination page size.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageSizeOutOfRange = "WorkerPortal.PageSize.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Pagination offset window exceeds the allowed ceiling.",
        Conditions = "Calculated offset (pageNumber - 1) * pageSize exceeds 10,000 on Int32 paged endpoints.",
        Distinctions = "Enforces bounded offset ceiling on O4, W7, W9, and W10.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageWindowExceeded = "WorkerPortal.Page.WindowExceeded";

    [ValidationCodeMetadata(
        Description = "History row version token is required.",
        Conditions = "Query parameter historyRowVersion is missing on completion subresources or completion-history page > 1.",
        Distinctions = "Enforces consistent snapshot pinning via historyRowVersion.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string HistoryRowVersionRequired = "WorkerPortal.HistoryRowVersion.Required";

    [ValidationCodeMetadata(
        Description = "History row version token format is invalid.",
        Conditions = "Query parameter historyRowVersion is not a valid 8-byte Base64 rowversion.",
        Distinctions = "Distinct from Common.ConcurrencyConflict (valid format that mismatches stored version).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string HistoryRowVersionInvalidFormat = "WorkerPortal.HistoryRowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Completion text field parameter is invalid.",
        Conditions = "Query parameter field is missing or neither 'completionNotes' nor 'reworkReason'.",
        Distinctions = "Field-level validation error for completion text-chunks query.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CompletionTextFieldInvalid = "WorkerPortal.CompletionTextField.Invalid";

    [ValidationCodeMetadata(
        Description = "Rejoin request row version token is required.",
        Conditions = "RequestRowVersion is missing, null, or whitespace on owner approve/deny commands.",
        Distinctions = "Field-level validation error for WorkerRejoinRequest RowVersion.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RequestRowVersionRequired = "WorkerPortal.RequestRowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Rejoin request row version token format is invalid.",
        Conditions = "RequestRowVersion is not a valid 8-byte Base64 rowversion.",
        Distinctions = "Distinct from Common.ConcurrencyConflict (valid format that mismatches stored version).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RequestRowVersionInvalidFormat = "WorkerPortal.RequestRowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Care task row version token is required.",
        Conditions = "TaskRowVersion is missing, null, or whitespace on owner rejoin decision/reservation commands.",
        Distinctions = "Field-level validation error for CareTask RowVersion.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TaskRowVersionRequired = "WorkerPortal.TaskRowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Care task row version token format is invalid.",
        Conditions = "TaskRowVersion is not a valid 8-byte Base64 rowversion.",
        Distinctions = "Distinct from Common.ConcurrencyConflict (valid format that mismatches stored version).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TaskRowVersionInvalidFormat = "WorkerPortal.TaskRowVersion.InvalidFormat";

    [ValidationCodeMetadata(
        Description = "Selected worker identifier is required.",
        Conditions = "SelectedWorkerId is empty GUID when approving a worker rejoin request.",
        Distinctions = "Distinct from Worker.NotFound (non-empty GUID missing or belonging to another orchard).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SelectedWorkerIdRequired = "WorkerPortal.SelectedWorkerId.Required";

    [ValidationCodeMetadata(
        Description = "Admission receipt identifier is required.",
        Conditions = "AdmissionReceiptId is missing, null, or whitespace when reserving an owner admission seat.",
        Distinctions = "Distinct from WorkerPortal.AdmissionReceiptUnavailable (receipt not active or mismatched).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AdmissionReceiptIdRequired = "WorkerPortal.AdmissionReceiptId.Required";

    [ValidationCodeMetadata(
        Description = "Admission receipt identifier exceeds maximum length.",
        Conditions = "AdmissionReceiptId exceeds 128 characters.",
        Distinctions = "Enforces AdmissionReceiptId column length bound.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AdmissionReceiptIdTooLong = "WorkerPortal.AdmissionReceiptId.TooLong";

    [ValidationCodeMetadata(
        Description = "Worker name is required.",
        Conditions = "Trimmed worker name is empty or whitespace in join or rejoin request.",
        Distinctions = "Field-level validation error for worker name.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NameRequired = "WorkerPortal.Name.Required";

    [ValidationCodeMetadata(
        Description = "Worker name exceeds maximum length.",
        Conditions = "Trimmed worker name exceeds 100 characters.",
        Distinctions = "Enforces Workers.Name maximum length (100).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NameMaxLength = "WorkerPortal.Name.MaxLength";

    [ValidationCodeMetadata(
        Description = "Worker phone number is required.",
        Conditions = "Trimmed worker phone number is empty or whitespace in join or rejoin request.",
        Distinctions = "Field-level validation error for worker phone number.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhoneNumberRequired = "WorkerPortal.PhoneNumber.Required";

    [ValidationCodeMetadata(
        Description = "Worker phone number exceeds maximum length.",
        Conditions = "Trimmed worker phone number exceeds 20 characters.",
        Distinctions = "Enforces Workers.PhoneNumber maximum length (20).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhoneNumberMaxLength = "WorkerPortal.PhoneNumber.MaxLength";

    [ValidationCodeMetadata(
        Description = "Progress update note is required.",
        Conditions = "Trimmed progress note is empty or whitespace.",
        Distinctions = "Field-level validation error for progress update note.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NoteRequired = "WorkerPortal.Note.Required";

    [ValidationCodeMetadata(
        Description = "Progress update note exceeds maximum length.",
        Conditions = "Trimmed progress note exceeds 1000 characters.",
        Distinctions = "Enforces ProgressUpdate.MaxNoteLength (1000).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NoteMaxLength = "WorkerPortal.Note.MaxLength";

    [ValidationCodeMetadata(
        Description = "Progress issue flag is required.",
        Conditions = "IssueFlag field is missing, null, or whitespace in progress update request.",
        Distinctions = "Field-level validation error for required IssueFlag enum string.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IssueFlagRequired = "WorkerPortal.IssueFlag.Required";

    [ValidationCodeMetadata(
        Description = "Progress issue flag value is invalid.",
        Conditions = "IssueFlag string is not one of None, MaterialShortage, or ToolIssue (or was passed numerically).",
        Distinctions = "Enforces strict string enum validation per WIRE-02.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IssueFlagInvalid = "WorkerPortal.IssueFlag.Invalid";

    [ValidationCodeMetadata(
        Description = "Photo attachment identifier list contains an empty GUID.",
        Conditions = "One or more entries in PhotoAttachmentIds equals Guid.Empty.",
        Distinctions = "Distinct from CareTask.PhotoAttachmentIds.Required.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhotoAttachmentIdsInvalidItem = "WorkerPortal.PhotoAttachmentIds.InvalidItem";

    [ValidationCodeMetadata(
        Description = "Photo attachment identifier list contains duplicate entries.",
        Conditions = "PhotoAttachmentIds contains duplicate GUID values.",
        Distinctions = "Distinct from invalid GUID item or list count bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PhotoAttachmentIdsDuplicate = "WorkerPortal.PhotoAttachmentIds.Duplicate";

    [ValidationCodeMetadata(
        Description = "Request body is not allowed for this endpoint.",
        Conditions = "A non-empty request body was sent to POST .../redeem.",
        Distinctions = "Enforces body-less redeem contract per VAL-WP-07.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BodyNotAllowed = "WorkerPortal.Body.NotAllowed";
}
