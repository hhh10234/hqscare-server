using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplyRequests.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.SupplyRequests;

public interface ISupplyRequestQueries
{
    Task<SupplyRequestDetailDto?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct);
    Task<PaginatedList<SupplyRequestDetailDto>> GetPagedAsync(Guid actorId, bool representative,
        SupplyRequestStatus? status, int pageNumber, int pageSize, CancellationToken ct);
}
