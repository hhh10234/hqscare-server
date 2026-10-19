namespace HQSCare.Application.Common.Validation;

public sealed record PasswordRuleOptions(
    string FieldLabel,
    string RequiredCode,
    string TooShortCode,
    string MissingUppercaseCode,
    string MissingLowercaseCode,
    string MissingDigitCode,
    string MissingSpecialCharCode);
