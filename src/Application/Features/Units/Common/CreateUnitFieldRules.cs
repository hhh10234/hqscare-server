using FluentValidation;
using HQSCare.Application.Features.Units.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Units.Common;

internal static class CreateUnitFieldRules
{
    public static void Add<T>(AbstractValidator<T> validator,
        System.Linq.Expressions.Expression<Func<T, string>> name,
        System.Linq.Expressions.Expression<Func<T, string?>> description)
    {
        validator.RuleFor(name).NotEmpty()
            .WithErrorCode(UnitValidationCodes.NameRequired)
            .WithMessage("Name is required.");
        validator.RuleFor(name)
            .Must(value => value is null || value.Trim().Length <= Unit.MaxNameLength)
            .WithErrorCode(UnitValidationCodes.NameTooLong)
            .WithMessage($"Name must not exceed {Unit.MaxNameLength} characters.");

        validator.RuleFor(description)
            .Must(value => value is null || value.Trim().Length <= Unit.MaxDescriptionLength)
            .WithErrorCode(UnitValidationCodes.DescriptionTooLong)
            .WithMessage($"Description must not exceed {Unit.MaxDescriptionLength} characters.");
    }
}
