#if !NAME_KEY_DROP
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Orchards;

public interface IZoneLegacyCodes
{
    Task<bool> ExistsByCodeAsync(Guid memberOrchardId, string normalizedCode, CancellationToken ct);
    Task AddAsync(Zone zone, string code, bool codeWasSupplied, CancellationToken ct);
    string GetTrackedCode(Zone zone);
}
#endif
