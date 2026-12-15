using FluentValidation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetAllZones;

public sealed class GetAllZonesQueryValidator : AbstractValidator<GetAllZonesQuery>
{
    public GetAllZonesQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard identifier is required.");
    }
}
