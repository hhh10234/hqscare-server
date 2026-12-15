using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.UpdateOrchardLayoutVersion;

internal sealed class UpdateOrchardLayoutVersionCommandValidator : AbstractValidator<UpdateOrchardLayoutVersionCommand>
{
    public UpdateOrchardLayoutVersionCommandValidator()
    {
        OrchardLayoutVersionValidationHelper.AddMetadataRules(this);

        RuleFor(x => x.VersionId)
            .NotEmpty()
            .WithErrorCode(OrchardLayoutVersionValidationCodes.VersionIdRequired)
            .WithMessage("Layout version identifier is required.");
    }
}
