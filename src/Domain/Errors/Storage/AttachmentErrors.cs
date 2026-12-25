using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class AttachmentErrors
{
    public const string UploadNotFoundCode = "Attachment.UploadNotFound";
    public const string InvalidUploadPurposeCode = "Attachment.InvalidUploadPurpose";
    public const string UploadExpiredCode = "Attachment.UploadExpired";
    public const string UploadConflictCode = "Attachment.UploadConflict";
    public const string InvalidFileContentCode = "Attachment.InvalidFileContent";
    public const string UnsupportedFileTypeCode = "Attachment.UnsupportedFileType";
    public const string NotFoundCode = "Attachment.NotFound";
    public const string ContentNotFoundCode = "Attachment.ContentNotFound";
    public const string RemovalNotAllowedCode = "Attachment.RemovalNotAllowed";
    public const string AlreadyRemovedCode = "Attachment.AlreadyRemoved";

    [ErrorMetadata(Description = "The staged upload was not found.", Conditions = "Missing upload or foreign actor/target scope.", Distinctions = "Does not reveal another actor's uploads.", DefaultHttpStatus = 404, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UploadNotFound = Error.NotFound(UploadNotFoundCode, "The staged upload was not found.");
    [ErrorMetadata(Description = "The upload purpose is invalid.", Conditions = "Purpose and target binding do not match the operation.", Distinctions = "Commercial create is unbound; final receipt requires an Open target.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidUploadPurpose = Error.Validation(InvalidUploadPurposeCode, "The upload purpose is invalid.");
    [ErrorMetadata(Description = "The staged upload has expired.", Conditions = "Expiry is at or before the current UTC instant.", Distinctions = "Expired files cannot be claimed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UploadExpired = Error.Validation(UploadExpiredCode, "The staged upload has expired.");
    [ErrorMetadata(Description = "The staged upload has changed or is no longer claimable.", Conditions = "CAS status or rowversion mismatch.", Distinctions = "No double claim or claim after cleanup ownership.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UploadConflict = Error.Conflict(UploadConflictCode, "The staged upload has changed or is no longer claimable.");
    [ErrorMetadata(Description = "The file content is invalid.", Conditions = "Empty, malformed, incompatible signature or bounded OOXML violation.", Distinctions = "Content validation is not malware scanning.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidFileContent = Error.Validation(InvalidFileContentCode, "The file content is invalid.");
    [ErrorMetadata(Description = "The file type is not supported.", Conditions = "Extension or MIME type is unsupported.", Distinctions = "PDF, JPEG, PNG, DOCX and XLSX only.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UnsupportedFileType = Error.Validation(UnsupportedFileTypeCode, "The file type is not supported.");
    [ErrorMetadata(Description = "The attachment was not found.", Conditions = "Unknown attachment, an attachment of another contract, or a document kind outside the contract attachment list.", Distinctions = "Does not reveal whether the attachment belongs to another record.", DefaultHttpStatus = 404, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "The attachment was not found.");
    [ErrorMetadata(Description = "The attachment file content was not found.", Conditions = "The attachment metadata exists but the stored object is missing.", Distinctions = "Storage failures other than a missing object are unexpected errors.", DefaultHttpStatus = 404, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContentNotFound = Error.NotFound(ContentNotFoundCode, "The attachment file content was not found.");
    [ErrorMetadata(Description = "This kind of document cannot be removed.", Conditions = "The document is a final handover record or a settlement payment receipt.", Distinctions = "Contract documents, amendment appendices and delivery notes can be removed while the contract is open.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RemovalNotAllowed = Error.Validation(RemovalNotAllowedCode, "Handover records and payment receipts cannot be removed.");
    [ErrorMetadata(Description = "The document has already been removed.", Conditions = "Another request removed the same document first.", Distinctions = "Reading a removed document returns Attachment.NotFound.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyRemoved = Error.Conflict(AlreadyRemovedCode, "The document has already been removed.");
}
