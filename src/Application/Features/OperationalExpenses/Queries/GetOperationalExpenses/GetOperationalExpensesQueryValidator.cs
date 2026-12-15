using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OperationalExpenses.Validation;

namespace HQSCare.Application.Features.OperationalExpenses.Queries.GetOperationalExpenses;

internal sealed class GetOperationalExpensesQueryValidator : PaginatedQueryValidator<GetOperationalExpensesQuery>
{
    public static readonly DateOnly MinDate = new(2000, 1, 1);
    public static readonly DateOnly MaxDate = new(2100, 12, 31);

    public GetOperationalExpensesQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(OperationalExpenseValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.FromDate)
            .Must(value => !value.HasValue || (value.Value >= MinDate && value.Value <= MaxDate))
            .WithErrorCode(OperationalExpenseValidationCodes.FromDateOutOfRange)
            .WithMessage("Start date must be between 2000-01-01 and 2100-12-31.");

        RuleFor(x => x.ToDate)
            .Must(value => !value.HasValue || (value.Value >= MinDate && value.Value <= MaxDate))
            .WithErrorCode(OperationalExpenseValidationCodes.ToDateOutOfRange)
            .WithMessage("End date must be between 2000-01-01 and 2100-12-31.");

        RuleFor(x => x.ToDate)
            .Must((query, value) => value!.Value >= query.FromDate!.Value)
            .WithErrorCode(OperationalExpenseValidationCodes.ToDateBeforeFromDate)
            .WithMessage("End date must not be before the start date.")
            .When(BothDatesInRange);

        RuleFor(x => x.Category)
            .Must(v => !v.HasValue || Enum.IsDefined(v.Value))
            .WithErrorCode(OperationalExpenseValidationCodes.CategoryInvalidValue)
            .WithMessage("Expense category is not a supported value.");
    }

    private static bool BothDatesInRange(GetOperationalExpensesQuery query) =>
        query.FromDate is { } from && from >= MinDate && from <= MaxDate &&
        query.ToDate is { } to && to >= MinDate && to <= MaxDate;
}
