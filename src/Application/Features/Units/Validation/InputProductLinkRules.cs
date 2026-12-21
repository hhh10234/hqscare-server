using System.Linq.Expressions;
using FluentValidation;
using HQSCare.Application.Features.Units.Contracts;

namespace HQSCare.Application.Features.Units.Validation;

internal static class InputProductLinkRules
{
    public static void Add<T>(AbstractValidator<T> validator,
        Expression<Func<T, IReadOnlyList<InputProductLinkRequest>?>> links)
    {
        var elements = Expression.Lambda<Func<T, IEnumerable<InputProductLinkRequest>>>(
            links.Body, links.Parameters);
        validator.RuleFor(links)
            .Must(items => items is null || !items.Where(x => x is not null)
                .GroupBy(x => x.InputProductId).Any(group => group.Count() > 1))
            .WithErrorCode(UnitValidationCodes.InputProductLinksDuplicate)
            .WithMessage("Each linked identifier must be unique.");
        validator.RuleForEach(elements).NotNull()
            .WithErrorCode(UnitValidationCodes.InputProductLinksNullItem)
            .WithMessage("A link cannot be null.");
        validator.RuleForEach(elements).Where(item => item is not null).ChildRules(link =>
        {
            link.RuleFor(x => x.InputProductId).NotEmpty()
                .WithErrorCode(UnitValidationCodes.InputProductIdRequired)
                .WithMessage("A linked identifier is required.");
            link.RuleFor(x => x.IsStockUnit).NotNull()
                .WithErrorCode(UnitValidationCodes.IsStockUnitRequired)
                .WithMessage("IsStockUnit is required.");
            link.RuleFor(x => x.IsPurchaseUnit).NotNull()
                .WithErrorCode(UnitValidationCodes.IsPurchaseUnitRequired)
                .WithMessage("IsPurchaseUnit is required.");
            link.RuleFor(x => x.IsDefaultPurchase).NotNull()
                .WithErrorCode(UnitValidationCodes.IsDefaultPurchaseRequired)
                .WithMessage("IsDefaultPurchase is required.");
        }).WithErrorCode(UnitValidationCodes.InputProductLinksNullItem);
    }
}
