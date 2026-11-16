using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.CareTasks.Queries.GetTaskLaborCost;

internal sealed class GetTaskLaborCostQueryValidator : AbstractValidator<GetTaskLaborCostQuery>
{
    public GetTaskLaborCostQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.TaskId).NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired)
            .WithMessage("Care task identifier is required.");
    }
}
