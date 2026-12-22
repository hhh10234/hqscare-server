using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.PhiEvidence.Validation;

public static class PhiEvidenceValidationCodes
{
    [ValidationCodeMetadata(
        Description = "PHI evidence content is missing or invalid.",
        Conditions = "The kind, dates, document source, evidence values, or review reason fail field validation.",
        Distinctions = "PhiEvidence.InvalidContent identifies incompatible evidence kind or scope after field validation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ContentInvalid = "PhiEvidence.Content.Invalid";

    [ValidationCodeMetadata(
        Description = "The evidence identifier is required.",
        Conditions = "The evidence identifier is an empty GUID.",
        Distinctions = "A valid identifier that cannot be found in the addressed season produces PhiEvidence.NotFound.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "PhiEvidence.Id.Required";

    [ValidationCodeMetadata(
        Description = "The row version must be an eight-byte SQL Server token.",
        Conditions = "A correction did not include a valid row version.",
        Distinctions = "A correctly sized stale token produces Common.ConcurrencyConflict.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalid = "PhiEvidence.RowVersion.Invalid";

    [ValidationCodeMetadata(
        Description = "A positive evidence version and an explicit review decision are required.",
        Conditions = "The review version is nonpositive or the review decision is missing.",
        Distinctions = "An explicit rejection is a valid decision. A stale version produces Common.ConcurrencyConflict.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReviewInvalid = "PhiEvidence.Review.Invalid";
}
