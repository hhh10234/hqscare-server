using HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ProtocolImpactQueries(ApplicationDbContext context) : IProtocolImpactQueries
{
    public async Task<IReadOnlyDictionary<Guid, int>> ReadVersionNumbersAsync(
        IReadOnlyCollection<Guid> lifecycleIds, CancellationToken ct)
        => await context.VarietyLifecycles.AsNoTracking()
            .Where(lifecycle => lifecycleIds.Contains(lifecycle.Id))
            .ToDictionaryAsync(lifecycle => lifecycle.Id, lifecycle => lifecycle.Version, ct);

    public async Task<IReadOnlyList<ProtocolImpactOrchard>> ReadOrchardsAsync(
        Guid varietyId, IReadOnlyCollection<Guid> orchardIds, CancellationToken ct)
    {
        var activePlants = context.Plants.AsNoTracking()
            .Where(plant => plant.VarietyId == varietyId && plant.LifecycleStatus == PlantLifecycleStatus.Active)
            .Select(plant => plant.PlantPosition!.PlantingRow!.Zone!.MemberOrchardId);

        return await context.MemberOrchards.AsNoTracking()
            .Where(orchard => orchardIds.Contains(orchard.Id))
            .OrderBy(orchard => orchard.Id)
            .Select(orchard => new ProtocolImpactOrchard(
                orchard.Id, orchard.OrchardName, orchard.Status == OrchardStatus.Active,
                activePlants.Contains(orchard.Id), orchard.OwnerId,
                context.CropSeasons
                    .Where(season => season.VarietyId == varietyId && season.Status == CropSeasonStatus.Active
                        && season.Zone!.MemberOrchardId == orchard.Id)
                    .OrderBy(season => season.Id)
                    .Select(season => new ProtocolImpactSeason(
                        season.Id, season.BaselineLifecycleId, season.CarePlan != null))
                    .ToList()))
            .ToListAsync(ct);
    }
}
