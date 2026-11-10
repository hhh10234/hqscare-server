using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.RescheduleCareTask;

public sealed class RescheduleCareTaskCommandValidator : AbstractValidator<RescheduleCareTaskCommand>
{
    public RescheduleCareTaskCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);

        RuleFor(x => x.NewExecutionDate)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.NewExecutionDateRequired);

        RuleFor(x => x.Reason)
            .MaximumLength(500)
            .WithErrorCode(CareTaskValidationCodes.ReasonTooLong);
    }
}
