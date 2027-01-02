using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.MemberOrchards;

public interface IMemberOrchardQueries
{
    Task<PaginatedList<OwnedOrchardResponse>> GetOwnedPagedAsync(
        Guid ownerId, int pageNumber, int pageSize, string? searchTerm,
        CancellationToken ct = default);

    Task<PaginatedList<MemberOrchardResponse>> GetAvailableOrchardsPagedAsync(
        int pageNumber, int pageSize, CancellationToken ct = default);

    Task<MemberOrchardDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<PaginatedList<MemberOrchardDetailResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, OrchardStatus? status,
        CancellationToken ct = default);
}
