using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitmentSummary;

internal sealed class GetCommitmentSummaryQueryHandler(IContractCommitmentQueries queries, TimeProvider clock)
    : IRequestHandler<GetCommitmentSummaryQuery, Result<ContractCommitmentSummaryDto>>
{
    public Task<Result<ContractCommitmentSummaryDto>> Handle(GetCommitmentSummaryQuery request, CancellationToken ct) =>
        queries.GetSummaryAsync(request.ContractId, request.ItemId, clock.GetVietnamToday(), ct);
}
