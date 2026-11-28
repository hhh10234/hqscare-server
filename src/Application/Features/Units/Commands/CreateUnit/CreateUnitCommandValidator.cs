using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Units.Commands.CreateUnit;

internal sealed class CreateUnitCommandValidator : AbstractValidator<CreateUnitCommand>
{
    public CreateUnitCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty()
            .WithErrorCode(UnitValidationCodes.CodeRequired)
            .WithMessage("Code is required.");
        RuleFor(x => x.Code)
            .Must(value => value is null || value.Trim().Length <= Unit.MaxCodeLength)
            .WithErrorCode(UnitValidationCodes.CodeTooLong)
            .WithMessage($"Code must not exceed {Unit.MaxCodeLength} characters.");

        CreateUnitFieldRules.Add(this, x => x.Name, x => x.Description);
    }
}

internal sealed class CreateUnitByNameCommandValidator : AbstractValidator<CreateUnitByNameCommand>
{
    public CreateUnitByNameCommandValidator()
    {
        CreateUnitFieldRules.Add(this, x => x.Name, x => x.Description);
    }
}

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
