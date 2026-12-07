using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CreateOrchardLayoutVersion;

internal sealed class CreateOrchardLayoutVersionCommandValidator : AbstractValidator<CreateOrchardLayoutVersionCommand>
{
    public CreateOrchardLayoutVersionCommandValidator()
    {
        OrchardLayoutVersionValidationHelper.AddMetadataRules(this);

        RuleFor(x => x.CropSeasonId)
            .Must(id => id != Guid.Empty)
            .WithErrorCode(OrchardLayoutVersionValidationCodes.CropSeasonIdInvalidValue)
            .WithMessage("Crop season identifier cannot be an empty GUID.")
            .When(x => x.CropSeasonId.HasValue);
    }
}
