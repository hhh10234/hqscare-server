using FluentValidation;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;

internal sealed class RegisterMemberOrchardCommandValidator
    : AbstractValidator<RegisterMemberOrchardCommand>
{
    public RegisterMemberOrchardCommandValidator()
    {
        RuleFor(x => x.TargetOwnerId)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.TargetOwnerIdRequired)
            .WithMessage("Target orchard owner ID is required.");

        RuleFor(x => x.OrchardCode)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.OrchardCodeRequired)
            .WithMessage("Orchard code is required.")
            .When(x => x.OrchardCode is not null);

        RuleFor(x => x.OrchardCode)
            .Must(value => value is null || value.Trim().Length <= LegacyCatalogCode.MaxLength)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardCodeTooLong)
            .WithMessage($"Orchard code must not exceed {LegacyCatalogCode.MaxLength} characters.");

        RuleFor(x => x.OrchardName)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.OrchardNameRequired)
            .WithMessage("Orchard name is required.");

        RuleFor(x => x.OrchardName)
            .Must(value => value is null || value.Trim().Length <= MemberOrchard.MaxOrchardNameLength)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardNameTooLong)
            .WithMessage($"Orchard name must not exceed {MemberOrchard.MaxOrchardNameLength} characters.");

        RuleFor(x => x.Address)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.AddressRequired)
            .WithMessage("Address is required.");

        RuleFor(x => x.Address)
            .Must(value => value is null || value.Trim().Length <= MemberOrchard.MaxAddressLength)
            .WithErrorCode(MemberOrchardValidationCodes.AddressTooLong)
            .WithMessage($"Address must not exceed {MemberOrchard.MaxAddressLength} characters.");

        RuleFor(x => x.ApproximateArea)
            .Must(value =>
                !value.HasValue ||
                (value.Value >= 0m &&
                 value.Value <= 99999999999999.9999m &&
                 decimal.Round(value.Value, 4) == value.Value))
            .WithErrorCode(MemberOrchardValidationCodes.ApproximateAreaOutOfRange)
            .WithMessage(
                "Approximate area must be between 0 and 99999999999999.9999 square meters with at most four decimal places.");

        RuleFor(x => x.ContactInformation)
            .Must(value => value is null || value.Trim().Length <= MemberOrchard.MaxContactInformationLength)
            .WithErrorCode(MemberOrchardValidationCodes.ContactInformationTooLong)
            .WithMessage(
                $"Contact information must not exceed {MemberOrchard.MaxContactInformationLength} characters.");
    }
}
