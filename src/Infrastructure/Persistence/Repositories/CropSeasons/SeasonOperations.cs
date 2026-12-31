using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.Operations;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class SeasonOperations(ApplicationDbContext db, ICurrentUser actor, TimeProvider clock, IPhiComplianceQueries phi)
    : ISeasonOperations
{
    private sealed record Entry(SeasonOperation Row, OperationInput Input)
    {
        internal Guid Id => Row.RequestId;
        internal string Kind => Row.Kind;
        internal static Entry Parse(SeasonOperation row) =>
            new(row, JsonSerializer.Deserialize<OperationInput>(row.Payload) ?? throw new InvalidDataException());
    }

    private bool Cooperative => actor.IsInRole(Roles.CooperativeRepresentative);
    private static Result<OperationReceipt> Reject() => Result.Failure<OperationReceipt>(OperationErrors.Conflict);
    private static Result<OperationReceipt> Missing() => Result.Failure<OperationReceipt>(OperationErrors.Missing);

    private async Task<CropSeason?> SeasonAsync(Guid id, CancellationToken ct)
    {
        var role = Cooperative ? Roles.CooperativeRepresentative : Roles.OrchardOwner;
        if (!actor.IsInRole(role) || !await db.Users.AnyAsync(u => u.Id == actor.Id && u.IsActive
            && !u.IsDeleted && u.Role == role, ct))
        {
            return null;
        }

        var cooperative = Cooperative;
        return await db.CropSeasons.Include(s => s.Zone).ThenInclude(z => z!.MemberOrchard)
            .Include(s => s.BaselineLifecycle).ThenInclude(v => v!.Stages).ThenInclude(l => l.SeasonalStages).ThenInclude(st => st.CareActions)
            .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
            .Include(s => s.Stages).ThenInclude(st => st.Reviews)
            .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares).ThenInclude(e => e.CareAction)
            .AsSplitQuery().SingleOrDefaultAsync(s => s.Id == id && (cooperative || s.Zone!.MemberOrchard!.OwnerId == actor.Id), ct);
    }

    private async Task<List<Entry>> HistoryAsync(Guid id, CancellationToken ct)
    {
        var coop = Cooperative;
        var rows = await db.Set<SeasonOperation>().AsNoTracking()
            .Where(e => (e.CropSeasonId == id || (coop && e.Kind == "group")) && (coop ? e.Kind != "sale" && e.Kind != "opening" :
                e.Kind == "feedback" || e.Kind == "accept" || e.Kind == "decline" || e.Kind == "receipt" || e.Kind == "reschedule"
                || e.Kind == "sale" || e.Kind == "propose" || e.Kind == "approve" || e.Kind == "execute"))
            .OrderBy(e => e.Sequence).ToListAsync(ct);
        return rows.ConvertAll(Entry.Parse);
    }

    private IQueryable<User> Reviewers => db.Users.Where(u => u.Role == Roles.CooperativeRepresentative
        && u.IsActive && !u.IsDeleted && u.Id != actor.Id);

    public async Task<Result<SeasonWorkspace>> ReadAsync(Guid seasonId, CancellationToken ct)
    {
        var s = await SeasonAsync(seasonId, ct);
        if (s?.Zone?.MemberOrchard is null)
        {
            return Result.Failure<SeasonWorkspace>(OperationErrors.Missing);
        }

        var state = await PreviewAsync(s, clock.GetUtcNow().ToVietnamDate(), ct);
        var entries = await HistoryAsync(seasonId, ct);
        var orchard = s.Zone.MemberOrchardId;
        List<HarvestRecord> harvests = Cooperative ? [] : await db.Set<HarvestRecord>().Where(h => h.CropSeasonId == seasonId).ToListAsync(ct);
        var deliveries = await db.Set<DeliveryLot>().Include(l => l.HarvestRecord).Where(l => l.CropSeasonId == seasonId
            && l.Status != DeliveryLotStatus.Cancelled).ToListAsync(ct);
        var blocked = await HeldAsync(db, [seasonId], ct);
        var report = await TraceReportAsync(s.Id, ct);
        List<OperationOption> grades = Cooperative ? [] : await db.Set<HarvestGrade>().Where(g => g.MemberOrchardId == orchard
            && g.VarietyId == s.VarietyId && g.Status == HarvestGradeStatus.Active)
            .Select(g => new OperationOption(g.Id, g.GradeName)).ToListAsync(ct);
        string Material(CareAction? action)
        {
            if (action?.DefaultInputProductId is not Guid product || action.DefaultQuantity is not decimal quantity)
            {
                return string.Empty;
            }
            if (!state.Products.TryGetValue(product, out var item))
            {
                return $" · {product} × {quantity} · —";
            }
            var amount = !Cooperative && item.WeightedAverageCost is decimal cost
                ? $" · ≈ {quantity * cost:N0} VND" : string.Empty;
            return $" · {item.ItemName} × {quantity} {item.StockUnit?.Code}{amount}";
        }
        var protocols = state.Targets.Select(p => new OperationOption(p.Id, $"{p.ProtocolName} v{p.Version}")).ToList();
        var actions = state.Targets.SelectMany(p => p.Stages.SelectMany(l => l.SeasonalStages.SelectMany(stage =>
            stage.CareActions.Select(a => new OperationAction(a.Id, p.Id,
                $"{l.StageName} / {stage.StageName} / {a.CareType} · {a.RecommendedDosage} {a.Instructions}{Material(a)}"))))).ToList();
        actions.AddRange(s.Stages.OrderBy(stage => stage.StageOrder).SelectMany(stage =>
            stage.ExpectedCares.Select(care => new OperationAction(care.CareActionId, s.BaselineLifecycleId,
                $"{stage.StageName} / {care.CareAction?.CareType} · {care.ExpectedDate:yyyy-MM-dd} · {care.ComplianceStatus}{Material(care.CareAction)}"))));
        var tasks = state.Tasks.Select(t => new OperationTask(t.Id, t.Status.ToString(),
            $"{t.TaskType} · {t.ExecutionDate:yyyy-MM-dd} · {(Cooperative ? null : t.WorkInstructions)} · {string.Join(", ", t.Resources.Select(r => $"{r.InventoryItemId} × {r.PlannedQuantity} / {r.ActualQuantityUsed}"))}", t.Status is CareTaskStatus.Scheduled or CareTaskStatus.PendingScheduling,
            t.Status is CareTaskStatus.PendingScheduling or CareTaskStatus.Scheduled or CareTaskStatus.InProgress)).ToList();
        var activeOrder = s.Stages.FirstOrDefault(st => st.Status == CropSeasonStageStatus.Active)?.StageOrder
            ?? s.BaselineLifecycle?.Stages.SelectMany(l => l.SeasonalStages).FirstOrDefault(st => st.Id == s.InitialSeasonalStageId)?.StageOrder;
        var lifecycleOrder = s.BaselineLifecycle?.Stages.FirstOrDefault(l => l.Id == s.CurrentLifecycleStageId)?.StageOrder;
        var due = state.Targets.SelectMany(p => p.Stages.Where(l => l.StageOrder == lifecycleOrder))
            .SelectMany(l => l.SeasonalStages.Where(st => st.StageOrder == activeOrder))
            .SelectMany(st => st.CareActions.Where(a => a.Recurrence == CareActionRecurrence.OneTime))
            .Select(a => new OperationOption(a.Id, a.CareType.ToString())).ToList();
        var mandatory = s.Stages.SelectMany(st => st.ExpectedCares)
            .Where(c => c.EnforcementLevel == CareEnforcementLevel.Mandatory).ToList();
        var ledger = await CertificateLedgerAsync(s, entries, ct);
        var today = clock.GetUtcNow().ToVietnamDate();
        var lots = deliveries.ToDictionary(l => l.Id);
        var history = entries.AsEnumerable().Reverse().Select(e => new OperationRow(e.Id, e.Kind, e.Row.RecordedAt,
            e.Input.Reference, e.Kind == "reschedule" ? s.CarePlan?.Adjustments
                .FirstOrDefault(a => a.Id.ToString() == e.Row.Snapshot)?.ApprovalStatus.ToString() ?? e.Row.Snapshot
                : e.Kind == "feedback" ? entries.Find(r => r.Input.ParentId == e.Id && r.Kind is "accept" or "decline")?.Kind
                    ?? (e.Row.Snapshot == Convert.ToBase64String(s.RowVersion) ? "pending" : "stale") : e.Row.Snapshot, e.Input.ParentId, e.Input.SubjectId, e.Input.Version, e.Input.Code,
            e.Input.From, e.Input.Through, e.Input.Kilograms, e.Input.AssignedVerifierId == actor.Id, e.Input.Detail,
            e.Input.Severity, (e.Input.HandlerId ?? e.Row.RecordedBy) == actor.Id, e.Input.GroupCode,
            e.Input.Scope, e.Input.Required, e.Input.DestinationId)
            {
                CertificateStatus = ledger.Status(e, today),
                CurrentMayClaim = ledger.CurrentClaim(e, s, lots)
            }).ToList();
        var label = $"{s.BaselineLifecycle?.ProtocolName} v{s.BaselineLifecycle?.Version}";
        if (!Cooperative)
        {
            label += state.Expenses is decimal cost ? $" · {cost:N0} VND" : " · —";
        }

        return Result.Success(new SeasonWorkspace(s.SeasonName, Cooperative, state.Revision, label, protocols,
            actions, tasks, Cooperative ? await Reviewers.Select(u => new OperationOption(u.Id, u.FullName)).ToListAsync(ct) : [],
            harvests.Select(h => new OperationOption(h.Id, $"{h.HarvestDate:yyyy-MM-dd} · {h.TotalHarvestedQuantity} kg")).ToList(),
            deliveries.Select(l => new OperationOption(l.Id, $"{l.LotCode} · {l.DeliveredQuantity} kg")).ToList(),
            grades, Cooperative ? await db.Set<InputProduct>().Select(p => new OperationOption(p.Id, p.ProductName)).ToListAsync(ct) : [],
            history, Cooperative ? null : await db.Set<RevenueTransaction>().Where(t => t.CropSeasonId == seasonId)
                .SumAsync(t => t.Amount, ct), blocked.Contains(seasonId)
                || await db.Set<DeliveryHold>().AnyAsync(h => h.CropSeasonId == seasonId && h.ReleasedAt == null, ct),
            Cooperative ? report.Nodes : [], Cooperative ? report.Investigations : [],
            Cooperative ? report.Sources : [], due,
            mandatory.Count(c => c.ComplianceStatus == ExpectedCareComplianceStatus.Verified), mandatory.Count, Cooperative ? await Successors.Select(u => new OperationOption(u.Id, u.FullName)).ToListAsync(ct) : []));
    }

    public async Task<Result<OperationReceipt>> RecordAsync(Guid seasonId, OperationInput input, CancellationToken ct)
    {
        // A merge may be issued from either season. Take the transaction-owned lock before
        // reading the shared event ranges to avoid lock conversion races between season writers.
        if (db.Database.IsSqlServer() && input.Kind is "move" or "recall" or "contact" or "receive" or "close" or "certificate"
            or "group" or "enroll" or "suspend" or "narrow" or "confirm" or "assess")
        {
            var acquired = await db.Database.SqlQueryRaw<int>("""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = 'SeasonOperations:trace-and-certificates',
                     @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
                SELECT @result AS [Value];
                """).ToListAsync(ct);
            if (acquired.Single() < 0)
            {
                return Reject();
            }
        }
        var s = await SeasonAsync(seasonId, ct);
        if (Cooperative == (input.Kind is "sale" or "execute" or "propose" or "receipt" or "feedback" or "reschedule"))
        {
            return Result.Failure<OperationReceipt>(Error.Forbidden("Auth.Forbidden", "The role cannot perform this operation."));
        }

        if (s?.Zone?.MemberOrchard is null)
        {
            return Missing();
        }

        var payload = JsonSerializer.Serialize(input);
        var prior = await db.Set<SeasonOperation>().SingleOrDefaultAsync(e => e.RequestId == input.RequestId, ct);
        if (prior is not null)
        {
            if (prior.CropSeasonId != seasonId || prior.RecordedBy != actor.Id || JsonSerializer.Serialize(Entry.Parse(prior).Input) != payload)
            {
                return Reject();
            }
            if (input.Kind == "assess")
            {
                var history = await HistoryAsync(seasonId, ct);
                var current = await CertificateAsync(s, input, history, history.Find(e => e.Id == input.ParentId), ct);
                if (current != prior.Snapshot)
                {
                    return Reject();
                }
            }
            return Receipt(prior);
        }

        if (input.AssignedVerifierId is Guid reviewer && !await Reviewers.AnyAsync(u => u.Id == reviewer, ct))
        {
            return Reject();
        }

        if ((input.SourceId.HasValue && input.Kind != "move") ||
            (input.Kind == "recall" && input.DestinationId.HasValue) ||
            (input.HandlerId.HasValue && (input.Kind != "finding" || input.HandlerId == input.AssignedVerifierId ||
            !await Reviewers.AnyAsync(u => u.Id == input.HandlerId, ct))) ||
            (input.Clauses is not null && input.Kind != "register") ||
            (input.Dates is not null && input.Kind != "propose"))
        {
            return Reject();
        }
        var now = clock.GetUtcNow();
        var today = now.ToVietnamDate();
        var entries = await HistoryAsync(seasonId, ct);
        var parent = entries.Find(e => e.Id == input.ParentId);
        string? outcome = input.Kind switch
        {
            "handover" => await HandoverAsync(s, input, now, ct),
            "receipt" or "feedback" or "accept" or "decline" or "reschedule" =>
                await FeedbackAsync(s, input, entries, parent, now, ct),
            "sale" => await SaleAsync(s, input, today, ct),
            "propose" or "approve" or "execute" => await TransitionAsync(s, input, entries, parent, now, ct),
            "group" or "enroll" or "narrow" or "certificate" or "suspend" or "confirm" or "assess" => await CertificateAsync(s, input, entries, parent, ct),
            "register" or "authorize" or "criterion" or "evidence" or "publish" => Catalog(s, input, entries, parent, today),
            "audit" or "inspect" or "finding" or "correct" or "verify" or "reopen" or "coverage" =>
                await AuditAsync(input, entries, parent, now, ct),
            "alert" or "release" or "reconcile" or "investigate" or "move" or "recall" or "contact" or "receive" or "close" =>
                await TraceAsync(s, input, entries, parent, now, ct),
            _ => null
        };
        if (outcome is null)
        {
            return Reject();
        }

        var row = SeasonOperation.Record(s.Id, input.RequestId, actor.Id, now, input.Kind, payload, outcome);
        db.Set<SeasonOperation>().Add(row);
        return Receipt(row);
    }

    private static Result<OperationReceipt> Receipt(SeasonOperation row) =>
        Result.Success(new OperationReceipt(row.RequestId, row.Kind, row.RecordedAt, row.Snapshot));

    private async Task<string?> SaleAsync(CropSeason s, OperationInput x, DateOnly today, CancellationToken ct)
    {
        if (s.Status != CropSeasonStatus.Active || x.From is not DateOnly day || day < s.StartDate
            || day > s.EndDate || day > today || x.Amount is not decimal amount
            || !Enum.TryParse<RevenueSource>(x.Code, out var source) || !Enum.IsDefined(source)
            || source.ToString() != x.Code || x.SubjectId == Guid.Empty)
        {
            return null;
        }

        var grade = x.SubjectId is Guid id ? await db.Set<HarvestGrade>().SingleOrDefaultAsync(g => g.Id == id, ct) : null;
        var result = RevenueTransaction.Create(s.Id, s.ZoneId, source, amount, day, s,
            x.Kilograms, x.SubjectId, x.UnitPrice, x.Reference, x.Detail, grade);
        if (result.IsFailure)
        {
            return null;
        }

        db.Set<RevenueTransaction>().Add(result.Value);
        return $"{amount:0.##} VND · {source}";
    }
}
