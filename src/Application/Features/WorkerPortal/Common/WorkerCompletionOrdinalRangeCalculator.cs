using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Common;

public sealed record OrdinalSeekRange(
    bool IsEmpty,
    long Offset,
    long StartOrdinal,
    long EndOrdinal);

public static class WorkerCompletionOrdinalRangeCalculator
{
    public static Result<OrdinalSeekRange> CalculateDescendingRange(
        long totalCount,
        long pageNumber,
        int pageSize)
    {
        if (!TryComputeOffset(pageNumber, pageSize, out var offset, out var error))
        {
            return Result.Failure<OrdinalSeekRange>(error!);
        }

        if (totalCount <= 0 || offset >= totalCount)
        {
            return Result.Success(new OrdinalSeekRange(
                IsEmpty: true,
                Offset: offset,
                StartOrdinal: 0,
                EndOrdinal: -1));
        }

        var endOrdinal = checked(totalCount - 1L - offset);
        var span = checked(pageSize - 1L);
        var startOrdinal = endOrdinal >= span ? endOrdinal - span : 0L;

        return Result.Success(new OrdinalSeekRange(
            IsEmpty: false,
            Offset: offset,
            StartOrdinal: startOrdinal,
            EndOrdinal: endOrdinal));
    }

    public static Result<OrdinalSeekRange> CalculateAscendingRange(
        long totalCount,
        long pageNumber,
        int pageSize)
    {
        if (!TryComputeOffset(pageNumber, pageSize, out var offset, out var error))
        {
            return Result.Failure<OrdinalSeekRange>(error!);
        }

        if (totalCount <= 0 || offset >= totalCount)
        {
            return Result.Success(new OrdinalSeekRange(
                IsEmpty: true,
                Offset: offset,
                StartOrdinal: 0,
                EndOrdinal: -1));
        }

        var startOrdinal = offset;
        var span = checked(pageSize - 1L);
        var candidateEnd = startOrdinal <= totalCount - 1L - span
            ? startOrdinal + span
            : totalCount - 1L;

        return Result.Success(new OrdinalSeekRange(
            IsEmpty: false,
            Offset: offset,
            StartOrdinal: startOrdinal,
            EndOrdinal: candidateEnd));
    }

    private static bool TryComputeOffset(
        long pageNumber,
        int pageSize,
        out long offset,
        out Error? error)
    {
        offset = 0;
        error = null;

        if (pageNumber < 1 || pageNumber > WorkerPortalPaginatedList<object>.MaxSafeJsonInteger)
        {
            error = Error.Validation(
                WorkerPortalValidationCodes.PageNumberOutOfRange,
                "Page number must be between 1 and 9,007,199,254,740,991.");
            return false;
        }

        if (pageSize < 1 || pageSize > 100)
        {
            error = Error.Validation(
                WorkerPortalValidationCodes.PageSizeOutOfRange,
                "Page size must be between 1 and 100.");
            return false;
        }

        try
        {
            offset = checked((pageNumber - 1L) * pageSize);
            return true;
        }
        catch (OverflowException)
        {
            error = Error.Validation(
                WorkerPortalValidationCodes.PageNumberOutOfRange,
                "Page number offset overflow.");
            return false;
        }
    }
}
