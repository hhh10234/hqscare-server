using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class CoordinationDocumentErrors
{
    public const string NotFoundCode = "CoordinationDocument.NotFound";
    public const string InvalidFileCode = "CoordinationDocument.InvalidFile";
    public const string StorageNotConfiguredCode = "CoordinationDocument.StorageNotConfigured";

    [ErrorMetadata(NotFoundCode, Description = "The document or its target was not found.",
        Conditions = "The target or document is missing or outside the caller's scope.", Distinctions = "Missing and foreign resources have the same response.", DefaultHttpStatus = 404, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "The document or its target was not found.");

    [ErrorMetadata(InvalidFileCode, Description = "The document format is invalid.",
        Conditions = "The extension and file signature do not match an allowed PDF, PNG or JPEG document.", Distinctions = "File name and size validation use separate field codes.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidFile = Error.Validation(InvalidFileCode, "The document must be a PDF, PNG or JPEG with a matching extension and signature.");

    [ErrorMetadata(StorageNotConfiguredCode, Description = "Private document storage is not configured.",
        Conditions = "The private document root is absent, relative or inside the application content root.", Distinctions = "No public or implicit storage fallback is used.", DefaultHttpStatus = 500, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StorageNotConfigured = Error.Failure(StorageNotConfiguredCode, "Private document storage is not configured.");
}
