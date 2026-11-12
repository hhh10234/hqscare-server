using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetAvailableOrchards;

internal sealed class GetAvailableOrchardsQueryHandler(IMemberOrchardQueries memberOrchardQueries)
    : IRequestHandler<GetAvailableOrchardsQuery, Result<PaginatedList<MemberOrchardDto>>>
{
    public async Task<Result<PaginatedList<MemberOrchardDto>>> Handle(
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
