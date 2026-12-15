using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.DeleteZone;

public sealed class DeleteZoneCommandValidator : AbstractValidator<DeleteZoneCommand>
{
    public DeleteZoneCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ZoneId)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.ZoneIdRequired)
                .WithMessage("Zone identifier is required.");

        RuleFor(x => x.RowVersion)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.RowVersionRequired)
                .WithMessage("Row version token is required.");

        RuleFor(x => x.RowVersion)
            .Must(BeValidRowVersion)
                .WithErrorCode(ZoneValidationCodes.RowVersionInvalidFormat)
                .WithMessage("Row version token must be valid 8-byte base64 string.")
            .When(x => !string.IsNullOrEmpty(x.RowVersion));
    }

    private static bool BeValidRowVersion(string rowVersion)
    {
        return RowVersionHelper.TryParse(rowVersion, out _);
    }
}
