using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.WorkerPortal.Projection;

public static class CareTaskCompletionCleanupPolicy
{
    public static Result TryBeginDetach(
        CareTaskCompletionProjectionHead? head,
        CareTaskCompletionDataset dataset,
        DateTimeOffset retiredAt)
    {
        if (dataset is null)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        if (head is not null
            && (head.CareTaskId != dataset.CareTaskId || head.ActiveDatasetId == dataset.Id))
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        return dataset.BeginRetiredDeleting(retiredAt);
    }
}
