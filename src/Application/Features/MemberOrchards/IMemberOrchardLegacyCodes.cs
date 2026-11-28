using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.MemberOrchards;

public interface IMemberOrchardLegacyCodes
{
    Task<string?> FindNameByCodeAsync(string code, CancellationToken ct);

    Task AddAsync(MemberOrchard orchard, string code, CancellationToken ct);
}
