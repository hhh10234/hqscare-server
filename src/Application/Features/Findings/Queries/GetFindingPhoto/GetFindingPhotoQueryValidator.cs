using FluentValidation;
using HQSCare.Application.Features.Findings.Validation;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingPhoto;

public sealed class GetFindingPhotoQueryValidator : AbstractValidator<GetFindingPhotoQuery>
{
    public GetFindingPhotoQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(FindingValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier cannot be empty.");

        RuleFor(x => x.FindingId)
            .NotEmpty()
            .WithErrorCode(FindingValidationCodes.FindingIdRequired)
            .WithMessage("Finding identifier cannot be empty.");

        RuleFor(x => x.PhotoId)
            .NotEmpty()
            .WithErrorCode(FindingValidationCodes.PhotoIdRequired)
            .WithMessage("Photo identifier cannot be empty.");
    }
}
