using FluentValidation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Common.Validation;

public static class UserValidationExtensions
{
    public const string PhoneNumberPattern = @"^(\+?[0-9]{8,15})?$";

    public static IRuleBuilderOptions<T, string> ApplyFullNameRules<T>(
        this IRuleBuilder<T, string> ruleBuilder)
    {
        return ruleBuilder
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.FullNameRequired)
                .WithMessage("Full name is required.")
            .MaximumLength(User.MaxFullNameLength)
                .WithErrorCode(UserValidationCodes.FullNameTooLong)
                .WithMessage($"Full name must not exceed {User.MaxFullNameLength} characters.");
    }

    public static IRuleBuilderOptions<T, string?> ApplyPhoneNumberRules<T>(
        this IRuleBuilder<T, string?> ruleBuilder,
        Func<T, string?> propertyGetter)
    {
        return ruleBuilder
            .MaximumLength(User.MaxPhoneNumberLength)
                .WithErrorCode(UserValidationCodes.PhoneNumberTooLong)
                .WithMessage($"Phone number must not exceed {User.MaxPhoneNumberLength} characters.")
            .Matches(PhoneNumberPattern)
                .WithErrorCode(UserValidationCodes.PhoneNumberInvalidFormat)
                .WithMessage("Phone number format is invalid.")
            .When(x => !string.IsNullOrWhiteSpace(propertyGetter(x)));
    }
}
