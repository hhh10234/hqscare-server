using HQSCare.Application.Features.MemberOrchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardById;

internal sealed class GetMemberOrchardByIdQueryHandler(IMemberOrchardQueries queries)
    : IRequestHandler<GetMemberOrchardByIdQuery, Result<MemberOrchardDetailDto>>
{
    public async Task<Result<MemberOrchardDetailDto>> Handle(
        GetMemberOrchardByIdQuery request, CancellationToken cancellationToken)
    {
        var orchard = await queries.GetByIdAsync(request.Id, cancellationToken);
        return orchard is null
            ? Result.Failure<MemberOrchardDetailDto>(MemberOrchardErrors.NotFound(request.Id))
            : Result.Success(orchard);
    }
}
