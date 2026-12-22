using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

public static class CoordinationDocumentValidationCodes
{
    [ValidationCodeMetadata(Description = "The document target type is required.", Conditions = "The target type is empty or absent.", Distinctions = "Unsupported non-empty types use InvalidValue.")]
    public const string TargetTypeRequired = "CoordinationDocument.TargetType.Required";
    [ValidationCodeMetadata(Description = "The coordination document field is invalid.", Conditions = "The document request violates its field validation rule.", Distinctions = "Ownership, file signature and storage checks are separate.")]
    public const string TargetTypeInvalidValue = "CoordinationDocument.TargetType.InvalidValue";
    [ValidationCodeMetadata(Description = "The coordination document field is invalid.", Conditions = "The document request violates its field validation rule.", Distinctions = "Ownership, file signature and storage checks are separate.")]
    public const string TargetIdRequired = "CoordinationDocument.TargetId.Required";
    [ValidationCodeMetadata(Description = "The coordination document field is invalid.", Conditions = "The document request violates its field validation rule.", Distinctions = "Ownership, file signature and storage checks are separate.")]
    public const string IdRequired = "CoordinationDocument.Id.Required";
    [ValidationCodeMetadata(Description = "The coordination document field is invalid.", Conditions = "The document request violates its field validation rule.", Distinctions = "Ownership, file signature and storage checks are separate.")]
    public const string FileNameInvalidFormat = "CoordinationDocument.FileName.InvalidFormat";
    [ValidationCodeMetadata(Description = "The coordination document field is invalid.", Conditions = "The document request violates its field validation rule.", Distinctions = "Ownership, file signature and storage checks are separate.")]
    public const string ContentOutOfRange = "CoordinationDocument.Content.OutOfRange";
}
