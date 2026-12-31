using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal static class EffectiveProtocolQuery
{
    // The switch controls publication. A finalized scope remains authoritative even
    // when expired or scheduled, so an empty current grant never revives legacy rights.
    internal static IQueryable<Guid> FinalVarieties(ApplicationDbContext context) =>
        context.ProtocolOrchardScopes.Where(scope => scope.State != ProtocolOrchardScopeState.Proposed)
            .Select(scope => scope.VarietyId);

    internal static IQueryable<VarietyLifecycle> ReadByVariety(ApplicationDbContext context, bool enabled,
        IQueryable<VarietyLifecycle> byGrant, IQueryable<VarietyLifecycle> legacy)
    {
        if (enabled)
        {
            return byGrant;
        }

        var transitioned = FinalVarieties(context);
        var ids = byGrant.Select(p => p.Id).Concat(legacy.Where(p => !transitioned.Contains(p.VarietyId)).Select(p => p.Id));
        return context.VarietyLifecycles.Where(p => ids.Contains(p.Id));
    }

    internal static IQueryable<VarietyLifecycle> Visible(ApplicationDbContext context, bool enabled, Guid orchardId) =>
        ReadByVariety(context, enabled, VisibleByGrant(context, context.VarietyLifecycles, orchardId),
            OwnerVisible(context.VarietyLifecycles, context.CropSeasons, orchardId));

    internal static IQueryable<VarietyLifecycle> Published(ApplicationDbContext context, bool enabled, DateOnly day, Guid? orchardId) =>
        ReadByVariety(context, enabled, ScopedCurrent(context, day, orchardId),
            context.VarietyLifecycles.Where(v => v.Status == ProtocolLifecycleStatus.Published && v.IsCurrent));

    public static IQueryable<VarietyLifecycle> VisibleByGrant(
        ApplicationDbContext context, IQueryable<VarietyLifecycle> protocols, Guid orchardId)
        => protocols.Where(protocol => protocol.Status != ProtocolLifecycleStatus.Draft
            && (context.ProtocolOrchardScopes.Any(scope => scope.MemberOrchardId == orchardId
                     && scope.VarietyLifecycleId == protocol.Id && scope.State == ProtocolOrchardScopeState.Granted)
                || context.CropSeasons.Any(season => season.BaselineLifecycleId == protocol.Id
                     && season.Zone!.MemberOrchardId == orchardId)));

    public static IQueryable<VarietyLifecycle> ScopedCurrent(ApplicationDbContext context, DateOnly day, Guid? orchardId)
    {
        var unique = UniqueCurrentGrants(context, day, orchardId);
        return context.VarietyLifecycles.Where(protocol => unique.Any(grant => grant.VarietyLifecycleId == protocol.Id));
    }

    public static IQueryable<ProtocolOrchardScope> UniqueCurrentGrants(ApplicationDbContext context, DateOnly day, Guid? orchardId)
    {
        var grants = CurrentGrants(context, day, orchardId);
        return grants.Where(grant => context.ProtocolAdoptions.Any(a => a.VarietyLifecycleId == grant.VarietyLifecycleId
            && a.MemberOrchardId == grant.MemberOrchardId && a.AdoptionStatus != ProtocolAdoptionStatus.Superseded
            && a.AssignedAt >= a.VarietyLifecycle!.ApprovedAt)
            && !grants.Any(other => other.Id != grant.Id
            && other.MemberOrchardId == grant.MemberOrchardId && other.VarietyId == grant.VarietyId));
    }

    public static IQueryable<VarietyLifecycle> ScopedConflicts(ApplicationDbContext context, DateOnly day, Guid? orchardId)
    {
        var grants = CurrentGrants(context, day, orchardId);
        var conflicts = grants.Where(grant => grants.Any(other => other.Id != grant.Id
            && other.MemberOrchardId == grant.MemberOrchardId && other.VarietyId == grant.VarietyId));
        return context.VarietyLifecycles.Where(protocol => conflicts.Any(grant => grant.VarietyLifecycleId == protocol.Id));
    }

    public static IQueryable<ProtocolOrchardScope> ScopeBlocks(ApplicationDbContext context, DateOnly day)
        => context.ProtocolOrchardScopes.Where(scope => scope.ValidFrom <= day && (scope.ValidTo == null || scope.ValidTo >= day)
            && (scope.State == ProtocolOrchardScopeState.Excluded || scope.State == ProtocolOrchardScopeState.Suspended));

    private static IQueryable<ProtocolOrchardScope> CurrentGrants(ApplicationDbContext context, DateOnly day, Guid? orchardId)
    {
        var blocks = ScopeBlocks(context, day);
        return context.ProtocolOrchardScopes.Where(grant =>
            (!orchardId.HasValue || grant.MemberOrchardId == orchardId.Value)
            && grant.State == ProtocolOrchardScopeState.Granted && grant.ValidFrom <= day
            && (grant.ValidTo == null || grant.ValidTo >= day)
            && context.MemberOrchards.Any(orchard => orchard.Id == grant.MemberOrchardId && orchard.Status == OrchardStatus.Active)
            && context.VarietyLifecycles.Any(protocol => protocol.Id == grant.VarietyLifecycleId && protocol.VarietyId == grant.VarietyId
                && protocol.Status == ProtocolLifecycleStatus.Published && protocol.EffectiveDate <= day
                && (protocol.EffectiveTo == null || protocol.EffectiveTo >= day))
            && !blocks.Any(block => block.MemberOrchardId == grant.MemberOrchardId && block.VarietyId == grant.VarietyId));
    }

    public static IQueryable<VarietyLifecycle> OwnerVisible(
        IQueryable<VarietyLifecycle> protocols, IQueryable<CropSeason> seasons, Guid orchardId)
    {
        var delivered = DeliveredTo(protocols, orchardId);
        return protocols.Where(protocol => protocol.Status != ProtocolLifecycleStatus.Draft
            && ((protocol.Status == ProtocolLifecycleStatus.Published && delivered.Any(item => item.Id == protocol.Id))
                || seasons.Any(season => season.BaselineLifecycleId == protocol.Id
                    && season.Zone!.MemberOrchardId == orchardId)));
    }

    public static IQueryable<VarietyLifecycle> DeliveredTo(
        IQueryable<VarietyLifecycle> protocols, Guid orchardId) =>
        protocols.Where(protocol => protocol.ApprovedAt != null && protocol.Adoptions.Any(adoption =>
            adoption.MemberOrchardId == orchardId
            && adoption.AdoptionStatus != ProtocolAdoptionStatus.Superseded
            && adoption.AssignedAt == protocol.ApprovedAt));

    public static IQueryable<VarietyLifecycle> Current(
        IQueryable<VarietyLifecycle> protocols, DateOnly today)
    {
        var effective = protocols.Where(protocol =>
            protocol.Status == ProtocolLifecycleStatus.Published && protocol.EffectiveDate <= today);
        return effective.Where(protocol => !effective.Any(other => other.Id != protocol.Id
            && other.VarietyId == protocol.VarietyId && other.EffectiveDate > protocol.EffectiveDate));
    }

    public static IQueryable<VarietyLifecycle> Conflicts(
        IQueryable<VarietyLifecycle> protocols, DateOnly today)
    {
        var effective = protocols.Where(protocol =>
            protocol.Status == ProtocolLifecycleStatus.Published && protocol.EffectiveDate <= today);
        return effective.Where(protocol => effective.Any(other => other.Id != protocol.Id
            && other.VarietyId == protocol.VarietyId
            && (other.EffectiveDate == protocol.EffectiveDate
                || other.ScopeType != protocol.ScopeType
                || protocol.Adoptions.Any(adoption => adoption.AssignedAt == protocol.ApprovedAt
                    && !other.Adoptions.Any(candidate => candidate.AssignedAt == other.ApprovedAt
                        && candidate.MemberOrchardId == adoption.MemberOrchardId))
                || other.Adoptions.Any(adoption => adoption.AssignedAt == other.ApprovedAt
                    && !protocol.Adoptions.Any(candidate => candidate.AssignedAt == protocol.ApprovedAt
                        && candidate.MemberOrchardId == adoption.MemberOrchardId)))));
    }
}
