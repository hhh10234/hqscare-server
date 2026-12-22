using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Users.Queries.GetUserById;

internal sealed class GetUserByIdQueryHandler(IUserQueries userQueries)
    : IRequestHandler<GetUserByIdQuery, Result<UserResponse>>
{
    public async Task<Result<UserResponse>> Handle(GetUserByIdQuery request, CancellationToken cancellationToken)
    {
        var user = await userQueries.GetByIdAsync(request.Id, cancellationToken);
        if (user is null)
        {
            return Result.Failure<UserResponse>(UserErrors.NotFound(request.Id));
        }

        return Result.Success(user);
    }
}
