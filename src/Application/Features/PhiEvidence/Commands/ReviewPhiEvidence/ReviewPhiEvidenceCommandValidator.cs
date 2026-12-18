using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.PhiEvidence.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.PhiEvidence.Validation;

namespace HQSCare.Application.Features.PhiEvidence.Commands.ReviewPhiEvidence;

internal sealed class ReviewPhiEvidenceCommandValidator : AbstractValidator<ReviewPhiEvidenceCommand>
{
    public ReviewPhiEvidenceCommandValidator()
    {
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
        RuleFor(x => x.EvidenceId).NotEmpty().WithErrorCode(PhiEvidenceValidationCodes.IdRequired);
        RuleFor(x => x.Version).GreaterThan(0).WithErrorCode(PhiEvidenceValidationCodes.ReviewInvalid);
        RuleFor(x => x.Verified).NotNull().WithErrorCode(PhiEvidenceValidationCodes.ReviewInvalid);
        RuleFor(x => x.Reason)
            .Must(reason => PhiEvidenceContentRules.HasText(reason, PhiEvidenceRevision.MaxReasonLength))
            .WithErrorCode(PhiEvidenceValidationCodes.ContentInvalid);
    }
}
