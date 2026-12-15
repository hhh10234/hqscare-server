using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.OperationalExpenses.Validation;

namespace HQSCare.Application.Features.OperationalExpenses.Commands.CreateOperationalExpense;

internal sealed class CreateOperationalExpenseCommandValidator : AbstractValidator<CreateOperationalExpenseCommand>
{
    public const decimal MaxAmount = 9999999999999999.99m;

    public CreateOperationalExpenseCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(OperationalExpenseValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ExpenseDate).NotNull()
            .WithErrorCode(OperationalExpenseValidationCodes.ExpenseDateRequired)
            .WithMessage("Expense date is required.");

        RuleFor(x => x.Amount).NotNull()
            .WithErrorCode(OperationalExpenseValidationCodes.AmountRequired)
            .WithMessage("Expense amount is required.");
        RuleFor(x => x.Amount)
            .Must(v => !v.HasValue || (v.Value > 0m && v.Value <= MaxAmount && decimal.Round(v.Value, 2, MidpointRounding.ToEven) == v.Value))
            .WithErrorCode(OperationalExpenseValidationCodes.AmountOutOfRange)
            .WithMessage("Expense amount must be greater than 0, at most 9999999999999999.99, with at most two decimal places.");

        RuleFor(x => x.Category).NotNull()
            .WithErrorCode(OperationalExpenseValidationCodes.CategoryRequired)
            .WithMessage("Expense category is required.");
        RuleFor(x => x.Category)
            .Must(v => !v.HasValue || Enum.IsDefined(v.Value))
            .WithErrorCode(OperationalExpenseValidationCodes.CategoryInvalidValue)
            .WithMessage("Expense category is not a supported value.");

        RuleFor(x => x.Note)
            .Must(v => v is null || v.Trim().Length <= OperationalExpense.MaxNoteLength)
            .WithErrorCode(OperationalExpenseValidationCodes.NoteTooLong)
            .WithMessage($"Expense note must not exceed {OperationalExpense.MaxNoteLength} characters.");

        RuleFor(x => x.RelatedCareTaskId)
            .Must(v => v != Guid.Empty)
            .When(x => x.RelatedCareTaskId.HasValue)
            .WithErrorCode(OperationalExpenseValidationCodes.RelatedCareTaskIdInvalidValue)
            .WithMessage("Related care task identifier must not be empty.");

        RuleFor(x => x.RelatedZoneId)
            .Must(v => v != Guid.Empty)
            .When(x => x.RelatedZoneId.HasValue)
            .WithErrorCode(OperationalExpenseValidationCodes.RelatedZoneIdInvalidValue)
            .WithMessage("Related zone identifier must not be empty.");

        RuleFor(x => x.RelatedCropSeasonId)
            .Must(v => v != Guid.Empty)
            .When(x => x.RelatedCropSeasonId.HasValue)
            .WithErrorCode(OperationalExpenseValidationCodes.RelatedCropSeasonIdInvalidValue)
            .WithMessage("Related crop season identifier must not be empty.");

        // An expense linked to a task and a different crop season makes the season cost summary inconsistent.
        RuleFor(x => x)
            .Must(x => (x.RelatedCareTaskId.HasValue ? 1 : 0) + (x.RelatedZoneId.HasValue ? 1 : 0) + (x.RelatedCropSeasonId.HasValue ? 1 : 0) <= 1)
            .OverridePropertyName("RelatedTarget")
            .WithErrorCode(OperationalExpenseValidationCodes.RelatedTargetMultipleNotAllowed)
            .WithMessage("An operational expense can be linked to at most one care task, zone or crop season.");
    }
}
