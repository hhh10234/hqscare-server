using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitments;

internal sealed class GetCommitmentsQueryHandler(ICommitmentQueries queries, ICurrentUser actor)
    : IRequestHandler<GetCommitmentsQuery, Result<PaginatedList<OutputCommitmentDetailResponse>>>
{
    public Task<Result<PaginatedList<OutputCommitmentDetailResponse>>> Handle(GetCommitmentsQuery request, CancellationToken ct) =>
        queries.GetPagedAsync(request.OrchardId, actor.Id, request.SupplyRequestItemId, request.PageNumber, request.PageSize, ct);
}
