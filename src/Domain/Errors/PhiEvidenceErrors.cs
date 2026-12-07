using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class PhiEvidenceErrors
{
    public const string NotFoundCode = "PhiEvidence.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The PHI evidence was not found.",
        Conditions = "The evidence or requested revision is absent or outside the addressed crop season.",
        Distinctions = "CropSeason.NotFound identifies a missing or inaccessible season instead.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"PHI evidence '{id}' was not found.");

    [ErrorMetadata(
        Description = "The evidence fields do not match its kind or scope.",
        Conditions = "Evidence contains incompatible details or references an unrelated lot, application resource, or label revision.",
        Distinctions = "The request passed field validation. PhiEvidence.Content.Invalid identifies malformed evidence fields at validation time.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.Both)]
    public static readonly Error InvalidContent =
        Error.Validation("PhiEvidence.InvalidContent", "The evidence fields do not match its kind or scope.");

    [ErrorMetadata(
        Description = "Evidence of this kind already exists for this task resource in the zone.",
        Conditions = "The same task resource is already recorded with the submitted evidence kind in this zone.",
        Distinctions = "Use the existing evidence record's correction endpoint to supply a new revision.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ApplicationAlreadyRecorded =
        Error.Conflict("PhiEvidence.ApplicationAlreadyRecorded", "An application evidence record already exists for this resource in the zone.");

    [ErrorMetadata(
        Description = "Submitters cannot review their own PHI evidence.",
        Conditions = "The HTX reviewer has the same authenticated identity as the submitter.",
        Distinctions = "Applies to both review decisions after the reviewer has passed the cooperative representative role check.",
        DefaultHttpStatus = 403,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SelfReviewForbidden =
        Error.Forbidden("PhiEvidence.SelfReviewForbidden", "Submitters cannot verify their own PHI evidence.");
}
