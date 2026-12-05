using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardInformation;

internal sealed class UpdateMemberOrchardInformationCommandValidator : AbstractValidator<UpdateMemberOrchardInformationCommand>
{
    public UpdateMemberOrchardInformationCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.IdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");

        RuleFor(x => x.RowVersion)
            .Must(value => value is null || value.Length == 0 || value.Length == 8)
            .WithErrorCode(MemberOrchardValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");

        RuleFor(x => x.OrchardName)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.OrchardNameRequired)
            .WithMessage("Orchard name is required.");

        RuleFor(x => x.OrchardName)
            .Must(value => value is null || value.Trim().Length <= MemberOrchard.MaxOrchardNameLength)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardNameTooLong)
            .WithMessage($"Orchard name must not exceed {MemberOrchard.MaxOrchardNameLength} characters.");

        RuleFor(x => x.OrchardName)
            .Must(name => name is null || !name.Contains('￾'))
            .WithErrorCode(MemberOrchardValidationCodes.OrchardNameInvalidUnicode)
            .WithMessage("Orchard name must not contain U+FFFE.");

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
