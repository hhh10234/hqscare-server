using FluentValidation;
using HQSCare.Application.Features.OperationalExpenses.Validation;

namespace HQSCare.Application.Features.OperationalExpenses.Queries.GetOperationalExpense;

internal sealed class GetOperationalExpenseQueryValidator : AbstractValidator<GetOperationalExpenseQuery>
{
    public GetOperationalExpenseQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(OperationalExpenseValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ExpenseId).NotEmpty()
            .WithErrorCode(OperationalExpenseValidationCodes.IdRequired)
            .WithMessage("Operational expense identifier is required.");
    }
}
