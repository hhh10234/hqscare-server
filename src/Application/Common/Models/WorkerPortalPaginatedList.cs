using System.Text.Json.Serialization;

namespace HQSCare.Application.Common.Models;

public sealed class WorkerPortalPaginatedList<T>
{
    public const long MaxSafeJsonInteger = 9_007_199_254_740_991L;

    public IReadOnlyList<T> Items { get; }

    public WorkerPortalPaginationMetadata Metadata { get; }

    [JsonConstructor]
    public WorkerPortalPaginatedList(IReadOnlyList<T> items, WorkerPortalPaginationMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(metadata);

        Items = items;
        Metadata = metadata;
    }

    public WorkerPortalPaginatedList(IReadOnlyList<T> items, long totalCount, long pageNumber, int pageSize)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (totalCount < 0 || totalCount > MaxSafeJsonInteger)
        {
            throw new ArgumentOutOfRangeException(nameof(totalCount));
        }

        if (pageNumber < 1 || pageNumber > MaxSafeJsonInteger)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);

        var totalPages = totalCount == 0
            ? 0L
            : checked(((totalCount - 1L) / pageSize) + 1L);

        if (totalPages > MaxSafeJsonInteger)
        {
            throw new ArgumentOutOfRangeException(nameof(totalCount));
        }

        Items = items;
        Metadata = new WorkerPortalPaginationMetadata(
            PageNumber: pageNumber,
            PageSize: pageSize,
            TotalCount: totalCount,
            TotalPages: totalPages,
            HasPreviousPage: pageNumber > 1,
            HasNextPage: pageNumber < totalPages);
    }
}
