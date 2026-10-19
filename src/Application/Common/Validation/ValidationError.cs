using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public sealed record ValidationError : Error
{
    public ValidationError(
        IDictionary<string, string[]> errors,
        IReadOnlyList<ValidationErrorItem> validationErrors)
        : base(ValidationErrorCodes.ValidationFailed, "One or more validation errors occurred.", ErrorType.Validation)
    {
        Errors = errors;
        ValidationErrors = validationErrors;
    }

    public IDictionary<string, string[]> Errors { get; init; }

    public IReadOnlyList<ValidationErrorItem> ValidationErrors { get; init; }

    public static ValidationError FromItems(IReadOnlyList<ValidationErrorItem> items)
    {
        var errors = items
            .GroupBy(i => i.Field)
            .ToDictionary(
                g => g.Key,
                g => g.Select(i => i.Message).Distinct().ToArray());

        return new ValidationError(errors, items);
    }
}
