using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SupplyRequests.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Queries.GetSupplyRequest;

internal sealed class GetSupplyRequestQueryHandler(ISupplyRequestQueries queries, ICurrentUser currentUser)
    : IRequestHandler<GetSupplyRequestQuery, Result<SupplyRequestDetailDto>>
{
    public async Task<Result<SupplyRequestDetailDto>> Handle(GetSupplyRequestQuery request, CancellationToken ct)
    {
        var detail = await queries.GetDetailAsync(request.Id, currentUser.Id, currentUser.IsInRole(Roles.CooperativeRepresentative), ct);
        return detail is null ? Result.Failure<SupplyRequestDetailDto>(OrchardSupplyRequestErrors.NotFound(request.Id)) : Result.Success(detail);
    }
}
