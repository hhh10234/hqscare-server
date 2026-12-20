using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.PhiEvidence.Queries.ListPhiEvidence;

internal sealed class ListPhiEvidenceQueryValidator : PaginatedQueryValidator<ListPhiEvidenceQuery>
{
    public ListPhiEvidenceQueryValidator()
    {
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
    }
}
