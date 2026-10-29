using FluentValidation;

namespace HQSCare.Application.Common.Validation;

public static class PasswordValidationExtensions
{
    public const int MinLength = 8;
    public const string UppercasePattern = @"[A-Z]";
    public const string LowercasePattern = @"[a-z]";
    public const string DigitPattern = @"[0-9]";
    public const string SpecialCharPattern = @"[\!\?\*\.\@\#\$\%\^\&\+\=]";

    public static readonly PasswordRuleOptions DefaultPasswordOptions = new(
        FieldLabel: "Password",
        RequiredCode: UserValidationCodes.PasswordRequired,
        TooShortCode: UserValidationCodes.PasswordTooShort,
        MissingUppercaseCode: UserValidationCodes.PasswordMissingUppercase,
        MissingLowercaseCode: UserValidationCodes.PasswordMissingLowercase,
        MissingDigitCode: UserValidationCodes.PasswordMissingDigit,
        MissingSpecialCharCode: UserValidationCodes.PasswordMissingSpecialChar);

    public static readonly PasswordRuleOptions NewPasswordOptions = new(
        FieldLabel: "New password",
        RequiredCode: UserValidationCodes.NewPasswordRequired,
        TooShortCode: UserValidationCodes.NewPasswordTooShort,
        MissingUppercaseCode: UserValidationCodes.NewPasswordMissingUppercase,
        MissingLowercaseCode: UserValidationCodes.NewPasswordMissingLowercase,
        MissingDigitCode: UserValidationCodes.NewPasswordMissingDigit,
        MissingSpecialCharCode: UserValidationCodes.NewPasswordMissingSpecialChar);

    public static IRuleBuilderOptions<T, string> ApplyPasswordRules<T>(
        this IRuleBuilder<T, string> ruleBuilder,
        PasswordRuleOptions? options = null)
    {
        var opt = options ?? DefaultPasswordOptions;

        return ruleBuilder
            .NotEmpty()
                .WithErrorCode(opt.RequiredCode)
                .WithMessage($"{opt.FieldLabel} is required.")
            .MinimumLength(MinLength)
                .WithErrorCode(opt.TooShortCode)
                .WithMessage($"{opt.FieldLabel} must be at least {MinLength} characters long.")
            .Matches(UppercasePattern)
                .WithErrorCode(opt.MissingUppercaseCode)
                .WithMessage($"{opt.FieldLabel} must contain at least one uppercase letter.")
            .Matches(LowercasePattern)
                .WithErrorCode(opt.MissingLowercaseCode)
                .WithMessage($"{opt.FieldLabel} must contain at least one lowercase letter.")
            .Matches(DigitPattern)
                .WithErrorCode(opt.MissingDigitCode)
                .WithMessage($"{opt.FieldLabel} must contain at least one digit.")
            .Matches(SpecialCharPattern)
                .WithErrorCode(opt.MissingSpecialCharCode)
                .WithMessage($"{opt.FieldLabel} must contain at least one special character.");
    }

    private sealed record PasswordContainer(string? Password);

    private sealed class PasswordContainerValidator : AbstractValidator<PasswordContainer>
    {
        public PasswordContainerValidator()
        {
            RuleFor(x => x.Password!)
                .ApplyPasswordRules();
        }
    }

    private static readonly PasswordContainerValidator _validatorInstance = new();

    public static bool ValidatePassword(string? password, out List<string> errors)
    {
        var result = _validatorInstance.Validate(new PasswordContainer(password));
        if (!result.IsValid)
        {
            errors = result.Errors.Select(e => e.ErrorMessage).ToList();
            return false;
        }

        errors = [];
        return true;
    }
}
