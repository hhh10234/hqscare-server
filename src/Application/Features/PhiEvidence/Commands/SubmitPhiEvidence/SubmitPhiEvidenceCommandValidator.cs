using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.PhiEvidence.Common;
using HQSCare.Application.Features.PhiEvidence.Validation;

namespace HQSCare.Application.Features.PhiEvidence.Commands.SubmitPhiEvidence;

internal sealed class SubmitPhiEvidenceCommandValidator : AbstractValidator<SubmitPhiEvidenceCommand>
{
    public SubmitPhiEvidenceCommandValidator()
    {
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
        RuleFor(x => x.Kind).IsInEnum().WithErrorCode(PhiEvidenceValidationCodes.ContentInvalid);
        RuleFor(x => x.Content).Must(PhiEvidenceContentRules.HasRequiredFields).WithErrorCode(PhiEvidenceValidationCodes.ContentInvalid);
    }
}
