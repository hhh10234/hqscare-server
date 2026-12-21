using FluentValidation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OperationalExpenses.Commands.CreateOperationalExpense;
using HQSCare.Application.Features.OperationalExpenses.Contracts;
using HQSCare.Application.Features.OperationalExpenses.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.OperationalExpenses.Commands.ChangeOperationalExpense;

public sealed record ChangeOperationalExpenseCommand(
    Guid OrchardId, Guid ExpenseId, string Reason, string RowVersion, CorrectOperationalExpenseRequest? Correction)
    : ICommand<Result>;

internal sealed class ChangeOperationalExpenseCommandValidator : AbstractValidator<ChangeOperationalExpenseCommand>
{
    public ChangeOperationalExpenseCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(OperationalExpenseValidationCodes.OrchardIdRequired);
        RuleFor(x => x.ExpenseId).NotEmpty().WithErrorCode(OperationalExpenseValidationCodes.IdRequired);
        RuleFor(x => x.Reason).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(OperationalExpenseValidationCodes.CorrectionReasonInvalid)
            .Must(reason => reason?.Trim().Length is > 0 and <= ChangeHistory.MaxReasonLength)
            .WithErrorCode(OperationalExpenseValidationCodes.CorrectionReasonInvalid);
        RuleFor(x => x.RowVersion).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(OperationalExpenseValidationCodes.CorrectionRowVersionInvalid)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(OperationalExpenseValidationCodes.CorrectionRowVersionInvalid);
        When(x => x.Correction is not null, () =>
        {
            RuleFor(x => x.Correction!.ExpenseDate).NotEmpty().WithErrorCode(OperationalExpenseValidationCodes.ExpenseDateRequired);
            RuleFor(x => x.Correction!.Amount)
                .Must(amount => amount > 0m && amount <= CreateOperationalExpenseCommandValidator.MaxAmount
                    && decimal.Round(amount, 2) == amount)
                .WithErrorCode(OperationalExpenseValidationCodes.AmountOutOfRange);
            RuleFor(x => x.Correction!.Category).IsInEnum().WithErrorCode(OperationalExpenseValidationCodes.CategoryInvalidValue);
            RuleFor(x => x.Correction!.Note).Must(note => note is null || note.Trim().Length <= OperationalExpense.MaxNoteLength)
                .WithErrorCode(OperationalExpenseValidationCodes.NoteTooLong);
        });
    }
}
