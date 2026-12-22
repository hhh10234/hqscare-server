using System.Linq.Expressions;
using FluentValidation;
using HQSCare.Application.Features.InputProducts.Contracts;

namespace HQSCare.Application.Features.InputProducts.Validation;

internal static class UnitLinkRules
{
    public static void Add<T>(AbstractValidator<T> validator,
        Expression<Func<T, IReadOnlyList<UnitLinkRequest>?>> links)
    {
        var elements = Expression.Lambda<Func<T, IEnumerable<UnitLinkRequest>>>(
            links.Body, links.Parameters);
        validator.RuleFor(links)
            .Must(items => items is null || !items.Where(x => x is not null)
                .GroupBy(x => x.UnitId).Any(group => group.Count() > 1))
            .WithErrorCode(InputProductValidationCodes.UnitLinksDuplicate)
            .WithMessage("Each linked identifier must be unique.");
        validator.RuleForEach(elements).NotNull()
            .WithErrorCode(InputProductValidationCodes.UnitLinksNullItem)
            .WithMessage("A link cannot be null.");
        validator.RuleForEach(elements).Where(item => item is not null).ChildRules(link =>
        {
            link.RuleFor(x => x.UnitId).NotEmpty()
                .WithErrorCode(InputProductValidationCodes.UnitIdRequired)
                .WithMessage("A linked identifier is required.");
            link.RuleFor(x => x.IsStockUnit).NotNull()
                .WithErrorCode(InputProductValidationCodes.IsStockUnitRequired)
                .WithMessage("IsStockUnit is required.");
            link.RuleFor(x => x.IsPurchaseUnit).NotNull()
                .WithErrorCode(InputProductValidationCodes.IsPurchaseUnitRequired)
                .WithMessage("IsPurchaseUnit is required.");
            link.RuleFor(x => x.IsDefaultPurchase).NotNull()
                .WithErrorCode(InputProductValidationCodes.IsDefaultPurchaseRequired)
                .WithMessage("IsDefaultPurchase is required.");
        }).WithErrorCode(InputProductValidationCodes.UnitLinksNullItem);
    }
}
