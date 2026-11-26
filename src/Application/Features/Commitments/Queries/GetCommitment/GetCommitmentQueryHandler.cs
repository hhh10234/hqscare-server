using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitment;

internal sealed class GetCommitmentQueryHandler(ICommitmentQueries queries, ICurrentUser actor)
    : IRequestHandler<GetCommitmentQuery, Result<OutputCommitmentDetailDto>>
{
    public Task<Result<OutputCommitmentDetailDto>> Handle(GetCommitmentQuery request, CancellationToken ct) =>
        queries.GetDetailAsync(request.OrchardId, request.Id, actor.Id, ct);
}
