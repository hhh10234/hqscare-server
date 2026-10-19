using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Account.Commands.UpdateProfile;

public sealed class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileCommandValidator()
    {
        RuleFor(x => x.FullName)
            .ApplyFullNameRules();

        RuleFor(x => x.PhoneNumber)
            .ApplyPhoneNumberRules(x => x.PhoneNumber);
    }
}
