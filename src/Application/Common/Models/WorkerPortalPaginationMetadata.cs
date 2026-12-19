namespace HQSCare.Application.Common.Models;

public sealed record WorkerPortalPaginationMetadata(
    long PageNumber,
    int PageSize,
    long TotalCount,
    long TotalPages,
    bool HasPreviousPage,
    bool HasNextPage);
 