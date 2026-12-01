using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerPhoto;

public sealed class GetWorkerPhotoQueryValidator : AbstractValidator<GetWorkerPhotoQuery>
{
    public GetWorkerPhotoQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.PhotoId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.PhotoIdRequired);
    }
}
