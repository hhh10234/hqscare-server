using System.Text.Json;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class SeasonOperations
{
    private async Task<string?> CertificateAsync(CropSeason s, OperationInput x, List<Entry> entries,
        Entry? parent, CancellationToken ct)
    {
        if (s.Zone!.MemberOrchard!.OwnerId is not Guid member)
        {
            return null;
        }

        var scope = new ProductionScope(member, s.Zone.MemberOrchardId, s.ZoneId, s.VarietyId, x.DestinationId);
        if (x.Kind == "group")
        {
            return !string.IsNullOrWhiteSpace(x.GroupCode) && !string.IsNullOrWhiteSpace(x.Code)
                && !string.IsNullOrWhiteSpace(x.Detail) && x.From.HasValue && x.Through >= x.From &&
                !entries.Exists(e => e.Kind == "group" && e.Input.GroupCode == x.GroupCode && SameCode(e.Input.Code, x.Code)
                    && e.Input.From <= x.Through && e.Input.Through >= x.From)
                ? x.GroupCode : null;
        }

        var ledger = await CertificateLedgerAsync(s, entries, ct);
        if (x.Kind == "enroll")
        {
            return parent?.Kind == "group" && x.From >= parent.Input.From && x.Through <= parent.Input.Through
                && x.From <= x.Through && x.DestinationId != Guid.Empty && x.GroupCode == parent.Input.GroupCode &&
                !ledger.Overlaps(parent.Input.Code, x)
                ? JsonSerializer.Serialize(scope) : null;
        }

        if (x.Kind == "certificate")
        {
            return x.From.HasValue && x.Through >= x.From && x.DestinationId != Guid.Empty
                && !string.IsNullOrWhiteSpace(x.Code) && !string.IsNullOrWhiteSpace(x.Detail)
                && !ledger.Overlaps(x.Code, x)
                ? JsonSerializer.Serialize(scope) : null;
        }

        if (parent?.Kind is not ("certificate" or "enroll") || parent.Row.Snapshot != JsonSerializer.Serialize(scope))
        {
            return null;
        }

        if (x.Kind is "suspend" or "narrow")
        {
            return x.From >= parent.Input.From && x.Through <= parent.Input.Through && x.Through >= x.From
                ? parent.Row.Snapshot : null;
        }

        var lot = await db.Set<DeliveryLot>().Include(l => l.HarvestRecord).SingleOrDefaultAsync(l =>
            l.Id == x.SubjectId && l.CropSeasonId == s.Id && l.Status != DeliveryLotStatus.Cancelled, ct);
        if (lot?.HarvestRecord is not { } harvest || harvest.CropSeasonId != s.Id || harvest.ZoneId != s.ZoneId)
        {
            return null;
        }

        if (x.Kind == "confirm")
        {
            if (parent.Kind == "enroll" && !entries.Exists(e => e.Id == parent.Input.ParentId &&
                e.Kind == "group" && parent.Input.Through == e.Input.Through))
            {
                return null;
            }

            return actor.Id != parent.Row.RecordedBy && !string.IsNullOrWhiteSpace(x.Detail)
                && harvest.HarvestDate >= parent.Input.From && harvest.HarvestDate <= parent.Input.Through
                && !ledger.Restricted(parent, harvest.HarvestDate) && !ledger.Restricted(parent, lot.DeliveryDate)
                && lot.DeliveryDate > parent.Input.Through && x.From == lot.DeliveryDate
                ? lot.LotCode : null;
        }

        return JsonSerializer.Serialize(ledger.Decision(parent, scope, lot));
    }

    private static bool SameCode(string? left, string? right) =>
        !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right) &&
        string.Equals(left.Trim().Normalize(), right.Trim().Normalize(), StringComparison.OrdinalIgnoreCase);

    // The evidence form has free text, not an issuer identifier. A changed description, group,
    // reference, facility or request key cannot establish a second grant for the same site and crop.
    private sealed class CertificateLedger(List<Entry> entries)
    {
        private readonly Dictionary<Guid, Entry> _records = entries.ToDictionary(e => e.Id);

        private string? Code(Entry e) => e.Kind switch
        {
            "certificate" => e.Input.Code,
            "enroll" when e.Input.ParentId is Guid id && _records.TryGetValue(id, out var group)
                && group.Kind == "group" => group.Input.Code,
            _ => null
        };

        internal bool Overlaps(string? code, OperationInput input) => entries.Exists(e =>
            SameCode(code, Code(e)) && e.Input.From <= input.Through && e.Input.Through >= input.From);

        private IEnumerable<Entry> Restrictions(Entry parent) => entries.Where(e =>
            e.Kind is "suspend" or "narrow" && e.Input.ParentId is Guid id &&
            (id == parent.Id || (_records.TryGetValue(id, out var other) && SameCode(Code(parent), Code(other)))));

        private static bool InvalidPeriod(Entry e) =>
            e.Input.From is null || e.Input.Through is null || e.Input.Through < e.Input.From;

        internal bool Restricted(Entry parent, DateOnly date) =>
            Restrictions(parent).Any(e => e.Input.From <= date && e.Input.Through >= date);

        internal string? Status(Entry parent, DateOnly today)
        {
            if (parent.Kind is not ("certificate" or "enroll"))
            {
                return null;
            }
            if (string.IsNullOrWhiteSpace(Code(parent)) || InvalidPeriod(parent) || Restrictions(parent).Any(InvalidPeriod))
            {
                return "Unverified";
            }
            if (today < parent.Input.From || today > parent.Input.Through)
            {
                return today < parent.Input.From ? "Pending" : "Expired";
            }
            return Restricted(parent, today) ? "Restricted" : "Active";
        }

        internal CertificateDecision Decision(Entry parent, ProductionScope scope, DeliveryLot lot)
        {
            if (lot.HarvestRecord is not { } harvest || harvest.CropSeasonId != lot.CropSeasonId ||
                harvest.ZoneId != scope.ZoneId || lot.ZoneId != scope.ZoneId || lot.MemberOrchardId != scope.OrchardId ||
                lot.Status == DeliveryLotStatus.Cancelled || parent.Row.Snapshot != JsonSerializer.Serialize(scope) ||
                string.IsNullOrWhiteSpace(Code(parent)) || !parent.Input.From.HasValue || !parent.Input.Through.HasValue)
            {
                return new(false, false, false);
            }
            // Only this issuance supplies positive evidence. Related records can restrict it, never fill gaps.
            var restrictions = Restrictions(parent).ToList();
            if (restrictions.Exists(InvalidPeriod))
            {
                return new(false, false, false);
            }
            var periods = restrictions.Prepend(parent)
                .Select(e => new CertificatePeriod(parent.Id, scope, e.Input.From!.Value, e.Input.Through!.Value,
                    e.Kind is "suspend" or "narrow", e.Input.Reference)).ToList();
            var issuer = entries.FindLast(e => e.Kind == "confirm" && e.Input.ParentId == parent.Id
                && e.Input.SubjectId == lot.Id && e.Input.From == lot.DeliveryDate);
            return VietGapEvidencePolicy.Assess(scope, lot.Id, harvest.HarvestDate, lot.DeliveryDate,
                periods, issuer is null ? null : new IssuerConfirmation(parent.Id, lot.Id, lot.DeliveryDate, issuer.Input.Reference));
        }

        internal bool? CurrentClaim(Entry row, CropSeason season, Dictionary<Guid, DeliveryLot> lots)
        {
            if (row.Kind != "assess")
            {
                return null;
            }
            if (row.Input.ParentId is not Guid id || !_records.TryGetValue(id, out var parent) ||
                parent.Row.CropSeasonId != season.Id || row.Input.SubjectId is not Guid subject ||
                !lots.TryGetValue(subject, out var lot) || season.Zone!.MemberOrchard!.OwnerId is not Guid member)
            {
                return false;
            }
            var scope = new ProductionScope(member, season.Zone.MemberOrchardId, season.ZoneId,
                season.VarietyId, row.Input.DestinationId);
            return Decision(parent, scope, lot).MayClaim;
        }
    }

    private async Task<CertificateLedger> CertificateLedgerAsync(CropSeason s, List<Entry> entries, CancellationToken ct)
    {
        var records = entries.Where(e => e.Kind is "certificate" or "group" or "enroll" or "suspend" or "narrow" or "confirm").ToList();
        if (Cooperative)
        {
            var related = db.CropSeasons.Where(c => c.Id != s.Id && c.ZoneId == s.ZoneId && c.VarietyId == s.VarietyId);
            var rows = await db.Set<SeasonOperation>().AsNoTracking()
                .Where(e => (e.Kind == "certificate" || e.Kind == "enroll" || e.Kind == "suspend" || e.Kind == "narrow")
                    && related.Any(c => c.Id == e.CropSeasonId)).ToListAsync(ct);
            records.AddRange(rows.ConvertAll(Entry.Parse));
        }
        return new CertificateLedger(records);
    }

    private string? Catalog(CropSeason season, OperationInput x, List<Entry> entries, Entry? parent, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(x.Version) || entries.Exists(e => e.Kind == "publish" && e.Input.Version == x.Version))
        {
            return null;
        }

        if (x.Kind == "register")
        {
            if (x.Clauses is not { Count: > 0 } || x.From is null || x.Through < x.From ||
                x.Scope is not ("variety" or "group") || x.AssignedVerifierId is null ||
                x.Clauses.DistinctBy(c => c.Code.Trim(), StringComparer.OrdinalIgnoreCase).Count() != x.Clauses.Count ||
                x.Clauses.Any(c => c.Code.Trim() != c.Code) ||
                (x.Scope == "group" && (string.IsNullOrWhiteSpace(x.GroupCode) || !entries.Exists(e => e.Kind == "enroll"
                    && e.Input.GroupCode == x.GroupCode && e.Input.From <= today && e.Input.Through >= today))))
            {
                return null;
            }
            return JsonSerializer.Serialize(new { season.VarietyId, season.BaselineLifecycleId, x.Clauses, x.GroupCode });
        }

        if (x.Kind == "authorize")
        {
            return parent?.Kind == "register" && parent.Input.Version == x.Version &&
                parent.Input.From <= today && !(parent.Input.Through < today) &&
                actor.Id == parent.Input.AssignedVerifierId && actor.Id != parent.Row.RecordedBy &&
                !entries.Exists(e => e.Kind == "authorize" && e.Input.Version == x.Version)
                ? parent.Row.Snapshot : null;
        }

        var source = entries.Find(e => e.Kind == "register" && e.Input.Version == x.Version &&
            entries.Exists(a => a.Kind == "authorize" && a.Input.ParentId == e.Id));
        if (source is null || source.Input.From > today || source.Input.Through < today ||
            source.Row.Snapshot != JsonSerializer.Serialize(new { season.VarietyId, season.BaselineLifecycleId,
                source.Input.Clauses, source.Input.GroupCode }) ||
            (source.Input.Scope == "group" && !entries.Exists(e => e.Kind == "enroll" &&
                e.Input.GroupCode == source.Input.GroupCode && e.Input.From <= today && e.Input.Through >= today &&
                !entries.Exists(a => a.Input.ParentId == e.Id && a.Kind is "suspend" or "narrow" &&
                    a.Input.From <= today && a.Input.Through >= today))))
        {
            return null;
        }
        var expected = source.Input.Clauses!;
        var catalog = entries.Where(e => e.Kind == "criterion" && e.Input.Version == x.Version).ToArray();
        if (x.Kind == "criterion")
        {
            return expected.Any(c => c.Code == x.Code && c.Clause == x.Detail && c.Mandatory == x.Required)
                && x.From >= source.Input.From && (!source.Input.Through.HasValue || x.Through <= source.Input.Through)
                && !string.IsNullOrWhiteSpace(x.Code) && !string.IsNullOrWhiteSpace(x.Detail)
                && x.From.HasValue && !(x.Through < x.From)
                && !catalog.Any(e => string.Equals(e.Input.Code?.Trim(), x.Code.Trim(), StringComparison.OrdinalIgnoreCase))
                ? x.Code : null;
        }

        if (x.Kind == "evidence")
        {
            return parent?.Kind == "criterion" && parent.Input.Version == x.Version
                && !string.IsNullOrWhiteSpace(x.Detail) && x.Scope is "internal" or "external" or "exempt"
                ? parent.Input.Code : null;
        }

        var rules = catalog.Select(e => new CriterionRequirement(x.Version, e.Input.Code!, e.Input.From!.Value,
            e.Input.Through, e.Input.Detail!, e.Input.Reference, e.Input.Required)).ToList();
        var evidence = new List<CriterionEvidence>();
        foreach (var criterion in catalog)
        {
            var proof = entries.FindLast(e => e.Kind == "evidence" && e.Input.ParentId == criterion.Id);
            if (proof is not null)
            {
                var exempt = proof.Input.Scope == "exempt";
                evidence.Add(new CriterionEvidence(x.Version, criterion.Input.Code!, proof.Row.RecordedBy,
                    proof.Input.Detail!, exempt ? null : proof.Input.Reference, exempt ? proof.Input.Reference : null));
            }
        }

        var referenced = season.BaselineLifecycle!.Stages.SelectMany(stage => stage.SeasonalStages)
            .SelectMany(stage => stage.CareActions).Where(action => !string.IsNullOrWhiteSpace(action.VietGapCriterionCode))
            .Select(action => action.VietGapCriterionCode!).Distinct(StringComparer.Ordinal).ToArray();
        if (source.Input.Scope == "variety" && referenced.Any(code => !rules.Exists(rule => rule.Code == code)))
        {
            return null;
        }
        return rules.Count == expected.Count && expected.All(c => rules.Exists(r => r.Code == c.Code &&
            r.Clause == c.Clause && r.Mandatory == c.Mandatory)) && VietGapEvidencePolicy.CanPublish(x.Version, today, rules, evidence)
            ? JsonSerializer.Serialize(new { season.BaselineLifecycleId, season.VarietyId, source.Id, source.Input.Reference, source.Input.Scope, source.Input.GroupCode, referenced, rules, evidence }) : null;
    }

    private static bool Open(Entry e, IReadOnlyList<Entry> entries)
    {
        var last = entries.LastOrDefault(r => r.Input.ParentId == e.Id
            && r.Kind is "verify" or "reopen" or "release" or "close");
        return last is null || last.Kind == "reopen";
    }

    private async Task<string?> AuditAsync(OperationInput x, List<Entry> entries,
        Entry? parent, DateTimeOffset now, CancellationToken ct)
    {
        if (x.Kind == "audit")
        {
            var members = await db.Set<MemberOrchard>().Where(o => o.OwnerId != null && o.Status == OrchardStatus.Active)
                .OrderBy(o => o.Id).Select(o => new AuditSite(o.OwnerId!.Value, o.Id, o.OrchardName)).ToListAsync(ct);
            return members.Count > 0 ? JsonSerializer.Serialize(members) : null;
        }

        if (parent?.Kind == "audit")
        {
            var sites = JsonSerializer.Deserialize<List<AuditSite>>(parent.Row.Snapshot)!;
            var inspected = entries.Where(e => e.Kind == "inspect" && e.Input.ParentId == parent.Id)
                .Select(e => e.Input.SubjectId).ToHashSet();
            if (x.Kind == "inspect")
            {
                return sites.Find(site => site.Site == x.SubjectId && !inspected.Contains(site.Site))?.Name;
            }

            if (x.Kind == "finding")
            {
                return x.AssignedVerifierId.HasValue && !string.IsNullOrWhiteSpace(x.Detail)
                    && x.Severity is "minor" or "major" or "critical" && !(x.Through < now.ToVietnamDate())
                    && (x.Severity != "critical" || x.Required)
                    && !string.IsNullOrWhiteSpace(x.Code) && sites.Exists(site => site.Site == x.SubjectId)
                    && (!x.Through.HasValue || !string.IsNullOrWhiteSpace(x.Scope)) ? x.Code : null;
            }

            if (x.Kind == "coverage")
            {
                var findings = entries.Where(e => e.Kind == "finding" && e.Input.ParentId == parent.Id && Open(e, entries))
                    .Select(e => new AssessmentFinding(e.Id, e.Input.HandlerId ?? e.Row.RecordedBy, e.Input.AssignedVerifierId!.Value,
                        e.Input.Required, e.Input.Through, e.Input.Scope, null)).ToArray();
                return JsonSerializer.Serialize(VietGapReviewPolicy.Coverage(sites.Select(a => (a.Member, a.Site)).ToHashSet(),
                    sites.Where(a => inspected.Contains(a.Site)).Select(a => (a.Member, a.Site)).ToHashSet(),
                    findings, now.ToVietnamDate()));
            }
        }

        if (parent?.Kind != "finding")
        {
            return null;
        }

        var open = Open(parent, entries);
        var latest = entries.FindLast(e => e.Input.ParentId == parent.Id && e.Kind is "correct" or "verify" or "reopen");
        return x.Kind switch
        {
            "correct" when open && actor.Id == (parent.Input.HandlerId ?? parent.Row.RecordedBy) && !string.IsNullOrWhiteSpace(x.Detail) => x.Detail,
            "verify" when open && latest?.Kind == "correct" && Review(parent, x, now).IsValidFor(parent.Id, parent.Input.HandlerId ?? parent.Row.RecordedBy) => x.Reference,
            "reopen" when !open && parent.Input.AssignedVerifierId == actor.Id => x.Reference,
            _ => null
        };
    }

    private sealed record AuditSite(Guid Member, Guid Site, string Name);

    private IndependentReview Review(Entry subject, OperationInput input, DateTimeOffset now) =>
        new(subject.Id, subject.Input.AssignedVerifierId.GetValueOrDefault(), actor.Id, subject.Input.HandlerId ?? subject.Row.RecordedBy,
            input.Reference, now);
}
