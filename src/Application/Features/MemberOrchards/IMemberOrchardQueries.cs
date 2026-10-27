using HQSCare.Application.Features.MemberOrchards.DTOs;

namespace HQSCare.Application.Features.MemberOrchards;

public interface IMemberOrchardQueries
{
    Task<MemberOrchardDetailDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
}
