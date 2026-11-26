using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Users.Queries.GetOrchardOwnersPaged;

internal sealed class GetOrchardOwnersPagedQueryHandler(IUserQueries userQueries)
    : IRequestHandler<GetOrchardOwnersPagedQuery, Result<PaginatedList<OrchardOwnerDto>>>
{
    public async Task<Result<PaginatedList<OrchardOwnerDto>>> Handle(
        GetOrchardOwnersPagedQuery request,
        CancellationToken cancellationToken)
    {
        var result = await userQueries.GetOrchardOwnersPagedAsync(
            request.PageNumber,
            request.PageSize,
            request.AvailableOnly,
            cancellationToken);

        return Result.Success(result);
    }
}
