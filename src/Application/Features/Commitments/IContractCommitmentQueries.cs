using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Commitments;

public interface IContractCommitmentQueries
{
    Task<Result<ContractCommitmentSummaryDto>> GetSummaryAsync(Guid contractId, Guid? itemId, DateOnly today, CancellationToken ct);
    Task<Result<PaginatedList<OrchardCommitmentDetailDto>>> GetPagedAsync(Guid contractId, Guid? itemId, Guid? orchardId,
        int pageNumber, int pageSize, CancellationToken ct);
}
