#if !NAME_KEY_DROP
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.FruitTypes;

public interface IFruitTypeLegacyCodes
{
    Task<string?> FindNameByCodeAsync(string code, CancellationToken ct);
    Task<FruitTypeNameMatch?> FindByNameAsync(string name, Guid? excludedId, CancellationToken ct);
    Task AddAsync(FruitType fruitType, string code, bool discloseCodeOnNameConflict, CancellationToken ct);
}

public sealed record FruitTypeNameMatch(string Name, string Code);
#endif
