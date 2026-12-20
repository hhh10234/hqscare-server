using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.PhiEvidence.Common;
using HQSCare.Application.Features.PhiEvidence.Validation;

namespace HQSCare.Application.Features.PhiEvidence.Commands.CorrectPhiEvidence;

internal sealed class CorrectPhiEvidenceCommandValidator : AbstractValidator<CorrectPhiEvidenceCommand>
{
    public CorrectPhiEvidenceCommandValidator()
    {
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
        RuleFor(x => x.EvidenceId).NotEmpty().WithErrorCode(PhiEvidenceValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).Must(version => version is { Length: 8 }).WithErrorCode(PhiEvidenceValidationCodes.RowVersionInvalid);
        RuleFor(x => x.Content).Must(PhiEvidenceContentRules.HasRequiredFields).WithErrorCode(PhiEvidenceValidationCodes.ContentInvalid);
    }
}
