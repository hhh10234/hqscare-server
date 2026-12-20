using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Users.Queries.GetUsersPaged;

internal sealed class GetUsersPagedQueryHandler(IUserQueries userQueries)
    : IRequestHandler<GetUsersPagedQuery, Result<PaginatedList<UserResponse>>>
{
    public async Task<Result<PaginatedList<UserResponse>>> Handle(
        GetUsersPagedQuery request,
        CancellationToken cancellationToken)
    {
        var users = await userQueries.GetPagedListAsync(
            request.PageNumber,
            request.PageSize,
            request.SearchTerm,
            cancellationToken);

        return Result.Success(users);
    }
}
