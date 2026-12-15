using FluentValidation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.DeleteOrchardLayoutVersion;

internal sealed class DeleteOrchardLayoutVersionCommandValidator : AbstractValidator<DeleteOrchardLayoutVersionCommand>
{
    public DeleteOrchardLayoutVersionCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(OrchardLayoutVersionValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.VersionId)
            .NotEmpty()
            .WithErrorCode(OrchardLayoutVersionValidationCodes.VersionIdRequired)
            .WithMessage("Layout version identifier is required.");
    }
}
