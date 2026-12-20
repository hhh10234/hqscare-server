using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetAvailableOrchards;

internal sealed class GetAvailableOrchardsQueryHandler(IMemberOrchardQueries memberOrchardQueries)
    : IRequestHandler<GetAvailableOrchardsQuery, Result<PaginatedList<MemberOrchardResponse>>>
{
    public async Task<Result<PaginatedList<MemberOrchardResponse>>> Handle(
        GetAvailableOrchardsQuery request,
        CancellationToken cancellationToken)
    {
        var result = await memberOrchardQueries.GetAvailableOrchardsPagedAsync(
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(result);
    }
}
