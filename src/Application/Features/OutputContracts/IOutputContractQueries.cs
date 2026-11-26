using HQSCare.Application.Features.OutputContracts.DTOs;

namespace HQSCare.Application.Features.OutputContracts;

public interface IOutputContractQueries
{
    Task<OutputContractDetailDto?> GetDetailAsync(Guid id, CancellationToken ct);
    Task<OutputContractReferences> GetReferencesAsync(IReadOnlyList<Guid> fruitIds,
        IReadOnlyList<Guid> unitIds, IReadOnlyList<Guid> varietyIds, CancellationToken ct);
}

public sealed record OutputContractReferences(IReadOnlyList<Guid> FruitIds, IReadOnlyList<Guid> UnitIds,
    IReadOnlyDictionary<Guid, Guid> VarietyFruitIds);
