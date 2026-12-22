namespace HQSCare.Application.Common.Messaging;

public interface IWindowedPaginatedQuery
{
    int PageNumber { get; }
    int PageSize { get; }
}
