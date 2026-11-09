using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Users.Queries.GetOrchardOwnerById;

internal sealed class GetOrchardOwnerByIdQueryHandler(IUserQueries userQueries)
    : IRequestHandler<GetOrchardOwnerByIdQuery, Result<OrchardOwnerDto>>
{
    public async Task<Result<OrchardOwnerDto>> Handle(
        GetOrchardOwnerByIdQuery request,
        CancellationToken cancellationToken)
    {
        var owner = await userQueries.GetOrchardOwnerByIdAsync(request.Id, cancellationToken);
        if (owner is null)
        {
            return Result.Failure<OrchardOwnerDto>(UserErrors.NotFound(request.Id));
        }

        return Result.Success(owner);
    }
}
