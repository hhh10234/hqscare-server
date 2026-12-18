using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardById;

internal sealed class GetMemberOrchardByIdQueryHandler(IMemberOrchardQueries queries)
    : IRequestHandler<GetMemberOrchardByIdQuery, Result<MemberOrchardDetailResponse>>
{
    public async Task<Result<MemberOrchardDetailResponse>> Handle(
        GetMemberOrchardByIdQuery request, CancellationToken cancellationToken)
    {
        var orchard = await queries.GetByIdAsync(request.Id, cancellationToken);
        return orchard is null
            ? Result.Failure<MemberOrchardDetailResponse>(MemberOrchardErrors.NotFound(request.Id))
            : Result.Success(orchard);
    }
}
