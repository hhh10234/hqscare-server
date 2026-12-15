#if !NAME_KEY_DROP
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Varieties;

public interface IVarietyLegacyCodes
{
    Task<string?> FindNameByCodeAsync(Guid fruitTypeId, string code, CancellationToken ct);
    Task<VarietyNameMatch?> FindByNameAsync(Guid fruitTypeId, string name, Guid? excludedId, CancellationToken ct);
    Task AddAsync(Variety variety, string code, bool discloseCodeOnConflict, CancellationToken ct);
}

public sealed record VarietyNameMatch(string Name, string Code);
#endif
