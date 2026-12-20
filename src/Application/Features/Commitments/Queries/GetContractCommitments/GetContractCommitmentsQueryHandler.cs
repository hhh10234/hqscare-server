using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetContractCommitments;

internal sealed class GetContractCommitmentsQueryHandler(ICommitmentQueries queries)
    : IRequestHandler<GetContractCommitmentsQuery, Result<PaginatedList<OrchardCommitmentDetailResponse>>>
{
    public Task<Result<PaginatedList<OrchardCommitmentDetailResponse>>> Handle(GetContractCommitmentsQuery request, CancellationToken ct) =>
        queries.GetContractPagedAsync(request.ContractId, request.ItemId, request.OrchardId, request.PageNumber, request.PageSize, ct);
}
