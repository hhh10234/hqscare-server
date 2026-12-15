using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Users.Queries.GetOrchardOwnerById;

internal sealed class GetOrchardOwnerByIdQueryHandler(IUserQueries userQueries)
    : IRequestHandler<GetOrchardOwnerByIdQuery, Result<OrchardOwnerResponse>>
{
    public async Task<Result<OrchardOwnerResponse>> Handle(
        GetOrchardOwnerByIdQuery request,
        CancellationToken cancellationToken)
    {
        var owner = await userQueries.GetOrchardOwnerByIdAsync(request.Id, cancellationToken);
        if (owner is null)
        {
            return Result.Failure<OrchardOwnerResponse>(UserErrors.NotFound(request.Id));
        }

        return Result.Success(owner);
    }
}
