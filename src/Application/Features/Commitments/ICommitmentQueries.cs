using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Commitments;

public interface ICommitmentQueries
{
    Task<Result<OutputCommitmentDetailDto>> GetDetailAsync(Guid orchardId, Guid id, Guid actorId, CancellationToken ct);
    Task<Result<PaginatedList<OutputCommitmentDetailDto>>> GetPagedAsync(Guid orchardId, Guid actorId,
        Guid? supplyRequestItemId, int pageNumber, int pageSize, CancellationToken ct);
}
