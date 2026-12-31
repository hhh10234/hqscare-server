namespace HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;

public interface IProtocolImpactQueries
{
    Task<List<TechnicalOrchard>> OrchardsAsync(CancellationToken ct);
    Task<List<PendingFeedback>> PendingAsync(CancellationToken ct);
    Task<List<PlantOption>> PlantsAsync(Guid orchardId, CancellationToken ct);
    Task<bool> HasUnmappedAsync(Guid varietyId, DateOnly today, CancellationToken ct);
    Task<HashSet<Guid>> UnmappedOrchardsAsync(Guid varietyId, DateOnly today, CancellationToken ct);

    Task<IReadOnlyList<ProtocolImpactOrchard>> ReadOrchardsAsync(
        Guid varietyId, IReadOnlyCollection<Guid> orchardIds, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, int>> ReadVersionNumbersAsync(IReadOnlyCollection<Guid> lifecycleIds, CancellationToken ct);
}

public sealed record ProtocolImpactOrchard(
    Guid Id, string Name, bool Active, bool HasActivePlant, Guid? OwnerId,
    IReadOnlyList<ProtocolImpactSeason> Seasons);

public sealed record ProtocolImpactSeason(Guid Id, Guid BaselineLifecycleId, bool HasPlan);

public sealed record TechnicalOrchard(Guid Id, string Name, Guid? OwnerId, string? OwnerName, bool Active);
public sealed record PlantOption(Guid ZoneId, string ZoneName, Guid VarietyId, string VarietyName);

public sealed record PendingFeedback(Guid SeasonId, string SeasonName, string Reason, DateTimeOffset CreatedAt);
