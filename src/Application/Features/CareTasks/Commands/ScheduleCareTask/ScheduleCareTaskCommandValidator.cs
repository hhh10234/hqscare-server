using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.CareTasks.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.ScheduleCareTask;

internal sealed class ScheduleCareTaskCommandValidator : AbstractValidator<ScheduleCareTaskCommand>
{
    public ScheduleCareTaskCommandValidator()
    {
        RuleFor(command => command.Id)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(command => command.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);

        RoutineCareTaskScheduleValidation.AddRules(this);
    }
}
