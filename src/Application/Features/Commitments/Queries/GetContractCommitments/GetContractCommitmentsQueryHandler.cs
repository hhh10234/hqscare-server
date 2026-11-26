using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetContractCommitments;

internal sealed class GetContractCommitmentsQueryHandler(IContractCommitmentQueries queries)
    : IRequestHandler<GetContractCommitmentsQuery, Result<PaginatedList<OrchardCommitmentDetailDto>>>
{
    public Task<Result<PaginatedList<OrchardCommitmentDetailDto>>> Handle(GetContractCommitmentsQuery request, CancellationToken ct) =>
        queries.GetPagedAsync(request.ContractId, request.ItemId, request.OrchardId, request.PageNumber, request.PageSize, ct);
}
