using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitment;

internal sealed class GetCommitmentQueryHandler(ICommitmentQueries queries, ICurrentUser actor)
    : IRequestHandler<GetCommitmentQuery, Result<OutputCommitmentDetailResponse>>
{
    public Task<Result<OutputCommitmentDetailResponse>> Handle(GetCommitmentQuery request, CancellationToken ct) =>
        queries.GetDetailAsync(request.OrchardId, request.Id, actor.Id, ct);
}
