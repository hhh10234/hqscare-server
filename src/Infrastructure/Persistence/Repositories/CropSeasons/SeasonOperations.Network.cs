using System.Text.Json;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class SeasonOperations
{
    private sealed record Lot(Guid Id, Guid Season, string Code, decimal Kg, Guid Zone, Guid? Harvest);
    private sealed record TraceReport(List<TraceNode> Nodes, List<Investigation> Investigations, List<OperationOption> Sources);

    private sealed class Network(List<Lot> lots, List<Entry> events)
    {
        internal readonly LotTraceability Graph = new(lots.ToDictionary(l => l.Id, l => l.Kg));
        internal readonly Dictionary<Guid, Lot> Lots = lots.ToDictionary(l => l.Id);
        internal readonly List<Entry> Events = events;
        internal readonly HashSet<Guid> Blocked = [];
        internal readonly HashSet<Guid> Retired = [];
        internal readonly HashSet<Guid> Incomplete = [];

        internal HashSet<Guid> Roots(Guid id) => Graph.Sources(id).Append(id).Where(Lots.ContainsKey).ToHashSet();

        internal HashSet<Guid> Exposed(Guid id) =>
            Graph.AffectedLots(id).Append(id).SelectMany(node => Roots(node)).ToHashSet();

        internal RecallPart[] Parts(Guid id) => Graph.AffectedParts(id, Retired)
            .OrderBy(p => p.DeliveryId).ThenBy(p => p.NodeId).ToArray();
    }

    internal static async Task<bool> HasTraceAsync(ApplicationDbContext context, Guid lot, Guid season, CancellationToken ct)
    {
        if (!await context.Set<SeasonOperation>().AnyAsync(e => e.Kind == "move" || e.Kind == "recall" || e.Kind == "alert" || e.Kind == "assess" || e.Kind == "confirm", ct))
        {
            return false;
        }
        var claims = await context.Set<SeasonOperation>().AsNoTracking()
            .Where(e => e.Kind == "assess" || e.Kind == "confirm").ToListAsync(ct);
        if (claims.Exists(e => Entry.Parse(e).Input.SubjectId == lot))
        {
            return true;
        }
        var net = await NetworkAsync(context, ct, [lot]);
        // A late application is not in the original snapshot. Keep its delivery available for investigation.
        foreach (var alert in net.Events.Where(e => e.Kind == "alert" && e.Input.Scope == "product" && Open(e, net.Events)))
        {
            if (alert.Input.SubjectId is Guid product && await ExposedSeasons(context, product).ContainsAsync(season, ct))
            {
                return true;
            }
        }
        return net.Events.Exists(e => e.Kind == "investigate" && e.Input.SubjectId == lot)
            || net.Events.Exists(e => e.Kind is "alert" or "reconcile" &&
            JsonSerializer.Deserialize<AlertScope>(e.Row.Snapshot)!.Delivered?.ContainsKey(lot) == true)
            || net.Blocked.Contains(lot) || net.Retired.Contains(lot) || net.Graph.AffectedLots(lot).Count > 0;
    }

    private static async Task<Network> NetworkAsync(ApplicationDbContext context, CancellationToken ct, Guid[]? requested = null)
    {
        var rows = await context.Set<SeasonOperation>().AsNoTracking().Where(e => e.Kind == "move" ||
            e.Kind == "recall" || e.Kind == "close" || e.Kind == "alert" || e.Kind == "release" ||
            e.Kind == "investigate" || e.Kind == "reconcile").OrderBy(e => e.Sequence).ToListAsync(ct);
        var events = rows.ConvertAll(Entry.Parse);
        var candidates = context.DeliveryLots.AsNoTracking();
        if (requested is not null)
        {
            var relevant = events.Where(e => e.Kind == "move").Select(e => e.Input.SubjectId.GetValueOrDefault())
                .Concat(requested).Distinct().ToArray();
            candidates = candidates.Where(l => relevant.Contains(l.Id));
        }
        var lots = await candidates.Where(l => l.Status != DeliveryLotStatus.Cancelled &&
            l.DeliveredQuantity > 0 && (l.SupplyRequestItem!.ContractItem!.Unit!.Code == "KG" ||
            l.SupplyRequestItem.ContractItem.Unit.Name == "Kilogram" || l.SupplyRequestItem.ContractItem.Unit.Name == "kg"))
            .Select(l => new Lot(l.Id, l.CropSeasonId, l.LotCode, l.DeliveredQuantity, l.ZoneId, l.HarvestRecordId)).ToListAsync(ct);
        var net = new Network(lots, events);
        foreach (var move in events.Where(e => e.Kind == "move"))
        {
            var x = move.Input;
            var destination = x.DestinationId ?? move.Id;
            // A merge must reference an existing split. Reconstruct available edges for
            // investigation, but never present a surviving portion as a complete batch.
            if (x.DestinationId.HasValue && net.Graph.AvailableKg(destination) is null)
            {
                net.Incomplete.Add(destination);
            }
            if (x.SubjectId is not Guid source || x.Kilograms is not decimal kilograms ||
                !net.Graph.TryRecord(new LotMovement(move.Id, source, destination, kilograms), x.SourceId))
            {
                net.Incomplete.Add(destination);
                if (x.SubjectId.HasValue)
                {
                    net.Incomplete.Add(x.SubjectId.Value);
                }
            }
        }
        // A failed historical edge may leave a plausible partial graph. Quarantine its descendants too.
        foreach (var invalid in net.Incomplete.ToArray())
        {
            net.Incomplete.UnionWith(net.Graph.AffectedLots(invalid));
        }
        net.Blocked.UnionWith(net.Incomplete);
        foreach (var e in events.Where(e => e.Kind == "recall" || (e.Kind == "alert" && e.Input.Scope == "lot")))
        {
            var id = e.Input.SubjectId!.Value;
            if (Open(e, events))
            {
                net.Blocked.UnionWith(net.Exposed(id));
                net.Blocked.Add(id);
                if (e.Kind == "recall")
                {
                    net.Blocked.UnionWith(RecallTotals(e.Row.Snapshot).Keys);
                }
            }
            else if (e.Kind == "recall")
            {
                net.Retired.Add(id);
                net.Retired.UnionWith(net.Graph.AffectedLots(id));
            }
        }
        foreach (var alert in events.Where(e => e.Kind == "alert" && Open(e, events)))
        {
            if (AlertDetails(alert, events).Delivered is { } delivered)
            {
                net.Blocked.UnionWith(delivered.Keys);
            }
        }
        return net;
    }

    private static AlertScope AlertDetails(Entry alert, List<Entry> events)
    {
        var record = events.Find(e => e.Kind == "reconcile" && e.Input.ParentId == alert.Id) ?? alert;
        return JsonSerializer.Deserialize<AlertScope>(record.Row.Snapshot)!;
    }

    internal static async Task<HashSet<Guid>> HeldLotsAsync(ApplicationDbContext context, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0 || !await context.Set<SeasonOperation>().AnyAsync(e => e.Kind == "alert" || e.Kind == "recall" || e.Kind == "move", ct))
        {
            return [];
        }
        var net = await NetworkAsync(context, ct, ids);
        await ApplyHoldsAsync(context, net, ct);
        net.Blocked.UnionWith(net.Retired);
        net.Blocked.IntersectWith(ids);
        return net.Blocked;
    }

    private static async Task ApplyHoldsAsync(ApplicationDbContext context, Network net, CancellationToken ct)
    {
        var seasons = net.Lots.Values.Select(l => l.Season).Distinct().ToArray();
        var blockedSeasons = await HeldAsync(context, seasons, ct);
        blockedSeasons.UnionWith(await context.Set<DeliveryHold>().Where(h => h.ReleasedAt == null)
            .Select(h => h.CropSeasonId).ToListAsync(ct));
        foreach (var root in net.Lots.Values.Where(l => blockedSeasons.Contains(l.Season)))
        {
            net.Blocked.UnionWith(net.Exposed(root.Id));
        }
    }

    private async Task<Dictionary<Guid, PhiAssessmentStatus>> SourceSafetyAsync(
        Network net, IEnumerable<Guid> roots, CancellationToken ct)
    {
        var targets = roots.Distinct().Select(id => net.Lots[id])
            .Select(l => new PhiAssessmentTarget(l.Season, l.Zone, l.Harvest, l.Id, null)).ToArray();
        var assessments = await phi.AssessBatchAsync(targets, ct);
        var status = new Dictionary<Guid, PhiAssessmentStatus>();
        foreach (var target in targets)
        {
            var id = target.DeliveryLotId!.Value;
            var decision = assessments[target];
            status[id] = decision.Status;
            if (decision.HasActiveSafetyHold)
            {
                net.Blocked.Add(id);
            }
        }
        return status;
    }

    private static PhiAssessmentStatus TraceStatus(Network net, Guid node, HashSet<Guid> roots,
        Dictionary<Guid, PhiAssessmentStatus> status)
    {
        if (roots.Any(id => status.TryGetValue(id, out var value) && value == PhiAssessmentStatus.Violation))
        {
            return PhiAssessmentStatus.Violation;
        }
        return roots.Count > 0 && !net.Incomplete.Contains(node) &&
            roots.All(id => status.TryGetValue(id, out var value) && value == PhiAssessmentStatus.Compliant)
            ? PhiAssessmentStatus.Compliant : PhiAssessmentStatus.InsufficientEvidence;
    }

    private async Task<TraceReport> TraceReportAsync(Guid seasonId, CancellationToken ct)
    {
        if (!Cooperative)
        {
            return new([], [], []);
        }

        var net = await NetworkAsync(db, ct);
        var nodes = new List<TraceNode>();
        var other = new List<OperationOption>();
        var investigations = new List<Investigation>();
        var status = await SourceSafetyAsync(net, net.Lots.Keys, ct);
        var names = net.Lots.Values.ToDictionary(l => l.Id, l => l.Code);
        foreach (var move in net.Events.Where(e => e.Kind == "move"))
        {
            names.TryAdd(move.Input.DestinationId ?? move.Id, move.Input.Reference);
        }
        foreach (var (id, name) in names)
        {
            var roots = net.Roots(id);
            var safety = TraceStatus(net, id, roots, status);
            var held = net.Retired.Contains(id) || net.Blocked.Contains(id) || roots.Overlaps(net.Blocked);
            var available = net.Retired.Contains(id) ? 0 : net.Graph.AvailableKg(id) ?? 0;
            if (roots.Any(r => net.Lots[r].Season == seasonId))
            {
                nodes.Add(new TraceNode(id, name, available, held, roots.ToArray(), safety));
            }
            else if (net.Lots.ContainsKey(id) && !held && safety == PhiAssessmentStatus.Compliant && available > 0)
            {
                other.Add(new OperationOption(id, $"{name} · {available} kg"));
            }
        }

        foreach (var alert in net.Events.Where(e => e.Kind == "alert" && e.Row.CropSeasonId == seasonId && Open(e, net.Events)))
        {
            var affected = await InvestigationsAsync(alert, net.Events, ct, net) ?? [];
            foreach (var item in affected)
            {
                investigations.Add(new Investigation(alert.Id, item.Key, item.Value,
                    net.Events.Exists(e => e.Kind == "investigate" && e.Input.ParentId == alert.Id && e.Input.SubjectId == item.Key)));
            }
        }
        return new(nodes, investigations, other);
    }
}
