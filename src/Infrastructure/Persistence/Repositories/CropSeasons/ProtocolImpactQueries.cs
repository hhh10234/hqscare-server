using HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ProtocolImpactQueries(ApplicationDbContext context) : IProtocolImpactQueries
{
    public Task<List<TechnicalOrchard>> OrchardsAsync(CancellationToken ct) =>
        context.MemberOrchards.OrderBy(o => o.Id).Select(o => new TechnicalOrchard(o.Id, o.OrchardName,
            o.Owner != null && o.Owner.IsActive && !o.Owner.IsDeleted && o.Owner.Role == HQSCare.Domain.Constants.Roles.OrchardOwner
                ? o.OwnerId : null, o.Owner == null ? null : o.Owner.FullName, o.Status == OrchardStatus.Active)).ToListAsync(ct);

    public async Task<List<PendingFeedback>> PendingAsync(CancellationToken ct)
    {
        var rows = await (from e in context.Set<HQSCare.Domain.Entities.SeasonOperation>()
                          join season in context.CropSeasons on e.CropSeasonId equals season.Id
                          where season.Status == CropSeasonStatus.Active && (e.Kind == "feedback" || e.Kind == "accept" || e.Kind == "decline")
                          select new { e.RequestId, e.CropSeasonId, e.Kind, e.Payload, e.Snapshot, e.RecordedAt,
                              e.RecordedBy, season.SeasonName, season.RowVersion, season.Zone!.MemberOrchard!.OwnerId }).ToListAsync(ct);
        var events = rows.Select(row => (Row: row, Input: System.Text.Json.JsonSerializer.Deserialize<
            HQSCare.Application.Features.Operations.Contracts.OperationInput>(row.Payload)!)).ToList();
        var decided = events.Where(e => e.Row.Kind != "feedback").Select(e => e.Input.ParentId).ToHashSet();
        return events.Where(e => e.Row.Kind == "feedback" && !decided.Contains(e.Row.RequestId)
                && e.Row.RecordedBy == e.Row.OwnerId && e.Row.Snapshot == Convert.ToBase64String(e.Row.RowVersion))
            .OrderBy(e => e.Row.RecordedAt).Select(e => new PendingFeedback(e.Row.CropSeasonId,
                e.Row.SeasonName, e.Input.Reference, e.Row.RecordedAt)).ToList();
    }

    public Task<List<PlantOption>> PlantsAsync(Guid orchardId, CancellationToken ct) =>
        context.Plants.Where(p => p.LifecycleStatus == PlantLifecycleStatus.Active
            && p.PlantPosition!.PlantingRow!.Zone!.MemberOrchardId == orchardId)
            .Select(p => new PlantOption(p.PlantPosition!.PlantingRow!.ZoneId, p.PlantPosition.PlantingRow.Zone!.ZoneName,
                p.VarietyId, p.Variety!.Name)).Distinct().ToListAsync(ct);

    public Task<bool> HasUnmappedAsync(Guid varietyId, DateOnly today, CancellationToken ct) =>
        UnmappedOrchards(varietyId, today).AnyAsync(ct);

    public Task<HashSet<Guid>> UnmappedOrchardsAsync(Guid varietyId, DateOnly today, CancellationToken ct) =>
        UnmappedOrchards(varietyId, today).Distinct().ToHashSetAsync(ct);

    private IQueryable<Guid> UnmappedOrchards(Guid varietyId, DateOnly today) =>
        context.ProtocolAdoptions.Where(a => a.VarietyLifecycle!.VarietyId == varietyId
            && a.VarietyLifecycle.Status == ProtocolLifecycleStatus.Published
            && (a.VarietyLifecycle.EffectiveTo == null || a.VarietyLifecycle.EffectiveTo >= today)
            && a.AdoptionStatus != ProtocolAdoptionStatus.Superseded
            && !context.ProtocolOrchardScopes.Any(g => g.VarietyLifecycleId == a.VarietyLifecycleId
                && g.MemberOrchardId == a.MemberOrchardId && g.State != ProtocolOrchardScopeState.Proposed))
            .Select(a => a.MemberOrchardId);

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
