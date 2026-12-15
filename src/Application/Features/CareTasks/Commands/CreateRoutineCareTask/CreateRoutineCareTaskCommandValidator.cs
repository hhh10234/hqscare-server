using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;

public sealed class CreateRoutineCareTaskCommandValidator : AbstractValidator<CreateRoutineCareTaskCommand>
{
    public CreateRoutineCareTaskCommandValidator()
    {
        RoutineCareTaskScheduleValidation.AddRules(this);

        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.CropSeasonIdRequired);

        RuleFor(x => x.CropSeasonStageId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.CropSeasonStageIdRequired);
    }
}
