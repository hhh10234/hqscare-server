using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetPendingProtocolExceptions;

internal sealed class GetPendingProtocolExceptionsQueryHandler(IVarietyLifecycleQueries queries)
    : IRequestHandler<GetPendingProtocolExceptionsQuery, Result<PaginatedList<ProtocolExceptionItemResponse>>>
{
    public async Task<Result<PaginatedList<ProtocolExceptionItemResponse>>> Handle(
        GetPendingProtocolExceptionsQuery request,
        CancellationToken cancellationToken)
    {
        var result = await queries.GetProtocolExceptionsPagedAsync(
            request.ApprovalStatus,
            request.VarietyId,
            request.MemberOrchardId,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(result);
    }
}
