namespace HQSCare.Application.Common.Messaging;

public interface IWorkerPortalPaginatedQuery
{
    long PageNumber { get; }
    int PageSize { get; }
}
