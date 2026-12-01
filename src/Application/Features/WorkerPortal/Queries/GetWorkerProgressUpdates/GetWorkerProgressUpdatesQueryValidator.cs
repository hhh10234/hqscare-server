using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerProgressUpdates;

public sealed class GetWorkerProgressUpdatesQueryValidator : AbstractValidator<GetWorkerProgressUpdatesQuery>
{
    private const long MaxOffsetWindow = 10_000L;

    public GetWorkerProgressUpdatesQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(WorkerPortalValidationCodes.PageSizeOutOfRange);

        RuleFor(x => x.PageNumber)
            .Cascade(CascadeMode.Stop)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(WorkerPortalValidationCodes.PageNumberOutOfRange)
            .Must((query, pageNumber) =>
            {
                if (query.PageSize is < 1 or > 100)
                {
                    return true;
                }

                return ((long)pageNumber - 1L) * query.PageSize <= MaxOffsetWindow;
            })
            .WithErrorCode(WorkerPortalValidationCodes.PageWindowExceeded);
    }
}
