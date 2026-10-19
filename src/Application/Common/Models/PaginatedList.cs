namespace HQSCare.Application.Common.Models;

public class PaginatedList<T>
{
    public IReadOnlyList<T> Items { get; }

    public PaginationMetadata Metadata { get; }

    [System.Text.Json.Serialization.JsonConstructor]
    public PaginatedList(IReadOnlyList<T> items, PaginationMetadata metadata)
    {
        Items = items;
        Metadata = metadata;
    }

    public PaginatedList(IReadOnlyList<T> items, int count, int pageNumber, int pageSize)
    {
        var totalPages = pageSize > 0 ? (int)Math.Ceiling(count / (double)pageSize) : 0;
        Items = items;
        Metadata = new PaginationMetadata(
            PageNumber: pageNumber,
            PageSize: pageSize,
            TotalCount: count,
            TotalPages: totalPages,
            HasPreviousPage: pageNumber > 1,
            HasNextPage: pageNumber < totalPages);
    }
}
