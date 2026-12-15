using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitmentSummary;

internal sealed class GetCommitmentSummaryQueryHandler(ICommitmentQueries queries, TimeProvider clock)
    : IRequestHandler<GetCommitmentSummaryQuery, Result<ContractCommitmentSummaryResponse>>
{
    public Task<Result<ContractCommitmentSummaryResponse>> Handle(GetCommitmentSummaryQuery request, CancellationToken ct) =>
        queries.GetContractSummaryAsync(request.ContractId, request.ItemId, clock.GetVietnamToday(), ct);
}
