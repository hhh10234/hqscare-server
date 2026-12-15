using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.PhiEvidence.Validation;

namespace HQSCare.Application.Features.PhiEvidence.Queries.GetPhiEvidence;

internal sealed class GetPhiEvidenceQueryValidator : AbstractValidator<GetPhiEvidenceQuery>
{
    public GetPhiEvidenceQueryValidator()
    {
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
        RuleFor(x => x.EvidenceId).NotEmpty().WithErrorCode(PhiEvidenceValidationCodes.IdRequired);
    }
}
