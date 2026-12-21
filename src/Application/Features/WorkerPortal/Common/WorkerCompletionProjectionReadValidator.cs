using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.WorkerPortal.Common;

public static class WorkerCompletionProjectionReadValidator
{
    public static Result ValidateHead(
        long taskCompletionRevision,
        byte[] actualTaskRowVersion,
        CareTaskCompletionProjectionHead? head,
        string? requestedHistoryRowVersion)
    {
        ArgumentNullException.ThrowIfNull(actualTaskRowVersion);

        if (head is null
            || head.Status != ProjectionHeadStatus.Ready
            || head.ActiveDatasetId is null
            || head.ActiveDatasetId == Guid.Empty
            || head.CoveredCompletionRevision != taskCompletionRevision
            || head.HistoryCount < 0
            || head.HistoryCount > WorkerPortalPaginatedList<object>.MaxSafeJsonInteger)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        return ValidateRowVersion(actualTaskRowVersion, requestedHistoryRowVersion);
    }

    public static Result ValidateRowVersion(byte[] actualTaskRowVersion, string? requestedHistoryRowVersion)
    {
        if (!string.IsNullOrWhiteSpace(requestedHistoryRowVersion))
        {
            if (!RowVersionHelper.TryParse(requestedHistoryRowVersion, out var requestedBytes))
            {
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }

            if (!requestedBytes.AsSpan().SequenceEqual(actualTaskRowVersion))
            {
                return Result.Failure(CommonErrors.ConcurrencyConflict);
            }
        }

        return Result.Success();
    }

    public static Result ValidateRowCountIntegrity(
        long expectedRowCount,
        long actualRowCount,
        long totalDeclaredCount)
    {
        if (expectedRowCount < 0
            || actualRowCount < 0
            || totalDeclaredCount < 0
            || totalDeclaredCount > WorkerPortalPaginatedList<object>.MaxSafeJsonInteger
            || actualRowCount != expectedRowCount)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        return Result.Success();
    }

    public static Result ResolveHistoryOrdinalAvailability(
        CareTaskCompletionProjectionHead head,
        long requestedHistoryOrdinal)
    {
        if (head is null || head.Status != ProjectionHeadStatus.Ready)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        if (requestedHistoryOrdinal < 0 || requestedHistoryOrdinal >= head.HistoryCount)
        {
            return Result.Failure(WorkerPortalErrors.CompletionRecordNotFound);
        }

        return Result.Success();
    }
}
