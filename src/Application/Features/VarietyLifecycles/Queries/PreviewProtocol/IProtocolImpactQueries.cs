namespace HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;

public interface IProtocolImpactQueries
{
    Task<IReadOnlyList<ProtocolImpactOrchard>> ReadOrchardsAsync(
        Guid varietyId, IReadOnlyCollection<Guid> orchardIds, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, int>> ReadVersionNumbersAsync(IReadOnlyCollection<Guid> lifecycleIds, CancellationToken ct);
}

public sealed record ProtocolImpactOrchard(
    Guid Id, string Name, bool Active, bool HasActivePlant, Guid? OwnerId,
    IReadOnlyList<ProtocolImpactSeason> Seasons);

public sealed record ProtocolImpactSeason(Guid Id, Guid BaselineLifecycleId, bool HasPlan);
