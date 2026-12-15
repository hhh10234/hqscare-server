using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Commitments;

public interface ICommitmentQueries
{
    Task<Result<OutputCommitmentDetailResponse>> GetDetailAsync(Guid orchardId, Guid id, Guid actorId, CancellationToken ct);
    Task<Result<PaginatedList<OutputCommitmentDetailResponse>>> GetPagedAsync(Guid orchardId, Guid actorId,
        Guid? supplyRequestItemId, int pageNumber, int pageSize, CancellationToken ct);
    Task<Result<ContractCommitmentSummaryResponse>> GetContractSummaryAsync(Guid contractId, Guid? itemId, DateOnly today, CancellationToken ct);
    Task<Result<PaginatedList<OrchardCommitmentDetailResponse>>> GetContractPagedAsync(Guid contractId, Guid? itemId, Guid? orchardId,
        int pageNumber, int pageSize, CancellationToken ct);
}
