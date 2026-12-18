namespace HQSCare.Application.Common.Messaging;

public interface IPaginatedQuery
{
    int PageNumber { get; }
    int PageSize { get; }
}
