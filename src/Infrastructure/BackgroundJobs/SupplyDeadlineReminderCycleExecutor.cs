using System.Globalization;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.BackgroundJobs;

// JOB-06 (GBR-144, AMENDMENT-v0.8 B5). Each reminder carries a deduplication key, so a restart on the same day sends nothing twice.
// Messages are fixed English templates (GBR-135). The numbers below are the processing steps of JOB-06 in Report 3.
public sealed class SupplyDeadlineReminderCycleExecutor(ApplicationDbContext db)
{
    public const int MaxResponseReminders = 3;

    public async Task<int> RunAsync(DateOnly today, DateTimeOffset now, CancellationToken ct)
    {
        var day = today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var pending = new List<(Notification Notice, Action? OnSent)>();

        // 1. Orchards that have not committed, one day before the response deadline of an item still open for registration.
        var tomorrow = today.AddDays(1);
        var uncommitted = await (
            from item in db.SupplyRequestItems
            where item.ResponseDeadline == tomorrow && item.OrchardSupplyRequest!.Status == SupplyRequestStatus.Published &&
                item.OrchardSupplyRequest.RegistrationClosedAt == null
            from orchard in db.MemberOrchards
            where orchard.Status == OrchardStatus.Active && orchard.OwnerId != null &&
                !db.OutputCommitments.Any(c => c.DeletedAt == null && c.MemberOrchardId == orchard.Id && c.SupplyRequestItemId == item.Id)
            select new { ItemId = item.Id, item.OrchardSupplyRequest!.RequestCode, OwnerId = orchard.OwnerId!.Value, OrchardId = orchard.Id })
            .ToListAsync(ct);
        foreach (var x in uncommitted)
        {
            pending.Add((Notification.Create(x.OwnerId, "CommitmentDeadlineReminder",
                $"Supply request {x.RequestCode} closes for commitments tomorrow.", now, "SupplyRequestItem", x.ItemId,
                $"supply:commitment-due:{x.ItemId:N}:{x.OrchardId:N}"), null));
        }

        // 2. Orchards that have not delivered their accepted allocation, two days before the delivery deadline. The key carries the
        // day, so a deadline moved after a reminder is announced again.
        var inTwoDays = today.AddDays(2);
        var undelivered = await db.ContractAllocations
            .Where(a => a.AcceptedQuantity > 0m && a.SupplyRequestItem!.DeliveryDeadline == inTwoDays && a.MemberOrchard!.OwnerId != null &&
                a.SupplyRequestItem.ContractItem!.OutputContract!.Status == OutputContractStatus.Open &&
                (db.DeliveryLots.Where(l => l.MemberOrchardId == a.MemberOrchardId && l.SupplyRequestItemId == a.SupplyRequestItemId &&
                        l.SupplementaryRequestId == null && l.Status != DeliveryLotStatus.Cancelled)
                    .Sum(l => (decimal?)l.DeliveredQuantity) ?? 0m) < a.AcceptedQuantity)
            .Select(a => new { a.Id, OwnerId = a.MemberOrchard!.OwnerId!.Value }).ToListAsync(ct);
        foreach (var x in undelivered)
        {
            pending.Add((Notification.Create(x.OwnerId, "DeliveryDeadlineReminder",
                "Your accepted allocation is not fully delivered and the delivery deadline is in 2 days.", now, "ContractAllocation", x.Id,
                $"supply:delivery-due:{x.Id:N}:{inTwoDays:yyyyMMdd}"), null));
        }

        // 3. The cooperative, once a contract item is past its delivery deadline without enough accepted quantity.
        var overdue = await db.ContractItems
            .Where(i => i.DeliveryDeadline < today && i.OutputContract!.Status == OutputContractStatus.Open &&
                (db.DeliveryLots.Where(l => l.SupplyRequestItem!.ContractItemId == i.Id && l.Status == DeliveryLotStatus.Inspected)
                    .Sum(l => l.AcceptedQuantity) ?? 0m) < i.RequiredQuantity)
            .Select(i => new { i.Id, i.OutputContract!.ContractCode }).ToListAsync(ct);
        // UC-101: a delivery tranche past its deadline while the net shipped quantity does not cover it yet.
        var yesterday = today.AddDays(-1);
        var scheduled = await db.ContractItems.AsNoTracking().Include(i => i.DeliveryTranches).Include(i => i.OutputContract)
            .Where(i => i.OutputContract!.Status == OutputContractStatus.Open && i.DeliveryTranches.Any(t => t.Deadline <= yesterday)).ToListAsync(ct);
        var lateTranches = scheduled.SelectMany(i => i.DeliveryTranches.Where(t => t.Deadline < today &&
                i.QuantityDeliveredToBuyer < i.DeliveryTranches.Where(p => p.Sequence <= t.Sequence).Sum(p => p.Quantity))
            .Select(t => new { ItemId = i.Id, i.OutputContract!.ContractCode, t.Sequence, t.Deadline })).ToArray();
        if (overdue.Count > 0 || lateTranches.Length > 0)
        {
            var representatives = await db.Users.AsNoTracking()
                .Where(u => u.IsActive && !u.IsDeleted && u.Role == Roles.CooperativeRepresentative).Select(u => u.Id).ToListAsync(ct);
            foreach (var item in overdue)
            {
                foreach (var user in representatives)
                {
                    pending.Add((Notification.Create(user, "ContractItemDeliveryOverdue",
                        $"An item of contract {item.ContractCode} is past its delivery deadline without enough accepted quantity.", now, "ContractItem", item.Id,
                        $"supply:item-overdue:{item.Id:N}:{user:N}"), null));
                }
            }
            foreach (var tranche in lateTranches)
            {
                foreach (var user in representatives)
                {
                    pending.Add((Notification.Create(user, "DeliveryTrancheOverdue",
                        $"Delivery tranche {tranche.Sequence} of contract {tranche.ContractCode} is past its deadline and not shipped in full.", now,
                        "ContractItem", tranche.ItemId, $"supply:tranche-overdue:{tranche.ItemId:N}:{tranche.Sequence}:{tranche.Deadline:yyyyMMdd}:{user:N}"), null));
                }
            }
        }

        // 4. Allocations, supplementary requests and changed terms (B7) awaiting the orchard's answer: daily, at most 3 times.
        var allocations = await db.ContractAllocations
            .Where(a => a.ResponseStatus == OfferResponseStatus.Pending && a.ResponseDeadline >= today && a.ReminderCount < MaxResponseReminders &&
                a.MemberOrchard!.OwnerId != null && a.SupplyRequestItem!.ContractItem!.OutputContract!.Status == OutputContractStatus.Open)
            .Select(a => new { Allocation = a, OwnerId = a.MemberOrchard!.OwnerId!.Value }).ToListAsync(ct);
        foreach (var x in allocations)
        {
            pending.Add((Notification.Create(x.OwnerId, "AllocationResponseReminder",
                $"A supply allocation awaits your response by {x.Allocation.ResponseDeadline:dd/MM/yyyy}.", now, "ContractAllocation", x.Allocation.Id,
                $"supply:allocation-response:{x.Allocation.Id:N}:{day}"), x.Allocation.MarkReminded));
        }
        var supplementary = await db.SupplementaryRequests
            .Where(s => s.Status == SupplementaryRequestStatus.Open && s.ResponseStatus == OfferResponseStatus.Pending && s.ResponseDeadline >= today &&
                s.ReminderCount < MaxResponseReminders && s.MemberOrchard!.OwnerId != null)
            .Select(s => new { Request = s, OwnerId = s.MemberOrchard!.OwnerId!.Value }).ToListAsync(ct);
        foreach (var x in supplementary)
        {
            pending.Add((Notification.Create(x.OwnerId, "SupplementaryResponseReminder",
                $"A supplementary request awaits your response by {x.Request.ResponseDeadline:dd/MM/yyyy}.", now, "SupplementaryRequest", x.Request.Id,
                $"supply:supplementary-response:{x.Request.Id:N}:{day}"), x.Request.MarkReminded));
        }

        var reconfirmations = await db.OutputCommitments
            .Where(c => c.DeletedAt == null && c.ReconfirmationReminderCount < MaxResponseReminders && c.MemberOrchard!.OwnerId != null &&
                c.AcceptedTermsVersion < c.SupplyRequestItem!.TermsVersion && c.SupplyRequestItem.ContractItem!.OutputContract!.Status == OutputContractStatus.Open)
            .Select(c => new { Commitment = c, OwnerId = c.MemberOrchard!.OwnerId!.Value, c.SupplyRequestItem!.OrchardSupplyRequestId,
                c.SupplyRequestItem.OrchardSupplyRequest!.RequestCode }).ToListAsync(ct);
        foreach (var x in reconfirmations)
        {
            pending.Add((Notification.Create(x.OwnerId, "CommitmentReconfirmationReminder",
                $"The terms of supply request {x.RequestCode} have changed; your commitment awaits reconfirmation.", now, "OrchardSupplyRequest", x.OrchardSupplyRequestId,
                $"supply:reconfirmation:{x.Commitment.Id:N}:{day}"), x.Commitment.MarkReconfirmationReminded));
        }
        // 5. Issued settlement statements awaiting confirmation (MSG-119): daily, at most 3 times.
        var statements = await db.SettlementStatements
            .Where(s => s.Status == SettlementStatementStatus.Issued && s.ReminderCount < MaxResponseReminders && s.MemberOrchard!.OwnerId != null)
            .Select(s => new { Statement = s, OwnerId = s.MemberOrchard!.OwnerId!.Value }).ToListAsync(ct);
        foreach (var x in statements.Where(x => x.Statement.IssuedAt?.ToVietnamDate() < today))
        {
            pending.Add((Notification.Create(x.OwnerId, "SettlementStatementReminder",
                $"Settlement statement {x.Statement.StatementNumber} awaits your confirmation.", now, "SettlementStatement", x.Statement.Id,
                $"supply:settlement-response:{x.Statement.Id:N}:{day}"), x.Statement.MarkReminded));
        }

        if (pending.Count == 0)
        {
            return 0;
        }
        var keys = pending.Select(p => p.Notice.DeduplicationKey!).ToArray();
        var sent = (await db.Notifications.AsNoTracking().Where(n => n.DeduplicationKey != null && keys.Contains(n.DeduplicationKey))
            .Select(n => n.DeduplicationKey!).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var fresh = pending.Where(p => !sent.Contains(p.Notice.DeduplicationKey!)).ToList();
        foreach (var (notice, onSent) in fresh)
        {
            onSent?.Invoke();
            await db.Notifications.AddAsync(notice, ct);
        }
        await db.SaveChangesAsync(ct);
        return fresh.Count;
    }
}
