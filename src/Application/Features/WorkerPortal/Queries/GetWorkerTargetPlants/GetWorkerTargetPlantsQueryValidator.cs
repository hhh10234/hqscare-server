using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTargetPlants;

public sealed class GetWorkerTargetPlantsQueryValidator : WindowedPaginatedQueryValidator<GetWorkerTargetPlantsQuery>
{
    public GetWorkerTargetPlantsQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
    }
}
