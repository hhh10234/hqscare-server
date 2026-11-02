using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.MemberOrchards;

public interface IMemberOrchardQueries
{
    Task<MemberOrchardDetailDto?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<PaginatedList<MemberOrchardDetailDto>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, OrchardStatus? status,
        CancellationToken ct = default);
}
