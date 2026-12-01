using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Inspections.Queries.GetInspectionById;

public sealed class GetInspectionByIdQueryValidator : AbstractValidator<GetInspectionByIdQuery>
{
    public GetInspectionByIdQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.OrchardIdInvalid)
            .WithMessage("Orchard identifier cannot be empty.");

        RuleFor(x => x.InspectionId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.InspectionIdInvalid)
            .WithMessage("Inspection identifier cannot be empty.");
    }
}
