using System.Data;
using System.Text.Json;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Allocations;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using HQSCare.Application.Features.Allocations.Common;
using HQSCare.Application.Features.Allocations.Contracts;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class AllocationPreviewService(ApplicationDbContext db, IDataProtectionProvider protection, TimeProvider clock)
    : IAllocationPreviewService
{
    public async Task<Result<AllocationPatchResult>> ValidateSnapshotAsync(Guid contractId, IReadOnlyList<AllocationPair> pairs,
        string snapshotToken, byte[] rowVersion, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Allocation apply requires the contract transaction.");
        }
        var preview = await PreviewAsync(contractId, pairs, ct);
        if (preview.IsFailure)
        {
            return Result.Failure<AllocationPatchResult>(preview.Error);
        }
        if (!preview.Value.RowVersion.SequenceEqual(rowVersion))
        {
            return Result.Failure<AllocationPatchResult>(CommonErrors.ConcurrencyConflict);
        }
        var protector = protection.CreateProtector("HQSCare.FE02.AllocationSnapshot.v1");
        try
        {
            if (!string.Equals(protector.Unprotect(snapshotToken), protector.Unprotect(preview.Value.SnapshotToken), StringComparison.Ordinal))
            {
                return Result.Failure<AllocationPatchResult>(ContractAllocationErrors.SnapshotStale);
            }
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return Result.Failure<AllocationPatchResult>(ContractAllocationErrors.SnapshotStale);
        }
        // GBR-141: a quota the orchard left unanswered past its deadline is not settled, so the same quantity is offered again,
        // unless nobody is there to answer it.
        var today = clock.GetVietnamToday();
        var available = Available(db);
        var settled = await db.ContractAllocations.AsNoTracking().Where(a => a.SupplyRequestItem!.ContractItem!.OutputContractId == contractId &&
                !(a.ResponseStatus == OfferResponseStatus.Pending && a.ResponseDeadline < today && available.Any(o => o.Id == a.MemberOrchardId)))
            .Select(a => new AllocationPair(a.SupplyRequestItemId, a.MemberOrchardId, a.AllocatedQuantity)).ToListAsync(ct);
        var changed = pairs.Where(p => !settled.Any(c => c.SupplyRequestItemId == p.SupplyRequestItemId && c.MemberOrchardId == p.MemberOrchardId && c.Quantity == p.Quantity)).ToArray();
        return Result.Success(new AllocationPatchResult(preview.Value.Pairs, changed, preview.Value.Warnings));
    }

    // The orchard is active and its owner can sign in to answer.
    internal static IQueryable<MemberOrchard> Available(ApplicationDbContext db) => db.MemberOrchards.AsNoTracking()
        .Where(o => o.Status == OrchardStatus.Active && db.Users.Any(u => u.Id == o.OwnerId && u.IsActive));

    public async Task<Result<AllocationPreviewResponse>> PreviewAsync(Guid contractId, IReadOnlyList<AllocationPair> pairs, CancellationToken ct)
    {
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var contract = await db.OutputContracts.AsNoTracking().Where(c => c.Id == contractId)
            .Select(c => new { c.Id, c.Status, c.RowVersion }).SingleOrDefaultAsync(ct);
        if (contract is null)
        {
            return Result.Failure<AllocationPreviewResponse>(OutputContractErrors.NotFound(contractId));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<AllocationPreviewResponse>(OutputContract.NotOpenError(contract.Status));
        }
        var items = await db.SupplyRequestItems.AsNoTracking().Where(i => i.ContractItem!.OutputContractId == contractId)
            .OrderBy(i => i.Id).Select(i => new AllocationSupplyItem(i.Id, i.ContractItemId)).ToListAsync(ct);
        var orchards = pairs.Select(p => p.MemberOrchardId).Distinct().ToArray();
        var eligible = await Available(db).Where(o => orchards.Contains(o.Id)).OrderBy(o => o.Id).Select(o => new { o.Id, o.OwnerId }).ToListAsync(ct);
        if (pairs.Any(p => items.All(i => i.SupplyRequestItemId != p.SupplyRequestItemId)) ||
            await db.MemberOrchards.AsNoTracking().CountAsync(o => orchards.Contains(o.Id), ct) != orchards.Length)
        {
            return Result.Failure<AllocationPreviewResponse>(ContractAllocationErrors.NotFound(Guid.Empty));
        }
        var current = await db.ContractAllocations.AsNoTracking().Where(a => a.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .OrderBy(a => a.SupplyRequestItemId).ThenBy(a => a.MemberOrchardId)
            .Select(a => new AllocationPair(a.SupplyRequestItemId, a.MemberOrchardId, a.AllocatedQuantity)).ToListAsync(ct);
        // UC-027: only an orchard whose owner can answer gets more; an unavailable one can still be lowered or left as it is.
        if (pairs.Any(p => eligible.All(o => o.Id != p.MemberOrchardId) && p.Quantity > (current.SingleOrDefault(c =>
                c.SupplyRequestItemId == p.SupplyRequestItemId && c.MemberOrchardId == p.MemberOrchardId)?.Quantity ?? 0m)))
        {
            return Result.Failure<AllocationPreviewResponse>(OfferResponseErrors.OrchardNotAvailable);
        }
        var commitments = await db.OutputCommitments.AsNoTracking().Where(c => c.DeletedAt == null &&
            c.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .OrderBy(c => c.SupplyRequestItemId).ThenBy(c => c.MemberOrchardId)
            .Select(c => new AllocationPair(c.SupplyRequestItemId, c.MemberOrchardId, c.CommittedQuantity)).ToListAsync(ct);
        var targets = await db.ContractItems.AsNoTracking().Where(i => i.OutputContractId == contractId).OrderBy(i => i.Id)
            .Select(i => new AllocationItemTarget(i.Id, i.RequiredQuantity, i.TolerancePercent)).ToListAsync(ct);
        var allocationVersions = await db.ContractAllocations.AsNoTracking()
            .Where(a => a.SupplyRequestItem!.ContractItem!.OutputContractId == contractId).OrderBy(a => a.Id)
            .Select(a => new { a.Id, a.RowVersion }).ToListAsync(ct);
        var commitmentVersions = await db.OutputCommitments.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.SupplyRequestItem!.ContractItem!.OutputContractId == contractId).OrderBy(c => c.Id)
            .Select(c => new { c.Id, c.RowVersion }).ToListAsync(ct);
        var lowered = pairs.Where(p => !current.Any(c => c.SupplyRequestItemId == p.SupplyRequestItemId && c.MemberOrchardId == p.MemberOrchardId &&
            c.Quantity == p.Quantity)).ToArray();
        if (lowered.Length > 0)
        {
            // AMENDMENT-v0.8 B1 (GBR-140): allocate only after registration closed or the response deadline passed. B3 (v0.9): a closed
            // request takes no more commitments either, so it never blocks the allocation.
            var changedItems = lowered.Select(p => p.SupplyRequestItemId).Distinct().ToArray();
            var today = clock.GetVietnamToday();
            if (await db.SupplyRequestItems.AsNoTracking().AnyAsync(i => changedItems.Contains(i.Id) &&
                    i.OrchardSupplyRequest!.Status == SupplyRequestStatus.Published && i.OrchardSupplyRequest.RegistrationClosedAt == null &&
                    i.ResponseDeadline >= today, ct))
            {
                return Result.Failure<AllocationPreviewResponse>(OfferResponseErrors.RegistrationOpen);
            }
            var loweredOrchards = lowered.Select(p => p.MemberOrchardId).Distinct().ToArray();
            var loweredItems = lowered.Select(p => p.SupplyRequestItemId).Distinct().ToArray();
            // H2 + AMENDMENT-v0.7: ordinary lots only; declared until weighed, weighed until inspected, then accepted; cancelled count nothing.
            var delivered = await db.DeliveryLots.AsNoTracking().Where(l => loweredOrchards.Contains(l.MemberOrchardId) &&
                    loweredItems.Contains(l.SupplyRequestItemId) && l.SupplementaryRequestId == null && l.Status != DeliveryLotStatus.Cancelled)
                .GroupBy(l => new { l.MemberOrchardId, l.SupplyRequestItemId })
                .Select(g => new { g.Key.MemberOrchardId, g.Key.SupplyRequestItemId,
                    Quantity = g.Sum(l => l.Status == DeliveryLotStatus.Inspected ? l.AcceptedQuantity ?? 0m
                        : l.Status == DeliveryLotStatus.Received ? l.ReceivedQuantity ?? l.DeliveredQuantity : l.DeliveredQuantity) })
                .ToListAsync(ct);
            var below = lowered.OrderBy(p => p.SupplyRequestItemId).ThenBy(p => p.MemberOrchardId)
                .Select(p => (Pair: p, Delivered: delivered.SingleOrDefault(d => d.MemberOrchardId == p.MemberOrchardId &&
                    d.SupplyRequestItemId == p.SupplyRequestItemId)?.Quantity ?? 0m))
                .FirstOrDefault(x => x.Pair.Quantity < x.Delivered);
            if (below.Pair is not null)
            {
                return Result.Failure<AllocationPreviewResponse>(
                    ContractAllocationErrors.BelowDeliveredQuantity(below.Pair.MemberOrchardId, below.Pair.SupplyRequestItemId, below.Delivered));
            }
        }
        var awaiting = await db.OutputCommitments.AsNoTracking().Where(c => c.DeletedAt == null &&
                c.SupplyRequestItem!.ContractItem!.OutputContractId == contractId && c.AcceptedTermsVersion < c.SupplyRequestItem.TermsVersion)
            .Select(c => new AllocationPair(c.SupplyRequestItemId, c.MemberOrchardId, c.CommittedQuantity)).ToListAsync(ct);
        var calculated = AllocationPatchCalculator.Calculate(current, pairs, commitments, items, targets, awaiting);
        var state = JsonSerializer.Serialize(new
        {
            ContractId = contract.Id, contract.Status, contract.RowVersion, Items = items, Current = current,
            Commitments = commitments, Targets = targets, Eligible = eligible, AllocationVersions = allocationVersions,
            CommitmentVersions = commitmentVersions,
            Patch = pairs.OrderBy(p => p.SupplyRequestItemId).ThenBy(p => p.MemberOrchardId)
        });
        var token = protection.CreateProtector("HQSCare.FE02.AllocationSnapshot.v1").Protect(state);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }
        return Result.Success(new AllocationPreviewResponse(contractId, contract.RowVersion, token, calculated.FinalPairs, calculated.Warnings));
    }
}
